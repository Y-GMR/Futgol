# Security Policy

## Scope

Futgol is an offline 2D football simulation engine and desktop visualizer running on .NET 9 and Raylib-cs.

| Runtime Behavior | Scope |
| :--- | :--- |
| Local File Output | `Futgol.Headless` writes diagnostic logs to a local `logs/` directory; `Futgol.Visualizer` writes PNG screenshots only when invoked with `--screenshot=<path>`. |
| Windows GPU Preference | On Windows, `Futgol.Visualizer` writes its executable path under `HKCU\Software\Microsoft\DirectX\UserGpuPreferences` (`GpuPreference=2`) so hybrid-GPU laptops prefer dedicated graphics acceleration. No elevated privileges or system-wide registry keys are used. |
| Network Access | `Futgol.Visualizer` checks `https://github.com/Y-GMR/Futgol/releases/latest/download/version.json` on startup for updates, validates downloaded zip packages against their manifest SHA256 before staging, and honors `--no-update` for strict offline use. `Futgol.Engine` and `Futgol.Headless` perform no network requests. |

## Reporting a Vulnerability

If you discover a security issue (such as unsafe native interop, buffer or memory corruption in Raylib bindings, path traversal in CLI arguments, or build/supply-chain exposure):

1. Do not open a public issue with exploit details before a fix is available.
2. Report privately via GitHub Private Vulnerability Reporting (Security Advisory) or direct maintainer contact with the affected file path, commit SHA, reproduction steps, and potential impact.

Maintainers aim to acknowledge reports within 72 hours and coordinate a fix before public disclosure.
