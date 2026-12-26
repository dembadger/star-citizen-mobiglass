using FleetLink.Core.Wire;
using AnnunciatorState = FleetLink.Core.Wire.VehicleAnnunciator.Types.AnnunciatorState;

namespace StarCitizenMobiGlass.App;

// Readings the 5.0 stream carries beyond the first MFD pages. They are kept as copies of the
// decoded messages and formatted when a layout asks for them. A layout that names none of these
// bindings behaves exactly as before.
public sealed partial record TelemetrySnapshot
{
    // The game repeats the location in most frames. Hold it across short gaps so a page does not blink.
    private const long LocationHoldMs = 3_000;

    internal VehicleState? Vehicle { get; init; }
    internal WeaponsFrame? Weapons { get; init; }
    internal ActorState? Actor { get; init; }
    internal ActorLocation? Location { get; init; }
    internal long LocationTick { get; init; }
    internal ContractDetails? Contract { get; init; }
    internal uint? ContractRevision { get; init; }

    private TelemetrySnapshot WithExtendedReadings(TelemetryStreamResponse message, TelemetrySnapshot? previous, long tick)
    {
        var state = message.Actor?.State;
        var location = state?.Location?.Clone();
        var locationTick = tick;
        if (location is null && message.Actor is not null && previous?.Location is not null &&
            tick - previous.LocationTick < LocationHoldMs)
        {
            location = previous.Location;
            locationTick = previous.LocationTick;
        }

        // Contract details arrive once per revision, so keep the last ones until the game stops tracking.
        ContractDetails? contract = null;
        uint? revision = null;
        if (state?.TrackedContract is { } tracked)
        {
            revision = tracked.Revision;
            contract = tracked.Details?.Clone() ?? previous?.Contract;
        }
        else if (message.Actor is null)
        {
            contract = previous?.Contract;
            revision = previous?.ContractRevision;
        }

        return this with
        {
            Vehicle = message.Vehicle?.State?.Clone(),
            Weapons = message.Weapons?.Clone(),
            Actor = state?.Clone(),
            Location = location,
            LocationTick = locationTick,
            Contract = contract,
            ContractRevision = revision,
        };
    }

    // The game orders shield faces front, back, left, right. One value is a bubble and two are front and back.
    private float? ShieldFace(int index)
    {
        var faces = Vehicle?.Shields?.Faces;
        if (faces is null || faces.Count == 0) return null;
        if (faces.Count == 1) return RatioPercent(faces[0]);
        return index < faces.Count ? RatioPercent(faces[index]) : null;
    }

    private float? ExtendedPercent(string binding)
    {
        var instruments = Vehicle?.Flight?.Instruments;
        var quantum = Vehicle?.QuantumTravel;
        return binding switch
        {
            "ship.hull" => Vehicle?.HasHealth == true ? RatioPercent(Vehicle.Health) : null,
            "ship.shields" => ShieldPercent,
            "ship.shield.front" => ShieldFace(0),
            "ship.shield.rear" => ShieldFace(1),
            "ship.shield.left" => ShieldFace(2),
            "ship.shield.right" => ShieldFace(3),
            "ship.quantumFuel" => RatioPercent(instruments?.HasQuantumFuel == true ? instruments.QuantumFuel : null),
            "ship.hydrogenFuel" => RatioPercent(instruments?.HasHydrogenFuel == true ? instruments.HydrogenFuel : null),
            "ship.boost" => RatioPercent(instruments?.Boost?.Reserves),
            "quantum.spool" => quantum?.State == QuantumTravelState.Aligning ? RatioPercent(quantum.SpoolRatio) : null,
            "quantum.calibration" => quantum?.State == QuantumTravelState.Aligning ? RatioPercent(quantum.CalibrationRatio) : null,
            _ => null,
        };
    }

    private string ExtendedValue(string binding)
    {
        if (ExtendedPercent(binding) is float percent) return $"{percent:0}%";
        var vehicle = Vehicle;
        var flight = vehicle?.Flight;
        var instruments = flight?.Instruments;
        var settings = flight?.Settings;
        var lamps = vehicle?.Annunciators;
        var power = vehicle?.Power;
        var quantum = vehicle?.QuantumTravel;
        return binding switch
        {
            "ship.maker" => vehicle is { Manufacturer.Length: > 0 } ? vehicle.Manufacturer : "—",
            "ship.type" => vehicle is null || vehicle.Type == VehicleType.Unspecified ? "—" : vehicle.Type.ToString().ToUpperInvariant(),
            "ship.landed" => flight?.State is { } state ? state.IsLanded ? "LANDED" : "FLYING" : "—",
            "ship.vtol" => flight?.State?.HasVtol == true ? flight.State.Vtol.ToString().ToUpperInvariant() : "—",
            "ship.doors" => vehicle?.Doors?.OpenState switch
            {
                VehicleDoorState.Types.DoorOpenState.Opened => "OPEN",
                VehicleDoorState.Types.DoorOpenState.Closed => "CLOSED",
                _ => "—"
            },
            "ship.doorLock" => vehicle?.Doors?.LockState switch
            {
                VehicleDoorState.Types.DoorLockState.Locked => "LOCKED",
                VehicleDoorState.Types.DoorLockState.Unlocked => "UNLOCKED",
                _ => "—"
            },
            "ship.lights" => vehicle is null ? "—" : SwitchText(vehicle.LightsEnabled),
            "ship.g" => Finite(instruments?.GMeter?.Current) is float g ? $"{g:0.0} G" : "—",
            "ship.gPeak" => Finite(instruments?.GMeter?.Max) is float peak ? $"{peak:0.0} G" : "—",
            "ship.boostState" => instruments?.Boost is { } boost ? boost.Engaged ? "ENGAGED" : boost.Critical ? "CRITICAL" : "READY" : "—",
            "ship.atmosphericDensity" => instruments?.HasAtmosphericDensity == true && Finite(instruments.AtmosphericDensity) is float density
                ? $"{density:0.00} kg/m³" : "—",
            "ship.pwr" => Lamp(lamps?.Pwr ?? AnnunciatorState.Unspecified),
            "ship.shld" => Lamp(lamps?.Shld ?? AnnunciatorState.Unspecified),
            "ship.cool" => Lamp(lamps?.Cool ?? AnnunciatorState.Unspecified),
            // Captures from before the dedicated master mode field reused this lamp for SCM and NAV.
            "ship.qdrv" => vehicle?.MasterMode is null ? "—" : Lamp(lamps?.Qdrv ?? AnnunciatorState.Unspecified),
            "ship.radr" => Lamp(lamps?.Radr ?? AnnunciatorState.Unspecified),
            "ship.prox" => Lamp(lamps?.Prox ?? AnnunciatorState.Unspecified),
            "ship.hit" => Lamp(lamps?.Hit ?? AnnunciatorState.Unspecified),
            "ship.misl" => Lamp(lamps?.Misl ?? AnnunciatorState.Unspecified),
            "ship.power.powerplants" => SwitchText(power?.Powerplants),
            "ship.power.coolers" => SwitchText(power?.Coolers),
            "ship.power.lifeSupport" => SwitchText(power?.LifeSupport),
            "ship.power.gravity" => SwitchText(power?.GravityGenerators),
            "ship.power.sensors" => SwitchText(power?.Sensors),
            "ship.assist.coupled" => AssistText(settings?.IfcsCoupled),
            "ship.assist.esp" => AssistText(settings?.IfcsEsp),
            "ship.assist.gSafe" => AssistText(settings?.IfcsGSafe),
            "ship.assist.cruise" => AssistText(settings?.IfcsCruiseMode),
            "ship.assist.speedLimiter" => AssistText(settings?.IfcsSpeedLimiter),
            "weapons.preset" => Weapons is { PresetName.Length: > 0 } ? Weapons.PresetName : "—",
            "weapons.count" => Weapons is null ? "—" : $"{Weapons.Weapons.Count}",
            "weapons.powered" => Weapons is null ? "—" : $"{Weapons.Weapons.Count(weapon => weapon.IsPowered)}",
            "weapons.ready" => Weapons is null ? "—" : $"{Weapons.Weapons.Count(weapon => weapon.ReadyToFire)}",
            "weapons.decoys" => Countermeasures(FleetLink.Core.Wire.Countermeasures.Types.CountermeasureType.Decoy),
            "weapons.noise" => Countermeasures(FleetLink.Core.Wire.Countermeasures.Types.CountermeasureType.Noise),
            "quantum.state" => quantum?.State switch
            {
                QuantumTravelState.Off => "OFF",
                QuantumTravelState.Idle => "IDLE",
                QuantumTravelState.Aligning => "ALIGNING",
                QuantumTravelState.Traveling => "TRAVELLING",
                QuantumTravelState.Cooldown => "COOLDOWN",
                _ => "—"
            },
            "quantum.destination" => PlaceName(quantum?.Destination),
            "quantum.eta" => quantum is { State: QuantumTravelState.Traveling, HasEtaSeconds: true } && Finite(quantum.EtaSeconds) is >= 0 and float eta
                ? $"{(int)eta / 60}:{(int)eta % 60:00}" : "—",
            "quantum.distance" => quantum is { State: QuantumTravelState.Traveling, HasRemainingDistanceM: true }
                ? DistanceText(quantum.RemainingDistanceM) : "—",
            "location.path" => Location is { Hierarchy.Count: > 0 }
                ? string.Join(" / ", Location.Hierarchy.Select(PlaceName).Where(name => name != "—")) : "—",
            "location.name" => PlaceName(Location?.Hierarchy.LastOrDefault()),
            "location.jurisdiction" => PlaceName(Location?.Jurisdiction),
            "location.armistice" => Location is null ? "—" : Location.ArmisticeZone ? "ARMISTICE" : "",
            "player.name" => Actor is { PlayerName.Length: > 0 } ? Actor.PlayerName : "—",
            "player.crimeStat" => Actor is null ? "—" : $"{Actor.CrimeStat}",
            "player.seat" => Actor is { SeatName.Length: > 0 } ? Actor.SeatName : "—",
            "player.crewRole" => Actor?.CrewRole switch
            {
                ActorCrewRole.Pilot => "PILOT",
                ActorCrewRole.Gunner => "GUNNER",
                ActorCrewRole.Crew => "CREW",
                _ => "—"
            },
            "contract.title" => Contract is { Title.Length: > 0 } ? Contract.Title : "—",
            "contract.giver" => Contract is { GiverName.Length: > 0 } ? Contract.GiverName : "—",
            "contract.objective" => Contract?.CurrentObjective is { Text.Length: > 0 } objective ? objective.Text : "—",
            "contract.progress" => Contract is { ObjectivesTotal: > 0 } ? $"{Contract.ObjectivesCompleted}/{Contract.ObjectivesTotal}" : "—",
            _ => "—"
        };
    }

    private string Countermeasures(Countermeasures.Types.CountermeasureType type) =>
        Weapons?.Countermeasures.FirstOrDefault(item => item.Type == type) is { } found ? $"{found.Amount}"
        : Weapons is null ? "—" : "0";

    private static float? Finite(float? value) => value is float reading && float.IsFinite(reading) ? reading : null;

    // Unavailable assists stay blank so a layout can show only what this ship offers.
    private static string AssistText(Availability? assist) =>
        assist is null || !assist.Enabled && !assist.Active ? "—" : assist.Active ? "ON" : "OFF";

    private static string PlaceName(LocationName? place) =>
        place is { DisplayName.Length: > 0 } ? place.DisplayName.ReplaceLineEndings(" ") : "—";

    private static string DistanceText(double metres) => !double.IsFinite(metres) || metres < 0 ? "—" : metres switch
    {
        >= 1e9 => $"{metres / 1e9:0.0} Gm",
        >= 1e6 => $"{metres / 1e6:0.0} Mm",
        >= 1e3 => $"{metres / 1e3:0.0} km",
        _ => $"{metres:0} m"
    };
}
