namespace GenHTTP.Lambda.Services.Databases;

/// <summary>
/// The database of a lambda, as its owner and an agent read it: its tables
/// and what they hold - and a row of a table, as its owner corrects or
/// removes it.
/// </summary>
/// <remarks>
/// What a database holds is written by the lambda, through the connection it
/// is handed, and how it keeps it is the app's: a change to that is a version
/// of the app, asked of an agent. A record that is wrong - a typo, a booking
/// made twice - is its owner's to correct by hand, as a file of the
/// workspace is: one row at a time, found by its primary key, through the
/// connection the lambda gets, kept to its database and its room. Never a
/// view, the history of the migrations or the key of a row.
///
/// Every call can name a feature instead, and then reads or changes the copy
/// that feature's preview works on.
/// </remarks>
public interface IDatabaseService
{

    /// <summary>
    /// Whether the lambda has a database, how full it is, and its tables with
    /// their columns and how many rows each holds.
    /// </summary>
    ValueTask<DatabaseOverview> GetAsync(string privateKey, string? feature = null, CancellationToken cancellation = default);

    /// <summary>
    /// A page of the rows of a table or view.
    /// </summary>
    /// <param name="order">A column to sort by; left out, the order the rows were written in</param>
    /// <param name="descending">Whether to reverse that order - newest first, where no column is named</param>
    ValueTask<DatabaseRows> ReadAsync(string privateKey, string table, int offset = 0, int limit = 50, string? order = null, bool descending = true,
                                      string? feature = null, CancellationToken cancellation = default);

    /// <summary>
    /// Sets the columns named of one row of a table to the values given.
    /// </summary>
    /// <param name="key">The row's primary key, every column of it, with the values it was read with</param>
    /// <param name="values">
    /// What to set, by column: a text as it was typed, which the database
    /// converts to the column's type; a number or a truth; or nothing, for NULL
    /// </param>
    ValueTask ChangeRowAsync(string privateKey, string table, IReadOnlyDictionary<string, object?> key, IReadOnlyDictionary<string, object?> values,
                             string? feature = null, CancellationToken cancellation = default);

    /// <summary>
    /// Deletes one row of a table.
    /// </summary>
    /// <param name="key">The row's primary key, every column of it, with the values it was read with</param>
    ValueTask DeleteRowAsync(string privateKey, string table, IReadOnlyDictionary<string, object?> key, string? feature = null,
                             CancellationToken cancellation = default);

    /// <summary>
    /// Writes the database of the lambda filed under the given identity into
    /// a file of its own, whole - what an export carries.
    /// </summary>
    /// <returns>Where the copy was written, for the caller to delete, or nothing where there is no database</returns>
    ValueTask<string?> ExportAsync(long lambdaId, CancellationToken cancellation = default);

}
