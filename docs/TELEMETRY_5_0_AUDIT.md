# Star Citizen 5.0 telemetry audit

References are the [official 5.0 API](https://developers.robertsspaceindustries.com/sc/sdk/5.0.0/api/), the SDK archive `starcitizen-sdk-sc-5.0.4.zip`, and the [StarDeck source](https://github.com/cig-oss/sc-stardeck-plugin). The SDK identifies its game contract as Alpha 5.0.0 and includes the game `.proto` files and a separate field catalogue for presentation. Compare by protobuf message and field number. Check field presence and values separately using an actual game capture.

| Area | Result |
| --- | --- |
| Shared FleetLink decoder | The declaration comparison found no missing official response fields or differences in the names and base types of matching fields. The omitted official declarations are stream-request metadata and action request and response fields. FleetLink decodes wire values without display scaling. Its forwarding filter already strips the turret and force-feedback sections. |
| MobiGlass | Convert shield and quantum fuel ratios to percent at display time. Hydrogen already used that convention. Scale intoxication over 0–3. Display pressure in hPa using the catalogue's conversion from atmospheres, and gravity in G. Keep radiation without a unit suffix until the game documents the unit. The catalogue's warning thresholds are display choices. |
| Standalone simulator | Random fuel and shield readings and coverage shield faces now use 0–1 ratios. The coverage fixture exercises fields present in the simulator schema. The simulator still lacks official fields for the frame header, actor identity and location, tracked contract, quantum travel, and game state and debug data. Those need schema and scenario work before claiming full 5.0 coverage. |
| Power allocation | `VehiclePowerState` has group on/off states. The published schema has no allocated power-pip counts or budget. Weapon pip fields describe aiming modes. |
| Gunner display | The SDK gives weapon names, powered and ready flags, active preset membership, and decoy/noise countermeasure counts. It has no documented per-gun ammunition count. Check what the local gunner and pilot each receive before planning a pilot summary of other seats. |

## In-game capture checklist

1. Record the game build and ship for each sample. Capture on foot in breathable air and in EVA. Verify body and external temperatures, pressure, gravity, radiation and whether unavailable values are absent or zero. If intoxication is easy to reproduce, record each level the game actually sends.
2. Compare hydrogen and quantum fuel with the cockpit display. Include a ship or vehicle without a quantum drive. Capture shield charge and face values from ships with different layouts, including a fully depleted face and a ship without shields. Check raw values, face order and display percentages.
3. Change power allocation with all systems still enabled, then toggle one system. Compare the frames. In the pilot and gunner seats, switch weapon presets and check weapon names, readiness, and countermeasure counts. If the HUD shows ammo, compare before and after firing to see whether anything in the stream tracks it.
4. Capture a quantum route, a tracked contract and a location change. Use the results to choose which missing simulator scenarios to add. Record which fields arrive from the game before adding UI or forwarding mappings.

## Local verification

The MobiGlass Windows harness passed. The packaged standalone simulator passed its parity, Game.log and declared schema stream tests. The MobiGlass schema probe also passed using the packaged simulator as its source, including the corrected shield and fuel display values and the four ordered shield ratios in the shared decoder's raw frame.
