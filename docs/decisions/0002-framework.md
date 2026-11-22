# 0002: Rendering framework

**Status:** **Accepted** for Axelay (2026-10-10, task 0.10, from the Spike A GPU prototype; see "Confirmation" below). Also accepted for the the earlier NES port port (MonoGame DesktopGL, own fixed-step accumulator, point sampling at whole-number scales).

## Options
- **MonoGame (DesktopGL):** C#-idiomatic, effects/shaders, render targets, input, gamepad and streaming audio support, more structure.
- **Raylib-cs:** very small API, GLSL shaders loaded at runtime, fast to prototype, native-library bindings.

## Provisional choice
MonoGame DesktopGL (already proven on the the earlier NES port port, including the host loop).

## What changed since the first draft
The first draft assumed a PPU model writing into a 256x224 buffer. Under decision 0003 the renderer is a **native layered renderer**: it draws a frame view (entities, layers, camera, HUD, effects) from asset packs at any resolution, and the bending horizon is a shader or geometry. The 256x224 buffer remains only as the *reference mode* for side-by-side checks with Mesen2.

## Why this is low risk
Keep the framework behind a thin presentation interface in `Axelay.Game`, so switching costs little. Both candidates can do render targets, shaders and fixed-step loops.

## Confirmation criteria (task 0.10)
- The Spike A prototype works: a layer texture with the bend as a shader (or mesh), at 1x and at a high resolution, without fighting the framework.
- The fixed-step loop at 60.0988 Hz with drawing at the monitor rate.
- A 256x224 reference-mode rendering with integer scaling and point sampling.

## Confirmation (2026-10-10)
The Spike A prototype (`tools/prototypes/bend-gpu/`) met the criteria without fighting the framework:
- **Shader:** an HLSL `.fx` file compiled by MonoGame's `dotnet-mgfxc` 3.8.5.1 (installed as a local dotnet tool, `dotnet-tools.json` next to the project; an MSBuild target compiles it before the build) and loaded with `new Effect(device, bytes)`; no content pipeline needed. It works through `SpriteBatch` with a pixel-shader-only effect (SpriteBatch's own vertex shader is used). Eight point-sampled textures (layers plus 224x1 per-row tables), explicit sampler registers.
- **Resolutions:** the same shader renders 256x224 (faithful) and 1024x896 or the window size (smooth); render targets save PNGs for automatic comparisons.
- **Loop:** own accumulator at 60.0988 Hz with `IsFixedTimeStep = false` and vsync, as on the earlier NES port.
- **Reference mode:** the 256x224 render target scaled by whole numbers with point sampling.

Pitfalls met: `line` is a reserved word in HLSL; SpriteBatch overwrites texture slot 0 with the texture passed to `Draw`, so the first layer rides in slot 0 (`register(s0)`).
