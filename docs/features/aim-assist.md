---
title: Aim Assist
parent: Features
nav_order: 1
---

# Aim Assist
{: .no_toc }

<video controls preload="none" playsinline poster="/videos/aim.jpg" src="/videos/aim.mp4" style="width:100%;border-radius:8px;margin:4px 0 16px"></video>

The core PowerAim feature: while an aim key is held, the mouse (or a virtual controller stick) is
nudged toward the tracked target inside the FOV.

![Aim Tools page with Aim Assist + AimConfig cards](../images/aim-tools-page.png)

1. TOC
{:toc}

## What it does

Each frame, PowerAim:

1. Captures the screen region defined by the **FOV** (the FOV size drives the scanned region, see [FOV Overlay]({{ '/features/fov-overlay' | relative_url }}))
2. Runs the loaded ONNX model and filters detections by minimum confidence + target classes
3. Feeds detections into the **smart aim pipeline** (default): a SORT-style tracker assigns a stable identity to each target and coasts through dropped frames
4. Selects a target with **switch hysteresis** so the lock doesn't flip-flop between two enemies
5. Smooths the aim point with a **1€ filter** and aims at the configured **aim region** inside the target
6. Drives the cursor toward it with a **frame-rate-independent damped controller**, then sends the delta via the configured **mouse input method** (or the virtual right stick)

If no aim key is held, steps 3–6 still track but never move the cursor. ESP boxes and the FOV ring keep drawing.

## How to enable

1. **Aim Tools → Aim Assist → toggle on**
2. Make sure **Global Active** (top-center of the window) is also on. It's the master kill switch.
3. Hold any of the configured **Aim Key Bindings** in-game.

The aim-key chip supports multiple keys. By default it lists `Right Mouse Button` + `Left Alt`, and either one arms the aim.

{: .note }
Aim assist can be **paused by the HUD state**. If the active profile has
[aim-disengage rules](#per-profile-aim-disengage), assist is held off while a HUD region matches
(e.g. while a knife is equipped or you're not scoped), even though the aim key is held.

## Aim profiles

Aim is organised into **named profiles**, exactly like [Anti-Recoil]({{ '/features/anti-recoil' | relative_url }}).
There is no single "global" aim config any more. Each profile bundles the full aim feel
(responsiveness, aim region, tracking/smoothing tuning, prediction) plus its own **required aim key**
and optional activation conditions. **Several profiles can be active at once**: the aim action runs
every profile whose aim key is held and whose OCR condition (if any) is met.

- **Profile list** (Aim section): add / duplicate / delete profiles; the row toggle **enables** a profile, and an **engaged** badge shows which are aiming right now.
- **Required aim key**: set at the top of the profile editor; a profile can't aim without one, and PowerAim warns if two profiles share the same key.
- **Per-profile row hotkey**: bind a key on the list row to flip that profile's *enabled* state in-game.
- **OCR weapon auto-switch**: set an OCR region + a weapon-name substring; the profile engages when the HUD shows that weapon (needs **Auto-switch on OCR** on the profile). See [OCR]({{ '/features/ocr' | relative_url }}).
- **Process scope**: limit auto-activation to specific games via a process-name pattern.

The old global aim key, EMA and prediction settings are migrated onto a seeded **Default** profile on
first load, so nothing is lost.

### Presets

The profile editor has a **preset dropdown** at the top. Picking one overwrites only the tuning
fields (name and activation conditions are kept). They're starting points; fine-tune from there.

| Preset | Feel | Sensitivity | Notable |
|:-------|:-----|:------------|:--------|
| **Balanced (recommended)** | Firm, smooth, immediate. Start here | 0.45 | 1€ smoothing, tracking off (instant lock) |
| **Smooth tracking** | Calm, very sticky lock | 0.30 | 1€ smoothing, tracking (`SwitchFrames` 10) |
| **Snappy / flick** | Fast convergence, snaps to nearest | 0.75 | No smoothing, no tracking |
| **Precise (high DPI)** | Very fine and slow, for high-DPI mice | 0.15 | Heavy 1€ standstill smoothing, tracking |
| **Humanized** | Natural feel with a random aim point | 0.40 | `RandomAimPoint` on, tracking |
| **Legacy (no tracking)** | The old single-target path | 0.25 | `Smart Aim` off |

## Target and aim point

The profile editor's **Target and aim point** card holds everything about the target: what counts as
one (minimum confidence, class rules, optional target rule) and where inside it the aim goes. A text
in the card says in words what applies with the current settings and the loaded model; settings the
chosen aim point does not use are greyed out.

**Aim point** picks what decides the point. Only one applies at a time:

| Choice | The aim goes to |
|---|---|
| **Aim region** | The middle of the rectangle you draw with **Edit aim region** (same visual editor as the trigger areas), or a random point in it with **Random aim point** |
| **Pose: head / chest** | A body point (keypoint) of the model: nose (else eyes), or the middle between the shoulders. Only pose models deliver body points; with any other model the aim region applies |

Order, first match wins: pose body points → class anchor (a fixed point from the class rules, for
that class) → aim region. The **distance-dependent offset** then pulls the point toward the box centre
for small (far) boxes (not with pose), and the **additional offset** is added last in every case.

- **Random aim point**: a new random point inside the region each time the aim starts on a target, for a less robotic feel (the **Humanized** preset turns this on). With a large region the aim lands anywhere in it, so keep the region tight if it should stay on the head.
- **Area colour in the ESP**: the colour the region is outlined in when the ESP has **Show aim area** on.
- With the **V2 engine** the aim rests once it is close to its point; how close follows the region's width, up to the default region's width.

## Smart aim tuning

The smart path is layered. An **always-on core** (aim at the nearest detection and move a
proportional fraction of the remaining offset each frame) plus two **opt-in, ego-motion-immune**
layers on top: aim-point **smoothing** and **target tracking**. With both off you get exactly the
core. (Velocity *lead* was removed: it's broken in this closed loop, because the assist's own view
pan looks like target motion. It only returns once ego-motion compensation exists.)

These knobs live on the profile (mirrored to the live `AISettings` when the profile activates):

| Setting | What it does | Default |
|:--------|:-------------|:--------|
| **Mouse Sensitivity** | Per-60 Hz-frame approach fraction. **Higher = snappier, lower = smoother.** | 0.45 |
| **Aim Deadzone** | Crosshair-to-target radius (px) within which the move stops nudging. Kills standstill shake. | 3 px |
| **Smoothing** | Aim-point smoothing mode: **None** (raw), **EMA** (cheap fixed), or **1€** (adaptive: heavy at rest, light on flicks). Position-only, never a lead. | 1€ |
| **Target tracking** | Stable per-enemy identity + switch hysteresis so the aim stays on the same target. Aims only at the *raw* detection (no velocity), so it can't drift. Off = simple sticky-nearest. | Off |
| **Coast frames** | *(Tracking)* Frames a track may coast through dropped detections before it's dropped (bridges YOLO drop-outs). | 8 |
| **Switch frames** | *(Tracking)* Consecutive frames a challenger must stay better before the lock actually moves. | 6 |
| **Switch margin** | *(Tracking)* How much better (fraction) a challenger must be to be considered for a switch. | 0.25 |
| **Calibration (px/count)** | Set by the calibration wizard (the **Calibrate** button next to the sensitivity slider): measured screen-pixels per mouse count. Converts the pixel offset into *exact* mouse counts so the slider feels the same in every game. 0 = uncalibrated (1 px ≈ 1 count). | 0 |

The **1€** mode's two parameters, *min cutoff* (1.0, lower = smoother at rest) and *beta* (0.7,
higher = less lag on flicks), are set per preset and live in the config; the editor exposes the mode
itself. Tracking's association params (IoU threshold 0.2, min hits 3, alpha/beta 0.5/0.2) are fixed
internal defaults.

### Aim engine: Classic or V2

**Classic** is the path described above: it moves a fixed share of the remaining distance every frame
(the sensitivity slider). **V2** controls each axis on a model of the game's view: it subtracts moves
that are already sent but not visible yet, leads a steadily moving target, holds still once it is on
target and learns the real sensitivity and latency while aiming. V2 ignores the strength slider and
the deadzone; set **Latency compensation** instead (the delay from screen to output, typically
30–80 ms, 50 ms if unset). Overshoot or swinging → raise it; sluggish → lower it. Turn on **Show aim
point** in the ESP settings to see where it steers (cross) and where it will land (orange ring).

### Minimum confidence

**AI Minimum Confidence** (1–100 %, default 45) belongs to the aim profile: the profile aims only at
detections the model is at least that sure about. Each trigger and the ESP have their own value, so the
aim can pull towards a target at 50 % while a trigger fires from 60 %.

### Class rules

**Class rules…** sets, per class of the loaded model, whether it is a target, a minimum confidence,
a priority (lower wins when several classes are visible) and an optional fixed aim point inside the box.

![Class rules dialog](../images/class-rules.png)

### Live tuning

**Live tuning…** under the profile list opens a small always-on-top window with the response sliders of
the profile in use and of the gamepad output, so you can tune while the game runs.

![Live tuning window](../images/live-tuning.png)

### Per-profile aim-disengage

Each profile carries its own OCR-driven **disengage rules**: conditions that pause aim assist while
true (e.g. "knife equipped", "not scoped"). Edit them from the profile; they're read for the active
profile only. New profiles start empty. See [OCR → aim-disengage]({{ '/features/ocr#aim-disengage-rules' | relative_url }}).

## Use controller for aim

The **Use Controller for Aim** toggle makes the pipeline drive the **virtual right stick** instead of
sending mouse motion. That's the right setting for games that only accept gamepad input. It's greyed out
until ViGEm is set up; see [Gamepad Aim]({{ '/features/gamepad-aim' | relative_url }}).

## Legacy aim path

Turn **Smart Aim** off (or pick the *Legacy* preset) to run the original single-target path instead
of the tracker. It uses:

- **Sticky Aim**: holds the current target between frames on a composite score (distance + confidence + size + lock bonus) and only switches when a clearly better candidate appears. Controlled by **Sticky Aim Enabled**, **Sticky Aim Threshold** (80 px) and **Sticky Aim Max Lock Score** (100).
- **Movement Path**: the curve between current and target position: **Bezier** (default), **Lerp**, **Exponential**, **Adaptive** (Lerp short / Bezier long), **PerlinNoise** (organic jitter).
- **EMA Smoothening**: an exponential moving average on the target position (its own toggle + strength slider).
- **Predictions**: optional lead on moving targets: **Kalman Filter**, **Shall0e's Prediction**, **wisethef0x's EMA Prediction**.

{: .note }
The smart pipeline replaces all of the above with its tracker + 1€ filter + lead-time + damped
controller, so those legacy controls only take effect when Smart Aim is off.

## Tips

- **Pick a preset, then tweak.** *Smooth tracking* is a safe start; *Precise* if you run a high-DPI mouse; *Snappy* for fast duels.
- **Sensitivity is the main dial.** Higher snaps faster but can overshoot, so start low and ramp up.
- **Standstill shake?** Raise the Aim Deadzone a little, or lower the 1€ min cutoff.
- **Lock won't leave a downed enemy?** Lower Switch frames / Switch margin so it re-targets faster.
- **Want a more human look?** Use the *Humanized* preset (random aim point + slight lead).

## Troubleshooting

- **No detections in-game?** Turn on **Show Detected Player** (ESP) and verify boxes appear. If not, the model doesn't recognise what's on screen; try a different model.
- **Aim feels jittery?** Raise the Aim Deadzone, keep the 1€ filter on, lower the 1€ min cutoff.
- **Aim is too slow / laggy?** Raise Mouse Sensitivity, add a little Lead time, raise the 1€ beta.
- **Aim drags / stutters?** Check [Low FPS troubleshooting]({{ '/troubleshooting/low-fps' | relative_url }}). The AI loop may be running below 30 FPS.
