using System.Globalization;
using System.Text;
using FlipGuard.App.Localization;
using FlipGuard.Core;
using FlipGuard.Core.Sessions;

namespace FlipGuard.App.Logs;

/// <summary>
/// Keeps a folder that people can read: a text file for every game and one table with all of them. Everything is made from
/// the stored sessions, so files that were deleted, locked or written in another language are simply made again.
/// </summary>
internal sealed class GameLog(SessionStore sessions, string folder)
{
    public const string TableName = "All games.csv";

    /// <summary>With the mark at the start, Excel and old versions of Notepad recognise UTF-8.</summary>
    private static readonly UTF8Encoding Encoding = new(encoderShouldEmitUTF8Identifier: true);

    private readonly Lock _gate = new();

    public string Folder { get; } = folder;

    /// <summary>The file of one game, or the folder when there is none.</summary>
    public string PathOf(SessionRecord? session)
    {
        Directory.CreateDirectory(Folder);
        string? path = session is null ? null : Path.Combine(Folder, sessions.NameOf(session) + ".txt");
        return File.Exists(path) ? path : Folder;
    }

    /// <summary>Brings every file up to date. Files that already have the right content are not touched.</summary>
    /// <exception cref="IOException">A file is open in another program, usually the table in Excel. The others are written.</exception>
    public void Update(Texts text, CultureInfo? regional = null)
    {
        lock (_gate)
        {
            Directory.CreateDirectory(Folder);
            var all = sessions.Load();
            Exception? problem = null;
            foreach (var session in all)
            {
                problem = Write(sessions.NameOf(session) + ".txt", GameReport.Build(session, text)) ?? problem;
            }

            problem = Write(TableName, GameTable.Build(all, text, regional ?? CultureInfo.CurrentCulture)) ?? problem;
            if (problem is not null)
            {
                throw new IOException(problem.Message, problem);
            }
        }
    }

    private Exception? Write(string name, string content)
    {
        string path = Path.Combine(Folder, name);
        try
        {
            if (!File.Exists(path) || File.ReadAllText(path, Encoding) != content)
            {
                File.WriteAllText(path, content, Encoding);
            }

            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return exception;
        }
    }
}
