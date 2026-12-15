# Reference

This plugin connects DeepSeek Harness (DSH) on Windows to desktop Adobe Photoshop. Photoshop must already be running when a tool needs it.

- Plugin version: 0.3.0
- Tested with: DSH 0.3.0-rc.2, Adobe Photoshop CC 2018 (19.1.9), Windows desktop at 2560×1600 / 150% scaling
- Bundled engine: `scripts/PaintVar.exe` (sources in [`engine/src`](../engine/src))

## Tools

### `photoshop_info`

Returns the Photoshop version and every open document (name, width, height, layer count, active marker). No parameters.

### `photoshop_do`

| Parameter | Type | Description |
|---|---|---|
| `action` | string | `run_jsx`, `open`, `zoom`, `fit`, `close` or `save_png` |
| `code` | string | `run_jsx`: ExtendScript source (takes precedence over `file`) |
| `file` | string | `run_jsx`: path to a `.jsx`; `open`/`save_png`: target file |
| `zoom` | number | `zoom`: 0.05–8 |
| `maxChars` | integer | `run_jsx`: truncation limit for returned text (default 12000) |

Actions:

- `run_jsx` — runs ExtendScript through the COM bridge and returns its text value. ExtendScript is ES3; build strings manually if you need JSON.
- `open` — opens a file with `app.open`.
- `zoom` — sets the active document zoom (0.05–8) using the `setPanZoom` action.
- `fit` — invokes Photoshop's "fit on screen" command.
- `close` — closes the active document without saving.
- `save_png` — saves a flattened PNG copy of the active document to `file` (document stays open).

### `photoshop_replay`

Replays a `.pspaint` plan in Photoshop.

| Parameter | Type | Default | Description |
|---|---|---|---|
| `file` | string | required | Plan file path |
| `outputDir` | string | plan directory | Destination for the resulting `.psd` and `.png` |
| `zoom` | number | plan `zoom` | Override 0.05–8 |
| `speed` | number | plan `speed` | Override 0.35–2 |
| `timeoutMinutes` | integer | 180 | Abort after this many minutes |
| `savePsd` | boolean | true | Keep layered PSD |
| `savePng` | boolean | true | Keep PNG |

Result fields: `ok`, `text`, `psd`, `png`, `batches`, `strokes`, `elapsedMs`, `replayDir`, `logTail`.

Each replay runs in an isolated temporary directory with a unique document title and a unique output stem (`replay-YYYYMMDDHHMMSS-xxxx`). Nothing is overwritten.

## Stroke plan (`.pspaint`)

```json
{
  "title": "My Painting",
  "width": 1254,
  "height": 1254,
  "layer": "Brushwork",
  "zoom": 0.9,
  "speed": 1.5,
  "batches": [
    {
      "brush": "pencil",
      "color": "3B3877",
      "size": 12,
      "strokes": [
        [[200, 300, 4], [300, 300, 20], [400, 300, 34], [500, 300, 20], [600, 300, 4]]
      ]
    }
  ]
}
```

- **Canvas**: `width` and `height` 16–30000 px. Points are canvas pixels in `[0, width-1] × [0, height-1]`.
- **Titles**: `title` and `layer` non-empty, ≤ 80 characters, no invalid filename characters.
- **Colours**: six hex digits without `#`.
- **Batches**: `{ brush, preset?, color, size, opacity?, flow?, wet?, mix?, load?, pace?, pressure?, strokes }`.
  - `brush`: `pencil`, `hard`, `soft`, `hb`, `graphite`, `charcoal`, `pastel`, `ink`, `oil`, `filbert` or `erase`.
  - `preset`: optional; defaults use a Simplified Chinese preset table (see the README). `pencil` must have an empty preset. On other Photoshop locales, set `preset` explicitly.
  - `size`: 1–5000. `opacity`/`flow`: 1–100. `wet`/`mix`: 0–100. `load`: 1–100. `pace`: 0.35–2. `pressure`: must be `false`.
- **Strokes**: 2–20000 points each; each point is `[x, y]` or `[x, y, width]` with `0 ≤ width ≤ 5000`. A stroke must contain at least two distinct points.
- **Engine**: `engine: "varwidth"` forces the variable-width path. Otherwise variable width is detected automatically when any point's third value differs from the stroke's first width.
- **Advanced keys**: `previous` (stage token `<pid>-<ticks>:<doc-id>:<layer-id>`), `sameLayer`, `fade`, `pan`, `zoomOutTo` — see [`engine/README.md`](../engine/README.md).

Validate a plan without drawing:

```powershell
.\scripts\PaintVar.exe path\to\plan.pspaint --check
# prints: OK <batches> batches, <strokes> strokes
```

## How variable-width replay works

For `[x, y, width]` points, the third value is an exact brush diameter in pixels. A stroke is split into consecutive runs of equal width (0.25 px tolerance in planning, rounded when drawn). At every width change the engine:

1. releases the mouse button,
2. sets the new diameter using Photoshop's tool options (not bracket keys — Photoshop ignores those during a pressed stroke and only allows its stepped sizes),
3. presses the mouse button again at the same coordinate and continues.

Runs are joined end-to-end, producing a smooth line that thickens toward the middle of a colour block and tapers at its ends. The engine ignores pointer drift and brief focus loss during drawing; pressing **Esc** still stops it. A drawing-session mutex prevents two replays from running at once.

## Performance and limits

Measured on the test machine (Photoshop CC 2018, 2560×1600 physical display at 150% scaling):

- Showcase plan (`examples/showcase/whale.pspaint`): 1254×1254, 8 batches, 1,282 strokes, 1,871 width segments, 87,433 points, about 269k px of stroke travel and 31,103 in-stroke mouse moves → **774 s** at zoom 1.05 and speed 2.0.
- Batch switch costs roughly 0.13 s; the variable-width engine additionally spends some milliseconds setting an exact diameter at each width segment (measured ~75 ms per segment in a micro-benchmark on this machine).
- Drawing speed is roughly 140–450 px of stroke travel per second depending on brush, point spacing and segment fragmentation.

Practical limits:

- Windows desktop only; Photoshop must be running with COM/ExtendScript enabled.
- A replay brings Photoshop to the foreground and maximizes it. Do not move the mouse, type, switch windows or lock the desktop while it runs.
- Zoom must keep the full canvas inside Photoshop's workspace. Keep dialogs closed so no point is covered. The engine pre-validates every point and refuses out-of-view or covered points.
- The plugin temporarily changes the active tool, colours and brush options and restores the previous tool/brush settings on completion.
- `run_jsx` executes arbitrary code in Photoshop; only run trusted plans and prompts.
- The plugin makes no network calls.

## Troubleshooting

| Message / symptom | What to do |
|---|---|
| `Paused: pointer moved` | A process took the mouse/focus. Use the bundled `PaintVar.exe` (default) which tolerates drift; keep hands off the mouse during replay. |
| `Point outside Photoshop canvas` / `Point covered …` | Reduce `zoom`, close overlapping dialogs/panels, or re-run; the view is pre-validated. |
| `Missing or ambiguous preset` | Use `pencil` or set `preset` to the exact name from your Brushes panel. |
| `Title already open` | Close the stale Photoshop document; the plugin otherwise appends a unique suffix. |
| `Output already exists` | Only occurs when running `PaintVar.exe` directly; the plugin always uses unique names. |
| `Another drawing session is running` | Wait for the current replay to end, or press Esc / kill the runner. |
| `variable-width engine PaintVar.exe not found` | Reinstall the plugin bundle, or set `PS_PAINT_EXE` / `config.paintExe` to a valid engine path. |
| Tools do not appear | Confirm DSH ≥ 0.3.0-rc.2 on Windows, the bundle is enabled, and Photoshop is in the same interactive session. |

## Configuration

- `config.paintExe` (plugin row) or `PS_PAINT_EXE` (env): explicit engine path. `config.paintExe` wins.
- Resolution order when unset: bundled `scripts/PaintVar.exe` → (variable plans) `~/.dsh/skills/photoshop-pencil/scripts/PaintVar.exe` → `~/.dsh/skills/photoshop-pencil/scripts/Paint.exe`.
- The bundled engine is staged to `%TEMP%\dsh-photoshop-engine` (exe + `paint.jsx`) before it is started; executables launched directly from a sandboxed workspace may be unable to enumerate the Photoshop window on Windows.
- `outputDir` on `photoshop_replay` chooses where results are copied.

## Example prompts for DSH

- "用 Photoshop 打开这张图并把画布缩放到 90%。" → `photoshop_do` with `open` then `zoom`.
- "把这个 .pspaint 在 Photoshop 里复现一遍。" → `photoshop_replay`.
- "看看 Photoshop 现在开着哪些文档。" → `photoshop_info`.

## Repository and licence

Source: <https://github.com/CoolChen999/dsh-plugin-photoshop> · MIT licence.
