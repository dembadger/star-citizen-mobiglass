namespace StarCitizenMobiGlass.TelemetryHarness;

internal sealed class ParityScenario
{
    public const long StartingBalance = 25_000;
    public const int Earn = 1_500;
    public const int Spend = 400;

    public static IReadOnlyList<(string Label, string Body)> Events { get; } =
    [
        ("Join shard", """<Join PU> shard[SIM-PU-01] private-simulation-value 192.0.2.44"""),
        ("Location", """<RequestLocationInventory> Location[Stanton1_Lorville] private-simulation-value"""),
        ("Armistice", """<SHUDEvent_OnNotification> Added notification "Entering Armistice Zone" """),
        ("Downed", """<SHUDEvent_OnNotification> Added notification "Incapacitated" """),
        ("Recovered", """<SHUDEvent_OnNotification> Added notification "Medical Bed: The bed has restored" """),
        ("Quantum arrival", """<Quantum Drive Arrived> private-simulation-value"""),
        ("Leave shard", """<Channel Disconnected> private-simulation-value"""),
    ];

    private readonly string path;

    public ParityScenario(string path)
    {
        this.path = Path.GetFullPath(path);
        if (!string.Equals(Path.GetFileName(this.path), "Game.log", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Use a new test path ending in Game.log.", nameof(path));
        Directory.CreateDirectory(Path.GetDirectoryName(this.path)!);
        using var file = new FileStream(this.path, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite);
    }

    public void Append(string body) =>
        File.AppendAllText(path, $"<{DateTimeOffset.UtcNow:yyyy-MM-ddTHH:mm:ss.fff'Z'}> [Notice] {body}{Environment.NewLine}");

    public async Task PlayAsync(Action<int> changeBalance, CancellationToken token)
    {
        // Give the test client time to connect before sending the first live log line.
        await Task.Delay(TimeSpan.FromSeconds(3), token);
        for (int step = 0; step < Events.Count; step++)
        {
            Append(Events[step].Body);
            if (step == 2) changeBalance(Earn);
            if (step == 4) changeBalance(-Spend);
            await Task.Delay(TimeSpan.FromSeconds(2), token);
        }
    }
}
