using System.Reflection;

namespace FlipGuard.App;

internal static class AppVersion
{
    private static readonly Assembly App = typeof(AppVersion).Assembly;

    public static string Short { get; } = App.GetName().Version!.ToString(3);

    /// <summary>Where this build comes from. Set by the release workflow, null for builds made at home.</summary>
    public static Uri? ProjectPage { get; } = App.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Where(data => data.Key == "ProjectPage" && Uri.IsWellFormedUriString(data.Value, UriKind.Absolute))
        .Select(data => new Uri(data.Value!))
        .FirstOrDefault(page => page.Scheme == Uri.UriSchemeHttps);
}
