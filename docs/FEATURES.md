# Feature brief

## Product direction

A standalone, local Star Citizen companion display that recreates the feel and information hierarchy of mobiGlas and ship cockpit MFDs. It reads the local telemetry stream and renders its own views.

MobiGlass supports solo play out of the box. Local telemetry, MFD setup, and normal cockpit use must work with FleetLink and Discord disabled, without an account or a fleet server. FleetLink and any future Discord features are optional.

KarmaFleet is the first org using the fleet integration. Keep org names and branding, server addresses, and future Discord settings configurable so another org can deploy and rebrand the full stack.

## Core modes

### In a ship

- Detect when the player is in a vehicle and identify the current ship from telemetry.
- Automatically select a layout suited to the current ship or ship class.
- Show an image or silhouette for the current ship. Prefer a matching ship image; use a class silhouette when an exact image is unavailable.
- Recreate the useful layout and visual language of the in-game MFDs where telemetry and screen space allow.
- Prioritize flight information such as speed, heading, altitude, vertical speed, fuel, shields, hull, master mode, landing gear and VTOL.
- Allow extra pages or configurable fields for information the in-game MFDs do not present.
- Support manual page or mode changes, with automatic selection returning when appropriate.

### On foot

- Show a mobiGlas-inspired player status view.
- Display health with a human wireframe or body silhouette, echoing the in-game mobiGlas. Highlight damaged regions if telemetry exposes body-part health; otherwise show overall health clearly.
- Show oxygen, hunger, thirst, body temperature and heart rate when available.
- Show environment context, including external temperature, pressure and breathable-atmosphere status.
- Switch back to the on-foot view when the player exits a vehicle.

## Alerts

- Configurable low-hunger and low-thirst thresholds, with clear prompts to eat or drink.
- A prominent, persistent visual warning when the current atmosphere is not breathable.
- Configurable threshold, cooldown, dismissal and re-alert behavior to keep reminders useful without becoming noisy.
- Keep urgent environmental warnings visually distinct from routine needs reminders.

## Display and WinWing MFD preset

- Compare [mobiLink for the Moza AMPCD](https://github.com/jimbo0270/mobiLink) with our WinWing layout. Its 800 × 800 screen and 20 surrounding buttons make bezel labels, full-screen placement and operator-mode page switching especially relevant.

- Support up to five independently enabled MFD slots. Any slot can use a dedicated display or float on a shared monitor.

- Provide a built-in WinWing MFD preset for users who have those displays.
- Detect the WinWing MFD screens when Windows exposes enough monitor/device metadata to identify them.
- Automatically open and fit the app's MFD windows to the detected displays, using their actual resolution and orientation.
- Support per-display render rotation (0°, 90°, 180° or 270°) so portrait MFD content can be oriented and fitted by the app without requiring Windows or DisplayLink desktop rotation.
- Detect orientation when the display reports it; allow a saved manual rotation override when it does not.
- Assign left and right MFD views consistently and remember the assignment across restarts.
- Include adjustable safe-area margins and offsets so content fits inside the physical bezel/aperture.
- Keep layouts and display assignments configurable. If Windows cannot uniquely identify a screen, offer a one-time selection and remember it rather than requiring coordinate setup every launch.

## Remote MFD screens

- A slot can serve its display to a browser on the same local network. Choose a remote browser screen in Setup, open that slot’s URL, and switch pages using the browser’s touch targets. Each slot has an independent page selection.
- The Default pack includes 1280×800 and 1280×780 landscape templates. The Calibration pack includes matching edge guides and the Winwing alignment tests. See the [template guide](PANEL_TEMPLATES.md).

## FleetLink

- The main window has a FleetLink panel for forwarding status and Start/Pause controls. Pairing and independent plugin updates are available under **Settings…**.
- FleetLink uses the companion’s existing read-only telemetry stream. Sharing starts paused and continues when the plugin settings window closes.
- The companion and standalone forwarder use the same shared plugin. Fleet discovery, membership, orders, crew feeds, FleetView break-in and optional log ingestion are tracked in the [KFSC handoff](https://github.com/dembadger/star-citizen-fleetlink-plugin/blob/9286dacec484a7d8058f916464a97fb952225e03/docs/KFSC-HANDOFF.md).

## Interaction

- Each slot’s base template defines the tabs and their order for each state. Each MFD selects its page independently, including when several show the same page.

- Support mode and page changes from mapped MFD buttons or keyboard shortcuts.
- Provide a manual mode override for cases where telemetry is missing or the automatic state is wrong.
- Avoid requiring a mouse cursor on the MFD screens during normal use.

## Future panel designer and template library

- Add editor commands for creating a blank panel and duplicating a bundled template into a personal pack.
- Provide a visual editor for the existing XML templates. Let authors position, resize and align readouts and artwork, bind values to telemetry, and edit pages and state transitions. Preview the WinWing aperture or a floating window at a chosen size, using simulator data to check each state.
- Extend the per-slot pack and base-template selectors with visual previews and a list of supported states.
- Import and export a template pack as one versioned ZIP containing a manifest, XML templates and their referenced assets. Include pack and template IDs, author, version, asset credits and compatible template format version. Validate references and compatibility on import, and identify updates before replacing an installed pack.

## Configuration

- Each MFD slot saves its display, layout pack and base template independently. Default contains the operating dashboards and Calibration contains the display alignment tests. Users can install additional pack folders and refresh the list in Set Up. See [the template guide](PANEL_TEMPLATES.md).
- Adjust layout, scale, rotation, margins, colors, alert thresholds and enabled telemetry fields.
- Configure ship-class-to-layout mappings and default behavior for unknown ships.
- Remember display arrangement and user overrides across restarts.
- Remember the last active ship page for each MFD independently. Restore each slot’s selection when returning to the same ship, including after an app restart. Use the template default for a new ship or a saved page that is no longer available.
- Define panel layouts and content in XML templates, so new panels and pages can be added without hardcoding each layout into the app.
- Let templates declare view states, pages, telemetry bindings, element positions, colors and typography.
- Select states automatically from telemetry. Each panel supports Next, Previous and direct Tab1–Tab5 keyboard or joystick bindings. Planned direct selection will target a page by its XML ID within the active state.

## Development and test harness

- Planned formatting coverage: exercise every displayed numeric telemetry binding at its meaningful minimum and maximum, including the widest formatted value with its sign, precision and unit. Check rounding boundaries, missing readings and sentinel values where applicable. For text and enums, exercise the longest supported label and the unknown-value fallback.
- Render these deterministic cases through the real panel templates. Check for clipping, overlap and unintended truncation inside the 768×768 aperture and at supported floating-window sizes. Use synthetic boundary cases independently of the standalone simulator’s in-game scenarios.

- Provide a synthetic local gRPC telemetry server that streams deterministic on-foot, EVA and ship scenarios.
- Include representative values, missing readings and invalid sentinel values so rendering and state changes can be checked without launching the game.
- Run the app's real telemetry client against the harness during CI, checking state selection, XML template loading, telemetry bindings, and invalid-altitude handling before publishing the Windows build.
- Keep a serve mode in the harness so a developer can point the desktop app at synthetic game data during manual UI work.

## Discovery console and distribution

- During development, open the discovery console at startup for live telemetry and read-only inspection of the game’s available actions.
- For distribution, start with the console hidden by default and provide a troubleshooting entry point that opens it on demand while the MFDs keep running.

- Add two independent, saved preferences for the main control window:
  - **Minimise on close** makes the window’s close button minimise it. With this option off, closing the window exits the app.
  - **Minimise to system tray** hides the minimised window from the taskbar and provides a tray icon to reopen it for telemetry details or setup. With this option off, restore the minimised window from the taskbar.
- With both options enabled, closing the control window sends it directly to the tray. Telemetry, button bindings and all open MFDs continue working while the control window is minimised. Provide an explicit **Exit** command in the control window and tray menu to quit the entire app.

## Data and reliability

- Consume the local Star Citizen telemetry service read-only; do not write to or inject into the game.
- Show a clear connection state and recover when the telemetry stream disconnects or restarts.
- Handle missing values without presenting stale readings as current.
- Work with the telemetry available in the current Star Citizen build; make unavailable fields configurable or hide them gracefully.

## Suggested delivery stages

1. **Discovery spike:** confirm which telemetry fields are available for player state, vehicle state, ship identity and damage detail; inspect how Windows identifies the WinWing displays and whether the DisplayLink/TSR setup already provides rotation.
2. **First usable build:** local telemetry connection, in-ship/on-foot detection, core ship and player views, WinWing display detection, automatic window fitting and app-side rotation.
3. **Alerts and interaction:** food, drink and breathable-atmosphere alerts; mapped button/page switching; manual override.
4. **Visual refinement:** automatic cockpit MFD colour schemes based on the current ship’s manufacturer (for example, Drake orange and Anvil green), ship imagery, mobiGlas-style wireframe health, per-ship layouts and additional configurable pages.

## Open questions to resolve during implementation

- Does the telemetry stream expose body-part health, or only aggregate player health?
- Can the local service provide reliable vehicle class/type information for layout selection across ships and ground vehicles?
- Which WinWing screen identifiers and EDID details are exposed on this PC, and can they distinguish left from right without setup?
- Does the DisplayLink/TSR software already support the needed portrait rotation, or should the app handle it for these screens?
- What source or format should be used for ship images and wireframe artwork?
- Which data belongs on each physical MFD, and which information should be on additional pages?
