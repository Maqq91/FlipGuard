using System.Net.Http.Headers;
using System.Security.Cryptography;
using FlipGuard.Core.Presentation;

namespace FlipGuard.Windows.Capture;

/// <summary>
/// Owns the PresentMon executable on disk. FlipGuard runs elevated, so the file is verified before every start and stays
/// locked against changes while it runs; otherwise any program of the user could swap it and gain administrator rights.
/// </summary>
public sealed class PresentMonBinary(string folder, PresentMonRelease release)
{
    public PresentMonBinary(string folder)
        : this(folder, PresentMonRelease.Pinned)
    {
    }

    public PresentMonRelease Release { get; } = release;

    public string FilePath { get; } = Path.Combine(folder, release.FileName);

    public bool Exists => File.Exists(FilePath);

    /// <summary>
    /// Opens the file without write sharing and checks its hash. Keep the stream open for as long as the program runs.
    /// Returns null when the file is not the pinned release.
    /// </summary>
    public FileStream? TryOpenVerified()
    {
        var stream = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        bool isPinned = false;
        try
        {
            isPinned = stream.Length == Release.SizeInBytes && Convert.ToHexStringLower(SHA256.HashData(stream)) == Release.Sha256;
            return isPinned ? stream : null;
        }
        finally
        {
            if (!isPinned)
            {
                stream.Dispose();
            }
        }
    }

    public async Task DownloadAsync(HttpClient client, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        string temporary = FilePath + ".download";
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, Release.DownloadUri);
            request.Headers.UserAgent.Add(new ProductInfoHeaderValue("FlipGuard", typeof(PresentMonBinary).Assembly.GetName().Version!.ToString(3)));
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
            await using (var target = new FileStream(temporary, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            {
                await CopyExactlyAsync(source, target, Release.SizeInBytes, cancellationToken).ConfigureAwait(false);
                target.Position = 0;
                byte[] hash = await SHA256.HashDataAsync(target, cancellationToken).ConfigureAwait(false);
                if (Convert.ToHexStringLower(hash) != Release.Sha256)
                {
                    throw new InvalidDataException("The downloaded file has a different SHA-256 than the official release.");
                }
            }

            File.Move(temporary, FilePath, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private static async Task CopyExactlyAsync(Stream source, Stream target, long expected, CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[81920];
        long total = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            total += read;
            if (total > expected)
            {
                break;
            }

            await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }

        if (total != expected)
        {
            throw new InvalidDataException("The downloaded file has a different size than the official release.");
        }
    }
}
