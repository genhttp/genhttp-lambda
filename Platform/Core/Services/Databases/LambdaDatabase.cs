using System.Data.Common;

using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Capabilities;
using GenHTTP.Lambda.Infrastructure;

namespace GenHTTP.Lambda.Services.Databases;

/// <summary>
/// The database as a running lambda connects to it: <c>Database</c> in its
/// code.
/// </summary>
/// <remarks>
/// Generic over the connection the database integration hands out, which is
/// what the code was compiled to be handed: a <c>SqliteConnection</c> where
/// SQLite keeps it, so code written while it was the only database goes on
/// compiling, a <see cref="DbConnection"/> everywhere else. Made for that
/// type when it is bound (<see cref="DatabaseVault.Bind"/>). The connection is
/// what the integration opened, so the cast cannot fail.
/// </remarks>
internal sealed class LambdaDatabase<TConnection>(DatabaseVault vault, DataScope scope) : ILambdaDatabase<TConnection>, ISeverable
    where TConnection : DbConnection
{
    private DatabaseVault? _vault = vault;

    #region Functionality

    public async ValueTask<TConnection> GetConnectionAsync(CancellationToken cancellation = default)
        => (TConnection)await Vault().ConnectAsync(scope, cancellation);

    public TConnection GetConnection() => Synchronous.Run(() => GetConnectionAsync(CancellationToken.None));

    public void Sever() => _vault = null;

    private DatabaseVault Vault() => _vault ?? throw new InvalidOperationException("The database of this lambda is not available here.");

    #endregion

}
