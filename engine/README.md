# Painting engine (`PaintVar.exe`)

`scripts/PaintVar.exe` is the bundled Windows painting engine used by `photoshop_replay`. It is a small C# (.NET Framework 4.x) program compiled from the sources in [`src/`](src), plus a ExtendScript helper [`src/paint.jsx`](src/paint.jsx) that performs all Photoshop-side operations through COM/ExtendScript.

It is a **drop-in superset** of `Paint.exe` from the `photoshop-pencil` skill:

- uniform plans with `[x, y]` points replay exactly like `Paint.exe`;
- plans with `[x, y, width]` points (or `"engine": "varwidth"`) ramp the brush size — see below;
- it is more tolerant of pointer drift and brief focus loss during a run while still stopping when **Esc** is pressed.

## How a replay runs

```text
paint-runner.ps1 -Plan plan.json -Exe scripts/PaintVar.exe -Mode --drag
   └─ PaintVar.exe plan.json --drag
        ├─ reads ../paint.jsx next to the exe
        ├─ Photoshop.Application (COM/ActiveX) ── list / start / snapshot / view / verify / save / restore
        ├─ Win32 SendInput ── mouse movement, mouse down/up, key presses
        └─ writes <plan-stem>.psd and <plan-stem>.png next to the plan
```

1. **Validate** — `PaintVar.exe plan --check` validates the plan without touching Photoshop.
2. **Start** — the runner brings Photoshop to the foreground and maximizes it. For a new plan the engine asks `paint.jsx` to create a new RGB document, add a layer, snapshot the current tool/brush settings, select the required tool and set colour/size/opacity/flow/wetness.
3. **View** — `paint.jsx` centers the document at the plan's `zoom` via Photoshop's `setPanZoom` action and returns the document viewport rectangle (`activeView.globalBounds`) and view transform.
4. **Verify** — every point is converted from canvas pixels to screen pixels. Points outside the viewport or covered by another window abort the run before any paint is applied.
5. **Drag** — for each stroke the engine moves the cursor to the first point, presses the left button, drags through the points at a speed derived from `speed` × `pace`, and releases. A short pause separates strokes and batches.
6. **Save / restore** — `paint.jsx` saves a layered `.psd` and a flattened `.png` next to the plan, then restores the previously active tool, foreground/background colours and brush settings. The document stays open in Photoshop.

The engine refuses to start if a drawing session mutex is already held, if a document with the same title is already open, or if the output files already exist. The DSH plugin works around the latter two by giving every replay a unique title and running from a temporary directory, copying results afterwards.

## Variable-width strokes

For each point the third value (when present) is the desired brush diameter in pixels. A stroke is split into consecutive runs of equal width (`0.25 px` tolerance in the planning tools; the engine compares rounded diameters). At every boundary the engine ends the current mouse-down segment, sets the new exact diameter via Photoshop's tool options (`paint.jsx`'s `brush` command), and presses the mouse down again at the same canvas coordinate before continuing along the path.

This produces a chain of joined strokes that reads as one line that grows thick in the middle and tapers at its ends. Brush options are set through ExtendScript ActionDescriptors rather than keyboard brackets, because Photoshop ignores bracket-key size changes while the mouse button is held down; a custom diameter can therefore be any value (not only the bracketed preset steps).

`PaintVar.exe` still accepts a point's third value as of the original stage protocol; a `[x, y, w]` point is simply a width in pixels. A run on a 1254×1254 showcase plan (8 batches, 1,282 strokes, 1,871 width segments, ~87k points) finished in about 13 minutes on a 2560×1600 display at 150% scaling with Photoshop CC 2018. Expect roughly 140–450 px of stroke travel per second depending on brush size, segment count and batch switches.

## Engine plan schema

The DSH plugin validates and forwards plans; the engine's full schema is:

```json
{
  "title": "My Painting",
  "layer": "Brushwork",
  "width": 1254,
  "height": 1254,
  "zoom": 1.05,
  "speed": 1.5,
  "engine": "varwidth",
  "batches": [
    {
      "brush": "pencil",
      "preset": "",
      "color": "3B3877",
      "size": 12,
      "opacity": 100,
      "flow": 100,
      "pace": 1.0,
      "pressure": false,
      "strokes": [ [[200, 300, 4], [300, 300, 20], [400, 300, 34]] ]
    }
  ]
}
```

| Key | Default | Notes |
|---|---|---|
| `width`, `height` | required | 16–30000 px. |
| `title`, `layer` | required | Non-empty, ≤ 80 chars, no invalid filename characters. |
| `zoom` | 0.5 | 0.05–8. The document is centered at this zoom before drawing. |
| `speed` | 1 | 0.35–2.0. |
| `engine` | — | Informational; `varwidth` forces the variable-width path in the DSH plugin. |
| `batches[].brush` | required | `pencil`, `hard`, `soft`, `hb`, `graphite`, `charcoal`, `pastel`, `ink`, `oil`, `filbert` or `erase`. |
| `batches[].preset` | from table | Brush preset name. `pencil` must use an empty preset. Defaults: `hard→硬边圆`, `soft→柔边圆`, `hb→Kyle 的绘画盒 - 快乐 HB`, `graphite→KYLE 终极硬心铅笔`, `charcoal→KYLE 终极炭笔 25 px 中等 2`, `pastel→Kyle 的终极粉彩派对`, `ink→KYLE 终极上墨（粗和细）`, `oil→Kyle 的真实油画 - 01`, `filbert→Kyle 的实际油画圆形 Flex 潮湿`, `erase→Kyle 的橡皮擦 - 自然边缘`. These are Simplified Chinese preset names; override `preset` on other Photoshop locales. |
| `batches[].color` | required | Six hex digits, no `#`. |
| `batches[].size` | required | 1–5000 px. |
| `batches[].opacity`, `flow` | 100 | 1–100. |
| `batches[].wet`, `mix`, `load` | 70, 22, 95 | Mixer Brush options; ranges 0–100, 0–100, 1–100. |
| `batches[].pace` | 1.0 | 0.35–2.0. |
| `batches[].pressure` | false | Must stay `false` (mouse mode). |
| `batches[].strokes[]` | required | 2–20000 points per stroke; each point `[x, y]` or `[x, y, width]` with `0 ≤ x ≤ width-1`, `0 ≤ y ≤ height-1`, `0 ≤ width ≤ 5000`. At least two distinct points per stroke. |

Advanced keys used for staged work:

- `previous` — internal stage token `<ps-pid>-<ps-start-ticks>:<doc-id>:<layer-id>`; continues painting on the referenced document/layer and fails if the Photoshop process changed.
- `sameLayer` (default `false`) — paint into the active layer instead of creating `layer`.
- `fade` (-1..100) — set the target layer opacity before painting; only valid together with `previous` and not with `sameLayer`.
- `pan` — `[dx, dy]` (each within ±1500); experimental viewport pan attempted after zoom, may be a no-op depending on Photoshop's viewport.
- `zoomOutTo` — optional zoom level to switch to after drawing starts; experimental.

Unknown JSON keys are ignored by the deserializer.

## Build

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\engine\build.ps1
```

The script invokes the classic compiler at `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe` with `/target:exe /platform:x64 /optimize+ /main:Paint` and references `System.Web.Extensions`, `System.Drawing` and `System.Windows.Forms`. It writes `scripts/PaintVar.exe`, copies `src/paint.jsx` there, and can be redirected with `-Output <path>`. Console-subsystem output is required so redirected stdout/stderr give the runner its log handles; the runner always starts the engine with a hidden window. The build is unsigned and self-contained apart from .NET Framework 4.x, which is part of Windows 10/11.

After rebuilding, reload the DSH plugin (or restart DSH) so new replays use the new executable; the running plugin passes the bundled path on every replay, so no cached process remains between runs.

## Source map

| File | Role |
|---|---|
| `src/Paint.cs` | Entry point, plan model + validation, stage orchestration, pan/zoom helpers, output naming. |
| `src/Glide.cs` | Mouse/keyboard input scheduling and `GlideStroke` / `GlideVariable` movement along points, including width segments. |
| `src/Pencil.cs` | Win32 P/Invoke layer, window/viewport lookup, point targeting and validation, focus/pointer guards, stop-file polling. |
| `src/Recording.cs` | Small screen-capture / logging helpers used by the original skill workflow. |
| `src/paint.jsx` | All Photoshop-side operations: create document/layer, snapshot & restore tools, set brush/colour, set view, verify document/layer token, save PSD/PNG. |

## Troubleshooting

- **`PaintVar.exe` exits immediately with a console-encoding error**: the engine was built as `/target:winexe` by mistake. Rebuild it with `engine/build.ps1` (`/target:exe`); the runner redirects stdout/stderr and needs a console-subsystem executable.
- **`No visible Photoshop window` from the bundled engine**: some sandboxed hosts start executables located inside a workspace with a restricted process view. The plugin copies its bundled `PaintVar.exe` and `paint.jsx` to `%TEMP%\dsh-photoshop-engine` before replay and runs them from there; keep that staging step if you embed the engine elsewhere.
- **`Point covered …` / `outside …`**: lower `zoom` in the plan or close dialogs/panels that overlap the canvas. The pre-flight `Verify` step checks every point before drawing.
- **`Missing or ambiguous preset`**: the requested preset name is not present exactly once in the Brushes panel. Use `pencil` or set `preset` explicitly.
- **`Title already open`**: close the stale document; the DSH plugin appends a unique suffix to avoid this.
- **`Another drawing session is running`**: only one replay can run at a time; wait for it to finish or press Esc/stop the runner.

## Licence

MIT — see the repository root [`LICENSE`](../LICENSE).
