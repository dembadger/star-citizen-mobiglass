using Grpc.Core;
using StarCitizenMobiGlass.Telemetry.Generated;

namespace StarCitizenMobiGlass.TelemetryHarness;

public sealed class SyntheticTelemetryService : GameTelemetryService.GameTelemetryServiceBase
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
                await responseStream.WriteAsync(frame);
                await Task.Delay(TimeSpan.FromMilliseconds(250), context.CancellationToken);
            }
            await Task.Delay(TimeSpan.FromSeconds(1), context.CancellationToken);
        }
    }
}
