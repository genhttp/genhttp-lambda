using GenHTTP.Lambda.Api.Databases;

using Microsoft.CodeAnalysis;

namespace GenHTTP.Lambda.Services.Deployment.Compilation;

/// <summary>
/// What the editor's questions about code are compiled with: the members,
/// imports and references a lambda's code would be compiled with as it is
/// deployed.
/// </summary>
/// <remarks>
/// Asked of the lambda the code is of (<c>ILambdaVersioning.SurfaceAsync</c>),
/// so the editor completes, colors and finds what the lambda may use - a
/// capability of the host's included where it may use it - and nothing that
/// would not compile.
/// </remarks>
public sealed class CodeSurface
{

    #region Get-/Setters

    /// <summary>
    /// What the code reaches of the platform's by name.
    /// </summary>
    internal IReadOnlyList<LambdaMember> Members { get; }

    /// <summary>
    /// What every file imports.
    /// </summary>
    internal IReadOnlyList<string> Imports { get; }

    /// <summary>
    /// What the code is compiled against.
    /// </summary>
    internal MetadataReference[] References { get; }

    /// <summary>
    /// What the lambda may use of the capabilities, which decides what of
    /// them is offered.
    /// </summary>
    internal CapabilityGate Gate { get; }

    #endregion

    #region Initialization

    private CodeSurface(IReadOnlyList<LambdaMember> members, IReadOnlyList<string> imports, MetadataReference[] references, CapabilityGate gate)
    {
        Members = members;
        Imports = imports;
        References = references;
        Gate = gate;
    }

    /// <summary>
    /// What code is compiled with that belongs to no lambda: one bound to its
    /// database this way that may use what the platform has of its own - its
    /// workspace, secrets and database - and nothing a host adds.
    /// </summary>
    public static CodeSurface Of(DatabaseBinding binding)
        => new(LambdaSurface.Of(binding), ModuleCatalog.ImportsFor(binding), ReferenceProvider.Resolve(binding, CapabilityGate.Nothing), CapabilityGate.Nothing);

    /// <summary>
    /// What the code of a lambda is compiled with, as its gate says.
    /// </summary>
    internal static CodeSurface Of(CapabilityGate gate, DatabaseBinding binding)
        => new(gate.Members, [.. ModuleCatalog.Imports, .. gate.Namespaces], ReferenceProvider.Resolve(binding, gate), gate);

    #endregion

}
