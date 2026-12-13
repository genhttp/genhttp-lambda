using System.Reflection;

namespace GenHTTP.Lambda.Services.Capabilities;

/// <summary>
/// The assemblies of the framework and the integrations the platform's own
/// capabilities hand a lambda, by name.
/// </summary>
internal static class BuiltInAssemblies
{

    /// <summary>
    /// The assemblies of these names, as far as the process has them: one
    /// that is named but was not shipped is handed to nobody.
    /// </summary>
    public static IEnumerable<Assembly> Load(IEnumerable<string> names)
    {
        foreach (var name in names)
        {
            Assembly? loaded;

            try
            {
                loaded = Assembly.Load(new AssemblyName(name));
            }
            catch (Exception e) when (e is FileNotFoundException or FileLoadException or BadImageFormatException)
            {
                loaded = null;
            }

            if (loaded != null)
            {
                yield return loaded;
            }
        }
    }

}
