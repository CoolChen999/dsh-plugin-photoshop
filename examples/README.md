# Examples

## `quick-check.pspaint`

A small smoke test that needs nothing but `pencil` (no locale-specific brush presets):

- 1254×1254 canvas, zoom 1.05, speed 2.0
- batch 1 `3B3877`: a straight taper (width 3 → 34 → 3), an S-curve with varying width, and a loop/ring whose width swells and shrinks
- batch 2 `E9AF80`: one uniform pencil stroke (tests batch switching)

Replay it from DSH:

```text
Replay examples/quick-check.pspaint in Photoshop.
```

Or with the `photoshop_replay` tool:

```json
{ "file": "examples/quick-check.pspaint", "outputDir": "examples/out" }
```

A successful run creates `replay-<timestamp>-<id>.psd` and `.png`, with four paint shapes inside the canvas. It takes a few seconds on the test machine.

## `showcase/whale.pspaint` + `showcase/result.png`

The full 13-minute showcase: a 10-colour pencil painting of a girl in a whale hoodie, built from contour-following variable-width strokes.

- `showcase/result.png` — the finished PNG produced by `photoshop_replay`; the reference illustration is in [`assets/reference.png`](../assets/reference.png)
- 1254×1254 canvas, 8 batches, 1,282 strokes, 1,871 width segments, 87,433 points
- `engine: "varwidth"`, `zoom: 1.05`, `speed: 2.0`, brush `pencil` only
- Measured replay time: 774 s on the test machine (Photoshop CC 2018, 2560×1600 at 150% scaling)

Use `timeoutMinutes` ≥ 20 when replaying it through DSH. The recording and finished PSD/PNG are attached to the repository's GitHub release.
