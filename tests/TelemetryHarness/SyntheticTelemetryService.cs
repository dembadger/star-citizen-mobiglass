using Grpc.Core;
using StarCitizenMobiGlass.Telemetry.Generated;

namespace StarCitizenMobiGlass.TelemetryHarness;

public sealed class SyntheticTelemetryService : GameTelemetryService.GameTelemetryServiceBase
{
    public override async Task TelemetryStream(
        TelemetryStreamRequest request,
        IServerStreamWriter<TelemetryStreamResponse> responseStream,
        ServerCallContext context)
    {
        var frames = SyntheticScenarios.Frames();
        while (!context.CancellationToken.IsCancellationRequested)
        {
            foreach (var frame in frames)
            {
                await responseStream.WriteAsync(frame);
                await Task.Delay(TimeSpan.FromMilliseconds(250), context.CancellationToken);
            }
            await Task.Delay(TimeSpan.FromSeconds(1), context.CancellationToken);
        }
    }
}

public static class SyntheticScenarios
{
    public static IReadOnlyList<TelemetryStreamResponse> Frames() =>
    [
        new TelemetryStreamResponse
        {
            Actor = new ActorFrame
            {
                State = new ActorState { Locomotion = ActorLocomotionState.OnFoot },
                Vitals = new ActorVitals
                {
                    Health = new Gauge { Current = 100, Max = 100 },
                    Oxygen = new Gauge { Current = 100, Max = 100 },
                    Hunger = new Gauge { Current = 72, Max = 100 },
                    Thirst = new Gauge { Current = 61, Max = 100 },
                    BodyTemperature = new Gauge { Current = 36.5f, Max = 100 },
                    HeartRate = 68,
                    Pressure = 1
                },
                Environment = new ActorEnvironment
                {
                    ExternalTemperature = 21,
                    BreathableAtmosphere = true
                }
            }
        },
        new TelemetryStreamResponse
        {
            Actor = new ActorFrame
            {
                State = new ActorState { Locomotion = ActorLocomotionState.Eva },
                Vitals = new ActorVitals
                {
                    Health = new Gauge { Current = 87, Max = 100 },
                    Oxygen = new Gauge { Current = 54, Max = 100 },
                    Hunger = new Gauge { Current = 72, Max = 100 },
                    Thirst = new Gauge { Current = 61, Max = 100 },
                    BodyTemperature = new Gauge { Current = 34.8f, Max = 100 },
                    HeartRate = 94
                },
                Environment = new ActorEnvironment
                {
                    ExternalTemperature = -120,
                    BreathableAtmosphere = false
                }
            }
        },
        new TelemetryStreamResponse
        {
            Vehicle = new VehicleFrame
            {
                State = new VehicleState
                {
                    Name = "ANVL_C8R_Pisces_930568944773",
                    ClassName = "ANVL_C8R_Pisces",
                    Flight = new VehicleFlight
                    {
                        State = new VehicleFlightState { IsLanded = false },
                        Instruments = new VehicleFlightInstruments
                        {
                            Speed = 142,
                            Heading = 271,
                            Altitude = float.MaxValue,
                            RadarAltitude = 42,
                            HydrogenFuel = 0.83f,
                            QuantumFuel = 0.67f
                        }
                    },
                    Shields = new VehicleShields { Level = 0.96f },
                    MasterMode = new VehicleMasterModeState { Mode = VehicleMasterMode.Scm }
                }
            },
            Actor = new ActorFrame
            {
                State = new ActorState
                {
                    Locomotion = ActorLocomotionState.Seated,
                    CrewRole = ActorCrewRole.Pilot
                },
                Vitals = new ActorVitals
                {
                    Health = new Gauge { Current = 100, Max = 100 },
                    Oxygen = new Gauge { Current = 100, Max = 100 },
                    Hunger = new Gauge { Current = 72, Max = 100 },
                    Thirst = new Gauge { Current = 61, Max = 100 },
                    BodyTemperature = new Gauge { Current = 36.5f, Max = 100 },
                    HeartRate = 68
                },
                Environment = new ActorEnvironment { BreathableAtmosphere = true }
            }
        }
    ];
}
