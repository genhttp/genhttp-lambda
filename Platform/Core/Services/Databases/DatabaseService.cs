using System.Collections.Concurrent;
using System.Data.Common;
using System.Globalization;
using System.Text.RegularExpressions;

using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Data;
using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Infrastructure;
using GenHTTP.Lambda.Api.Databases;
using GenHTTP.Lambda.Services.Capabilities;
using GenHTTP.Lambda.Services.Data;
using GenHTTP.Lambda.Services.Deployment.Model;
using GenHTTP.Lambda.Services.Features;
using GenHTTP.Lambda.Services.Meta;
using GenHTTP.Lambda.Services.Storage;

using Microsoft.EntityFrameworkCore;

namespace GenHTTP.Lambda.Services.Databases;

/// <summary>
/// What the owner and the agents read of a lambda's database, and the rows
/// its owner corrects or removes.
/// </summary>
/// <remarks>
/// What a database holds is asked of the database integration, which knows
/// where its catalog is; what is shown of it - a page of rows, a text cut
/// short, a number a browser reads exactly - is decided here, the same for
/// every database.
/// </remarks>
public sealed partial class DatabaseService(IDbContextFactory<LambdaDbContext> databases, ILambdaLookup meta, IFeatureService features,
                                            IStorageService storage, DatabaseVault vault, IDatabaseProvider provider, ICapabilityRules capabilities)
    : IDatabaseService
{

    /// <summary>
    /// The most rows one page holds.
    /// </summary>
    public const int MaxLimit = 200;

    /// <summary>
    /// How much of a text a page carries before it is cut short.
    /// </summary>
    /// <remarks>
    /// A column holding the JSON of a document would otherwise make a page of
    /// fifty rows weigh megabytes, to be read one line at a time. What is cut
    /// says how long it was.
    /// </remarks>
    public const int MaxText = 2000;

    /// <summary>
    /// How long a row may take to change before the statement is stopped -
    /// the lambda may be holding the table at the time.
    /// </summary>
    private const int Patience = 5;

    private readonly ConcurrentDictionary<(long LambdaId, int Version), bool> _uses = [];

    #region Functionality

    public async ValueTask<DatabaseOverview> GetAsync(string privateKey, string? feature = null, CancellationToken cancellation = default)
    {
        var (lambdaId, featureId) = await ResolveAsync(privateKey, feature, cancellation);

        var enabled = await EnabledAsync(lambdaId, cancellation);

        var used = await UsedAsync(lambdaId, featureId, cancellation);

        var room = await vault.RoomOfAsync(lambdaId, featureId, cancellation);

        if (!enabled)
        {
            return new DatabaseOverview(false, 0, room, [], used);
        }

        // statements of the lambda's own - a view is SQL it wrote - which a
        // database that answers at once runs on the thread they are sent on
        var tables = await Offload.Run(() => TablesOfAsync(lambdaId, featureId, cancellation), cancellation);

        return new DatabaseOverview(true, await vault.SizeOfAsync(lambdaId, featureId, cancellation), room, tables, used);
    }

    public async ValueTask<DatabaseRows> ReadAsync(string privateKey, string table, int offset = 0, int limit = 50, string? order = null, bool descending = true,
                                                   string? feature = null, CancellationToken cancellation = default)
    {
        var (lambdaId, featureId) = await ResolveAsync(privateKey, feature, cancellation);

        var enabled = await EnabledAsync(lambdaId, cancellation);

        if (!enabled)
        {
            throw LambdaException.Conflict(DataKinds.DatabaseOff);
        }

        var name = table ?? string.Empty;

        return await Offload.Run(() => RowsOfAsync(lambdaId, featureId, name, Math.Max(0, offset), Math.Clamp(limit, 1, MaxLimit), order, descending, cancellation),
                                 cancellation);
    }

    public async ValueTask ChangeRowAsync(string privateKey, string table, IReadOnlyDictionary<string, object?> key, IReadOnlyDictionary<string, object?> values,
                                          string? feature = null, CancellationToken cancellation = default)
    {
        if (values.Count == 0)
        {
            throw LambdaException.Invalid("Name at least one column to change.");
        }

        await WriteAsync(privateKey, feature, table, key, values, cancellation);
    }

    public ValueTask DeleteRowAsync(string privateKey, string table, IReadOnlyDictionary<string, object?> key, string? feature = null,
                                    CancellationToken cancellation = default)
        => WriteAsync(privateKey, feature, table, key, null, cancellation);

    /// <summary>
    /// Whether code calls <c>Database.GetConnectionAsync()</c>, or
    /// <c>Database.GetConnection()</c> as code written before does.
    /// </summary>
    /// <remarks>
    /// Read off the text, as the names of the secrets are: it is there to
    /// warn somebody about to switch the database off that the code would
    /// fail, and to tell an agent that switched it on nothing reads it.
    /// </remarks>
    public static bool Uses(string code) => UsePattern().IsMatch(code);

    [GeneratedRegex(@"\bDatabase\s*\.\s*GetConnection(?:Async)?\s*\(")]
    private static partial Regex UsePattern();

    #endregion

    #region Reading

    private async ValueTask<List<DatabaseTable>> TablesOfAsync(long lambdaId, long? featureId, CancellationToken cancellation)
    {
        await using var connection = await vault.OpenForReadingAsync(lambdaId, featureId, cancellation);

        return connection == null ? [] : await DescribeAsync(provider, connection, cancellation);
    }

    private async ValueTask<DatabaseRows> RowsOfAsync(long lambdaId, long? featureId, string table, int offset, int limit, string? order, bool descending,
                                                      CancellationToken cancellation)
    {
        await using var connection = await vault.OpenForReadingAsync(lambdaId, featureId, cancellation)
                                  ?? throw LambdaException.NotFound($"There is no table called '{table}': the database is empty.");

        return await PageAsync(provider, connection, table, offset, limit, order, descending, cancellation);
    }

    public ValueTask<string?> ExportAsync(long lambdaId, CancellationToken cancellation = default) => vault.ExportAsync(lambdaId, cancellation);

    /// <summary>
    /// The tables and views, with their columns and how many rows each holds.
    /// </summary>
    /// <remarks>
    /// What the database keeps for itself is left out by the integration:
    /// none of it is anything the app wrote.
    /// </remarks>
    private static async ValueTask<List<DatabaseTable>> DescribeAsync(IDatabaseProvider provider, DbConnection connection, CancellationToken cancellation)
    {
        var tables = new List<DatabaseTable>();

        foreach (var found in await provider.TablesAsync(connection, cancellation))
        {
            var columns = await ColumnsAsync(provider, connection, found.Name, cancellation);

            tables.Add(new DatabaseTable(found.Name, found.View ? "view" : "table", await CountAsync(provider, connection, found.Name, cancellation), columns,
                                         IsChangelog(found.Name, columns)));
        }

        return tables;
    }

    private static async ValueTask<DatabaseRows> PageAsync(IDatabaseProvider provider, DbConnection connection, string table, int offset, int limit, string? order,
                                                          bool descending, CancellationToken cancellation)
    {
        var columns = await ColumnsAsync(provider, connection, table, cancellation);

        if (columns.Count == 0)
        {
            throw LambdaException.NotFound($"There is no table called '{table}'.");
        }

        // a column to sort by is one the table has, or none at all - never
        // text taken from the request and put into SQL
        var sorted = order == null ? null : columns.FirstOrDefault(c => c.Name == order)?.Name
                  ?? throw LambdaException.Invalid($"The table '{table}' has no column called '{order}'.");

        var direction = descending ? "DESC" : "ASC";

        // the order rows were written in, where no column is named and the
        // database keeps one - else whatever order it hands them over in
        var natural = sorted == null ? await provider.NaturalOrderAsync(connection, table, cancellation) : null;

        var by = sorted != null ? $"ORDER BY {provider.Quote(sorted)} {direction}" : natural != null ? $"ORDER BY {natural} {direction}" : string.Empty;

        var rows = new List<IReadOnlyList<object?>>();

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = $"SELECT * FROM {provider.Quote(table)} {by} LIMIT @limit OFFSET @offset";

            Add(command, "@limit", limit);
            Add(command, "@offset", offset);

            await using var reader = await command.ExecuteReaderAsync(cancellation);

            while (await reader.ReadAsync(cancellation))
            {
                var row = new object?[reader.FieldCount];

                for (var i = 0; i < reader.FieldCount; i++)
                {
                    row[i] = Value(reader, i);
                }

                rows.Add(row);
            }
        }

        return new DatabaseRows(table, columns, rows, await CountAsync(provider, connection, table, cancellation) ?? rows.Count + offset, offset, limit, sorted, descending);
    }

    private static async ValueTask<List<DatabaseColumn>> ColumnsAsync(IDatabaseProvider provider, DbConnection connection, string table, CancellationToken cancellation)
        => [.. (await provider.ColumnsAsync(connection, table, cancellation)).Select(c => new DatabaseColumn(c.Name, c.Type, c.NotNull, c.PrimaryKey, c.Default))];

    /// <summary>
    /// How many rows a table holds, or nothing where counting took longer
    /// than reading a database is allowed to.
    /// </summary>
    private static async ValueTask<long?> CountAsync(IDatabaseProvider provider, DbConnection connection, string table, CancellationToken cancellation)
    {
        try
        {
            await using var command = connection.CreateCommand();

            command.CommandText = $"SELECT count(*) FROM {provider.Quote(table)}";

            return Convert.ToInt64(await command.ExecuteScalarAsync(cancellation), CultureInfo.InvariantCulture);
        }
        catch (DbException)
        {
            return null;
        }
    }

    /// <summary>
    /// A value as it can travel as JSON: numbers as numbers where a browser
    /// reads them exactly, text cut short where it is long, bytes by their
    /// length - and anything else a database may hold as the text it reads as.
    /// </summary>
    private static object? Value(DbDataReader reader, int column)
    {
        if (reader.IsDBNull(column))
        {
            return null;
        }

        var type = reader.GetFieldType(column);

        if (type == typeof(long) || type == typeof(int) || type == typeof(short) || type == typeof(byte))
        {
            var value = Convert.ToInt64(reader.GetValue(column), CultureInfo.InvariantCulture);

            // beyond 2^53 a JavaScript number is no longer the number
            return Math.Abs(value) <= (1L << 53) ? value : value.ToString(CultureInfo.InvariantCulture);
        }

        if (type == typeof(double) || type == typeof(float))
        {
            var value = Convert.ToDouble(reader.GetValue(column), CultureInfo.InvariantCulture);

            return double.IsFinite(value) ? value : value.ToString(CultureInfo.InvariantCulture);
        }

        if (type == typeof(byte[]))
        {
            return new BinaryValue(reader.GetBytes(column, 0, null, 0, 0));
        }

        if (type == typeof(bool))
        {
            return reader.GetBoolean(column);
        }

        var text = type == typeof(string) ? reader.GetString(column) : Text(reader.GetValue(column));

        return text.Length > MaxText ? new TruncatedText(text[..MaxText], text.Length) : text;
    }

    /// <summary>
    /// What a value of a type JSON has no number for reads as: a decimal
    /// exactly, a time in ISO 8601, the rest as it prints.
    /// </summary>
    private static string Text(object value) => value switch
    {
        DateTime time => time.ToString("O", CultureInfo.InvariantCulture),
        DateTimeOffset time => time.ToString("O", CultureInfo.InvariantCulture),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty
    };

    private static void Add(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();

        parameter.ParameterName = name;
        parameter.Value = value;

        command.Parameters.Add(parameter);
    }

    /// <summary>
    /// Whether a table is the one Evolve keeps the migrations it applied in.
    /// </summary>
    private static bool IsChangelog(string name, List<DatabaseColumn> columns)
        => name.Equals("changelog", StringComparison.OrdinalIgnoreCase)
        && columns.Any(c => c.Name == "checksum") && columns.Any(c => c.Name == "installed_on");

    #endregion

    #region Changing

    /// <summary>
    /// Changes or deletes one row, where the owner may change the lambda and
    /// its database is on.
    /// </summary>
    /// <param name="values">What to set, or nothing to delete the row</param>
    private async ValueTask WriteAsync(string privateKey, string? feature, string table, IReadOnlyDictionary<string, object?> key,
                                       IReadOnlyDictionary<string, object?>? values, CancellationToken cancellation)
    {
        var (lambdaId, featureId) = await ResolveAsync(privateKey, feature, cancellation, editable: true);

        if (values != null)
        {
            // nothing changed where the lambda may not use its database -
            // what it kept is still read, exported, and deleted row by row
            await capabilities.RequireGrantedAsync(lambdaId, DataKinds.DatabaseId, cancellation);
        }

        var enabled = await EnabledAsync(lambdaId, cancellation);

        if (!enabled)
        {
            throw LambdaException.Conflict(DataKinds.DatabaseOff);
        }

        var name = table ?? string.Empty;

        // the catalog and the statement are the lambda's database's, which a
        // database that answers at once runs on the thread they are sent on
        await Offload.Run(() => WriteRowAsync(lambdaId, featureId, name, key, values, cancellation), cancellation);
    }

    private async Task WriteRowAsync(long lambdaId, long? featureId, string table, IReadOnlyDictionary<string, object?> key,
                                     IReadOnlyDictionary<string, object?>? values, CancellationToken cancellation)
    {
        await using var connection = await vault.OpenForWritingAsync(lambdaId, featureId, cancellation);

        var found = (await provider.TablesAsync(connection, cancellation)).FirstOrDefault(t => t.Name == table)
                 ?? throw LambdaException.NotFound($"There is no table called '{table}'.");

        if (found.View)
        {
            throw LambdaException.Invalid($"'{table}' is a view: what it shows is changed in the tables it reads.");
        }

        var columns = await provider.ColumnsAsync(connection, table, cancellation);

        if (IsChangelog(table, [.. columns.Select(c => new DatabaseColumn(c.Name, c.Type, c.NotNull, c.PrimaryKey, c.Default))]))
        {
            throw LambdaException.Invalid($"'{table}' is the history Evolve keeps of the migrations it applied, which only a migration changes.");
        }

        var keys = columns.Where(c => c.PrimaryKey).ToList();

        if (keys.Count == 0)
        {
            throw LambdaException.Invalid($"The table '{table}' has no primary key, so one of its rows cannot be told from another.");
        }

        if (key.Count != keys.Count || keys.Any(k => !key.ContainsKey(k.Name)))
        {
            throw LambdaException.Invalid($"A row of '{table}' is found by {string.Join(", ", keys.Select(k => k.Name))}: name each of them, and nothing else.");
        }

        if (key.Values.Any(v => v == null))
        {
            throw LambdaException.Invalid("A row is found by the values of its key, which are never empty.");
        }

        // a column to set is one the table has, never text taken from the
        // request and put into SQL - and never one of the key, which is what
        // tells the row apart and what other tables may point to
        var set = new List<DatabaseColumnInfo>();

        foreach (var column in values?.Keys ?? [])
        {
            var known = columns.FirstOrDefault(c => c.Name == column)
                     ?? throw LambdaException.Invalid($"The table '{table}' has no column called '{column}'.");

            if (known.PrimaryKey)
            {
                throw LambdaException.Invalid($"'{column}' is part of the key of the row, which stays as it is.");
            }

            set.Add(known);
        }

        await using var transaction = await connection.BeginTransactionAsync(cancellation);

        await using var command = connection.CreateCommand();

        command.Transaction = transaction;
        command.CommandTimeout = Patience;

        var where = string.Join(" AND ", keys.Select((k, i) => $"{provider.Quote(k.Name)} = {provider.Bind($"@key{i}", k)}"));

        for (var i = 0; i < keys.Count; i++)
        {
            Add(command, $"@key{i}", key[keys[i].Name]!);
        }

        if (values == null)
        {
            command.CommandText = $"DELETE FROM {provider.Quote(table)} WHERE {where}";
        }
        else
        {
            var assignments = string.Join(", ", set.Select((c, i) => $"{provider.Quote(c.Name)} = {provider.Bind($"@value{i}", c)}"));

            for (var i = 0; i < set.Count; i++)
            {
                Add(command, $"@value{i}", values[set[i].Name] ?? DBNull.Value);
            }

            command.CommandText = $"UPDATE {provider.Quote(table)} SET {assignments} WHERE {where}";
        }

        int affected;

        try
        {
            affected = await command.ExecuteNonQueryAsync(cancellation);
        }
        catch (DbException e)
        {
            // what the database refused - a value it cannot read as the
            // column's type, a column that may not be empty, a value another
            // row has - is the owner's to know, in its words
            throw LambdaException.Invalid($"The database refused it: {e.Message}");
        }

        if (affected != 1)
        {
            // a key that is not one in fact - a table whose key the database
            // does not hold it to - changes nothing rather than several rows
            await transaction.RollbackAsync(cancellation);

            throw affected == 0
                ? LambdaException.NotFound("The row is not there any more: it was changed or deleted since it was read.")
                : LambdaException.Conflict($"The key of the row is shared by {affected} rows, so none of them was changed.");
        }

        await transaction.CommitAsync(cancellation);
    }

    #endregion

    #region Helpers

    /// <param name="editable">Whether it is about to be changed, which is refused for a demo and a blocked lambda</param>
    private async ValueTask<(long LambdaId, long? FeatureId)> ResolveAsync(string privateKey, string? feature, CancellationToken cancellation, bool editable = false)
    {
        if (!string.IsNullOrWhiteSpace(feature))
        {
            var (lambdaId, featureId) = await features.RequireAsync(privateKey, feature, editable, cancellation);

            return (lambdaId, featureId);
        }

        if (editable)
        {
            return (await meta.RequireEditableAsync(privateKey, cancellation), null);
        }

        return (await meta.GetIdAsync(privateKey, cancellation) ?? throw LambdaException.NotFound("This lambda does not exist (or has been deleted)."), null);
    }

    private async ValueTask<bool> EnabledAsync(long lambdaId, CancellationToken cancellation)
    {
        await using var database = await databases.CreateDbContextAsync(cancellation);

        return await capabilities.IsOnAsync(database, lambdaId, DataKinds.DatabaseId, cancellation);
    }

    /// <summary>
    /// Whether the code connects to the database: the feature's own, or the
    /// lambda's - what is online and what was saved last.
    /// </summary>
    private async ValueTask<bool> UsedAsync(long lambdaId, long? featureId, CancellationToken cancellation)
    {
        if (featureId is { } feature)
        {
            return UsedIn(storage.ReadFeature(lambdaId, feature));
        }

        await using var database = await databases.CreateDbContextAsync(cancellation);

        var active = await database.Lambdas.AsNoTracking().Where(l => l.Id == lambdaId).Select(l => l.ActiveVersion).FirstOrDefaultAsync(cancellation);

        var newest = await database.Deployments.AsNoTracking().Where(d => d.LambdaId == lambdaId).MaxAsync(d => (int?)d.Version, cancellation);

        foreach (var version in new[] { active, newest }.OfType<int>().Distinct())
        {
            if (Uses(lambdaId, version))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether one version connects, remembered - a version never changes.
    /// </summary>
    private bool Uses(long lambdaId, int version)
    {
        if (_uses.TryGetValue((lambdaId, version), out var known))
        {
            return known;
        }

        var found = UsedIn(storage.Read(lambdaId, version));

        if (_uses.Count > 4096)
        {
            _uses.Clear();
        }

        return _uses[(lambdaId, version)] = found;
    }

    /// <summary>
    /// Whether the C# of the files connects to the database, which is all of them that is read.
    /// </summary>
    private static bool UsedIn(IReadOnlyList<VersionFile>? files) => files != null && files.Any(f => f.IsCompiled && Uses(f.ReadText()));

    #endregion

}
