namespace FlipGuard.Core;

public static class FileNames
{
    private static readonly char[] Forbidden = ['<', '>', ':', '"', '/', '\\', '|', '?', '*'];

    /// <summary>A program name as part of a file name. Replaces everything Windows does not allow there.</summary>
    public static string Safe(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        string safe = new([.. name.Select(character => Forbidden.Contains(character) || char.IsControl(character) ? '_' : character)]);
        return safe.Length == 0 ? "game" : safe;
    }
}
