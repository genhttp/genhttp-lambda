using Acme.Colleagues;

namespace GenHTTP.Lambda.Enterprise;

/// <summary>
/// The organization's directory of the people who work here, as the host
/// reaches it - an LDAP server or Microsoft Graph in a real installation,
/// a few made-up people in this sample.
/// </summary>
/// <remarks>
/// Registered in the host's services and taken from there as the capability
/// is built (<see cref="ColleaguesCapability"/>), so it is made once and
/// shared by every lambda allowed to use it - as a client of a real directory
/// would be, with its address and account configured where the host is.
/// </remarks>
public sealed class StaffDirectory : IColleagues
{
    private static readonly Colleague[] Everybody =
    [
        new("Ada Example", "ada@example.com", "Design", "+1 555 0100"),
        new("Ben Example", "ben@example.com", "Finance"),
        new("Cleo Example", "cleo@example.com", "Design", "+1 555 0102"),
        new("Dan Example", "dan@example.com", "Facilities", "+1 555 0103")
    ];

    public Task<IReadOnlyList<Colleague>> FindAsync(string query, CancellationToken cancellation = default)
    {
        IReadOnlyList<Colleague> found = Everybody.Where(c => c.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                                                              || c.Department.Contains(query, StringComparison.OrdinalIgnoreCase))
                                                  .OrderBy(c => c.Name, StringComparer.Ordinal)
                                                  .Take(20)
                                                  .ToList();

        return Task.FromResult(found);
    }

    public Task<Colleague?> ReadAsync(string email, CancellationToken cancellation = default)
        => Task.FromResult(Everybody.FirstOrDefault(c => string.Equals(c.Email, email, StringComparison.OrdinalIgnoreCase)));

}
