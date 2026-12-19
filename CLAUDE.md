# Presentiment

Experiments in Unity UI compositing (3D models and particles in UI, camera stacks, canvas
modes, render textures) and screen transitions, with the aim of understanding performance
tradeoffs. Unity 6000.7, URP, Heartwood core. No PlayFab backend.

Baseline for comparisons: Heartwood's render-to-texture models (`View.SetModel`).

## Agent access

- Editor: `.mcp.json` runs `unity mcp` against this project (the Editor must be open).
- Development builds include the `com.unity.pipeline` runtime server (desktop players only).
  It is disabled for release builds; keep it that way.
- Make each experiment drivable and measurable through the CLI/MCP, not only by hand.
