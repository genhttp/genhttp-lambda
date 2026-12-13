using System.Reflection;

namespace GenHTTP.Lambda.Infrastructure;

/// <summary>
/// The files a project exported from a lambda is made of, kept in the
/// assembly (<c>Resources/Export/</c>).
/// </summary>
/// <remarks>
/// Read by the packer, and by the platform's capabilities, which say which of
/// them a project needs to run what they give a lambda without the platform.
/// </remarks>
internal static class ExportTemplates
{

    /// <summary>
    /// The file of the given name - <c>LocalWorkspace.cs</c> - with its lines
    /// ending as they do in a repository.
    /// </summary>
    public static string Read(string file)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"GenHTTP.Lambda.Resources.Export.{file}.txt")
                        ?? throw new InvalidOperationException($"The export file '{file}' is missing from the assembly.");

        using var reader = new StreamReader(stream);

        return reader.ReadToEnd().ReplaceLineEndings("\n");
    }

}
