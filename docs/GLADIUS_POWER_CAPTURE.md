# Gladius power capture

Star Citizen LIVE, 25 November 2026. The exact game build was unrecorded. The capture contains 838 frames over 48.8 seconds. The pilot placed each marker after the action.

| Marker | Cockpit action | Received telemetry (UTC) |
| --- | --- | --- |
| Event 1 | Start engines | THR went from OFF to MAJOR_ON at 23:02:46.771 and NOMINAL at 23:02:48.737. Engine power switched on at 23:02:48.737. |
| Unmarked | Increase engine allocation one pip, then return it | Both actions occurred between events 1 and 2. Their individual times are unknown. |
| Event 2 | Increase weapons allocation from 3 to 4 pips | WPN changed from MINOR_ON to NOMINAL at 23:03:01.535. |
| Event 3 | Decrease weapons allocation from 4 to 3 pips | WPN returned to MINOR_ON at 23:03:12.902. |

Weapons power stayed on. The WPN wire values 4 and 1 encode annunciator states. Only the cockpit observations establish the exact pip counts. This capture yielded no identified numeric allocation field or separate THR annunciator transition for the unmarked engine pip changes.

[Standalone simulator scenario](https://github.com/dembadger/star-citizen-telemetry-simulator/issues/5)
