# UnoParticles

A real-time GPU particle simulation built with [Uno Platform](https://platform.uno) and WebGPU. Up to 2 million particles orbit, spiral and slingshot around draggable gravity wells. All of the physics runs in a WGSL compute shader, and the whole thing is driven by plain XAML data binding.

It runs from a single codebase on **Desktop** (Windows, macOS, Linux) and in the **browser** via WebAssembly.

## Highlights

- **WGSL compute shader physics.** Every frame a compute pass (`@workgroup_size(256)`) integrates each particle against up to 8 gravity wells. Particles that get flung off-screen respawn at random, so the field never runs dry.
- **Additive sprite rendering with motion trails.** A full-screen fade pass blends the previous frame toward the background, then particles are drawn as instanced, additively blended sprites. Each one is colored by its speed.
- **XAML drives the shader.** `GravityParticlesCanvas` extends Uno's `WebGpuCanvasElement` and exposes every simulation knob as a dependency property. The UI binds to those properties, and each frame they're packed into a uniform buffer (`SimulationParams`) that mirrors the WGSL `Params` struct byte for byte.
- **Interactive wells.** Drag a well to move it, right-click it to flip between attract and repel, double-tap empty space to add one, or double-tap a well to remove it.
- **Live shader view.** The side panel shows the actual WGSL compute source the app is running.
- **Graceful fallback.** If WebGPU isn't available, the app falls back to Skia and shows a banner explaining why.

## Controls

| Group | Settings |
| --- | --- |
| Physics | Force law (Newtonian `1/r²`, cosmic string `1/r`, spring `r`), gravity, swirl, damping, time scale, pause compute pass |
| Look | Particle count (16K to 2M), palette (Nebula, Ember, Aurora, Ice, Toxic), point size, brightness, trails |
| Wells | Add well, invert all, re-seed particles, reset |

## Project layout

```
UnoParticles/
├── Rendering/
│   ├── GravityParticlesCanvas.cs   # WebGPU element: pipelines, buffers, frame loop, dependency properties
│   ├── ParticleShaders.cs          # WGSL compute + render shader sources
│   └── SimulationParams.cs         # CPU mirror of the WGSL uniform struct
├── Models/                         # GravityWell, ParticlePalette, option records
├── Presentation/MainViewModel.cs   # MVVM state and commands (CommunityToolkit.Mvvm)
├── Controls/                       # LabeledSlider, WellMarker
├── MainPage.xaml                   # Simulation surface + control panel
└── Platforms/                      # Desktop and WebAssembly hosts
```

## Getting started

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- Uno Platform tooling. Run [`uno-check`](https://aka.platform.uno/uno-check) to set up your environment.
- A WebGPU-capable GPU, plus a browser that supports WebGPU (a recent Chrome or Edge, for example) for the WebAssembly target

The Uno SDK version is pinned in `global.json` (`Uno.Sdk` 7.0.22).

### Run on desktop

```bash
dotnet run --project UnoParticles/UnoParticles.csproj -f net10.0-desktop
```

### Run in the browser

```bash
dotnet run --project UnoParticles/UnoParticles.csproj -f net10.0-browserwasm
```

You can also open `UnoParticles.sln` in Visual Studio, VS Code or Rider and choose a target framework there.

## Built with

- [Uno Platform](https://platform.uno) (Uno.Sdk single project) with the `WebGpu`, `Skia`, `Material`, `Toolkit` and `Mvvm` features
- [Silk.NET.WebGPU](https://github.com/dotnet/Silk.NET) bindings
- [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet)
