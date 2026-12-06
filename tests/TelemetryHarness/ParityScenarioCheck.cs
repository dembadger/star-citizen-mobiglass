using Grpc.Net.Client;
using StarCitizenMobiGlass.Telemetry.Generated;

namespace StarCitizenMobiGlass.TelemetryHarness;

internal static class ParityScenarioCheck
{
    public static async Task RunAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        string directory = Path.Combine(Path.GetTempPath(), $"TelemetryHarnessParity-{Guid.NewGuid():N}");
        string logPath = Path.Combine(directory, "Game.log");
        try
        {
            var parity = new ParityScenario(logPath);
            var wallet = new SyntheticWallet();
            int port = ServerHost.FindFreePort();
            await using var server = await ServerHost.StartAsync(port, wallet: wallet);
            using var channel = GrpcChannel.ForAddress($"http://127.0.0.1:{port}");
            var client = new GameTelemetryService.GameTelemetryServiceClient(channel);
            using var call = client.TelemetryStream(new TelemetryStreamRequest(), cancellationToken: timeout.Token);

            var expected = new Queue<long>([25_000, 26_500, 26_100]);
            var play = parity.PlayAsync(wallet.Change, timeout.Token);
            while (expected.Count > 0 && await call.ResponseStream.MoveNext(timeout.Token))
                if (call.ResponseStream.Current.Actor?.State?.UecBalance == expected.Peek()) expected.Dequeue();

            await play;
            var lines = File.ReadAllLines(logPath);
            if (expected.Count != 0 || lines.Length != ParityScenario.Events.Count ||
                !lines.Zip(ParityScenario.Events).All(pair => pair.First.EndsWith(pair.Second.Body, StringComparison.Ordinal)))
                throw new InvalidOperationException("The synthetic wallet or Game.log sequence did not match expectations.");

            try
            {
                _ = new ParityScenario(logPath);
                throw new InvalidOperationException("The simulator accepted an existing Game.log path.");
            }
            catch (IOException) { }

            Console.WriteLine("Simulator parity wallet sequence and isolated Game.log events passed.");
        }
        finally
        {
            if (File.Exists(logPath)) File.Delete(logPath);
            if (Directory.Exists(directory)) Directory.Delete(directory);
        }
    }
}