# dsh-plugin-photoshop

A [DeepSeek Harness](https://github.com/deepseek-ai/dsh) plugin for Windows desktop **Adobe Photoshop**: query documents, run ExtendScript, control tools and zoom, and replay saved brush-stroke plans on the real canvas — including smooth **variable-width strokes** that swell to fill a colour block and narrow back down along the same line.

![Windows](https://img.shields.io/badge/platform-Windows-0078D6)
![DSH](https://img.shields.io/badge/DSH-%3E%3D0.3.0--rc.2-4D6BFE)
![License](https://img.shields.io/badge/license-MIT-green)

[中文说明](README.md) · [Reference](docs/DETAIL.md) · [Examples](examples/README.md)

| Original reference | Result (replayed in Photoshop) |
|---|---|
| ![Original reference](assets/reference.png) | ![Result](assets/result.png) |

> **Showcase** — the picture on the right was reproduced in Photoshop CC 2018 from a `.pspaint` file by physically dragging the pencil across the canvas: 8 colour batches, 1,282 strokes, 1,871 variable-width segments, ~87k points, ~31k in-stroke mouse moves, about 13 minutes. The plan and output are in [`examples/showcase/`](examples/showcase/). Release assets include the full replay recording and finished PSD/PNG.

## Features

- **`photoshop_info`** — Photoshop version and all open documents (name, size, active document, layer count).
- **`photoshop_do`** — named actions (`run_jsx`, `open`, `zoom`, `fit`, `close`, `save_png`) plus arbitrary ExtendScript through the ExtendScript/COM bridge.
- **`photoshop_replay`** — read a `.pspaint` plan, draw every stroke on the real Photoshop canvas, and return a fresh layered `.psd` + `.png`. Existing outputs are never overwritten.
- **Variable-width strokes** — points are `[x, y]` or `[x, y, width]`. When the width changes along a stroke the bundled engine (`scripts/PaintVar.exe`) lifts the pen, sets the new brush diameter and puts the pen back down at the same point, so one continuous path can widen and narrow like a real brush.
- **Self-contained** — the painting engine is bundled and built from the C# sources in [`engine/src`](engine/src); no separate skill is required.

## How it works

```mermaid
flowchart LR
    A[DSH Agent / User] --> B[dsh-plugin-photoshop<br/>index.js]
    B -->|run-jsx.ps1| C[Photoshop COM / ExtendScript<br/>paint.jsx]
    B -->|paint-runner.ps1| D[scripts/PaintVar.exe<br/>engine/src + paint.jsx]
    D -->|Win32 SendInput<br/>mouse + keyboard| C
    C --> E[Photoshop canvas<br/>layers]
    C --> F[.psd / .png outputs]
```

This is not a headless rasterizer. The engine moves the actual mouse cursor and sends key presses to the running Photoshop window: it picks the tool, brush preset, colour and diameter from the toolbar, drags along the planned points, and lifts the mouse button between strokes. That is why each replay looks like a (very fast) person drawing on the canvas, and why Photoshop must be foregrounded and remain unobstructed while a replay runs.

## Requirements

- **Windows 10/11** with a desktop session (the plugin is marked `os: ["win32"]`; it relies on Win32 mouse/keyboard input and PowerShell 5.1).
- **Adobe Photoshop** desktop, running and able to accept COM/ExtendScript. Tested with **Adobe Photoshop CC 2018 (19.1.9)**; newer versions with classic scripting support should work but have not been verified here.
- **DeepSeek Harness ≥ 0.3.0-rc.2** with a Windows desktop profile.
- PowerShell 5.1 (`powershell.exe`). No Node.js runtime is needed beyond DSH itself; no npm dependencies are installed.

## Installation

### From GitHub (recommended)

1. Open DSH → **Plugins** → **Add plugin** (添加插件).
2. Paste the repository URL, either:
   - `https://github.com/CoolChen999/dsh-plugin-photoshop`, or
   - the explicit git spec `git+https://github.com/CoolChen999/dsh-plugin-photoshop.git` (optionally pinned to a commit: `git+https://github.com/CoolChen999/dsh-plugin-photoshop.git#<40-char-sha>`).
3. Confirm the installation and enable **Photoshop 绘画控制** / **Photoshop Control** in the plugin list.
4. Make sure Photoshop is already running with its scripting interface available. If the tools do not appear, reload the plugin or restart DSH.

### From a local checkout

```powershell
git clone https://github.com/CoolChen999/dsh-plugin-photoshop.git
```

Then add the cloned folder as a local plugin bundle in DSH, or copy it into your DSH profile's `node_modules` and reference the row (name `dsh-plugin-photoshop`) in the profile's `cordis.patch.yml`. The bundle manifest is `package.json` → `dsh.bundle.patch: ./cordis.patch.yml`.

### Verify the installation

In a DSH session on a desktop with Photoshop open:

```text
Use photoshop_info to show the open Photoshop documents.
Replay examples/quick-check.pspaint in Photoshop.
```

Or let the agent call `photoshop_replay` on [`examples/quick-check.pspaint`](examples/quick-check.pspaint) (three variable-width pencil strokes plus one uniform stroke, a few seconds). Outputs are written next to the plan, or to `outputDir` if supplied.

## Tools

### `photoshop_info`

Takes no parameters. Returns the running Photoshop version and every open document with its pixel size, layer count and which document is active.

### `photoshop_do`

| Parameter | Type | Notes |
|---|---|---|
| `action` | string | `run_jsx`, `open`, `zoom`, `fit`, `close` or `save_png` |
| `code` | string | `run_jsx`: ExtendScript source; takes precedence over `file` |
| `file` | string | `run_jsx`: path to a `.jsx`; `open` / `save_png`: target file |
| `zoom` | number | `zoom`: 0.05–8 (also centers the document) |
| `maxChars` | integer | `run_jsx`: truncate the text returned to the model (default 12000) |

ExtendScript is ES3 and has no `JSON` global; build structured strings manually and return them as text. Note that `save_png` saves a flattened copy of the active document without closing it, while `close` discards unsaved changes.

### `photoshop_replay`

| Parameter | Type | Default | Notes |
|---|---|---|---|
| `file` | string | required | `.pspaint` / `.json` plan |
| `outputDir` | string | plan directory | Where the new `.psd` and `.png` are copied |
| `zoom` | number | plan `zoom` | Override 0.05–8 |
| `speed` | number | plan `speed` | Override 0.35–2 (higher is faster) |
| `timeoutMinutes` | integer | `180` | Abort the replay after this many minutes |
| `savePsd` | boolean | `true` | Keep the layered PSD |
| `savePng` | boolean | `true` | Keep the PNG |

Returned fields: `ok`, `text`, `psd`, `png`, `batches`, `strokes`, `elapsedMs`, `replayDir`, `logTail`. Each replay uses a uniquely titled document (the plan title plus a short suffix), so it never collides with an already-open Photoshop document, and output filenames are timestamped + random (`replay-YYYYMMDDHHMMSS-xxxx.*`).

## Stroke plans (`.pspaint`)

A plan is a plain JSON file. The smallest useful plan looks like this:

```json
{
  "title": "My Painting",
  "width": 1254,
  "height": 1254,
  "layer": "Brushwork",
  "zoom": 1.05,
  "speed": 1.5,
  "batches": [
    {
      "brush": "pencil",
      "color": "3B3877",
      "size": 12,
      "strokes": [
        [[200, 300, 4], [300, 300, 20], [400, 300, 34], [500, 300, 20], [600, 300, 4]]
      ]
    },
    {
      "brush": "pencil",
      "color": "E9AF80",
      "size": 18,
      "strokes": [
        [[850, 900], [900, 902], [1000, 900], [1050, 900]]
      ]
    }
  ]
}
```

| Field | Required | Description |
|---|---|---|
| `title` | recommended | Document title base; non-empty, ≤ 80 chars (the replay adds a suffix). |
| `width`, `height` | yes | Canvas size in pixels. Every point must lie inside `0 .. width-1`, `0 .. height-1`. |
| `layer` | recommended | Name of the layer that receives the paint (≤ 80 chars). |
| `zoom` | no | Initial Photoshop zoom (default 0.5; 0.05–8). Choose a zoom at which the whole canvas is visible in your Photoshop workspace. |
| `speed` | no | Playback speed multiplier, 0.35–2.0 (default 1). |
| `batches[]` | yes | Ordered list of stroke batches; each batch sets a brush, colour and base size once, then draws its strokes in order. |
| `batches[].brush` | yes | One of `pencil` (Pencil tool, no preset), `hard`, `soft`, `hb`, `graphite`, `charcoal`, `pastel`, `ink` (Paintbrush tool presets), `oil` / `filbert` (Mixer Brush presets), `erase` (Eraser preset). |
| `batches[].preset` | no | Brush-preset name looked up in Photoshop's brush list. Defaults come from a fixed table using Simplified Chinese preset names (see note below); pass `preset` explicitly if your Photoshop is set to another language. |
| `batches[].color` | yes | Six hex digits `RRGGBB` **without** `#`. |
| `batches[].size` | yes | Base diameter in pixels (1–5000). For a varying-width stroke this is the starting diameter hint; widths are carried per point. |
| `batches[].strokes[]` | yes | Each stroke is an array of 2–20,000 points, each `[x, y]` or `[x, y, width]`. A variable-width plan needs at least 2 points per stroke. |
| `batches[].opacity`, `flow` | no | Integer percentages, 1–100 (default 100). |
| `batches[].wet`, `mix`, `load` | no | Mixer-brush options (`oil` / `filbert`): `wet` and `mix` 0–100 (defaults 70 / 22), `load` 1–100 (default 95). |
| `batches[].pace` | no | Per-batch speed multiplier, 0.35–2.0. |
| `batches[].pressure` | no | Must be `false` (the engine drives a mouse, not a pen tablet). |
| `engine` | no | Set `"varwidth"` to force the variable-width engine. It is also detected automatically when any point's third value differs from the stroke's first width. |

The same object may include a few power-user keys understood by the engine (`previous`, `sameLayer`, `fade`, `pan`, `zoomOutTo`); they are documented in the [engine README](engine/README.md).

> **Brush preset names are locale-dependent.** When `preset` is omitted the engine uses its built-in table: `hard → 硬边圆`, `soft → 柔边圆`, `hb → Kyle 的绘画盒 - 快乐 HB`, `graphite → KYLE 终极硬心铅笔`, `charcoal → KYLE 终极炭笔 25 px 中等 2`, `pastel → Kyle 的终极粉彩派对`, `ink → KYLE 终极上墨（粗和细）`, `oil → Kyle 的真实油画 - 01`, `filbert → Kyle 的实际油画圆形 Flex 潮湿`, `erase → Kyle 的橡皮擦 - 自然边缘`. These names come from the Chinese Photoshop installation used for testing. On an English or other-language Photoshop, keep `pencil` (which needs no preset) or provide the exact `preset` name from your Brushes panel.

**Tips for writing plans**

- Group strokes by brush + colour + size. Every batch switch costs a fraction of a second; batching is the main performance lever.
- Put the broad filling strokes first and finer strokes later, and keep points in drawing order. Resampling a curve every 3–5 px gives smooth motion without excessive plans.
- Use 2-element points for uniform strokes; use 3-element points when you want width to ramp. Repeated identical widths are merged into one continuous mouse-down segment by the engine.
- Zoom affects only how the canvas is displayed while drawing. The runner temporarily maximizes Photoshop and sets the plan zoom; framing that is too large for the workspace can make edge points unreachable, so prefer a zoom (e.g. 1.05 on a 2560×1600 display at 150% scaling) that keeps the full canvas inside the workspace.

### Coordinates and the drawing model

Points are **canvas pixels** measured from the top-left. During replay the engine converts them to screen coordinates using Photoshop's document view position and zoom. It also validates every point before starting, so a plan that is out of bounds or hidden under another window fails fast instead of painting a partial picture.

For a 3-element point, the third value is an exact brush diameter in pixels. A stroke is split into runs of equal width. At each boundary the engine:

1. finishes the current segment (mouse up),
2. selects the new diameter (set via Photoshop's brush options so non-standard diameters are exact),
3. restarts at the boundary coordinate (mouse down) and continues.

The result is a series of joined mouse-down segments that read as one tapered, swelling line. The `PaintVar.exe` engine also ignores pointer drift and brief focus loss while it is running (pressing **Esc** still stops it) so the pointer can be parked over the canvas without aborting long strokes.

## Showcase

| | |
|---|---|
| ![Result — final PNG produced by `photoshop_replay`](examples/showcase/result.png) | ![Replaying in Photoshop](assets/photoshop-replay.jpg) |
| Result — final PNG produced by `photoshop_replay` | Mid-replay in Photoshop at 105% zoom (from the full recording) |

- Plan: [`examples/showcase/whale.pspaint`](examples/showcase/whale.pspaint)
- Layers: background + `Pencil - growing line` on a 1254×1254 canvas, 10 colours sampled from a reference image, variable-width pencil strokes only (no fills, no blend modes).
- Measured on the test machine: 8 batches, 1,282 strokes, 1,871 width segments, 87,433 points, ~269k px of stroke travel, 31,103 in-stroke mouse moves, **774 s** end-to-end at zoom 1.05, speed 2.0.
- The same plan replays deterministically: after fixing the plan and running it through the plugin, the second full run took the same time and produced the same picture (PSD + PNG).

The full 13-minute screen recording (`whale-pencil-replay.mp4`, 2560×1600, 15 fps) and finished `whale-pencil.psd` / `.png` are attached to the GitHub release; large media is kept out of the Git tree.

## Repository layout

```text
dsh-plugin-photoshop/
├─ index.js                  # DSH plugin entry: tools + parameter schemas
├─ package.json              # DSH bundle manifest (dsh.bundle.patch)
├─ cordis.patch.yml          # bundle patch row
├─ icon.svg                  # plugin icon
├─ locale/{en,zh}.json       # plugin titles / descriptions
├─ scripts/
│  ├─ PaintVar.exe           # bundled painting engine (built from engine/src)
│  ├─ paint.jsx              # ExtendScript helper loaded by PaintVar.exe
│  ├─ paint-runner.ps1       # launches the engine, handles stop files / logs
│  └─ run-jsx.ps1            # Photoshop COM bridge for photoshop_info / photoshop_do
├─ engine/
│  ├─ build.ps1              # one-command rebuild of PaintVar.exe (no SDK needed)
│  ├─ src/                   # C# engine sources + paint.jsx
│  └─ README.md              # engine architecture, plan schema, build notes
├─ examples/
│  ├─ quick-check.pspaint    # small variable-width demo
│  ├─ showcase/              # full 13-minute showcase plan + finished PNG
│  └─ README.md
├─ docs/DETAIL.md            # tool reference, formats, limits, troubleshooting
├─ assets/                   # README images (reference, result, replay capture)
├─ LICENSE                   # MIT
├─ README.md                 # Chinese README
└─ README.en.md              # this file (English)
```

## Configuration

| Setting | Where | Effect |
|---|---|---|
| `paintExe` | plugin row `config` (e.g. in the DSH plugin settings) | Absolute path to an engine executable. Leave empty to use the bundled `scripts/PaintVar.exe`. |
| `PS_PAINT_EXE` | environment variable | Same override; `config.paintExe` wins if both are set. |
| `outputDir` | `photoshop_replay` tool arg | Destination for replay results (default: next to the plan). |

Engine resolution order: `config.paintExe` / `PS_PAINT_EXE` → bundled `scripts/PaintVar.exe` → (variables only) `~/.dsh/skills/photoshop-pencil/scripts/PaintVar.exe` → `~/.dsh/skills/photoshop-pencil/scripts/Paint.exe`. The bundled engine (with its `paint.jsx` companion) is copied to `%TEMP%\dsh-photoshop-engine` before each replay, so it is never started from inside a sandboxed workspace folder. If you point `paintExe` at an original `Paint.exe`, variable-width plans are rejected with a clear error instead of being drawn incorrectly.

## Build the engine from source

`PaintVar.exe` is compiled from the C# sources in [`engine/src`](engine/src) with the classic .NET Framework compiler that ships with Windows:

```powershell
# from the repository root
powershell -NoProfile -ExecutionPolicy Bypass -File .\engine\build.ps1
# or: npm run build:engine
```

The build writes `scripts/PaintVar.exe` and copies `engine/src/paint.jsx` next to it. No Visual Studio or .NET SDK is required. See [`engine/README.md`](engine/README.md) for architecture, the engine plan schema and rebuild details.

## Limits and troubleshooting

| Symptom | Likely cause / fix |
|---|---|
| Replay stops with `Paused: pointer moved` | Another process took the mouse or focus. The bundled engine ignores pointer drift during a run, but the final `Paint.exe` fallback does not. Keep hands off the mouse and do not switch windows while a replay runs. |
| Replay stops with `Point covered …` / `outside …` | The canvas is partly off-screen, the zoom is too large for the workspace, or a popup covers a point. Lower `zoom` (or pass a smaller `zoom`) and close dialogs before replaying. |
| `variable-width engine PaintVar.exe not found` | Reinstall the plugin bundle so `scripts/PaintVar.exe` exists, or set `PS_PAINT_EXE` / `config.paintExe` to a valid copy. |
| `No visible Photoshop window` from the bundled engine | Use the plugin as shipped (it stages the engine to `%TEMP%\dsh-photoshop-engine`); if you set `paintExe` yourself, point it outside the sandboxed workspace and make sure Photoshop is already running with a visible main window. |
| `Title already open` | An old Photoshop document with the same title is still open. Replay uses a unique suffix, so this normally means Photoshop is busy or a previous run left a document to recover; close stale docs and retry. |
| Nothing appears to move | Photoshop is not foreground / minimized, or the desktop session is locked. Bring Photoshop to the front and keep the screen unlocked for the duration of the replay. |
| Replay is much slower than expected | Many tiny batches, high point density, or `speed` below 1. Group batches and keep the plan's `speed` at 1.5–2.0. |
| Tools missing after install | Confirm DSH is on Windows and ≥ 0.3.0-rc.2, the bundle is enabled, and Photoshop's scripting interface answers from the same user session. |

**Operational limits**

- Only Windows desktop; no macOS/Linux support.
- The plugin moves the real mouse and keyboard. Do not use the machine while a replay is running.
- A full replay temporarily changes Photoshop's active tool, colours and brush settings; it restores the previous tool/brush state at the end where possible. It leaves the document open so you can inspect or save it.
- Recordings of replays are external to the plugin (any screen recorder works, e.g. `ffmpeg -f gdigrab -i desktop ...`); no recording capability is bundled.
- Very long plans are bounded by `timeoutMinutes` (default 180) and by Photoshop's responsiveness. At ~140–450 px of stroke travel per second, budget several minutes for any large painting.

## Security and privacy

- The plugin makes **no network requests**. It only talks to the local Photoshop installation via PowerShell COM/ExtendScript and the local engine executable.
- `photoshop_do` with `run_jsx` executes arbitrary ExtendScript inside Photoshop. Treat it like giving the agent control of the open Photoshop session, and only run plans and prompts you trust.
- Reproducing a plan moves your mouse and types keys and may create or overwrite files at the output location you choose (new timestamped names; existing files are never overwritten).
- No API keys or personal data are embedded in this repository or the engine binary.

## Credits

Created by [CoolChen999](https://github.com/CoolChen999). The engine is a derived work built on the original `Paint.exe` automation approach from the `photoshop-pencil` skill and is distributed under the MIT licence together with the plugin. The reference illustration and the replayed result are included with the project.

See [docs/DETAIL.md](docs/DETAIL.md) for the complete reference and [README.md](README.md) for the Chinese documentation.
