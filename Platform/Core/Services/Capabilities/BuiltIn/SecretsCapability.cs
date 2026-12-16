using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Api.Secrets;
using GenHTTP.Lambda.Capabilities;
using GenHTTP.Lambda.Infrastructure;
using GenHTTP.Lambda.Services.Deployment;
using GenHTTP.Lambda.Services.Secrets;

namespace GenHTTP.Lambda.Services.Capabilities;

/// <summary>
/// The secrets of a lambda: API keys, passwords and tokens its owner enters
/// and it reads with <c>Secret.ReadAsync</c>, never shown again.
/// </summary>
public sealed class SecretsCapability(ISecretVault vault, ISecretProvider provider) : IStatefulCapability, ISwitchedOffBinding
{

    #region Description

    public string Id => CapabilityIds.Secrets;

    public CapabilityInfo Info { get; } = new(
        "Secrets",
        "API keys, passwords and tokens the owner enters and the lambda reads with Secret.ReadAsync - never shown again.",
        "Keys and passwords",
        "Your app uses keys and passwords you enter - for a payment or a mail service, say - which nobody sees again.",
        BuiltIn: true,
        Defaults: BuiltInRules.Everywhere
    );

    public CapabilityCompilation Compilation { get; } = new([], [], CapabilitySurface.Contract, new CapabilityBinding("Secret", typeof(ILambdaSecrets)));

    /// <remarks>
    /// Environment variables of the same names in a project, whose values are
    /// never exported.
    /// </remarks>
    public CapabilityExport Export => BuiltInExports.Secrets;

    public bool EnabledByDefault => false;

    public string Guide(CapabilityGuideContext context) => $$"""
        API keys, passwords, tokens. Data like the workspace; a feature has a copy, which set_secret with feature changes.

        - Off until enable_capability 'secrets'. Secret.ReadAsync("STRIPE_KEY") returns the value or throws saying how to set it; Secret.ExistsAsync("STRIPE_KEY") checks. Read it where it is used, not into a static, so a change applies without a deploy.
        - Write Secret.ReadAsync("NAME"), switch secrets on, and tell the user which names to enter in the editor (Secrets; Keys and passwords in the simple view) and where to get the values: no value passes through you, and never ask for one. list_secrets names the missing ones. A value the user hands you anyway goes to set_secret - where you are the installation's own agent, it is refused: tell them where to enter it.
        - Never put a value in code, resources, the workspace, a log line, a specification or a change, nor return, print or repeat it. Nothing shows one again.
        - Names: letters, digits and underscores, no leading digit, case sensitive. Up to {{SecretVault.MaxSecrets}}, {{SecretVault.MaxValue / 1024}} KB each. An export reads each from the environment variable of its name.{{BuiltInGuides.Added(provider, context)}}
        """;

    #endregion

    #region Binding

    public object? Bind(DataScope scope) => vault.Bind(scope.LambdaId, scope.FeatureId);

    /// <remarks>
    /// Bound as when it is on: the vault answers whether a secret exists with
    /// false while secrets are off, so code that works with and without a
    /// value works in either case, and refuses a read with what to do.
    /// </remarks>
    public object SwitchedOff(DataScope scope, string reason) => Bind(scope)!;

    #endregion

    #region Data

    /// <remarks>
    /// Nothing to prepare: there are none until the owner enters one.
    /// </remarks>
    public ValueTask ActivateAsync(DataScope scope, CancellationToken cancellation = default) => ValueTask.CompletedTask;

    public ValueTask DeactivateAsync(long lambdaId, CancellationToken cancellation = default) => vault.ClearAsync(lambdaId, cancellation);

    public ValueTask CopyAsync(DataScope source, DataScope target, CancellationToken cancellation = default)
        => vault.CopyAsync(source.LambdaId, BuiltInScopes.CopyTarget(source, target), cancellation);

    public ValueTask DeleteScopeAsync(DataScope scope, CancellationToken cancellation = default)
        => vault.RemoveCopyAsync(scope.LambdaId, BuiltInScopes.Copy(scope), cancellation);

    public ValueTask DeleteAllAsync(long lambdaId, CancellationToken cancellation = default) => vault.ClearAsync(lambdaId, cancellation);

    /// <remarks>
    /// Counted, not measured: a secret takes no room of the lambda's data.
    /// </remarks>
    public async ValueTask<CapabilityUsage> UsageAsync(DataScope scope, CancellationToken cancellation = default)
        => new(0, await vault.CountAsync(scope.LambdaId, scope.FeatureId, cancellation), MaxItems: SecretVault.MaxSecrets);

    #endregion

}
