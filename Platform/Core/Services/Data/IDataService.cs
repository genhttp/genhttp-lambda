using GenHTTP.Lambda.Api.Capabilities;

namespace GenHTTP.Lambda.Services.Data;

/// <summary>
/// The data of a lambda: what each capability keeping data holds, and
/// switching them on and off.
/// </summary>
/// <remarks>
/// What is in the data of a capability is reached through the service for it -
/// the files of the workspace through the workspace service, the tables of the
/// database through the database service. This is the part every one shares,
/// so that the editor, the API and an agent can list the data of a lambda
/// without knowing each capability there is. Whether a lambda may switch one
/// on is the capability service's to say, which switches it through here.
/// </remarks>
public interface IDataService
{

    /// <summary>
    /// Every capability keeping data, as the lambda has it - or, where a
    /// feature is named, as that feature's copy of it is.
    /// </summary>
    ValueTask<IReadOnlyList<DataStoreInfo>> ListAsync(string privateKey, string? feature = null, CancellationToken cancellation = default);

    /// <summary>
    /// Whether each capability keeping data is switched on for a lambda, by
    /// its id - without measuring what it holds.
    /// </summary>
    ValueTask<IReadOnlyDictionary<string, bool>> SwitchedOnAsync(long lambdaId, CancellationToken cancellation = default);

    /// <summary>
    /// One capability keeping data, as the lambda has it.
    /// </summary>
    ValueTask<DataStoreInfo> GetAsync(string privateKey, string kind, CancellationToken cancellation = default);

    /// <summary>
    /// Switches a capability keeping data on or off for a lambda. Nothing
    /// happens if it is so already.
    /// </summary>
    /// <remarks>
    /// Switched on, it is made there before it is recorded as on, so the first
    /// request finds it. Switched off, it is recorded as off first and then
    /// deletes everything it held, the copies of the lambda's features
    /// included: deleting is the point rather than a side effect - a
    /// capability switched off holds nothing, so no data nobody can see is
    /// left lying about, and switching it on again starts empty.
    /// </remarks>
    /// <returns>Whether it changed</returns>
    ValueTask<bool> SwitchAsync(long lambdaId, IStatefulCapability capability, bool on, CancellationToken cancellation = default);

}
