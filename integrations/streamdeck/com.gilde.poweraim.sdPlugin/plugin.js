// Stream Deck plugin for Power Aim's remote control.
// Plain Node.js 24 (WebSocket and fetch are built in): no packages, no build step.
//
// Two connections: one to the Stream Deck app (it starts this file and tells it the port), one to
// Power Aim's local interface. Port and token for the second come from the file Power Aim writes.
const fs = require('node:fs');
const path = require('node:path');

const argument = name => process.argv[process.argv.indexOf('-' + name) + 1];
const settingsFile = process.env.POWERAIM_REMOTE_SETTINGS || path.join(process.env.APPDATA || '', 'AI-M', 'RemoteControl.json');
const KIND = { 'com.gilde.poweraim.toggle': 'toggle', 'com.gilde.poweraim.config': 'command', 'com.gilde.poweraim.slider': 'slider' };

const controls = new Map();   // context -> { action, controller, id }: what is on the device right now
let items = new Map();        // id -> item, as Power Aim lists it
let app = null;               // { url, headers } while Power Aim answers
const connected = () => app !== null;

// ---------- Stream Deck ----------
const deck = new WebSocket('ws://127.0.0.1:' + argument('port'));
const send = (event, context, payload) => {
    if (deck.readyState === WebSocket.OPEN) deck.send(JSON.stringify({ event, context, payload }));
};
deck.addEventListener('open', () => deck.send(JSON.stringify({ event: argument('registerEvent'), uuid: argument('pluginUUID') })));
deck.addEventListener('close', () => process.exit(0));
deck.addEventListener('message', message => {
    const { event, action, context, payload } = JSON.parse(message.data);
    const control = controls.get(context);
    switch (event) {
        case 'willAppear':
            controls.set(context, { action, controller: payload.controller, id: payload.settings?.id });
            show(context);
            break;
        case 'didReceiveSettings':
            if (control) { control.id = payload.settings?.id; show(context); }
            break;
        case 'willDisappear':
            controls.delete(context);
            break;
        case 'keyDown':
            if (control) change(context, KIND[control.action] === 'command' ? 'run' : 'toggle');
            break;
        case 'dialRotate':
            if (control && payload.ticks) change(context, 'adjust?steps=' + payload.ticks);
            break;
        case 'sendToPlugin':   // the settings panel asks what can be put on this control
            send('sendToPropertyInspector', context, {
                connected: connected(),
                items: [...items.values()].filter(item => item.kind === KIND[action]).map(({ id, title, group }) => ({ id, title, group })),
            });
            break;
    }
});

// A title in up to three short lines: the keys do not wrap text themselves.
function wrap(title) {
    const lines = [];
    for (const word of title.split(/\s+/)) {
        if (lines.length && (lines.at(-1) + ' ' + word).length <= 10) lines[lines.length - 1] += ' ' + word;
        else lines.push(word);
    }
    return lines.length > 3 ? lines.slice(0, 3).join('\n') + '…' : lines.join('\n');
}

function show(context) {
    const control = controls.get(context);
    if (!control) return;
    const item = items.get(control.id);
    const known = connected() && item;
    if (control.controller === 'Encoder') {
        const share = item && item.max > item.min ? Math.round((item.value - item.min) / (item.max - item.min) * 100) : 0;
        send('setFeedback', context, { title: item?.title ?? 'Power Aim', value: known ? item.text : '–', indicator: { value: known ? share : 0 } });
        return;
    }
    send('setTitle', context, { title: item ? wrap(item.title) + (known ? '' : '\n–') : control.id ? '?' : 'Power\nAim' });
    if (KIND[control.action] === 'toggle') send('setState', context, { state: known && item.value ? 1 : 0 });
}
const showAll = id => { for (const [context, control] of controls) if (id === undefined || control.id === id) show(context); };

// ---------- Power Aim ----------
async function change(context, verb) {
    const control = controls.get(context);
    try {
        if (!connected() || !control.id) throw new Error('not connected');
        const answer = await fetch(`${app.url}/api/items/${encodeURIComponent(control.id)}/${verb}`, { method: 'POST', headers: app.headers });
        if (!answer.ok) throw new Error('status ' + answer.status);
        const item = await answer.json();
        if (item?.id) { items.set(item.id, item); showAll(item.id); }
        if (verb === 'run') send('showOk', context);
    } catch {
        send('showAlert', context);   // the yellow triangle: Power Aim is closed, remote control is off, or the item is gone
    }
}

async function loadItems(api) {
    const answer = await fetch(api.url + '/api/items', { headers: api.headers });
    if (!answer.ok) throw new Error('status ' + answer.status);
    items = new Map((await answer.json()).map(item => [item.id, item]));
}

// Reads the list, then listens for changes until the connection ends; then waits and starts over.
// So the keys come back by themselves when Power Aim starts, restarts or gets a new token.
async function watchApp() {
    for (;;) {
        try {
            const { Port, Token } = JSON.parse(fs.readFileSync(settingsFile, 'utf8').replace(/^﻿/, ''));
            const api = { url: 'http://127.0.0.1:' + Port, headers: { Authorization: 'Bearer ' + Token } };
            await loadItems(api);
            const events = await fetch(api.url + '/api/events', { headers: api.headers });
            if (!events.ok) throw new Error('status ' + events.status);
            app = api;
            showAll();
            let buffer = '';
            for await (const chunk of events.body.pipeThrough(new TextDecoderStream())) {
                buffer += chunk;
                for (let end; (end = buffer.indexOf('\n\n')) >= 0; buffer = buffer.slice(end + 2)) {
                    const block = buffer.slice(0, end);
                    const event = /^event: (.*)$/m.exec(block)?.[1];
                    if (event === 'item') {
                        const item = JSON.parse(/^data: (.*)$/m.exec(block)[1]);
                        items.set(item.id, item);
                        showAll(item.id);
                    } else if (event === 'catalog') {
                        await loadItems(api);
                        showAll();
                    }
                }
            }
        } catch {
            // Power Aim is closed, its remote control is off, or the token changed: try again below.
        }
        if (app) { app = null; showAll(); }
        await new Promise(resolve => setTimeout(resolve, 2000));
    }
}
watchApp();
