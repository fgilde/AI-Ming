// Runs the plugin against a stand-in for the Stream Deck app and a stand-in for Power Aim:
//   node integrations/streamdeck/test.mjs
// No Stream Deck, no Power Aim and no packages needed. Exits with an error when the plugin misbehaves.
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { createHash } from 'node:crypto';
import fs from 'node:fs';
import http from 'node:http';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const TOKEN = 'test-token';

// ---------- stand-in for Power Aim's local interface ----------
const items = [
    { id: 'ToggleState.AimAssist', kind: 'toggle', group: 'Toggles', title: 'Aim Assist', value: 0, text: 'off', min: 0, max: 1, step: 1 },
    { id: 'SliderSettings.FOVSize', kind: 'slider', group: 'Sliders', title: 'FOV Size', value: 600, text: '600 Size', min: 100, max: 1100, step: 10 },
    { id: 'Config.cod.cfg', kind: 'command', group: 'Configs', title: 'cod', value: 0, text: '', min: 0, max: 0, step: 0 },
];
const requests = [];
let listener = null;   // the open event stream
const push = item => listener?.write(`event: item\ndata: ${JSON.stringify(item)}\n\n`);
const app = http.createServer((request, response) => {
    if (request.headers.authorization !== 'Bearer ' + TOKEN) return response.writeHead(401).end('{}');
    const url = new URL(request.url, 'http://x');
    requests.push(request.method + ' ' + decodeURIComponent(url.pathname) + url.search);
    if (url.pathname === '/api/events') {
        response.writeHead(200, { 'Content-Type': 'text/event-stream' });
        response.write('event: hello\ndata: {}\n\n');
        listener = response;
        return;
    }
    if (url.pathname === '/api/items') return response.end(JSON.stringify(items));
    const [, , , id, verb] = url.pathname.split('/');
    const item = items.find(i => i.id === decodeURIComponent(id));
    if (!item) return response.writeHead(404).end('{}');
    if (verb === 'toggle') { item.value = item.value ? 0 : 1; item.text = item.value ? 'on' : 'off'; }
    if (verb === 'adjust') { item.value += Number(url.searchParams.get('steps')) * item.step; item.text = item.value + ' Size'; }
    response.end(JSON.stringify(item));
});

// ---------- stand-in for the Stream Deck app: a WebSocket server, just enough of it ----------
const sent = [];       // what the plugin told the device
let plugin = null;     // socket to the plugin
const waiting = [];
const deck = http.createServer().on('upgrade', (request, socket) => {
    const accept = createHash('sha1').update(request.headers['sec-websocket-key'] + '258EAFA5-E914-47DA-95CA-C5AB0DC85B11').digest('base64');
    socket.write(`HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: ${accept}\r\n\r\n`);
    plugin = socket;
    let buffer = Buffer.alloc(0);
    socket.on('data', data => {
        buffer = Buffer.concat([buffer, data]);
        for (;;) {   // frames from a client are masked; lengths over 64 KiB do not occur here
            if (buffer.length < 2) return;
            let length = buffer[1] & 127, offset = 2;
            if (length === 126) { if (buffer.length < 4) return; length = buffer.readUInt16BE(2); offset = 4; }
            if (buffer.length < offset + 4 + length) return;
            const mask = buffer.subarray(offset, offset + 4), body = Buffer.from(buffer.subarray(offset + 4, offset + 4 + length));
            const opcode = buffer[0] & 15;
            buffer = buffer.subarray(offset + 4 + length);
            if (opcode !== 1) continue;
            for (let i = 0; i < body.length; i++) body[i] ^= mask[i % 4];
            sent.push(JSON.parse(body.toString()));
            waiting.splice(0).forEach(check => check());
        }
    });
});
const tell = message => {
    const body = Buffer.from(JSON.stringify(message));
    const head = body.length < 126 ? Buffer.from([129, body.length]) : Buffer.from([129, 126, body.length >> 8, body.length & 255]);
    plugin.write(Buffer.concat([head, body]));
};
// Waits until the plugin has sent a message that fits, and returns it.
const expect = (what, fits) => new Promise((resolve, reject) => {
    const from = sent.length;
    const timer = setTimeout(() => reject(new Error(`not seen: ${what}\nsent since: ${JSON.stringify(sent.slice(from))}`)), 5000);
    const check = () => {
        const hit = sent.slice(from).find(fits);
        if (hit) { clearTimeout(timer); resolve(hit); } else waiting.push(check);
    };
    check();
});
const listen = server => new Promise(resolve => server.listen(0, '127.0.0.1', () => resolve(server.address().port)));

const appPort = await listen(app), deckPort = await listen(deck);
const settings = path.join(fs.mkdtempSync(path.join(os.tmpdir(), 'poweraim-sd-')), 'RemoteControl.json');
fs.writeFileSync(settings, '﻿' + JSON.stringify({ Enabled: true, Port: appPort, Token: TOKEN }));
const child = spawn(process.execPath, [path.join(here, 'com.gilde.poweraim.sdPlugin', 'plugin.js'),
    '-port', deckPort, '-pluginUUID', 'PLUGIN', '-registerEvent', 'registerPlugin', '-info', '{}'],
    { env: { ...process.env, POWERAIM_REMOTE_SETTINGS: settings }, stdio: 'inherit' });

try {
    const TOGGLE = 'com.gilde.poweraim.toggle', CONFIG = 'com.gilde.poweraim.config', SLIDER = 'com.gilde.poweraim.slider';
    assert.deepEqual(await expect('registration', m => m.event === 'registerPlugin'), { event: 'registerPlugin', uuid: 'PLUGIN' });
    const appear = (action, context, id, controller = 'Keypad') =>
        tell({ event: 'willAppear', action, context, device: 'D', payload: { settings: id ? { id } : {}, controller } });

    // a key shows its item's title and state as soon as Power Aim answers
    let wait = [expect('title', m => m.event === 'setTitle' && m.context === 'K1' && m.payload.title === 'Aim Assist'),
                expect('state off', m => m.event === 'setState' && m.context === 'K1' && m.payload.state === 0)];
    appear(TOGGLE, 'K1', 'ToggleState.AimAssist');
    await Promise.all(wait);

    // pressing it switches the item in Power Aim, with the token, and the key turns on
    wait = expect('state on', m => m.event === 'setState' && m.context === 'K1' && m.payload.state === 1);
    tell({ event: 'keyDown', action: TOGGLE, context: 'K1', payload: {} });
    await wait;
    assert.ok(requests.includes('POST /api/items/ToggleState.AimAssist/toggle'));

    // a change made in Power Aim itself reaches the key
    wait = expect('state off again', m => m.event === 'setState' && m.context === 'K1' && m.payload.state === 0);
    push({ ...items[0], value: 0, text: 'off' });
    await wait;

    // a dial changes the slider by the turned steps and shows value and position
    wait = expect('dial display', m => m.event === 'setFeedback' && m.context === 'E1' && m.payload.value === '600 Size' && m.payload.indicator.value === 50);
    appear(SLIDER, 'E1', 'SliderSettings.FOVSize', 'Encoder');
    await wait;
    wait = expect('dial display after turn', m => m.event === 'setFeedback' && m.context === 'E1' && m.payload.value === '570 Size');
    tell({ event: 'dialRotate', action: SLIDER, context: 'E1', payload: { ticks: -3, pressed: false } });
    await wait;
    assert.ok(requests.includes('POST /api/items/SliderSettings.FOVSize/adjust?steps=-3'));

    // a config key loads the config and confirms
    appear(CONFIG, 'C1', 'Config.cod.cfg');
    wait = expect('ok mark', m => m.event === 'showOk' && m.context === 'C1');
    tell({ event: 'keyDown', action: CONFIG, context: 'C1', payload: {} });
    await wait;
    assert.ok(requests.includes('POST /api/items/Config.cod.cfg/run'));

    // the settings panel is offered only what fits the action
    wait = expect('list for the panel', m => m.event === 'sendToPropertyInspector' && m.context === 'K1');
    tell({ event: 'sendToPlugin', action: TOGGLE, context: 'K1', payload: { request: 'items' } });
    assert.deepEqual((await wait).payload, { connected: true, items: [{ id: 'ToggleState.AimAssist', title: 'Aim Assist', group: 'Toggles' }] });

    // choosing another item in the panel changes what the key shows
    wait = expect('unknown item', m => m.event === 'setTitle' && m.context === 'K1' && m.payload.title === '?');
    tell({ event: 'didReceiveSettings', action: TOGGLE, context: 'K1', payload: { settings: { id: 'Gone.Item' } } });
    await wait;
    wait = expect('alert', m => m.event === 'showAlert' && m.context === 'K1');
    tell({ event: 'keyDown', action: TOGGLE, context: 'K1', payload: {} });
    await wait;

    // Power Aim closes: keys show that they are cut off; it comes back: they recover by themselves
    appear(TOGGLE, 'K2', 'ToggleState.AimAssist');
    wait = expect('cut off', m => m.event === 'setTitle' && m.context === 'K2' && m.payload.title.endsWith('–'));
    listener.destroy(); listener = null;
    await wait;
    await expect('back', m => m.event === 'setTitle' && m.context === 'K2' && m.payload.title === 'Aim Assist');

    console.log('OK: Stream Deck plugin behaves');
} finally {
    child.kill();
    app.closeAllConnections(); app.close(); deck.close(); plugin?.destroy();
    fs.rmSync(path.dirname(settings), { recursive: true, force: true });
}
