#nullable enable

namespace Acme.Colleagues;

/// <summary>
/// Somebody who works here, as the directory lists them.
/// </summary>
/// <param name="Name">Their full name</param>
/// <param name="Email">Their work email address</param>
/// <param name="Department">The team they belong to</param>
/// <param name="Phone">Their work phone number, if they have one</param>
public sealed record Colleague(string Name, string Email, string Department, string? Phone = null);
