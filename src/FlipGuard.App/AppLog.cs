using System.Globalization;

namespace FlipGuard.App;

/// <summary>A small text log for problems that the UI cannot show. Keeps one previous file.</summary>
internal sealed class AppLog(string path)
{
    private const long LargestFile = 1024 * 1024;

    private readonly Lock _gate = new();
    private string? _last;

    public string FilePath { get; } = path;

    public void Write(string message)
    {
        lock (_gate)
        {
            // A sensor that fails on every tick should not fill the disk with the same line.
            if (message == _last)
            {
                return;
            }

            _last = message;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                if (File.Exists(FilePath) && new FileInfo(FilePath).Length > LargestFile)
                {
                    File.Move(FilePath, FilePath + ".old", overwrite: true);
                }

                File.AppendAllText(FilePath, string.Create(CultureInfo.InvariantCulture, $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}"));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Logging must never be the reason for a failure.
            }
        }
    }
}
