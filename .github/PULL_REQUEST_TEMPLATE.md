## Summary
Describe the changes and why they are needed.

## Verification
- [ ] `dotnet build Futgol.sln -warnaserror` (`0` warnings, `0` errors)
- [ ] `dotnet run --project src/Futgol.Headless -c Release -- --audit-bad-plays --match` (`0` kinematic anomalies)
- [ ] `dotnet run --project src/Futgol.Headless -c Release -- --matches 24` (if changing engine or AI behavior)

## Notes for Reviewers
Link any related issue or bug report.
