using System.IO;
using System.Text;

namespace StarCitizenMobiGlass.App;

internal enum GameLogEvent { QuantumArrival }

internal sealed class GameLogReader(string path)
{
    public const string DefaultFolder = @"C:\Program Files\Roberts Space Industries\StarCitizen\LIVE";
    private readonly byte[] buffer = new byte[8192];
    private readonly byte[] anchor = new byte[32];
    private readonly byte[] line = new byte[8192];
    private int anchorLength;
    private int lineLength;
    private bool skipLine;
    private bool following;
    private long offset;

    public async Task RunAsync(Action<GameLogEvent> onEvent, CancellationToken token)
    {
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(500));
            do
            {
                ReadAvailable(onEvent);
            } while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    internal void ReadAvailable(Action<GameLogEvent> onEvent)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var end = stream.Length;
            if (!following)
            {
                // Start with fresh events. An existing partial line still belongs to history.
                offset = end;
                if (end > 0)
                {
                    stream.Position = end - 1;
                    skipLine = stream.ReadByte() != '\n';
                }
                RememberPosition(stream);
                following = true;
                return;
            }

            if (end < offset || !HasSamePrefix(stream))
            {
                offset = 0;
                anchorLength = 0;
                lineLength = 0;
                skipLine = false;
            }

            stream.Position = offset;
            var remaining = Math.Min(end - offset, 256 * 1024);
            while (remaining > 0)
            {
                var read = stream.Read(buffer, 0, (int)Math.Min(remaining, buffer.Length));
                if (read == 0) break;
                for (int i = 0; i < read; i++) ReadByte(buffer[i], onEvent);
                offset += read;
                remaining -= read;
            }
            RememberPosition(stream);
        }
        catch (IOException) { /* The game may be creating or replacing the log. Retry next poll. */ }
        catch (UnauthorizedAccessException) { /* Keep local telemetry usable when the log is inaccessible. */ }
    }

    private void ReadByte(byte value, Action<GameLogEvent> onEvent)
    {
        if (value == '\n')
        {
            if (!skipLine && Encoding.UTF8.GetString(line, 0, lineLength)
                    .Contains("<Quantum Drive Arrived", StringComparison.Ordinal))
                onEvent(GameLogEvent.QuantumArrival);
            skipLine = false;
            lineLength = 0;
        }
        else if (!skipLine)
        {
            if (lineLength == line.Length) skipLine = true;
            else line[lineLength++] = value;
        }
    }

    private bool HasSamePrefix(FileStream stream)
    {
        Span<byte> current = stackalloc byte[32];
        stream.Position = offset - anchorLength;
        return stream.ReadAtLeast(current[..anchorLength], anchorLength, throwIfEndOfStream: false) == anchorLength
            && current[..anchorLength].SequenceEqual(anchor.AsSpan(0, anchorLength));
    }

    private void RememberPosition(FileStream stream)
    {
        anchorLength = (int)Math.Min(offset, anchor.Length);
        stream.Position = offset - anchorLength;
        anchorLength = stream.ReadAtLeast(anchor.AsSpan(0, anchorLength), anchorLength, throwIfEndOfStream: false);
    }
}
