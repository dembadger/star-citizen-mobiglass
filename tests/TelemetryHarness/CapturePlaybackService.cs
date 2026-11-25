using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;
using Grpc.Core;
using StarCitizenMobiGlass.Telemetry.Generated;

namespace StarCitizenMobiGlass.TelemetryHarness;

internal sealed record CapturePlayback(string Path);

internal sealed class CapturePlaybackService(CapturePlayback capture) : GameTelemetryService.GameTelemetryServiceBase
{
    public override async Task TelemetryStream(TelemetryStreamRequest request,
        IServerStreamWriter<TelemetryStreamResponse> response, ServerCallContext context)
    {
        using var file = File.OpenRead(capture.Path);
        using var gzip = new GZipStream(file, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip);
        var token = context.CancellationToken;
        DateTimeOffset? first = null;
        var clock = new Stopwatch();
        while (await reader.ReadLineAsync(token) is string line)
        {
            using var record = JsonDocument.Parse(line);
            var entry = record.RootElement;
            if (entry.GetProperty("kind").GetString() != "frame") continue;
            var utc = entry.GetProperty("utc").GetDateTimeOffset();
            if (first == null)
            {
                first = utc;
                clock.Start();
            }
            var delay = utc - first.Value - clock.Elapsed;
            if (delay > TimeSpan.Zero) await Task.Delay(delay, token);
            var frame = TelemetryStreamResponse.Parser.ParseFrom(entry.GetProperty("payload").GetBytesFromBase64());
            await response.WriteAsync(frame, token);
        }
    }
}
