<a href="#gh-dark-mode-only">
  <img alt="Futgol" src="docs/assets/futgol_title_dark.png#gh-dark-mode-only" width="320">
</a>
<a href="#gh-light-mode-only">
  <img alt="Futgol" src="docs/assets/futgol_title_light.png#gh-light-mode-only" width="320">
</a>

Futgol is a deterministic 50 Hz 2D football match simulation engine and live visualizer for Windows (x64), built with .NET 9 and Raylib-cs. Both the CLI runner and desktop visualizer advance state on the same fixed `0.02s` timestep and produce identical match trajectories for any seed.

[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
[![Platform: Windows x64](https://img.shields.io/badge/Platform-Windows%20x64-0078D6)](#getting-started)
[![Framework: .NET 9.0 Raylib-cs](https://img.shields.io/badge/Framework-.NET%209.0%20Raylib--cs-512BD4)](https://dotnet.microsoft.com/)

---

## Getting Started

### Prebuilt Binary (Windows x64)

Self-contained releases bundle the .NET 9 runtime and native Raylib libraries with zero external setup:

1. Extract the release archive so `Futgol.Visualizer.exe` sits beside its `assets/` directory.
2. Open `Futgol.Visualizer.exe` to launch the live match viewer. On Windows, the viewer checks GitHub Releases on startup and prompts with a native dialog when a SHA256-verified update is ready (pass `--no-update` to disable).

### Build from Source

Requires [.NET 9.0 SDK](https://dotnet.microsoft.com/download/dotnet/9.0) (64-bit).

```bash
# Build all projects with warnings treated as errors
dotnet build Futgol.sln -warnaserror

# Launch the 2D visualizer (or run run_visualizer.bat on Windows)
dotnet run --project src/Futgol.Visualizer -c Release

# Run a single 90-minute match with kinematic anomaly checks
dotnet run --project src/Futgol.Headless -c Release -- --audit-bad-plays --match

# Run a 24-match parallel simulation batch
dotnet run --project src/Futgol.Headless -c Release -- --matches 24

# Run a 20-team, 380-match season simulation
dotnet run --project src/Futgol.Headless -c Release -- --season

# Publish a self-contained Windows x64 executable
dotnet publish src/Futgol.Visualizer/Futgol.Visualizer.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o release/Futgol-Visualizer-win-x64
```

---

## Visualizer Controls

| Input | Action |
| :--- | :--- |
| `Space` | Pause or resume playback |
| `1`, `2`, `3`, `4` | Set playback speed (`0.25x`, `1x`, `2x`, `5x`) |
| `Left-Click` | Select player and open inspector panel |
| `Right-Click` or `Esc` | Clear selection or close event feed |
| `Tab` | Toggle passing lanes overlay |
| `T` | Toggle tactical anchors overlay |
| `O` | Toggle offside lines overlay |
| `V` | Toggle velocity vectors overlay |
| `L` | Toggle match event feed drawer |
| `B` | Cycle ball sprite style |
| `F1` | Start a new match |

---

## Simulation Architecture

```
Futgol.sln
├── src/Futgol.Engine/      # Simulation library (physics, UtilityAI, laws, tactics, telemetry)
├── src/Futgol.Headless/    # CLI harness for single matches, batches, and season runs
└── src/Futgol.Visualizer/  # Raylib-cs 2D renderer, HUD, and live player inspector
```

| Subsystem | Specification |
| :--- | :--- |
| Contact Geometry | Ball touches, tackles, interceptions, and traps require geometric distance <= `0.535m` (`PlayerRadius 0.425m + Ball.Radius 0.11m`) with zero suction radii. |
| Ball Aerodynamics | 3D flight simulation with Magnus spin curl, knuckleball flutter, supercritical drag crisis, bounce restitution, and aerial duel height checks. |
| Analytical AI | UtilityAI scoring paired with psychological modulation, 2-ply trajectory lookahead, `OpponentEncounterMemory`, off-ball space evaluation, and disciplinary awareness. |
| Stamina & Injuries | Dual-pool physiology splitting `BurstStamina` (sprints and sharp cuts) from `MatchStamina` (half-time recovery, aerobic drift, non-contact strain hazard). |
| Match Officials | On-field referee (IFAB Law 9 deflection and dropped-ball checks) and two assistant referees tracking dynamic offside lines. |
| Viewport Scaling | Resolution-adaptive pitch scaling, `CruyffSans` HUD typography, and inspector panels verified at 1080p, 1440p, and 4K. |

---

## Documentation

| Document | Purpose |
| :--- | :--- |
| [ARCHITECTURE.md](ARCHITECTURE.md) | Module boundaries and per-tick `MatchEngine.Tick` pipeline |
| [CHANGELOG.md](CHANGELOG.md) | Release history and semantic version notes |
| [CONTRIBUTING.md](CONTRIBUTING.md) | Engineering invariants, build checks, and pull request checklist |
| [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md) | Contributor conduct standards |
| [SECURITY.md](SECURITY.md) | Vulnerability reporting policy |
| [LICENSE](LICENSE) | MIT license terms |
