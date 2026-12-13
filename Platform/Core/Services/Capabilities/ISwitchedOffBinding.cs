using GenHTTP.Lambda.Api;

namespace GenHTTP.Lambda.Services.Capabilities;

/// <summary>
/// A capability of the platform's own whose contract says what it does while
/// its owner switched it off - other than refusing every call, which is what
/// a lambda is handed for any other (<see cref="SwitchedOff"/>).
/// </summary>
/// <remarks>
/// Not part of the contracts a host implements: what a lambda written before
/// capabilities could rely on, kept as it was.
/// </remarks>
internal interface ISwitchedOffBinding
{

    /// <summary>
    /// What the lambda is handed while the capability is switched off.
    /// </summary>
    /// <param name="reason">Why it is off and how to switch it on, for whatever is refused</param>
    object SwitchedOff(DataScope scope, string reason);

}
