# Azimuth by SettWorx

A configurable local companion display for Star Citizen and cockpit MFDs. Existing MobiGlass org RCs can update in place and keep their screen setup, bindings and FleetLink pairing.

The first Azimuth launch or installer copies existing user data into `%LOCALAPPDATA%\SettWorx\Azimuth` before using it. Quit any running MobiGlass copy before launching Azimuth Setup.

The current discovery build reads the local telemetry stream at `127.0.0.1:2942`, inventories connected displays, and opens up to five configurable MFD windows. The windows use XML panel templates with automatic ship, ground vehicle, on-foot and EVA states and selectable pages. Display assignments and per-screen content rotation are saved between runs.

The app is separate from InfoPanel; InfoPanel may remain useful for PC hardware telemetry. Telemetry access is read-only.

## Org testing on Windows x64

Open [Releases](https://github.com/dembadger/star-citizen-mobiglass/releases), select the newest org prerelease, and download its Setup.exe. Close any portable copy before launching the installed app. Configure your panels with **Set Up**. Installed candidates check for updates at startup. The control window and tray menu show download progress. When the download finishes, choose **Restart to apply** in either place, or keep playing and let the update apply on a later launch. An offline machine continues using its installed build. Keep custom XML and artwork backed up outside the install directory. The portable Actions download is also available for testing a specific revision.

For a first test, start the simulator with the game closed. Check the on-foot Environment page, board the Anvil Spartan, then switch to the Polaris. Check each MFD changes state and remembers its page when you return. Close the simulator before starting LIVE or PTU. Include the RC version, game build, vehicle class, expected reading and actual reading in a bug report. Review recordings for player information before sharing them publicly.

## Download the Windows build

Open the repository's **Actions** tab, choose **Build → Run workflow**, and select `main` or the feature branch you want to test. When the run succeeds, download the `StarCitizenMobiGlass-win-x64` artifact. Extract the entire ZIP and run `StarCitizenMobiGlass.exe` with its adjacent folders in place. The artifact is self-contained and does not require installing the .NET runtime. Workflow artifacts are retained for 14 days.

## Run from source

Install the .NET 10 SDK and clone with `--recurse-submodules`. For an existing checkout, initialise the bundled plugin with `git submodule update --init --recursive`. Then run the app.

```powershell
dotnet run --project src/StarCitizenMobiGlass.App/StarCitizenMobiGlass.App.csproj
```

The telemetry service must be running locally. On first run, enable the MFD slots you want and select their displays with **SET UP**. The enabled MFDs appear when the game or simulator supplies an active session. Use **Open MFDs** to preview them while idle.

## Panel windows and page controls

In **Set Up**, enable a slot and choose its monitor, **Layout pack** and **Base template**. For example, use **Default → Winwing** on MFD 1 and **Default → Wide dashboard** on MFD 2. Two slots can also use the same template and show different pages. **Fullscreen MFD** fills the selected display and aligns the square panel to the lower aperture. Clear it for a movable, resizable desktop window. Floating panels can share one monitor. Leave their placement blank for automatic tiling, or specify X, Y and size per window. Switch off a slot to close it and retain its settings.

Choose **Next**, **Previous** or **Tab1–Tab5** in the panel's binding menu, then choose **Assign** and press the desired joystick button or keyboard shortcut. Select **Save & Open MFDs**. Next and Previous wrap through the active state’s pages in the order defined by that slot’s template. Direct selection follows the bezel positions and ignores blanks. Choose a shortcut that is free in the game, because the companion observes the input in the background. With HidHide, bind a device the companion can see, such as a mapped vJoy button.

## Local telemetry simulator

Download the standalone simulator from [Star Citizen Telemetry Simulator releases](https://github.com/dembadger/star-citizen-telemetry-simulator/releases). With the game closed, extract the ZIP and run `StarCitizenTelemetrySimulator.exe` alongside the companion app. The simulator listens on the game's usual loopback port (2942). Choose **On foot**, **EVA** or **Ship**, or select **Randomise readings** to keep the current state and generate new values. In the updated simulator, select **Manufacturer**, then **Ship / vehicle**. Choose before boarding or switch while seated. Close the simulator before starting the game.

## Player alerts

Every enabled panel shows the same alert strip under its tabs. Set the hunger, thirst and oxygen thresholds in **Set Up** (default 20% each). Warnings trigger at or below the threshold and clear three percentage points above it, capped at 100%. Low oxygen takes the first position. Unbreathable atmosphere stays visible in EVA in a steady blue indicator.

For a bezel check, run the simulator on foot and select **Recover**. Open Vitals on one MFD and Environment on another. Press **Low oxygen**, switch tabs, then press **Recover**. Check that the warning is readable from your seat and clears while each panel keeps its selected tab. Low hunger, low thirst and unbreathable presets can be combined. Recover in EVA restores vitals and keeps the vacuum indicator.

## Synthetic telemetry harness

The Windows build pipeline starts a local gRPC server, streams synthetic on-foot, EVA and ship scenarios through the app's actual telemetry client, and checks state selection, template loading, bindings and invalid altitude handling.

To watch the synthetic values in the app manually, start the harness:

```powershell
dotnet run --project tests/TelemetryHarness/TelemetryHarness.csproj -- --serve 2943
```
To test FleetLink with the same synthetic stream, add `--parity-log <new-path-ending-in-Game.log>` and set `SCMOBIGLAS_GAME_LOG` to that path before launching the client. Use port 2942 when testing the standalone Forwarder. The sequence runs once and sends a 25,000 → 26,500 → 26,100 aUEC balance, plus shard, location, downed, recovery and quantum events. The harness self-test verifies the gRPC balance sequence and the separate synthetic log.


Then, in the PowerShell window used to launch the app:

```powershell
$env:SCMOBIGLAS_TELEMETRY_ADDRESS = "http://127.0.0.1:2943"
.\StarCitizenMobiGlass.exe
```

## Panel templates

Choose a layout pack and base template for each slot in **Set Up**. Default contains the operating dashboards. Calibration contains the bezel and screen alignment tests. Use **Open packs folder** to install your own packs and **Refresh packs** to discover them. The format supports states, pages, telemetry bindings, text, metric and rule elements. See [the template guide](docs/PANEL_TEMPLATES.md).

See [the feature brief](docs/FEATURES.md) for the product scope and open questions.

## Adding ships to an installed build

Open `Assets/Ships/ships.json` beside the executable. Add an entry keyed by the telemetry class from Discovery, and put its nose-up PNG in the same folder. For example:

```json
{
  "RSI_Polaris": {
    "name": "Polaris",
    "image": "rsi_polaris.png",
    "shieldType": "quadrant"
  }
}
```

Restart the app to load your changes. Only the display name is required. Shield types are `bubble`, `quadrant`, and `unknown` (the default). XML panels can read the type through `ship.shieldLayout` and total charge through `ship.shields`. Unlisted ships use their telemetry names. Older per-ship JSON files still load; the central entry takes precedence for a matching class. Back up your edited catalog when upgrading.

## Licence

The companion’s original code is available under the [MIT License](LICENSE). Third-party materials, including ship artwork, retain their respective terms.

## Local Game.log events

MobiGlass follows new lines in `Game.log` and shows the latest quantum arrival
on the main window. This works with FleetLink disabled. The reader starts at the
end of the existing file, and reads without locking it against the game.

The default file is
`C:\Program Files\Roberts Space Industries\StarCitizen\LIVE\Game.log`.
Set `SCMOBIGLAS_GAME_LOG` to the full file path before launching MobiGlass if
your installation is elsewhere or you are using a test log.

## FleetLink plugin

The companion bundles the [shared FleetLink plugin](https://github.com/dembadger/star-citizen-fleetlink-plugin). It uses the companion’s existing local telemetry stream. The FleetLink card in the control window shows the forwarding status separately from the game connection and provides **Start sharing**, **Pause sharing** and **Settings…**.

If your server offers fleet discovery, open **Settings… → Check for live fleets** to see operations available to your paired account. Enable **Notify me when fleets become available** for background discovery and desktop alerts. Discovery also works with the game closed and sharing paused.

To dedicate a local or browser MFD to the roster, select **Default → FleetView** for that slot and open **OPEN MFDs**. A browser using that slot can read the displayed fleet names. The full list is also available in FleetLink Settings.

1. Open **Settings…**, enter your KFSC server address and choose **Find server**.
2. On the site, open **Live → Connect your game** and generate a one-time pairing code. Enter it in the companion to pair this device.
3. Choose **Start sharing** on the card, then check your game or simulator readings on the KFSC Live board. Closing Settings leaves forwarding active. Use **Pause sharing** to stop.

Sharing starts paused at every launch. The companion pairs separately from the standalone forwarder. KFSC accepts one active source per member, so a second app waits and retries when the first source releases the connection.

The plugin checks for newer compatible releases at launch and every four hours. Choose **Install plugin update** when prompted, then restart the companion to activate the download. The loader can fall back to the bundled version. See the [KFSC handoff](https://github.com/dembadger/star-citizen-fleetlink-plugin/blob/9286dacec484a7d8058f916464a97fb952225e03/docs/KFSC-HANDOFF.md) for the planned fleet features and their test gates.
