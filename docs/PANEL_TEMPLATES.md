# XML panel templates

In **Set Up**, each enabled MFD has a **Layout pack** and a **Base template** selector. The Default pack includes Winwing (768 × 768) and Wide dashboard (1366 × 768). The design size controls the scaled panel surface. Floating windows can be resized. Each slot retains its placement, rotation, controls and remembered pages independently.

The bundled **Calibration** pack contains the Winwing aperture test, edge rulers, inset outline, seated corner check and both landscape edge tests. To extend it, place the diagnostic template in `Templates/calibration/` and register it in that folder’s `pack.xml`.

## Check the Winwing bezel alignment

In Set Up, select **Calibration → Winwing aperture test** for the Winwing slot, keep its normal display and rotation, then choose **Save & Open MFDs**. A two-pixel white outline marks the inside edge of the expected 768 × 768 aperture on black. Check all four edges from your seated position and note any gap or clipping for each display. Select your usual base template afterwards.

A base template can use `fullBleed="true"` to draw its page across the aperture without the tab row or alert strip. In tabbed layouts, the tab identifies the page.

## 1280 × 800 and 1280 × 780 landscape displays

In the Default pack select the **Landscape dashboard** matching the display’s resolution for normal use or switch to the Calibration pack and select the matching **Landscape edge test** to see a two-pixel white perimeter on black. The dashboard includes ship, ground, on-foot and EVA pages. For a browser screen, enter fullscreen before checking the edges.

## Create and share a pack

To make a pack, copy the shipped `Templates/default` folder into **Open packs folder** (`%LocalAppData%/StarCitizenMobiGlass/Templates`). Change the pack ID and name in `pack.xml`. Give each base template a unique panel ID within its pack and set its name and design dimensions. Keep IDs stable across revisions. For example, use `Templates/bridge/pack.xml` with `standard.xml`, `wide.xml`, the catalogue and the `Pages/` folder alongside the manifest. To share it, zip the entire `bridge` folder. Recipients extract it directly into **Open packs folder** so the manifest is exactly one folder below the packs directory.

```xml
<pack id="bridge" name="Bridge" version="1">
  <template src="standard.xml" />
  <template src="wide.xml" />
</pack>
```

Select **Refresh packs**, choose the pack and base template for each slot, and choose **Save & Open MFDs**. If a pack is missing from the list, check the folder depth, referenced filenames and that its pack ID differs from every installed pack, including `default`. Unavailable packs fall back to Default. An unavailable base template falls back to the first template in the pack. Existing installations start on Winwing and keep saved page IDs where the page exists.

Set `fadeInMs="180"` on a page to fade it in when it opens. The range is 0–1000 milliseconds, and 0 is the default. A `<page src="…" fadeInMs="0" />` reference can override the referenced page. Fades follow the Windows animation setting and apply to desktop MFDs. Telemetry updates do not restart the fade.

A `gauge` works like a `metric` and adds an open-arc dial for health, oxygen, hunger, thirst, external temperature, body temperature, heart rate, intoxication, radiation, pressure or gravity. Its `width` and `height` size the dial. Set `animateMs="200"` to ease changes on desktop. A missing reading shows a dash and a dotted track. A zero percentage shows an empty solid track. The dial scales are provisional. External temperature spans −100 to +100 °C, body temperature 25–45 °C, and heart rate 0–200 BPM. Raw scales are 0–5 for intoxication, 0–1 for radiation, and 0–2 each for pressure and gravity. The arc stops at the end of its range. The numeric readout still shows the reported value.

Each base template can list states inline or reference a catalogue in its folder. Add a page XML file under `Pages/` and reference it with `<page src="Pages/cargo.xml" />` in the desired state. Multiple templates can reference the same page. Reference order is tab order. For a working example, compare [the Winwing base](../src/StarCitizenMobiGlass.App/Templates/default/standard.xml), its [shared page catalogue](../src/StarCitizenMobiGlass.App/Templates/default/mfd-pages.xml) and [the wide base](../src/StarCitizenMobiGlass.App/Templates/default/wide.xml). The wide base substitutes a dashboard for the first ship page and reuses the other page files. Shared manufacturer palettes and ship art remain available across packs.

## Structure

```xml
<panel id="standard" name="Winwing" designWidth="768" designHeight="768" background="#FF07131D">
  <state id="ship" when="ship" title="SHIP / FLIGHT">
    <page id="flight" title="FLIGHT">
      <text value="01 / FLIGHT" x="48" y="84" fontSize="22" color="#FF55DCEC" bold="true" />
      <metric label="RADAR ALT" bind="ship.radarAltitude" x="60" y="388" fontSize="34" color="#FFE5F1F2" />
      <rule x="48" y="170" width="672" color="#FF31505C" />
    </page>
  </state>
</panel>
```

- `panel` sets the template ID, reference canvas size and background.
- `state` selects the relevant view automatically. Supported state keys are `ship`, `ground`, `on-foot` and `eva`. An optional `when="*"` state is a fallback.
- `page` defines a selectable page. A slot restores its remembered page ID when available. Otherwise it uses the base template’s default for the state (for example, `<default state="ship" page="flight" />` inside `panel`), or the first page if no default is specified. Stock layouts reserve five top positions. Ship uses all five, ground vehicles and EVA use three, and on foot uses two. Buttons occupy five equal columns aligned with the top bezel buttons. Shorter lists leave spare positions and extra pages wrap to another row. Tab1–Tab5 select the first five positions. Next and Previous also reach later pages.
- `text`, `metric` and `rule` are the first supported elements. Coordinates and dimensions use the reference canvas.
- Text and metrics can use `bind` to read a telemetry field. A text element can use `value` for static text.

## Telemetry bindings

| Binding | Meaning |
| --- | --- |
| `ship.name`, `ship.class` | Current vehicle identity |
| `ship.speed`, `ship.heading` | Flight speed and heading |
| `ship.altitude`, `ship.radarAltitude` | Barometric and radar altitude |
| `ship.hydrogenFuel`, `ship.quantumFuel`, `ship.shields` | Vehicle systems |
| `ship.gear`, `ship.verticalSpeed` | Landing gear deployment and vertical speed |
| `ship.masterMode` | Current master mode |
| `player.mode`, `player.health`, `player.oxygen` | Player state and vitals |
| `player.hunger`, `player.thirst` | Player needs |
| `player.bodyTemperature`, `player.heartRate`, `player.intoxication` | Player vitals. Intoxication is the reported level. |
| `environment.atmosphere` | Breathable-atmosphere state |
| `environment.radiation`, `environment.pressure`, `environment.gravity` | Raw readings, with no unit conversion. Missing readings show a dash. |
| `ship.hull`, `ship.maker`, `ship.type` | Hull integrity as a percentage, the manufacturer and the vehicle type |
| `ship.shield.front`, `ship.shield.rear`, `ship.shield.left`, `ship.shield.right` | Shield faces as percentages. A two-face ship reports front and rear. A bubble reports the same value on every side. |
| `ship.landed`, `ship.vtol`, `ship.doors`, `ship.doorLock`, `ship.lights` | Landed or flying, VTOL deployment, doors open or closed, door lock and lights |
| `ship.g`, `ship.gPeak`, `ship.atmosphericDensity` | G-force now and at its peak, and outside air density |
| `ship.boost`, `ship.boostState` | Boost reserves as a percentage, and `ENGAGED`, `CRITICAL` or `READY` |
| `ship.pwr`, `ship.wpn`, `ship.thr`, `ship.shld`, `ship.cool`, `ship.qdrv`, `ship.radr`, `ship.prox`, `ship.hit`, `ship.misl` | Annunciator lamps: `NOMINAL`, `OFF`, `MINOR`, `MINOR FLASH`, `MAJOR` or `MAJOR FLASH` |
| `ship.power.weapons`, `ship.power.engines`, `ship.power.generators`, `ship.power.emitters`, `ship.power.powerplants`, `ship.power.coolers`, `ship.power.lifeSupport`, `ship.power.gravity`, `ship.power.sensors` | Power group switches, `ON` or `OFF` |
| `ship.assist.coupled`, `ship.assist.esp`, `ship.assist.gSafe`, `ship.assist.cruise`, `ship.assist.speedLimiter` | Flight assists, `ON` or `OFF`. An assist the ship does not offer shows a dash. |
| `weapons.preset`, `weapons.count`, `weapons.powered`, `weapons.ready`, `weapons.decoys`, `weapons.noise` | Active weapon preset, weapon counts and countermeasures left |
| `quantum.state`, `quantum.destination` | Drive state (`OFF`, `IDLE`, `ALIGNING`, `TRAVELLING`, `COOLDOWN`) and the destination name |
| `quantum.spool`, `quantum.calibration` | Percentages while aligning |
| `quantum.eta`, `quantum.distance` | Time and distance left while travelling |
| `location.path`, `location.name`, `location.jurisdiction`, `location.armistice` | The location from system down to place, its last part, the jurisdiction, and `ARMISTICE` inside an armistice zone |
| `player.name`, `player.seat`, `player.crewRole`, `player.crimeStat` | Handle, seat, crew role and CrimeStat |
| `contract.title`, `contract.giver`, `contract.objective`, `contract.progress` | The tracked contract, its current objective and objectives done out of the total |

A `gauge` can also read `ship.hull`, `ship.shields`, each shield face, `ship.hydrogenFuel`, `ship.quantumFuel`, `ship.boost`, `quantum.spool` and `quantum.calibration`.

Unknown bindings render as an em dash. Add new elements or binding names in the renderer only when the template needs a new control or telemetry field.

## Cockpit colours and shields

The bundled manufacturer colours come from `Templates/palettes.xml`. To distribute colours with your pack, copy that file alongside its base templates. Set `palettes="palettes.xml"` on the `catalog` for catalogue-backed states or on the `panel` for inline states. Edit `<default>` for unknown manufacturers. Each palette inherits the default colours and can override `background`, `surface`, `accent`, `onAccent`, `text`, `muted`, `line`, `positive`, `warning`, `danger`, `criticalBackground`, `onCritical`, `info` and `art`. Pages can use those names directly, e.g. `color="muted"` for secondary readings. Add a `palette` with a pipe-separated `makers` list and an `accent` colour. Telemetry manufacturer names take priority, with the ship class prefix as a fallback. Use `color="accent"` on ship page elements. The default accent is cyan. The `shieldRing` element draws total shield charge clockwise from the top, around the ship artwork. Missing shield data hides the ring. Set `animateMs="200"` on a `shieldRing` to ease charge changes on desktop MFDs. For ships catalogued as quadrant layouts, four inner guides fade in around the ship. The guides show layout only. The outer ring shows the total charge.

## Suit wireframe

Place `<suitWireframe x="274" y="166" width="220" height="454" color="#FF6599A6" />` on a page to draw the front of the suit at that position and size. It scales uniformly and uses a single neutral colour. Pair it with `player.health` for live overall health. The diagram does not indicate individual injuries.

## Remote browser MFDs

Enable a slot in **MFD setup**, tick **Remote browser screen**, choose its layout pack and base template, and select the gaming PC's LAN address. Choose **Save & Open MFDs**. Open the displayed URL on a browser on the same trusted network, for example `http://192.168.1.20:2943/mfd2` for MFD 2. Allow the companion through Windows Firewall on the private network if prompted. The URL serves anyone who can reach it on that interface.

Use **Fullscreen** (or the browser's own fullscreen mode) and tap the rendered tab buttons. Each slot has independent page selection. Two browsers on the same slot share its page. Browser mode needs no Windows monitor assignment. The browser reconnects when that slot reopens. Touch controls only select companion pages.

## Fit a panel to its bezel

In **MFD Setup**, select the physical display and **Fullscreen MFD** for the slot. Assign keyboard shortcuts or joystick buttons to **OffsetLeft**, **OffsetRight**, **OffsetUp** and **OffsetDown** in that slot’s binding list. Each press moves the complete panel one display pixel in the direction you see, including with a rotated layout.

Choose **Calibrate bezel…** and adjust the live outline from your usual seat. The four insets shrink the visible rectangle independently. X and Y shift the whole rectangle at its current size. The assigned buttons also work in this dialog. **Reset** zeros the six values. Choose **Use calibration**, then **Save & Open MFDs** to keep them. With a fullscreen panel open, further bound nudges apply immediately and are saved for that slot.
