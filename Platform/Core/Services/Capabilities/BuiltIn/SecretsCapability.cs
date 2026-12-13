using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Capabilities;
using GenHTTP.Lambda.Infrastructure;
using GenHTTP.Lambda.Services.Deployment;
using GenHTTP.Lambda.Services.Secrets;

namespace GenHTTP.Lambda.Services.Capabilities;

/// <summary>
/// The secrets of a lambda: API keys, passwords and tokens its owner enters
/// and it reads with <c>Secret.ReadAsync</c>, never shown again.
/// </summary>
public sealed class SecretsCapability(ISecretVault vault) : IStatefulCapability, ISwitchedOffBinding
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

    public CapabilityCompilation Compilation { get; } = new([], [], new CapabilityBinding("Secret", typeof(ILambdaSecrets)));

    /// <remarks>
    /// Environment variables of the same names in a project, whose values are
    /// never exported.
    /// </remarks>
    public CapabilityExport Export => BuiltInExports.Secrets;

    public bool EnabledByDefault => false;

    public string Guide(CapabilityGuideContext context)
        => "API keys, passwords and tokens: `await Secret.ReadAsync(\"STRIPE_KEY\")` returns the value or throws saying how to set it. "
         + "The owner enters the values in the editor; no value passes through an agent. See platform_guide, secrets.";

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

    public async ValueTask<CapabilityUsage> UsageAsync(DataScope scope, CancellationToken cancellation = default)
        => new(0, await vault.CountAsync(scope.LambdaId, scope.FeatureId, cancellation));

    #endregion

}
