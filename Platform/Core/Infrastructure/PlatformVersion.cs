using System.Reflection;

namespace GenHTTP.Lambda.Infrastructure;

/// <summary>
/// The version of GenHTTP Lambda running, as <c>Directory.Build.props</c>
/// gave it to the build.
/// </summary>
/// <remarks>
/// Without the build metadata the SDK appends to it (the commit it was built
/// from): what the usage report and the MCP endpoints say is the release,
/// which is all a reader of either can do something with.
/// </remarks>
public static class PlatformVersion
{

    public static string Current { get; } = Read();

    private static string Read()
    {
        var assembly = typeof(PlatformVersion).Assembly;

        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                   ?? assembly.GetName().Version?.ToString()
                   ?? "0.0.0";

        var metadata = version.IndexOf('+');

        return metadata > 0 ? version[..metadata] : version;
    }

}
