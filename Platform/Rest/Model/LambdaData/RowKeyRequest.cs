using System.Text.Json;

using GenHTTP.Api.Content.Documentation;

namespace GenHTTP.Lambda.Rest.Model;

[Summary("A row of a table, found by its key.")]
public sealed record RowKeyRequest(
    [Summary("The primary key of the row: each of its columns with the value it was read with")]
    Dictionary<string, JsonElement> Key
);
