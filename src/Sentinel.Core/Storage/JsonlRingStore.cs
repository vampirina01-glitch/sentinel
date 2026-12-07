using System.Text;
using System.Text.Json;

namespace Sentinel.Core.Storage;

/// <summary>
/// Journal JSONL borné : rotation par taille, écriture directe (WriteThrough)
/// et flush physique à chaque ligne pour survivre à une coupure brutale.
/// </summary>
public sealed class JsonlRingStore : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly string _directory;
    private readonly string _baseName;
    private readonly long _maxBytes;
    private readonly int _maxFiles;
    private readonly object _sync = new();

    private FileStream? _stream;
    private StreamWriter? _writer;
    private long _written;

    public JsonlRingStore(string directory, string baseName, long maxBytes, int maxFiles)
    {
        _directory = directory;
        _baseName = baseName;
        _maxBytes = maxBytes;
        _maxFiles = Math.Max(1, maxFiles);
        Directory.CreateDirectory(directory);
    }

    public string CurrentPath => Path.Combine(_directory, _baseName + ".jsonl");

    private string PathFor(int index) =>
        index == 0 ? CurrentPath : Path.Combine(_directory, $"{_baseName}.{index}.jsonl");

    public void Append<T>(T value)
    {
        string line = JsonSerializer.Serialize(value, JsonOptions);
        int bytes = Encoding.UTF8.GetByteCount(line) + Environment.NewLine.Length;

        lock (_sync)
        {
            EnsureOpen();
            _writer!.WriteLine(line);
            _writer.Flush();
            _stream!.Flush(true);

            _written += bytes;
            if (_written >= _maxBytes)
                Rotate();
        }
    }

    private void EnsureOpen()
    {
        if (_stream is not null)
            return;

        _stream = new FileStream(
            CurrentPath,
            FileMode.Append,
            FileAccess.Write,
            FileShare.Read,
            bufferSize: 4096,
            FileOptions.WriteThrough | FileOptions.SequentialScan);
        _writer = new StreamWriter(_stream, new UTF8Encoding(false)) { AutoFlush = false };
        _written = _stream.Length;
    }

    private void Rotate()
    {
        Close();

        for (int i = _maxFiles - 1; i >= 1; i--)
        {
            string source = PathFor(i - 1);
            string destination = PathFor(i);

            if (File.Exists(destination))
                File.Delete(destination);
            if (File.Exists(source))
                File.Move(source, destination);
        }

        EnsureOpen();
    }

    private void Close()
    {
        _writer?.Dispose();
        _writer = null;
        _stream = null;
        _written = 0;
    }

    public void Dispose()
    {
        lock (_sync)
            Close();
    }
}
