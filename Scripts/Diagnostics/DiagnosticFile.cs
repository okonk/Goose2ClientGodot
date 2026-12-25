using System;
using System.IO;
using System.Threading.Tasks;

namespace Goose2Client.Diagnostics;

public sealed class DiagnosticFile
{
    private readonly string _path;
    private readonly long _maxBytes;
    private readonly object _gate = new();
    private Task _tail = Task.CompletedTask;

    public DiagnosticFile(string path, long maxBytes)
    {
        _path = path;
        _maxBytes = maxBytes;
    }

    public string PreviousPath => _path + ".old";

    public void Write(string text)
    {
        string line = $"{DateTimeOffset.UtcNow:O} {text}{Environment.NewLine}";
        lock (_gate)
            _tail = _tail.ContinueWith(_ => Append(line), TaskScheduler.Default);
    }

    public void Flush(TimeSpan timeout)
    {
        Task tail;
        lock (_gate)
            tail = _tail;
        tail.Wait(timeout);
    }

    private void Append(string line)
    {
        try
        {
            var file = new FileInfo(_path);
            if (file.Exists && file.Length >= _maxBytes)
                File.Move(_path, PreviousPath, overwrite: true);
            File.AppendAllText(_path, line);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}
