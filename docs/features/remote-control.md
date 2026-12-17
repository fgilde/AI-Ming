---
title: Remote Control
parent: Features
nav_order: 20
---

# Remote Control

Control PowerAim from a control surface on the same PC, such as a **Loupedeck** or a **Stream Deck**: buttons
for toggles, aim profiles, triggers and configs, dials for sliders. Buttons show the current state.

Open the **Remote control** page in the navigation.

## Switch it on

**Enable remote control** starts a small local server. It is **off by default**.

- It listens on this PC only (`127.0.0.1`), never on the network.
- Every request needs the **token** shown on the page. **New token** locks out every device that still has the old one.
- While it is on, a port is open on this PC (default `47800`, changeable). Switch it off when you use no control surface.

The page shows whether the server runs and how many devices are listening.

## Loupedeck

**Install Loupedeck plugin** opens the plugin package; the Loupedeck software installs it. The plugin finds port
and token by itself, there is nothing to set up.

In the Loupedeck software the plugin **Power Aim** then offers:

| Action | Use it on | What it does |
|---|---|---|
| **Toggle** | A button | One per toggle, aim profile and trigger. Press switches it, the button is green and says ON while it is on |
| **Config** | A button | One per config. Press loads it |
| **Slider** | A dial | One per slider. Turning changes it by the slider's own step, the display shows the value |

While PowerAim is closed or its remote control is off, the buttons are dark and show `–`; they come back by
themselves when the app is there again.

## Stream Deck

**Install Stream Deck plugin** opens the plugin package; the Stream Deck app asks whether to install it. It
needs Stream Deck 7.1 or newer and finds port and token by itself.

The plugin was built and tested against Elgato's documentation and a stand-in for the Stream Deck app, **not yet
on a real Stream Deck**. If something does not work, please open an issue.

In the Stream Deck app the category **Power Aim** then offers three actions. Drag one onto a key or dial and
choose in its settings what it controls:

| Action | Use it on | What it does |
|---|---|---|
| **Toggle** | A key | A toggle, aim profile or trigger. Press switches it, the key is green while it is on |
| **Load config** | A key | Press loads the chosen config |
| **Slider** | A dial (Stream Deck +) | Turning changes the slider by its own step, the touch strip shows value and position |

While PowerAim is closed or its remote control is off, keys show `–` under their name and answer a press with
the warning sign; they come back by themselves when the app is there again.

## What can be controlled

The table lists everything a device may see and change: every toggle and slider of the settings pages, each aim
profile and trigger (on/off) and each config (load).

- Untick **Allowed** to hide an item from all devices.
- **Test** sends the same request a device would send, so you see that it works without the hardware.
- **Copy address** copies the request for that item, for devices without a plugin.

**Last requests** shows what arrived and how it was answered, to find a wrongly assigned button.

## Other devices and scripts

Anything that can send an HTTP request on this PC can use the interface. Send the token in the header
`Authorization: Bearer <token>` (or as `?token=` in the address).

| Request | Effect |
|---|---|
| `GET /api/items` | All allowed items with value, text and range |
| `POST /api/items/{id}/toggle` | Switch a toggle, aim profile or trigger; also runs a command |
| `POST /api/items/{id}/set?value=` | Set a toggle (`on` / `off`) or a slider (number) |
| `POST /api/items/{id}/adjust?steps=` | Change a slider by that many of its own steps (negative = down) |
| `POST /api/items/{id}/run` | Run a command (load a config) |
| `GET /api/events` | Server-sent events: `item` when a value changed, `catalog` when the list changed |

The `id` of each item is shown in the table.
