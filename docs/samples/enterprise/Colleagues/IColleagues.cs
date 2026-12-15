#nullable enable

using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Acme.Colleagues;

/// <summary>
/// The organization's staff directory, read only: the people who work here,
/// found by their name or their team.
/// </summary>
public interface IColleagues
{

    /// <summary>
    /// The colleagues whose name or department contains what was asked for,
    /// ignoring case - at most twenty, by name.
    /// </summary>
    Task<IReadOnlyList<Colleague>> FindAsync(string query, CancellationToken cancellation = default);

    /// <summary>
    /// The colleague with this email address, or none.
    /// </summary>
    Task<Colleague?> ReadAsync(string email, CancellationToken cancellation = default);

}
