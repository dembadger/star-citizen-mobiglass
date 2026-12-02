# XML panel templates

In **Set Up**, each enabled MFD has a **Layout pack** and a **Base template** selector. The Default pack includes Winwing (768 × 768) and Wide dashboard (1366 × 768). The design size controls the scaled panel surface. Floating windows can be resized. Each slot retains its placement, rotation, controls and remembered pages independently.

To make a pack, copy the shipped `Templates/default` folder into **Open packs folder** (`%LocalAppData%/StarCitizenMobiGlass/Templates`). Change the pack ID and name in `pack.xml`. Give each base template a unique panel ID within its pack and set its name and design dimensions. Keep IDs stable across revisions. A pack can be shared by distributing its folder.

```xml
<pack id="bridge" name="Bridge" version="1">
  <template src="standard.xml" />
  <template src="wide.xml" />
</pack>
```

Select **Refresh packs**, choose the pack and base template for each slot, and save. Unavailable packs fall back to Default. An unavailable base template falls back to the first template in the pack. Existing installations start on Winwing and keep saved page IDs where the page exists.

Each base template can list states inline or reference a catalogue in its folder. Add a page XML file under `Pages/` and reference it with `<page src="Pages/cargo.xml" />` in the desired state. Multiple templates can reference the same page. Reference order is tab order. Shared manufacturer palettes and ship art remain available across packs.

## Structure

```xml
<panel id="standard" designWidth="768" designHeight="768" background="#FF07131D">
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
- `state` selects the relevant view automatically. Supported state keys are `ship`, `on-foot` and `eva`; an optional `when="*"` state is a fallback.
- `page` defines a selectable page. Entering a state opens the panel’s configured default, falling back to the first page if no default is specified. Stock layouts reserve five top positions. Ship uses all five, on foot uses two and EVA uses three. Buttons occupy five equal columns aligned with the top bezel buttons. Shorter lists leave spare positions and extra pages wrap to another row. Page buttons appear above the canvas inside the bottom-aligned square aperture.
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
| `player.bodyTemperature`, `player.heartRate` | Player vitals |
| `environment.atmosphere` | Breathable-atmosphere state |

Unknown bindings render as an em dash. Add new elements or binding names in the renderer only when the template needs a new control or telemetry field.

## Cockpit colours and shields

Edit the shared `Templates/palettes.xml` file. Edit `<default>` for unknown manufacturers. Each palette inherits the default colours and can override `background`, `surface`, `accent`, `onAccent`, `text`, `muted`, `line`, `positive`, `warning`, `danger`, `criticalBackground`, `onCritical`, `info` and `art`. Pages can use those names directly, e.g. `color="muted"` for secondary readings. Add a `palette` with a pipe-separated `makers` list and an `accent` colour. Telemetry manufacturer names take priority, with the ship class prefix as a fallback. Use `color="accent"` on ship page elements. The default accent is cyan. The `shieldRing` element draws total shield charge clockwise from the top, around the ship artwork. Missing shield data hides the ring.

## Suit wireframe

Place `<suitWireframe x="274" y="166" width="220" height="454" color="#FF6599A6" />` on a page to draw the front of the suit at that position and size. It scales uniformly and uses a single neutral colour. Pair it with `player.health` for live overall health. The diagram does not indicate individual injuries.
