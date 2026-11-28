# Contributing to Futgol

Review the architecture map in [ARCHITECTURE.md](ARCHITECTURE.md) and the engineering invariants below before opening a pull request.

## Core Engineering Invariants

| Invariant | Requirement |
| :--- | :--- |
| Zero-Forcefield Contact (`<= 0.535m`) | Every ball touch, tackle, interception, and trap must satisfy geometric distance `<= 0.535m` (`PlayerRadius 0.425m + Ball.Radius 0.11m`). Suction spheres are prohibited. |
| Deterministic 50 Hz Timestep | `Futgol.Visualizer` and `Futgol.Headless` both advance simulation state via `MatchEngine.FixedPhysicsTimestep = 0.02f` so any seed produces bitwise-identical trajectories across runners. |
| Analytical UtilityAI | Carrier and off-ball decisions run through `UtilityAI` and `TacticalMindEngine` with deterministic evaluation per seed. |
| Zero-Warning Builds | All projects in `Futgol.sln` must compile cleanly with warnings treated as errors. |

## Local Development and Verification

Prerequisites: [.NET 9.0 SDK](https://dotnet.microsoft.com/download/dotnet/9.0) (64-bit).

```bash
# Build all projects with warnings treated as errors
dotnet build Futgol.sln -warnaserror

# Run a single-match kinematic bad-play audit
dotnet run --project src/Futgol.Headless -c Release -- --audit-bad-plays --match

# Run the 24-match parallel balance benchmark
dotnet run --project src/Futgol.Headless -c Release -- --matches 24

# Launch the 2D Raylib visualizer
dotnet run --project src/Futgol.Visualizer -c Release
```

## Pull Request Checklist

- Keep commits focused and descriptive using `type(scope): message` (`feat(engine): ...`, `fix(visualizer): ...`, `docs(readme): ...`, `chore(release): ...`).
- Verify `dotnet build Futgol.sln -warnaserror` succeeds with `0` warnings and `0` errors.
- Include `--audit-bad-plays --match` and `--matches 24` output summaries for simulation or AI changes.
- Update [ARCHITECTURE.md](ARCHITECTURE.md), [CHANGELOG.md](CHANGELOG.md), or [README.md](README.md) when adding modules, CLI flags, or version bumps.
- Exclude build outputs (`bin/`, `obj/`, `release/`), local logs (`logs/`), and screenshots from commits.

## Versioning Scheme

Futgol uses **Determinism-Aware Semantic Versioning** (`EPOCH.SIM.PATCH[-stage]`) so contributors, testers, and forks know both feature scope and whether deterministic match seeds remain comparable across builds:

| Segment | Increment Trigger | Examples |
| :--- | :--- | :--- |
| `EPOCH` (`X.0.0`) | `0.x.y` marks pre-1.0 foundation development. Bump `X` (`1.0.0`+) for major architecture rewrites, timestep changes (`!= 50 Hz`), or breaking simulation/contract milestones. | `0.x.y` -> `1.0.0` |
| `SIM` (`0.Y.0`) | Backwards-compatible new engine mechanics, visualizer tools, or any physics, AI, or stamina tuning that alters match outcomes for a fixed seed. | `0.1.0` -> `0.2.0` |
| `PATCH` (`0.1.Z`) | Bug fixes, UI/HUD/font/icon polish, documentation, CI updates, or optimizations that preserve `Futgol.Engine` seed trajectories. | `0.1.0` -> `0.1.1` |
| `-stage` (`-prealpha.N`, `-alpha.N`, `-beta.N`, `-rc.N`) | Optional pre-release tag for early foundation or closed test builds before cutting a stable `SIM` or `EPOCH` release. | `0.1.0-prealpha.1` |

### Release Checklist

1. Update `<Version>` in [Directory.Build.props](Directory.Build.props), [version.json](version.json), and add the corresponding section in [CHANGELOG.md](CHANGELOG.md).
2. Commit with `chore(release): bump version to v<version>` and push an annotated tag `v<version>` (`v*.*.*`).
3. GitHub Actions ([release.yml](.github/workflows/release.yml)) automatically publishes `Futgol-Visualizer-win-x64.zip`, `SHA256SUMS.txt`, and marks tags containing `-` as GitHub Pre-releases.
