# To do

## Now
- [x] Cheat menu system in Heartwood, plus on-device controls for this demo. Built; the
      accelerometer trigger and anything on a real phone are untested.

## Next
- [x] Put a real 3D scene, seen in perspective, behind the UI (`presentiment.world`, the
      World cheat category). Built and shown to interfere.
- [x] Prevent that interference: a stacked UI camera that clears depth (`--ui_camera`).
- [x] Show that objects can escape table cells, and that a per-cell mask can stop it, turned
      on at will: `table set --content Bust --cell_clip true --cell_shape Circle --frames true`
      (`CellClip`, `CellClip.hlsl`). Rect and round cells, frame and badge drawn over the model,
      all under a scrolling soft mask (`--dither true` makes stacked elements fade as one);
      Editor only. Particles in cells need no work: they just need the same shader features.
- [ ] Known issue: with a soft mask, stacked elements (a badge over a model over a plate) fade
      at different rates, since each is faded separately. `--dither true` fixes it but looks
      grainy; dithering would want to animate over time. Live with it, or revisit.

- [x] Screen transitions between two 3D worlds (`presentiment.transition`, Transition cheat
      category, "Transitions" on the main menu): crossfade, fade to black, iris to black, iris
      reveal (no black), diagonal wipe with an optional black gap. Rest = the shown world draws
      to the screen; transition = both draw to render textures and one shader blends them.
      Editor only. A black-clear camera (stops the Editor's "No cameras rendering", and is the
      letterbox clear) cost ~0.8 ms and 8.7 MB un-stripped, because the PC renderer's SSAO, the
      asset's depth/opaque texture and a final blit all ran on an empty camera. `LeanCamera` (lightest
      renderer, no depth/opaque texture) makes it ~0.2 ms and no extra memory, and the world cameras
      ~1.1 ms cheaper. Letterbox built (`--letterbox <aspect>`, `--letterbox_mode`): reduced viewport
      plus the lean clear camera, against full-screen cameras with UI bars. Editor result with
      light content: the viewport saved no GPU time and cost ~0.5 ms CPU at rest while a clear camera
      did the bars; now a frame-level clear command does (`ClearBars`, plus UI bars during a
      transition, since the Editor ignores the clear when no camera draws to the screen), and the
      CPU difference is within noise (~0.02 ms). In a Windows
      development player (D3D, 1666x1042) the clear command works with no screen camera, at rest and
      mid-transition (without it the bars smear), so the composite canvas's UI bars are only needed
      in the Editor; CPU overhead is within noise there too. Player fill-bound frame time: viewport
      -40% (1.0) and -30 to -37% (2.4), bars 0 to -4%. But a non-full viewport makes URP render
      through an intermediate target (`requiresBlit...` in UniversalRenderer.cs): 12 bytes per
      viewport pixel (13 MB at 1.0) at rest, where full screen and bars allocate none. The player's
      `gpuMs` is junk during transitions; use `frameMs`. Avoided with `--letterbox_mode Mask`:
      the camera stays full screen and draws the bars first, writing depth (`DepthMask.shader`, field
      of view widened to keep the framing), so what is behind them is never shaded. It looks the same
      as Viewport and matches its fill-bound frame time (5.70 vs 5.68 ms at 1.0, 6.11 vs 6.12 at 2.4;
      none 8.98, bars ~9.0) with no render target. It still submits what is behind the bars, and
      anything that ignores depth or a full-screen post effect would not be saved. `FillLoad` now
      tests depth. (`--letterbox_bars` became `--letterbox_mode`.) Untested on a tile-based GPU: the
      mask, and the clear command's cost. Transitions use smaller render textures in the viewport
      (-16 MB). Fill-bound test (`--fill 8 --fill_cost 512`, GPU ~9 ms at full screen): the viewport cuts GPU time
      in proportion to the pixels saved (-34% pillarboxed 1.0, -31% letterboxed 2.4, at rest and
      mid-transition); bars over full-screen cameras save nothing. Desktop Editor GPU only: repeat on a phone.
      Still to try: blur, dissolve and other shaped wipes; a camera-stack version
      (no render textures); half-resolution render textures; measure on a phone.

- [x] Particles in the UI: a pointer-following Unity ParticleSystem (`presentiment.particles`,
      Particles cheat category). Real mouse and touch input untested; the demo pointer was used.
- [x] Particles: compared with a canvas-based 2D particle system (`--mode Canvas`).
- [ ] Particles: test sorting against UI in front of and behind them, masking them (a
      Canvas-mode graphic under RectMask2D should work), and an alpha-blended material for
      light backgrounds. Measure the Canvas mode on IL2CPP and a phone.

- [ ] Isolate UI models from the world's rendering: post-processing done (per-camera, and the
      UI camera's renderer can switch it off). Lighting tested (`--scene_light`, `--sun`,
      `--ambient`, `--fog`, `--bolt`, `--light_layers`): sun, ambient and point lights all leak
      into UI models that use scene lighting; light layers stop sun and point light, not
      ambient; fog leaks weakly. (The solid-cyan knots seen during testing were the Editor's
      placeholder for a shader still compiling, not a light leak.) `--ui_ambient` plus
      `--light_layers` isolates the scene-lit test shaders; `--per_camera` replaces both for
      `Presentiment/Model`. Still to do: shadows; mobile; the cost of scene-lit shaders on a phone. `UI_Renderer` exists and is registered in PC_RPAsset only, not Mobile.

- [x] One shader and material for world and UI: lighting is chosen per camera
      (`--per_camera`, `--world_models`), Editor only. `Presentiment/Model` (2 variants) and
      `CameraLighting` are the production version. Next: world shadows and point lights if wanted;
      measure on a phone.
- [ ] Build check for URP Lit materials and shader variant budgets. Low priority: the user has
      one on a larger project; experiments come first.

- [ ] Decide the lean renderer for real: the template's PC renderer (SSAO on, depth and opaque
      texture required by the asset) taxes every camera, including this project's other demos, so
      earlier Editor numbers are inflated by work Presentiment/Model never uses. Re-measure the
      table and particle demos with lean cameras, and check Mobile_RPAsset (one renderer, no SSAO).

## To discuss
- [ ] Our own reduced, URP-Lit-like shaders with a UI mode, and the problems with URP Lit
      (lower priority).
- [ ] A debug server of our own for phones: `com.unity.pipeline` 1.2.0 has no runtime server on
      Android or iOS (earlier versions did). Should expose Heartwood's cheat commands, and ideally
      speak enough of the Pipeline protocol that `unity command` and MCP work against a device.
