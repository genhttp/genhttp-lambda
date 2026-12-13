using GenHTTP.Api.Content.Documentation;
using GenHTTP.Api.Protocol;

using GenHTTP.Lambda.Infrastructure;
using GenHTTP.Lambda.Rest.Infrastructure;
using GenHTTP.Lambda.Rest.Model;
using GenHTTP.Lambda.Services.Databases;
using GenHTTP.Lambda.Services.Features;
using GenHTTP.Lambda.Services.Meta;

using GenHTTP.Modules.Reflection;
using GenHTTP.Modules.Webservices;

using Microsoft.Extensions.Logging;

namespace GenHTTP.Lambda.Rest;

/// <remarks>
/// What is in the database is written by the lambda, and how it keeps it is
/// the app's. Its owner corrects or deletes a row of a table here, one at a
/// time, found by its primary key - as they would correct a file of the
/// workspace. A run of the installation's agent may not: what a record holds
/// is the owner's, and the agent changes the app.
/// </remarks>
[Tag(ApiDocumentation.Database)]
[Summary("The database of a lambda, read as its owner reads it: its tables, and the records in them.")]
[Remarks("""
         Every lambda may have a database of its own, which its code reaches with `Database.GetConnectionAsync()` - whichever
         database the installation keeps it in (`GET /admin/integrations` tells its operator). Its schema is made
         by migrations the lambda ships in `resources/migrations/`, applied as it starts; its records are written by the
         lambda. This API reads it, and lets its owner correct or delete a row of a table, one at a time, found by its
         primary key - never a view, the history of the migrations or a key. How the app keeps its records is changed by a
         version of the app.

         It is data: every version reads the same database, deploying and rolling back leave it alone, and a feature works on
         a copy of it, read below `…/features/{feature}/database`. It is off until it is switched on
         (`PUT /lambdas/{privateKey}/data/database`), which makes it empty. Switching it off deletes it.
         """)]
[Response(ResponseStatus.NotFound, ApiDocumentation.NoLambda, Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
public sealed class DatabaseResource(IDatabaseService databases, ILambdaLookup meta, IFeatureService features, ILogger<DatabaseResource> logger)
{

    #region The lambda's

    [ResourceMethod("lambdas/:privateKey/database")]
    [Summary("Lists the tables of the database")]
    [Remarks("""
             And whether the lambda has a database at all, how much room it takes, and whether its code connects to it. Tables
             the database keeps for itself are left out; the one Evolve keeps of the migrations it applied is marked (`migrations`).
             While the database is switched off, the answer says so and lists nothing.
             """)]
    [return: Summary("The database and its tables")]
    public async ValueTask<DatabaseResponse> Get([Summary(ApiDocumentation.PrivateKey)] string privateKey)
        => Describe(await databases.GetAsync(privateKey));

    [ResourceMethod("lambdas/:privateKey/database/tables/:table")]
    [Summary("Reads rows of a table")]
    [Remarks("""
             The newest rows first, unless a column to sort by is named. Each row is a list of values in the order of the
             columns. A text longer than 2000 characters is cut and sent as `{ "text": …, "length": … }`, bytes as
             `{ "blob": length }`, and an integer beyond what JavaScript holds exactly as text.
             """)]
    [Response(ResponseStatus.NotFound, "No lambda has this editor key, or its database has no such table.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [Response(ResponseStatus.BadRequest, "The table has no column of the name to sort by.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [Response(ResponseStatus.Conflict, "The database is switched off.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [return: Summary("A page of rows")]
    public async ValueTask<DatabaseRowsResponse> Rows([Summary(ApiDocumentation.PrivateKey)] string privateKey,
                                                      [Summary("The name of the table or view, encoded as one segment")] string table,
                                                      [Summary("A column to sort by; left out, the order the rows were written in")] string? order,
                                                      [Summary("How many rows to skip")] int offset = 0,
                                                      [Summary("How many rows to answer with, 1 to 200")] int limit = 50,
                                                      [Summary("Whether the order is reversed - newest, or highest, first - which it is unless this is `false`")] bool descending = true)
        => Describe(await databases.ReadAsync(privateKey, table, offset, limit, order, descending));

    [ResourceMethod(Method.Patch, "lambdas/:privateKey/database/tables/:table/rows")]
    [Summary("Changes a row of a table")]
    [Remarks(RowChange)]
    [Response(ResponseStatus.NoContent, "Changed. There is no body.")]
    [Response(ResponseStatus.BadRequest, RowRefused, Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [Response(ResponseStatus.NotFound, "No lambda has this editor key, its database has no such table, or no row has this key.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [Response(ResponseStatus.Conflict, "The database is switched off.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [Response(ResponseStatus.Forbidden, ApiDocumentation.Demo, Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    public async ValueTask ChangeRow([Summary(ApiDocumentation.PrivateKey)] string privateKey,
                                     [Summary("The name of the table, encoded as one segment")] string table,
                                     RowChangeRequest request, IRequest call)
    {
        AgentRequests.OwnersOnly(call, "change records");

        await databases.ChangeRowAsync(privateKey, table, RowValues.Of(request.Key), RowValues.Of(request.Values));

        logger.LogInformation("Changed a row of table {Table} of lambda {Lambda}", table, await meta.PublicKeyOfAsync(privateKey));
    }

    [ResourceMethod(Method.Delete, "lambdas/:privateKey/database/tables/:table/rows")]
    [Summary("Deletes a row of a table")]
    [Remarks(RowDelete)]
    [Response(ResponseStatus.NoContent, ApiDocumentation.Deleted)]
    [Response(ResponseStatus.BadRequest, RowRefused, Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [Response(ResponseStatus.NotFound, "No lambda has this editor key, its database has no such table, or no row has this key.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [Response(ResponseStatus.Conflict, "The database is switched off.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [Response(ResponseStatus.Forbidden, ApiDocumentation.Demo, Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    public async ValueTask DeleteRow([Summary(ApiDocumentation.PrivateKey)] string privateKey,
                                     [Summary("The name of the table, encoded as one segment")] string table,
                                     RowKeyRequest request, IRequest call)
    {
        AgentRequests.OwnersOnly(call, "delete records");

        await databases.DeleteRowAsync(privateKey, table, RowValues.Of(request.Key));

        logger.LogInformation("Deleted a row of table {Table} of lambda {Lambda}", table, await meta.PublicKeyOfAsync(privateKey));
    }

    #endregion

    #region A feature's copy

    [ResourceMethod("lambdas/:privateKey/features/:feature/database")]
    [Summary("Lists the tables of a feature's database")]
    [Remarks("The copy its preview reads and writes, taken when the feature was started or its data last refreshed. Its migrations may have changed its schema.")]
    [Response(ResponseStatus.NotFound, ApiDocumentation.NoFeature, Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [return: Summary("The feature's copy of the database and its tables")]
    public async ValueTask<DatabaseResponse> GetOfFeature([Summary(ApiDocumentation.PrivateKey)] string privateKey, [Summary(ApiDocumentation.Feature)] string feature)
        => Describe(await databases.GetAsync(privateKey, feature));

    [ResourceMethod("lambdas/:privateKey/features/:feature/database/tables/:table")]
    [Summary("Reads rows of a feature's database")]
    [Remarks("As for the lambda's own database.")]
    [Response(ResponseStatus.NotFound, "No lambda has this editor key, it has no such feature, or the copy has no such table.",
              Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [Response(ResponseStatus.BadRequest, "The table has no column of the name to sort by.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [Response(ResponseStatus.Conflict, "The lambda's database is switched off.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [return: Summary("A page of rows")]
    public async ValueTask<DatabaseRowsResponse> RowsOfFeature([Summary(ApiDocumentation.PrivateKey)] string privateKey,
                                                               [Summary(ApiDocumentation.Feature)] string feature,
                                                               [Summary("The name of the table or view, encoded as one segment")] string table,
                                                               [Summary("A column to sort by; left out, the order the rows were written in")] string? order,
                                                               [Summary("How many rows to skip")] int offset = 0,
                                                               [Summary("How many rows to answer with, 1 to 200")] int limit = 50,
                                                               [Summary("Whether the order is reversed, which it is unless this is `false`")] bool descending = true)
        => Describe(await databases.ReadAsync(privateKey, table, offset, limit, order, descending, feature));

    [ResourceMethod(Method.Patch, "lambdas/:privateKey/features/:feature/database/tables/:table/rows")]
    [Summary("Changes a row of a feature's database")]
    [Remarks("As for the lambda's own database; the change stays with the copy, which merging the feature throws away.")]
    [Response(ResponseStatus.NoContent, "Changed. There is no body.")]
    [Response(ResponseStatus.BadRequest, RowRefused, Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [Response(ResponseStatus.NotFound, "No lambda has this editor key, it has no such feature, the copy has no such table, or no row has this key.",
              Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [Response(ResponseStatus.Conflict, "The lambda's database is switched off.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [Response(ResponseStatus.Forbidden, ApiDocumentation.Demo, Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    public async ValueTask ChangeRowOfFeature([Summary(ApiDocumentation.PrivateKey)] string privateKey,
                                              [Summary(ApiDocumentation.Feature)] string feature,
                                              [Summary("The name of the table, encoded as one segment")] string table,
                                              RowChangeRequest request, IRequest call)
    {
        AgentRequests.OwnersOnly(call, "change records");

        await databases.ChangeRowAsync(privateKey, table, RowValues.Of(request.Key), RowValues.Of(request.Values), feature);

        logger.LogInformation("Changed a row of table {Table} of feature '{Feature}' of lambda {Lambda}",
                              table, await features.NameOfAsync(privateKey, feature), await meta.PublicKeyOfAsync(privateKey));
    }

    [ResourceMethod(Method.Delete, "lambdas/:privateKey/features/:feature/database/tables/:table/rows")]
    [Summary("Deletes a row of a feature's database")]
    [Remarks("As for the lambda's own database; the copy is what loses it.")]
    [Response(ResponseStatus.NoContent, ApiDocumentation.Deleted)]
    [Response(ResponseStatus.BadRequest, RowRefused, Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [Response(ResponseStatus.NotFound, "No lambda has this editor key, it has no such feature, the copy has no such table, or no row has this key.",
              Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [Response(ResponseStatus.Conflict, "The lambda's database is switched off.", Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    [Response(ResponseStatus.Forbidden, ApiDocumentation.Demo, Type = typeof(ErrorResponse), ContentType = ApiDocumentation.Json)]
    public async ValueTask DeleteRowOfFeature([Summary(ApiDocumentation.PrivateKey)] string privateKey,
                                              [Summary(ApiDocumentation.Feature)] string feature,
                                              [Summary("The name of the table, encoded as one segment")] string table,
                                              RowKeyRequest request, IRequest call)
    {
        AgentRequests.OwnersOnly(call, "delete records");

        await databases.DeleteRowAsync(privateKey, table, RowValues.Of(request.Key), feature);

        logger.LogInformation("Deleted a row of table {Table} of feature '{Feature}' of lambda {Lambda}",
                              table, await features.NameOfAsync(privateKey, feature), await meta.PublicKeyOfAsync(privateKey));
    }

    #endregion

    #region Documentation

    private const string RowChange = """
        Sets the columns named to the values given, in the row found by its primary key - each column of the key with the value
        it was read with. A text is read by the database as the type of its column; send a number or `true` as it was read.
        Only the columns sent change; a column of the key does not. A table without a primary key, a view and the history of
        the migrations are not changed. The change runs through the connection the lambda gets, kept to its database and its
        room, and is refused unless it changes exactly that one row.
        """;

    private const string RowDelete = """
        Deletes the row found by its primary key - each column of the key with the value it was read with. The body names the
        key, as for a change. Refused unless it deletes exactly that one row; a row other tables point to is refused where the
        database keeps them to it.
        """;

    private const string RowRefused = "The table cannot be changed by hand, the key is not the table's, a column is unknown or of the key, a value is "
                                    + "an object or a list, or the database refused the value - with its words. Nothing was changed.";

    #endregion

    internal static DatabaseResponse Describe(DatabaseOverview overview)
        => new(overview.Enabled, overview.UsedBytes, overview.QuotaBytes, [.. overview.Tables.Select(Describe)], overview.Used);

    private static DatabaseTableResponse Describe(DatabaseTable table)
        => new(table.Name, table.Kind, table.Rows, [.. table.Columns.Select(Describe)], table.Migrations);

    private static DatabaseColumnResponse Describe(DatabaseColumn column)
        => new(column.Name, column.Type, column.NotNull, column.PrimaryKey, column.Default);

    internal static DatabaseRowsResponse Describe(DatabaseRows rows)
        => new(rows.Table, [.. rows.Columns.Select(Describe)], [.. rows.Rows.Select(r => r.Select(Describe).ToList())], rows.Total, rows.Offset, rows.Limit,
               rows.Order, rows.Descending);

    private static object? Describe(object? value) => value switch
    {
        TruncatedText text => new TextValue(text.Text, text.Length),
        BinaryValue binary => new BlobValue(binary.Blob),
        _ => value
    };

}
