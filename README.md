# Star Citizen mobiGlas

A configurable local companion display for Star Citizen, styled around mobiGlas and cockpit MFDs.

The first discovery build is a Windows WPF dashboard. It reads the local telemetry stream at `127.0.0.1:2942` and inventories connected displays, showing their dimensions and orientation. It currently presents player vitals and flight telemetry in one desktop window; WinWing window placement and automatic mode switching come later.

The app is separate from InfoPanel; InfoPanel may remain useful for PC hardware telemetry. Telemetry access is read-only.

## Run

Install the .NET 10 SDK, clone this repository, then run:

```powershell
dotnet run --project src/StarCitizenMobiGlass.App/StarCitizenMobiGlass.App.csproj
```

The telemetry service must be running locally. If it is not available, the dashboard stays open and retries.

See [the feature brief](docs/FEATURES.md) for the initial scope and open questions.
