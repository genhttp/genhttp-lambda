using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;

namespace GenHTTP.Lambda.Capabilities;

/// <summary>
/// The database a lambda keeps its records in. Named <c>Database</c> in its
/// code: <c>await using var connection = await Database.GetConnectionAsync();</c>,
/// or a context of Entity Framework Core on it (<c>options.UseDatabase(connection)</c>).
/// </summary>
/// <remarks>
/// <para>
/// Each call opens a connection of its own, taken from a pool, which the
/// caller disposes of - one per request, not one shared between requests.
/// Await what is sent over it too: <c>ToListAsync</c>, <c>SaveChangesAsync</c>.
/// </para>
/// <para>
/// Generic over the connection handed out, so code that names the
/// connection of the library its database is kept with goes on compiling
/// where that library keeps it (<c>SqliteConnection</c>); every other
/// database hands out a <see cref="DbConnection"/>, which is what code
/// written for any of them names.
/// </para>
/// </remarks>
/// <typeparam name="TConnection">The connection handed out</typeparam>
public interface ILambdaDatabase<TConnection> where TConnection : DbConnection
{

    /// <summary>
    /// Opens a connection to the database, for plain SQL or for a context of
    /// Entity Framework Core. Dispose of it when done - it goes back to a pool.
    /// </summary>
    ValueTask<TConnection> GetConnectionAsync(CancellationToken cancellation = default);

    /// <summary>
    /// An open connection to the database, opened with a plain call - prefer
    /// <see cref="GetConnectionAsync"/>, which waits for nothing where the
    /// database is on another machine. Dispose of it when done.
    /// </summary>
    TConnection GetConnection();

}
