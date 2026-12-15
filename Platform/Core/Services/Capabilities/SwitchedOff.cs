using System.Reflection;

namespace GenHTTP.Lambda.Services.Capabilities;

/// <summary>
/// What a lambda is handed for a capability its owner switched off: the
/// contract, refusing every call with the reason and how to switch it on.
/// </summary>
/// <remarks>
/// Code that names a capability it may use compiles whether it is switched
/// on or not, so switching it does not break a build - only what is called
/// fails, with what the stack trace in the log then says. Whether it is on is
/// part of what the lambda is built with, so switching it restarts the lambda
/// on its next request, with the real thing or this. Made for any contract,
/// since what refuses knows nothing of what it stands in for.
/// </remarks>
public class SwitchedOff : DispatchProxy
{
    private string _reason = string.Empty;

    /// <summary>
    /// A stand-in for the given contract that refuses every call with the
    /// given reason.
    /// </summary>
    public static object For(Type contract, string reason)
    {
        var created = Create(contract, typeof(SwitchedOff));

        ((SwitchedOff)created)._reason = reason;

        return created;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => throw new InvalidOperationException(_reason);

}
