using System.IO;
using System.IO.Compression;
using System.Text.Json;

namespace StarCitizenMobiGlass.App;

public sealed class TelemetryRecorder
{
    private readonly object _gate = new();
    private StreamWriter? _writer;
    public event Action<string>? Failed;

    public void Start(string path)
    {
        lock (_gate)
        {
            if (_writer != null) throw new InvalidOperationException("A capture is already open.");
            var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            try
            {
                _writer = new StreamWriter(new GZipStream(file, CompressionLevel.Fastest));
            }
            catch
            {
                file.Dispose();
                throw;
            }
        }
    }

    public void Frame(byte[] payload) => Write("frame", payload, null);
    public void Mark(string label) => Write("marker", null, label);

    private void Write(string kind, byte[]? payload, string? label)
    {
        lock (_gate)
        {
            if (_writer == null) return;
            try
            {
                _writer.WriteLine(JsonSerializer.Serialize(new { utc = DateTimeOffset.UtcNow, kind, payload, label }));
            }
            catch (IOException ex)
            {
                try { Stop(); } catch (IOException) { }
                Failed?.Invoke(ex.Message);
            }
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            var writer = _writer;
            _writer = null;
            writer?.Dispose();
        }
    }
}
