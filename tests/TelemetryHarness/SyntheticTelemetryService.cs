using Grpc.Core;
using StarCitizenMobiGlass.Telemetry.Generated;

namespace StarCitizenMobiGlass.TelemetryHarness;

public sealed class SyntheticWallet
{
    private long balance = ParityScenario.StartingBalance;
    public long Balance => Interlocked.Read(ref balance);
    public void Change(int amount) => Interlocked.Add(ref balance, amount);
}

public sealed class SyntheticTelemetryService(SyntheticWallet wallet) : GameTelemetryService.GameTelemetryServiceBase
{
    public override Task<ListTriggerableActionsResponse> ListTriggerableActions(
        ListTriggerableActionsRequest request, ServerCallContext context)
    {
        var response = new ListTriggerableActionsResponse();
        response.Actions.Add(new TriggerableAction { ActionName = "test_action", Category = "synthetic", Holdable = true });
        return Task.FromResult(response);
    }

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
                var snapshot = frame.Clone();
                snapshot.Actor.State.UecBalance = wallet.Balance;
                await responseStream.WriteAsync(snapshot);
                await Task.Delay(TimeSpan.FromMilliseconds(250), context.CancellationToken);
            }
            await Task.Delay(TimeSpan.FromSeconds(1), context.CancellationToken);
        }
    }
}
