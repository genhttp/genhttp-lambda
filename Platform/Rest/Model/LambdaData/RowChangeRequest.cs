using System.Text.Json;

using GenHTTP.Api.Content.Documentation;

namespace GenHTTP.Lambda.Rest.Model;

[Summary("A row of a table, found by its key, and what to set in it.")]
public sealed record RowChangeRequest(
    [Summary("The primary key of the row: each of its columns with the value it was read with")]
    Dictionary<string, JsonElement> Key,
    [Summary("What to set, by column: a text as it was typed, which the database reads as the column's type; a number; true or false; or null")]
    Dictionary<string, JsonElement> Values
);
