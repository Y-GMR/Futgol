# Futgol Architecture

Futgol is a deterministic 50 Hz 2D football match simulation built on .NET 9 (`Futgol.sln`). The repository contains three tracked projects (`Futgol.Engine`, `Futgol.Headless`, `Futgol.Visualizer`) and a local gitignored xUnit test project (`Futgol.Tests`) under `src/`.

## Solution Projects

| Project | Path | Purpose |
| :--- | :--- | :--- |
| `Futgol.Engine` | `src/Futgol.Engine/` | Physics, kinematics, pitch rules, tactical AI, match state, telemetry |
| `Futgol.Headless` | `src/Futgol.Headless/` | CLI batch match runner and bad-play audit harness |
| `Futgol.Visualizer` | `src/Futgol.Visualizer/` | Raylib-cs 50 Hz live viewer, broadcast HUD, and player inspector |
| `Futgol.Tests` | `src/Futgol.Tests/` | Local xUnit verification suite (gitignored) |

## `Futgol.Engine` Directory Map

### Core (`src/Futgol.Engine/Core/`)

Partial-class breakdown of `MatchEngine` running at `FixedPhysicsTimestep = 0.02f` (50 Hz):

| File | Responsibility |
| :--- | :--- |
| `MatchEngine.cs` | Lifecycle, kickoff and halftime transitions (`AdvanceToSecondHalf`), main `Tick`, telemetry sampling, and per-tick orchestration |
| `MatchAiOrchestrator.cs` | Per-player tactical evaluation dispatch, carrier decision execution, sprint vs run pacing, micro-shuffling, and off-ball steering |
| `MatchDuels.cs` | Ground and aerial ball contests, physical `0.535m` contact checks, tackle fouls and card/injury evaluation, shot blocking, goalkeeper save physics, and goal-line checks |
| `MatchRestarts.cs` | Out-of-bounds detection, throw-ins, corners, goal kicks, free kicks, dropped-ball restarts, and restart positioning |
| `MatchState.cs` | `MatchState` enum and `MatchClock` covering kickoff, in-play, dead-ball restarts, halftime, celebration, and fulltime states |

### AI (`src/Futgol.Engine/AI/`)

| File | Responsibility |
| :--- | :--- |
| `UtilityAI.cs` | Carrier action scoring across pass, shoot, and dribble options using psychological modulation, discipline awareness, and opponent memory |
| `InterceptionSolver.cs` | Ball trajectory rollout (spin, drag, height) and earliest legal interception time solver per player |
| `PassingEvaluator.cs` | Pass lane safety, receiver space, through-ball lead targets, and passing triangle scoring |
| `PitchControlEvaluator.cs` | Spatial arrival-time dominance and pitch control evaluation |
| `ExpectedThreatGrid.cs` | Static 12x8 expected-threat grid scoring field progression value |
| `TacticalMemory.cs` | `OpponentEncounterMemory` and `PlayerTacticalMemory` tracking recent duel wins, losses, and close-down failures |
| `DecisionResult.cs` | Scored action output (`Pass`, `Shoot`, `Dribble`) returned by `UtilityAI` |
| `TacticalMindEngine.cs` | Off-ball role evaluation covering GK sweeping, primary pressing, lane screening, defensive shape, attacking pockets, and offside recovery |
| `PlayerMind.cs` | Per-tick `TacticalIntentFlags`, candidate options, and inspector rationale strings |
| `Steering.cs` | `Seek`, `Arrive`, `Intercept`, `SmoothTarget`, and angular reversal braking |

### Entities (`src/Futgol.Engine/Entities/`)

| File | Responsibility |
| :--- | :--- |
| `Player.cs` | Kinematics integration, burst and match stamina pools, halftime recovery, injury state, card counters, and timers |
| `PlayerAttributes.cs` | Player ratings, `IsGoalkeeper` state synced to `PlayerRole.GK`, speed curves, and Morin arrival-time kinematics |
| `PlayerRole.cs`, `PlayerState.cs`, `PlayStyle.cs`, `Run009Types.cs` | Domain enums for positions, movement states, play styles, and cognitive timers |
| `Ball.cs` | 3D ball kinematics (`Position`, `Height`, `Velocity`, `VerticalVelocity`, `Spin3D`), air drag, bounce restitution, spin curl, and ownership (`0.535m` physical reach) |
| `Team.cs` | Squad container, scoreline state, dynamic tactical attribute modulation, and active tactical status text |
| `MatchOfficial.cs` | Referee and two assistant referees with line-of-sight mechanics, offside tracking, and physical ball-deflection bounds |
| `CelebrationDirector.cs` | Post-goal movement targets and event narrative updates |
| `PlayerGenerator.cs`, `TeamFactory.cs` | Procedural squad generation and default match construction (`Blue FC` vs `Red FC`) |
| `Goalkeeper/IGoalkeeperController.cs`, `Goalkeeper/ScriptedPhysicsGoalkeeper.cs` | Goalkeeper decision contract and scripted dive/parry kinematics |

### Domain Helpers and Infrastructure

| Path | Contents |
| :--- | :--- |
| `src/Futgol.Engine/Math/` | `Vector2D.cs`, `MathUtils.cs` (2D vector operations, clamping, segment distance) |
| `src/Futgol.Engine/Pitch/` | `PitchDimensions.cs` (105m x 68m field geometry, penalty boxes, goal bounds) |
| `src/Futgol.Engine/Rules/` | `MatchRules.cs` (Laws of the Game checks, card rules, injury severity, offside snapshots) |
| `src/Futgol.Engine/Tactics/` | `FormationPosition.cs`, `TeamTactics.cs`, `Formation.cs`, `FormationRegistry.cs` |
| `src/Futgol.Engine/Identity/` | `NamePoolRegistry.cs`, `ShirtNumberAllocator.cs` |
| `src/Futgol.Engine/Events/` | `MatchLog.cs` (match event feed and structured statistics) |
| `src/Futgol.Engine/Logging/` | `PlayerMindTelemetry.cs`, `MatchTelemetryLogger.cs` |

## `Futgol.Visualizer` Directory Map

| Path | Responsibility |
| :--- | :--- |
| `src/Futgol.Visualizer/Program.cs` | Raylib window loop, fixed-step accumulator, DPI-aware scaling, and input shortcuts |
| `src/Futgol.Visualizer/Rendering/PitchRenderer.cs` | Pitch markings, grass stripes, penalty boxes, corner flags, and goals |
| `src/Futgol.Visualizer/Rendering/EntityRenderer.cs` | Players, goalkeepers, officials, cards, shadows, and 3D height-scaled ball rendering |
| `src/Futgol.Visualizer/Rendering/DebugRenderer.cs` | Tactical overlays for passing lanes, anchors, offside lines, velocity vectors, and player vision cones |
| `src/Futgol.Visualizer/Rendering/AssetManager.cs` | Runtime texture and `CruyffSans` `.ttf` font weight loading |
| `src/Futgol.Visualizer/UI/BroadcastTheme.cs` | Achromatic neutral surface tokens, typography metrics, and chip controls |
| `src/Futgol.Visualizer/UI/MatchHud.cs` | Top scoreboard bar, clock, speed selector, bottom stats bar, overlay toggles, and collapsible event feed |
| `src/Futgol.Visualizer/UI/PlayerInspector.cs` | Selected-player panel showing live attributes, burst and match stamina, discipline, and tactical intent |

## `MatchEngine.Tick` Execution Order (50 Hz)

1. Advance match clock and handle transitions across kickoff, in-play, halftime (`AdvanceToSecondHalf` triggers `ApplyHalfTimeRecovery`), goal celebration, and fulltime.
2. During `InPlay`, update match officials (`MatchOfficial`) and ball physics (`Ball.Update`, out-of-bounds checks, referee deflection).
3. Evaluate AI decisions and movement targets (`MatchAiOrchestrator`) across all 22 players, distinguishing urgent sprints from controlled off-ball runs.
4. Integrate player velocities, collisions, stamina pools, and timers (`Player.UpdateKinematics`).
5. Resolve physical `0.535m` ball contests, aerial duels, tackles, fouls/cards/injuries, shots, goalkeeper saves, and goals (`MatchDuels`).
6. Flush per-tick telemetry (`MatchTelemetryLogger`) when enabled.

## Where Common Changes Go

| Change | Primary File(s) |
| :--- | :--- |
| Ball physics, spin, or bounce | `src/Futgol.Engine/Entities/Ball.cs` |
| Player stamina, injury timers, speed curves | `src/Futgol.Engine/Entities/Player.cs`, `src/Futgol.Engine/Entities/PlayerAttributes.cs` |
| Passing, shooting, dribbling decisions | `src/Futgol.Engine/AI/UtilityAI.cs`, `src/Futgol.Engine/AI/PassingEvaluator.cs` |
| Off-ball positioning and GK sweeping | `src/Futgol.Engine/AI/TacticalMindEngine.cs`, `src/Futgol.Engine/Core/MatchAiOrchestrator.cs` |
| Tackles, aerial duels, fouls, GK saves | `src/Futgol.Engine/Core/MatchDuels.cs` |
| Set pieces, offside, referee restarts | `src/Futgol.Engine/Core/MatchRestarts.cs`, `src/Futgol.Engine/Entities/MatchOfficial.cs` |
| Formations and match teams | `src/Futgol.Engine/Tactics/`, `src/Futgol.Engine/Entities/TeamFactory.cs` |
| Broadcast UI and debug overlays | `src/Futgol.Visualizer/UI/`, `src/Futgol.Visualizer/Rendering/` |
| Regression and simulation tests | `src/Futgol.Tests/` |

## Versioning and Release Automation

Futgol follows Determinism-Aware SemVer (`EPOCH.SIM.PATCH[-stage]`), defined in [CONTRIBUTING.md](CONTRIBUTING.md#versioning-scheme):

| Artifact | Role |
| :--- | :--- |
| [Directory.Build.props](Directory.Build.props) | Single source of truth for assembly/package `<Version>` across `Futgol.sln` |
| [version.json](version.json) | Machine-readable release manifest (`version`, `releaseDate`, `downloadUrl`, `sha256`) |
| [CHANGELOG.md](CHANGELOG.md) | Keep a Changelog ledger parsed automatically for release notes |
| [build.yml](.github/workflows/build.yml) | Windows .NET 9 CI verifying `-warnaserror` compilation and headless anomaly audit |
| [release.yml](.github/workflows/release.yml) | Tag-triggered (`v*.*.*`) workflow publishing `Futgol-Visualizer-win-x64.zip` and `SHA256SUMS.txt` |
