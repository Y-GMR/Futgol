# Changelog

All notable changes to Futgol are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.1.0-prealpha.3] - 2026-11-29

### Changed
- **Kinematic Arrival Braking (`Steering.Arrive` & `MatchAiOrchestrator`)**: Enforced kinematic stopping envelope (`v^2 = 2 * a * d`) with stronger braking gain to eliminate high-speed target overshoot and reverse oscillation.
- **Through-Ball Commitment & Trajectory Lead (`MatchAiOrchestrator`, `PassingEvaluator`, `TacticalMindEngine`)**: Added immediate full-sprint commitment on through-ball launch, expanded lead prediction (`0.82 * tFlight` / up to `13.5m` through-ball lead), and expanded loose/through-ball primary chase (`38.0m`).
- **Proactive Offside Awareness (`TacticalMindEngine`)**: Added `FindPredictiveSafeOnsideLineX` (`0.55s` step-up lookahead) with positional skill & forward-momentum buffers so attackers bend runs onside before defenders step up.
- **Tactical Set-Piece Decision-Making (`MatchEngine`, `MatchRestarts`, `UtilityAI`)**: Added `HasReadyThrowInOption` (waits up to `3.2s` unless a beneficial open option exists), plus Risk-vs-Reward expected-value selection across goal kicks (penalizing high-press turnover risk), free kicks, and 3-mode GK open-play distribution (roll, overhead throw, long kick).
- **Goalkeeper Box Awareness & Penalty Realism (`TacticalMindEngine`, `MatchDuels`, `MatchRestarts`, `ScriptedPhysicsGoalkeeper`, `Player`)**: Added GK periodic micro-scanning, clean slow-ball box claims within geometric reach (`<= 0.535m`), 2v1/multi-attacker cutback lane holding (disabling reckless 2v1 rushing), and empirical guess-based penalty dives (`CommitPenaltyGuess`).
- **Winger Low-xG Angles, Dribbling & Crosses (`UtilityAI`, `PassingEvaluator`, `MatchAiOrchestrator`)**: Nonlinear shot angle xG factor, tight-angle cutback/recycle preservation, anti-suicide ±135° dribble evasion, and ballistic lofted/whipped cross trajectories (`Loft` / `Curve`).
- **90-Minute Match Stamina (`Player`, `MatchEngine`)**: Balanced match endurance scaling and aerobic locomotion drain so outfielders realistically fatigue into the ~35–85% range without exhausting to `0%`.

## [0.1.0-prealpha.2] - 2026-11-28

### Added
- Built-in Windows auto-updater (`UpdateManager`) checking GitHub Releases on startup with SHA256 verification, Zip Slip path validation, native `MessageBoxW` confirmation, HUD `Update` chip, PowerShell swap/rollback, and `--no-update` offline flag.
- Automated `version.json` manifest generation and upload in [release.yml](.github/workflows/release.yml).

## [0.1.0-prealpha.1] - 2026-11-28

### Added
- Deterministic 50 Hz 2D match simulation engine (`Futgol.Engine`) with `0.535m` physical contact rules, 3D ball aerodynamics, dual-pool stamina, and IFAB match officials.
- Multi-threaded CLI runner and anomaly audit harness (`Futgol.Headless`).
- DPI-adaptive Raylib-cs 2D visualizer (`Futgol.Visualizer`) with embedded white `FG` app/window icon, `CruyffSans` typography, default-on tactical overlays, vision cones, and live `PlayerInspector`.
- Determinism-Aware SemVer (`EPOCH.SIM.PATCH[-stage]`) documentation, issue/PR templates, and automated Windows x64 CI/release workflows.
