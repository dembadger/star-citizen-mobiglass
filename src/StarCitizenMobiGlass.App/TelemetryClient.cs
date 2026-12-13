using FleetLink.Telemetry;
using AnnunciatorState = FleetLink.Core.Wire.VehicleAnnunciator.Types.AnnunciatorState;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Google.Protobuf;
using Grpc.Core;
using Grpc.Net.Client;
using FleetLink.Core.Wire;

namespace StarCitizenMobiGlass.App;

public sealed class TelemetryClient : IDisposable
{
    // Capture each decompressed protobuf payload before the shared decoder parses it.
    private static readonly Method<TelemetryStreamRequest, byte[]> RawStream = new(
        MethodType.ServerStreaming, GameTelemetryService.Descriptor.FullName, "TelemetryStream",
        Marshallers.Create<TelemetryStreamRequest>(request => request.ToByteArray(), bytes => TelemetryStreamRequest.Parser.ParseFrom(bytes)),
        Marshallers.Create<byte[]>(bytes => bytes, bytes => bytes));

    public event Action<byte[]>? FrameReceived;
    private readonly object _frameGate = new();
    private readonly List<ChannelWriter<ReadOnlyMemory<byte>>> _frameSubscribers = [];
    private byte[]? _latestFrame;
    private long _latestFrameTick;

    private readonly string _address;
    private readonly GrpcChannel _channel;
    private readonly GameTelemetryService.GameTelemetryServiceClient _client;

    public event Action<string>? StatusChanged;
    public event Action<TelemetrySnapshot>? SnapshotReceived;

    public TelemetryClient(string address = "http://127.0.0.1:2942")
    {
        AppContext.SetSwitch("System.Net.Http.SocketsHttpHandler.Http2UnencryptedSupport", true);
        _address = address;
        _channel = GrpcChannel.ForAddress(address);
        _client = new GameTelemetryService.GameTelemetryServiceClient(_channel);
    }

    public async Task<IReadOnlyList<TriggerableAction>> ListActionsAsync(CancellationToken token)
    {
        using var call = _client.ListTriggerableActionsAsync(new ListTriggerableActionsRequest(),
            deadline: DateTime.UtcNow.AddSeconds(5), cancellationToken: token);
        var response = await call.ResponseAsync;
        return response.Actions.OrderBy(action => action.Category).ThenBy(action => action.ActionName).ToArray();
    }

    public async IAsyncEnumerable<ReadOnlyMemory<byte>> WatchRawFramesAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var frames = Channel.CreateBounded<ReadOnlyMemory<byte>>(new BoundedChannelOptions(64)
        {
            SingleReader = true,
            FullMode = BoundedChannelFullMode.DropOldest
        });
        lock (_frameGate)
        {
            if (_latestFrame is not null && Environment.TickCount64 - _latestFrameTick < 3_000)
                frames.Writer.TryWrite(_latestFrame);
            _frameSubscribers.Add(frames.Writer);
        }
        try
        {
            await foreach (var frame in frames.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
                yield return frame;
        }
        finally
        {
            lock (_frameGate) _frameSubscribers.Remove(frames.Writer);
        }
    }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var delay = TimeSpan.FromSeconds(2);
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                StatusChanged?.Invoke($"Connecting to telemetry at {new Uri(_address).Authority}…");
                using var call = _channel.CreateCallInvoker().AsyncServerStreamingCall(RawStream, null,
                    new CallOptions(cancellationToken: cancellationToken), new TelemetryStreamRequest());
                StatusChanged?.Invoke("Connected · waiting for game data");
                delay = TimeSpan.FromSeconds(2);

                var receivedData = false;
                await foreach (var message in call.ResponseStream.ReadAllAsync(cancellationToken))
                {
                    if (!receivedData)
                    {
                        receivedData = true;
                        StatusChanged?.Invoke("Streaming telemetry");
                    }

                    lock (_frameGate)
                    {
                        _latestFrame = message;
                        _latestFrameTick = Environment.TickCount64;
                        foreach (var subscriber in _frameSubscribers) subscriber.TryWrite(message);
                    }
                    FrameReceived?.Invoke(message);
                    SnapshotReceived?.Invoke(TelemetrySnapshot.From(TelemetryDecoder.Decode(message)));
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (RpcException ex) when (ex.StatusCode == StatusCode.Cancelled && cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                lock (_frameGate) _latestFrame = null;
                StatusChanged?.Invoke($"Telemetry unavailable · retrying ({ex.GetType().Name})");
                await Task.Delay(delay, cancellationToken).ContinueWith(_ => { }, TaskScheduler.Default);
                delay = TimeSpan.FromSeconds(Math.Min(delay.TotalSeconds * 2, 15));
            }
            finally
            {
                lock (_frameGate) _latestFrame = null;
            }
        }

        StatusChanged?.Invoke("Telemetry stopped");
    }

    public void Dispose() => _channel.Dispose();
}

public sealed record TelemetrySnapshot(
    string PlayerMode,
    string Health,
    string Oxygen,
    string Hunger,
    string Thirst,
    string BodyTemperature,
    string HeartRate,
    string Environment,
    string ShipName,
    string ShipClass,
    string Speed,
    string Heading,
    string Altitude,
    string RadarAltitude,
    string QuantumFuel,
    string HydrogenFuel,
    string Shields,
    string MasterMode,
    string ExternalTemperature = "—",
    string LandingGear = "—",
    string VerticalSpeed = "—",
    float? HungerPercent = null,
    float? ThirstPercent = null,
    float? OxygenPercent = null,
    bool? Breathable = null,
    string Manufacturer = "",
    float? ShieldPercent = null,
    string SubsystemPower = "—",
    AnnunciatorState Wpn = AnnunciatorState.Unspecified,
    AnnunciatorState Thr = AnnunciatorState.Unspecified,
    bool? WeaponsOn = null, bool? EnginesOn = null, bool? GeneratorsOn = null, bool? EmittersOn = null)
{
    public bool HasGameplayData { get; init; }
    public float? HealthPercent { get; init; }
    public float? BodyTemperatureC { get; init; }
    public float? HeartRateBpm { get; init; }
    public float? ExternalTemperatureC { get; init; }
    public float? AmbientRadiationRate { get; init; }
    public float? Pressure { get; init; }
    public float? Gravity { get; init; }
    public int? IntoxicationLevel { get; init; }

    public float? VitalPercent(string binding) => binding switch
    {
        "player.health" => HealthPercent,
        "player.oxygen" => OxygenPercent,
        "player.hunger" => HungerPercent,
        "player.thirst" => ThirstPercent,
        "environment.externalTemperature" when ExternalTemperatureC is float c => Math.Clamp((c + 100) / 2, 0, 100),
        "player.bodyTemperature" => ScaleDial(BodyTemperatureC, 25, 45),
        "player.heartRate" => ScaleDial(HeartRateBpm, 0, 200),
        "player.intoxication" => ScaleDial(IntoxicationLevel, 0, 5),
        "environment.radiation" => ScaleDial(AmbientRadiationRate, 0, 1),
        "environment.pressure" => ScaleDial(Pressure, 0, 2),
        "environment.gravity" => ScaleDial(Gravity, 0, 2),
        _ => null,
    };

    private static float? ScaleDial(float? reading, float minimum, float maximum) =>
        reading is float value && float.IsFinite(value) ? Math.Clamp((value - minimum) / (maximum - minimum) * 100, 0, 100) : null;

    public string DisplayShipName => ShipCatalog.Find(ShipClass)?.Name ?? ShipName;

    public string ViewState
    {
        get
        {
            if (PlayerMode.Contains("EVA", StringComparison.OrdinalIgnoreCase)) return "eva";
            if ((PlayerMode.Equals("OnFoot", StringComparison.OrdinalIgnoreCase) || PlayerMode.Contains("ON_FOOT", StringComparison.OrdinalIgnoreCase))) return "on-foot";
            if (ShipCatalog.Find(ShipClass)?.Kind == "ground") return "ground";
            if (ShipName != "No ship detected") return "ship";
            return "on-foot";
        }
    }

    public string GetValue(string binding) => binding switch
    {
        "player.mode" => PlayerMode,
        "player.health" => Health,
        "player.oxygen" => Oxygen,
        "player.hunger" => Hunger,
        "player.thirst" => Thirst,
        "player.bodyTemperature" => BodyTemperature,
        "player.heartRate" => HeartRate,
        "player.intoxication" => IntoxicationLevel is int level ? $"{level}" : "—",
        "environment.radiation" => ReadingText(AmbientRadiationRate),
        "environment.pressure" => ReadingText(Pressure),
        "environment.gravity" => ReadingText(Gravity),
        "environment.externalTemperature" => ExternalTemperature,
        "environment.atmosphere" => Environment,
        "ship.name" => DisplayShipName,
        "ship.class" => ShipClass,
        "ship.shieldLayout" => ShipCatalog.Find(ShipClass)?.ResolvedShieldLayout ?? "unknown",
        "ship.gear" => LandingGear,
        "ship.verticalSpeed" => VerticalSpeed,
        "ship.speed" => Speed,
        "ship.heading" => Heading,
        "ship.altitude" => Altitude,
        "ship.radarAltitude" => RadarAltitude,
        "ship.quantumFuel" => QuantumFuel,
        "ship.hydrogenFuel" => HydrogenFuel,
        "ship.wpn" => Lamp(Wpn),
        "ship.thr" => Lamp(Thr),
        "ship.power.weapons" => SwitchText(WeaponsOn),
        "ship.power.engines" => SwitchText(EnginesOn),
        "ship.power.generators" => SwitchText(GeneratorsOn),
        "ship.power.emitters" => SwitchText(EmittersOn),
        "ship.shields" => Shields,
        "ship.masterMode" => MasterMode,
        _ => "—"
    };

    public static TelemetrySnapshot From(TelemetryStreamResponse message)
    {
        var actor = message.Actor;
        var vitals = actor?.Vitals;
        var actorState = actor?.State;
        var environment = actor?.Environment;
        var vehicle = message.Vehicle?.State;
        var flightState = vehicle?.Flight?.State;
        var instruments = vehicle?.Flight?.Instruments;
        float? shield = vehicle?.Shields?.Level;
        if (shield is not (>= 0 and <= 100)) shield = null;

        return new TelemetrySnapshot(
            actorState?.Locomotion.ToString() ?? "—",
            GaugeText(vitals?.Health),
            GaugeText(vitals?.Oxygen),
            GaugeText(vitals?.Hunger),
            GaugeText(vitals?.Thirst),
            vitals?.BodyTemperature?.Current is float bodyTemp && float.IsFinite(bodyTemp) ? $"{bodyTemp:0.#} °C" : "—",
            vitals?.HasHeartRate == true && float.IsFinite(vitals.HeartRate) ? $"{vitals.HeartRate:0} bpm" : "—",
            environment is null ? "—" : environment.BreathableAtmosphere ? "BREATHABLE" : "NOT BREATHABLE",
            vehicle?.Name ?? "No ship detected",
            vehicle?.ClassName ?? "—",
            instruments is null ? "—" : $"{instruments.Speed:0.#} m/s",
            instruments is null || !instruments.HasHeading ? "—" : $"{instruments.Heading:0}°",
            AltitudeText(instruments is not null && instruments.HasAltitude ? instruments.Altitude : null),
            AltitudeText(instruments is not null && instruments.HasRadarAltitude ? instruments.RadarAltitude : null),
            instruments is null || !instruments.HasQuantumFuel ? "—" : $"{instruments.QuantumFuel:0.#}%",
            instruments?.HasHydrogenFuel == true && instruments.HydrogenFuel is >= 0 and <= 1
                ? $"{instruments.HydrogenFuel * 100:0}%" : "—",
            shield.HasValue ? $"{shield:0.#}%" : "—",
            (vehicle?.MasterMode?.Mode ?? LegacyMasterMode(vehicle?.Annunciators)) switch
            {
                VehicleMasterMode.Scm => "SCM",
                VehicleMasterMode.Navigation => "NAV",
                VehicleMasterMode.Stealth => "STEALTH",
                _ => "—"
            },
            environment?.HasExternalTemperature == true && float.IsFinite(environment.ExternalTemperature)
                ? $"{environment.ExternalTemperature:0.#} °C" : "—",
            flightState?.HasGear == true ? flightState.Gear.ToString().ToUpperInvariant() : "—",
            instruments?.HasVerticalSpeedIndicator == true && float.IsFinite(instruments.VerticalSpeedIndicator)
                ? $"{instruments.VerticalSpeedIndicator:0.#} m/s" : "—",
            GaugePercent(vitals?.Hunger), GaugePercent(vitals?.Thirst), GaugePercent(vitals?.Oxygen),
            environment?.BreathableAtmosphere, vehicle?.Manufacturer ?? "", shield, DescribePower(vehicle?.Power),
            vehicle?.Annunciators?.Wpn ?? AnnunciatorState.Unspecified,
            vehicle?.Annunciators?.Thr ?? AnnunciatorState.Unspecified,
            vehicle?.Power?.Weapons, vehicle?.Power?.Engines, vehicle?.Power?.ShieldGenerators, vehicle?.Power?.ShieldEmitters)
        {
            HealthPercent = GaugePercent(vitals?.Health),
            BodyTemperatureC = PresentReading(vitals?.BodyTemperature is not null, vitals?.BodyTemperature?.Current),
            HeartRateBpm = PresentReading(vitals?.HasHeartRate == true, vitals?.HeartRate),
            AmbientRadiationRate = PresentReading(environment?.HasAmbientRadiationRate == true, environment?.AmbientRadiationRate),
            Pressure = PresentReading(vitals?.HasPressure == true, vitals?.Pressure),
            Gravity = PresentReading(vitals?.HasGravity == true, vitals?.Gravity),
            IntoxicationLevel = vitals?.HasIntoxicationLevel == true ? vitals.IntoxicationLevel : null,
            ExternalTemperatureC = environment?.HasExternalTemperature == true && float.IsFinite(environment.ExternalTemperature)
                ? environment.ExternalTemperature : null,
            HasGameplayData = actorState != null || vitals != null || vehicle != null
        };
    }

    // Older LIVE captures used annunciator tag 6 for SCM/NAV. Prefer the dedicated field when sent.
    private static VehicleMasterMode LegacyMasterMode(VehicleAnnunciator? annunciators) =>
        annunciators is null ? VehicleMasterMode.Unspecified : (VehicleMasterMode)(int)annunciators.Qdrv;

    private static string Lamp(AnnunciatorState state) => state switch
    {
        AnnunciatorState.Nominal => "NOMINAL",
        AnnunciatorState.Off => "OFF",
        AnnunciatorState.MinorOn => "MINOR",
        AnnunciatorState.MinorFlashing => "MINOR FLASH",
        AnnunciatorState.MajorOn => "MAJOR",
        AnnunciatorState.MajorFlashing => "MAJOR FLASH",
        _ => "—"
    };

    private static string SwitchText(bool? value) => value switch { true => "ON", false => "OFF", null => "—" };

    private static string DescribePower(VehiclePowerState? power)
    {
        if (power is null) return "—";
        static string State(bool on) => on ? "ON" : "OFF";
        return $"Weapons {State(power.Weapons)} · Engines {State(power.Engines)}\n" +
               $"Shield generators {State(power.ShieldGenerators)} · Emitters {State(power.ShieldEmitters)}";
    }

    private static float? PresentReading(bool present, float? value) =>
        present && value is float reading && float.IsFinite(reading) ? reading : null;

    private static string ReadingText(float? value) => value is float reading ? $"{reading:G4}" : "—";

    private static string GaugeText(Gauge? gauge) => GaugePercent(gauge) is float value ? $"{value:0}%" : "—";

    private static float? GaugePercent(Gauge? gauge)
    {
        if (gauge is null) return null;
        var value = gauge.Max > 0 ? gauge.Current / gauge.Max * 100 : gauge.Current;
        return float.IsFinite(value) && value is >= 0 and <= 100 ? value : null;
    }

    private static string AltitudeText(float? value)
    {
        if (!value.HasValue || !float.IsFinite(value.Value) || value.Value is < -10_000_000f or > 10_000_000f)
            return "—";
        return $"{value.Value:0.#} m";
    }
}
