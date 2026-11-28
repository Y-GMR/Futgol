# Changelog

All notable changes to Futgol are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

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
