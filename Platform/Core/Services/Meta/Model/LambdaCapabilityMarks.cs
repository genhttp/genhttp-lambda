namespace GenHTTP.Lambda.Services.Meta.Model;

/// <summary>
/// What the panel's list marks of a lambda's capabilities, beside the data it
/// keeps (<see cref="LambdaUses"/>).
/// </summary>
/// <param name="Granted">The ids of those keeping no data that it may use - connecting, say - its tier's or the operator's</param>
/// <param name="Requested">The ids of those it asked for and waits for</param>
public sealed record LambdaCapabilityMarks(IReadOnlyList<string> Granted, IReadOnlyList<string> Requested);
