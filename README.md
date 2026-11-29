# Star Citizen mobiGlas

A configurable local companion display for Star Citizen, styled around mobiGlas and cockpit MFDs.

The current discovery build reads the local telemetry stream at `127.0.0.1:2942`, inventories connected displays, and opens up to five configurable MFD windows. The windows use XML panel templates with automatic ship, on-foot and EVA states and selectable pages. Display assignments and per-screen content rotation are saved between runs.

The app is separate from InfoPanel; InfoPanel may remain useful for PC hardware telemetry. Telemetry access is read-only.

## Download the Windows build

Open the repository's **Actions** tab, choose **Build → Run workflow**, and select `main` or the feature branch you want to test. When the run succeeds, download the `StarCitizenMobiGlass-win-x64` artifact. Extract the ZIP and run `StarCitizenMobiGlass.exe`. The artifact is self-contained and does not require installing the .NET runtime. Workflow artifacts are retained for 14 days.

## Run from source

Install the .NET 10 SDK, clone this repository, then run:

```powershell
dotnet run --project src/StarCitizenMobiGlass.App/StarCitizenMobiGlass.App.csproj
```

The telemetry service must be running locally. On first run, enable the MFD slots you want and select their displays with **SET UP**. Once saved, the MFD windows reopen on those screens at the next app launch.

## Panel windows and page controls

In **Set Up**, select a monitor for each panel. **Fullscreen MFD** fills the selected display and aligns the square panel to the lower aperture. Clear it for a movable, resizable desktop window. Floating panels can share one monitor. Leave their placement blank for automatic tiling, or specify X, Y and size per window. Switch off a slot to close it and retain its settings.

Choose **Next**, **Previous** or **Tab1–Tab5** in the panel's binding menu, then choose **Assign** and press the desired joystick button or keyboard shortcut. Select **Save & Open MFDs**. Next and Previous wrap through that panel's pages. Direct selection follows the bezel positions and ignores blanks. Choose a shortcut that is free in the game, because the companion observes the input in the background. With HidHide, bind a device the companion can see, such as a mapped vJoy button.

## Local telemetry simulator

Download the standalone simulator from [Star Citizen Telemetry Simulator releases](https://github.com/dembadger/star-citizen-telemetry-simulator/releases). With the game closed, extract the ZIP and run `StarCitizenTelemetrySimulator.exe` alongside the companion app. The simulator listens on the game's usual loopback port (2942). Choose **On foot**, **EVA** or **Ship**, or select **Randomise readings** to keep the current state and generate new values. Use **Test ship** to pick from six hulls before boarding or switch ships while seated. Close the simulator before starting the game.

## Player alerts

Every enabled panel shows the same alert strip under its tabs. Set the hunger, thirst and oxygen thresholds in **Set Up** (default 20% each). Warnings trigger at or below the threshold and clear three percentage points above it, capped at 100%. Low oxygen takes the first position. Unbreathable atmosphere stays visible in EVA in a steady blue indicator.

For a bezel check, run the simulator on foot and select **Recover**. Open Vitals on one MFD and Environment on another. Press **Low oxygen**, switch tabs, then press **Recover**. Check that the warning is readable from your seat and clears while each panel keeps its selected tab. Low hunger, low thirst and unbreathable presets can be combined. Recover in EVA restores vitals and keeps the vacuum indicator.

## Synthetic telemetry harness

The Windows build pipeline starts a local gRPC server, streams synthetic on-foot, EVA and ship scenarios through the app's actual telemetry client, and checks state selection, template loading, bindings and invalid altitude handling.

To watch the synthetic values in the app manually, start the harness:

```powershell
dotnet run --project tests/TelemetryHarness/TelemetryHarness.csproj -- --serve 2943
```

Then, in the PowerShell window used to launch the app:

```powershell
$env:SCMOBIGLAS_TELEMETRY_ADDRESS = "http://127.0.0.1:2943"
.\StarCitizenMobiGlass.exe
```

## Panel templates

Edit the XML files in `src/StarCitizenMobiGlass.App/Templates`. The format supports states, pages, telemetry bindings, text, metric and rule elements. See [the template guide](docs/PANEL_TEMPLATES.md).

See [the feature brief](docs/FEATURES.md) for the product scope and open questions.

## Adding ships to an installed build

In the extracted app's `Assets/Ships` folder, create a JSON file named after the telemetry class shown in Discovery (for example, `ANVL_Liberator.json`). Put the ship's nose-up transparent PNG in the same folder.

```json
{ "name": "Liberator", "image": "anvl_liberator.png" }
```

Restart the app to load the definition. Class matching ignores case. Variants can reference the same image. A name-only entry can omit `image`. An unlisted class displays its telemetry name. Keep your custom files when moving to a fresh installation.

Use the optional `shieldLayout` property for confirmed hull layouts (`"bubble"` or `"quadrant"`). XML templates can read `ship.shieldLayout`. Missing or unrecognised values resolve to `unknown`. Layout describes the hull. The `ship.shields` binding still reports the total charge supplied by telemetry.
