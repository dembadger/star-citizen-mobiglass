using FleetLink.Core.Wire;
using StarCitizenMobiGlass.App;
using Lamp = FleetLink.Core.Wire.VehicleAnnunciator.Types.AnnunciatorState;

namespace StarCitizenMobiGlass.TelemetryHarness;

// Bindings for the 5.0 readings beyond the first MFD pages: hull, shield faces, quantum travel,
// location, contract, weapons, flight assists and the remaining annunciators.
internal static class ExtendedReadingsCheck
{
    public static void Run()
    {
        var frame = SyntheticScenarios.Frames().Single(item => item.Vehicle != null);
        var before = TelemetrySnapshot.From(frame);
        foreach (var binding in new[] { "ship.hull", "ship.shield.front", "ship.g", "ship.boostState", "ship.doors", "ship.pwr",
                     "ship.assist.esp", "weapons.count", "weapons.decoys", "quantum.state", "quantum.eta", "location.path",
                     "location.armistice", "player.crimeStat", "contract.title", "contract.progress" })
            Require(before.GetValue(binding) == (binding is "player.crimeStat" ? "0" : "—"), $"{binding} must stay unavailable until the game sends it.");
        Require(before.GetValue("ship.shields") == "96%" && before.GetValue("ship.quantumFuel") == "67%" &&
            before.GetValue("ship.hydrogenFuel") == "83%", "Existing ship bindings must keep their text.");
        Require(before.VitalPercent("ship.hull") == null && before.VitalPercent("ship.shields") == 96 &&
            before.VitalPercent("player.hunger") == 72, "Gauges read ship ratios beside the existing vitals.");

        var vehicle = frame.Vehicle.State;
        vehicle.Manufacturer = "Anvil Aerospace";
        vehicle.Type = VehicleType.Spaceship;
        vehicle.Health = 0.24f;
        vehicle.LightsEnabled = true;
        vehicle.Shields = new VehicleShields { Level = 0.5f, Faces = { 0.4f, 0.36f, 0.48f, 0.52f } };
        vehicle.Doors = new VehicleDoorState
        {
            OpenState = VehicleDoorState.Types.DoorOpenState.Closed, LockState = VehicleDoorState.Types.DoorLockState.Locked
        };
        vehicle.Annunciators = new VehicleAnnunciator { Pwr = Lamp.Nominal, Shld = Lamp.MinorOn, Hit = Lamp.MajorFlashing, Qdrv = Lamp.Off };
        vehicle.Power.Coolers = true;
        vehicle.Flight.State.Vtol = VehicleComponentDeploymentState.Deployed;
        vehicle.Flight.Settings = new VehicleFlightSettings
        {
            IfcsCoupled = new Availability { Enabled = true, Active = true },
            IfcsEsp = new Availability { Enabled = true },
            IfcsCruiseMode = new Availability()
        };
        vehicle.Flight.Instruments.GMeter = new Gauge { Current = 2.14f, Max = 4.2f };
        vehicle.Flight.Instruments.Boost = new VehicleThrusterBoost { Reserves = 0.92f };
        vehicle.Flight.Instruments.AtmosphericDensity = 1.2f;
        vehicle.QuantumTravel = new VehicleQuantumTravel
        {
            State = QuantumTravelState.Aligning, SpoolRatio = 0.5f, CalibrationRatio = 0.25f,
            Destination = new LocationName { Id = "1", DisplayName = "Everus Harbor" }, EtaSeconds = 166, RemainingDistanceM = 18.2e9
        };
        frame.Weapons = new WeaponsFrame
        {
            PresetName = "Guns",
            Weapons = { new WeaponState { IsPowered = true, ReadyToFire = true }, new WeaponState { IsPowered = true }, new WeaponState() },
            Countermeasures = { new Countermeasures { Type = Countermeasures.Types.CountermeasureType.Decoy, Amount = 42 } }
        };
        var actor = frame.Actor.State;
        actor.PlayerName = "Tester";
        actor.SeatName = "Pilot Seat";
        actor.CrimeStat = 1;
        actor.Location = new ActorLocation
        {
            Hierarchy = { new LocationName { DisplayName = "Stanton" }, new LocationName { DisplayName = "Crusader" }, new LocationName { DisplayName = "Yela" } },
            Jurisdiction = new LocationName { DisplayName = "Crusader Security" }, ArmisticeZone = true
        };
        actor.TrackedContract = new ActorContract
        {
            Revision = 3,
            Details = new ContractDetails
            {
                Title = "Medical pickup", GiverName = "Crusader", CurrentObjective = new ContractObjective { Text = "Reach the pad" },
                ObjectivesCompleted = 2, ObjectivesTotal = 4
            }
        };

        var ship = TelemetrySnapshot.From(frame);
        void Reads(string binding, string expected) =>
            Require(ship.GetValue(binding) == expected, $"{binding} read '{ship.GetValue(binding)}', expected '{expected}'.");
        Reads("ship.hull", "24%");
        Reads("ship.maker", "Anvil Aerospace");
        Reads("ship.type", "SPACESHIP");
        // The game orders faces front, back, left, right.
        Reads("ship.shield.front", "40%");
        Reads("ship.shield.rear", "36%");
        Reads("ship.shield.left", "48%");
        Reads("ship.shield.right", "52%");
        Reads("ship.landed", "FLYING");
        Reads("ship.vtol", "DEPLOYED");
        Reads("ship.doors", "CLOSED");
        Reads("ship.doorLock", "LOCKED");
        Reads("ship.lights", "ON");
        Reads("ship.g", "2.1 G");
        Reads("ship.gPeak", "4.2 G");
        Reads("ship.boost", "92%");
        Reads("ship.boostState", "READY");
        Reads("ship.atmosphericDensity", "1.20 kg/m³");
        Reads("ship.pwr", "NOMINAL");
        Reads("ship.shld", "MINOR");
        Reads("ship.hit", "MAJOR FLASH");
        Reads("ship.qdrv", "OFF");
        Reads("ship.misl", "—");
        Reads("ship.power.coolers", "ON");
        Reads("ship.power.sensors", "OFF");
        Reads("ship.assist.coupled", "ON");
        Reads("ship.assist.esp", "OFF");
        Reads("ship.assist.cruise", "—");
        Reads("ship.assist.gSafe", "—");
        Reads("weapons.preset", "Guns");
        Reads("weapons.count", "3");
        Reads("weapons.powered", "2");
        Reads("weapons.ready", "1");
        Reads("weapons.decoys", "42");
        Reads("weapons.noise", "0");
        Reads("quantum.state", "ALIGNING");
        Reads("quantum.destination", "Everus Harbor");
        Reads("quantum.spool", "50%");
        Reads("quantum.calibration", "25%");
        Reads("quantum.eta", "—");
        Reads("location.path", "Stanton / Crusader / Yela");
        Reads("location.name", "Yela");
        Reads("location.jurisdiction", "Crusader Security");
        Reads("location.armistice", "ARMISTICE");
        Reads("player.name", "Tester");
        Reads("player.seat", "Pilot Seat");
        Reads("player.crewRole", "PILOT");
        Reads("player.crimeStat", "1");
        Reads("contract.title", "Medical pickup");
        Reads("contract.giver", "Crusader");
        Reads("contract.objective", "Reach the pad");
        Reads("contract.progress", "2/4");
        Require(ship.VitalPercent("ship.hull") == 24 && ship.VitalPercent("ship.shield.right") == 52 &&
            ship.VitalPercent("quantum.spool") == 50 && ship.VitalPercent("ship.boost") == 92, "Gauges read the new ratios as percentages.");

        // A legacy capture has no master mode message and reuses the QDRV lamp for SCM and NAV.
        var legacy = frame.Clone();
        legacy.Vehicle.State.MasterMode = null;
        Require(TelemetrySnapshot.From(legacy).GetValue("ship.qdrv") == "—", "The reused QDRV lamp must not be shown as a warning.");

        // Two faces are front and back. One is a bubble and reads the same on every side.
        var twoFaces = frame.Clone();
        twoFaces.Vehicle.State.Shields = new VehicleShields { Level = 0.5f, Faces = { 0.8f, 0.2f } };
        var pair = TelemetrySnapshot.From(twoFaces);
        Require(pair.GetValue("ship.shield.front") == "80%" && pair.GetValue("ship.shield.rear") == "20%" &&
            pair.GetValue("ship.shield.left") == "—", "Two shield faces are front and rear only.");
        twoFaces.Vehicle.State.Shields = new VehicleShields { Level = 0.6f, Faces = { 0.6f } };
        Require(TelemetrySnapshot.From(twoFaces).GetValue("ship.shield.left") == "60%", "A bubble shield reads the same on each side.");

        // In flight the drive reports arrival time and distance, and stops reporting spool.
        var jump = frame.Clone();
        jump.Vehicle.State.QuantumTravel.State = QuantumTravelState.Traveling;
        var travelling = TelemetrySnapshot.From(jump, ship);
        Require(travelling.GetValue("quantum.eta") == "2:46" && travelling.GetValue("quantum.distance") == "18.2 Gm" &&
            travelling.GetValue("quantum.spool") == "—" && travelling.GetValue("quantum.state") == "TRAVELLING", "Quantum travel readings are wrong.");

        // Contract details arrive once per revision. Later frames repeat only the revision.
        jump.Actor.State.TrackedContract.Details = null;
        jump.Actor.State.Location = null;
        var later = TelemetrySnapshot.From(jump, travelling);
        Require(later.GetValue("contract.title") == "Medical pickup" && later.GetValue("contract.progress") == "2/4",
            "Contract details must persist while the game keeps tracking the contract.");
        Require(later.GetValue("location.name") == "Yela", "A frame without a location keeps the last one briefly.");
        Require(TelemetrySnapshot.From(jump).GetValue("contract.title") == "—", "Without earlier details the contract is unknown.");
        jump.Actor.State.TrackedContract = null;
        Require(TelemetrySnapshot.From(jump, later).GetValue("contract.title") == "—", "An untracked contract must clear.");
        Require(TelemetrySnapshot.From(jump, later with { LocationTick = later.LocationTick - 10_000 }).GetValue("location.name") == "—",
            "A stale location must clear.");

        Console.WriteLine("PASS: hull, shield faces, quantum, location, contract, weapons and annunciator bindings resolve.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
