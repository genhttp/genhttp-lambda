#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

using Acme.Colleagues;

namespace Platform;

/// <summary>
/// The staff directory, here: the colleagues of the JSON file COLLEAGUES
/// names - [{ "name": "…", "email": "…", "department": "…", "phone": "…" }] -
/// or three made up, so the app shows somebody away from the installation.
/// </summary>
public sealed class LocalColleagues : IColleagues
{
    private readonly IReadOnlyList<Colleague> _everybody = Read();

    public Task<IReadOnlyList<Colleague>> FindAsync(string query, CancellationToken cancellation = default)
    {
        IReadOnlyList<Colleague> found = _everybody.Where(c => c.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                                                               || c.Department.Contains(query, StringComparison.OrdinalIgnoreCase))
                                                   .OrderBy(c => c.Name, StringComparer.Ordinal)
                                                   .Take(20)
                                                   .ToList();

        return Task.FromResult(found);
    }

    public Task<Colleague?> ReadAsync(string email, CancellationToken cancellation = default)
        => Task.FromResult(_everybody.FirstOrDefault(c => string.Equals(c.Email, email, StringComparison.OrdinalIgnoreCase)));

    private static IReadOnlyList<Colleague> Read()
    {
        var file = Environment.GetEnvironmentVariable("COLLEAGUES");

        if (!string.IsNullOrEmpty(file))
        {
            return JsonSerializer.Deserialize<List<Colleague>>(File.ReadAllText(file), new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? [];
        }

        return
        [
            new("Ada Example", "ada@example.com", "Design", "+1 555 0100"),
            new("Ben Example", "ben@example.com", "Finance"),
            new("Cleo Example", "cleo@example.com", "Design", "+1 555 0102")
        ];
    }
}
