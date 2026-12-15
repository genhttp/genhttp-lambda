using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Capabilities;
using GenHTTP.Lambda.Infrastructure;

namespace GenHTTP.Lambda.Services.Secrets;

/// <summary>
/// The secrets as a running lambda reads them: <c>Secret</c> in its code.
/// </summary>
/// <remarks>
/// Reads through the vault on every call, so a secret changed in the editor
/// is what the next request reads, and no value is kept in the lambda. The
/// plain calls are the awaited ones through <see cref="Synchronous"/>, which
/// waits for nothing where the secrets integration answers at once.
///
/// Exists answers false while secrets are switched off rather than throwing,
/// so code that works with and without a value works in either case; Read
/// throws with what to do, which is what the log then says.
/// </remarks>
internal sealed class LambdaSecrets(SecretVault vault, DataScope scope) : ILambdaSecrets, ISeverable
{
    private SecretVault? _vault = vault;

    #region Functionality

    public async ValueTask<string> ReadAsync(string name, CancellationToken cancellation = default)
        => (await Vault().ReadAsync(scope, name, true, cancellation))!;

    public async ValueTask<bool> ExistsAsync(string name, CancellationToken cancellation = default)
        => await Vault().ReadAsync(scope, name, false, cancellation) != null;

    public string Read(string name) => Synchronous.Run(() => ReadAsync(name, CancellationToken.None));

    public bool Exists(string name) => Synchronous.Run(() => ExistsAsync(name, CancellationToken.None));

    public void Sever() => _vault = null;

    private SecretVault Vault() => _vault ?? throw new InvalidOperationException("The secrets of this lambda are not available here.");

    #endregion

}
