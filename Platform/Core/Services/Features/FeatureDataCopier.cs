using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Capabilities;
using GenHTTP.Lambda.Infrastructure;
using GenHTTP.Lambda.Services.Capabilities;
using GenHTTP.Lambda.Services.Problems;

using Microsoft.Extensions.Logging;

namespace GenHTTP.Lambda.Services.Features;

/// <summary>
/// Copies a lambda's data into a feature and removes that copy again when the
/// feature ends - of every capability that keeps data.
/// </summary>
/// <remarks>
/// Kept apart from the feature's turn to change, which a save would otherwise
/// wait for across what can be gigabytes of workspace or database content:
/// copies into the same feature serialize on a <see cref="Turns"/> of their
/// own so two concurrent refreshes never overwrite each other's staging.
/// </remarks>
public sealed class FeatureDataCopier(ICapabilityCatalog capabilities, IProblemReporter problems, ILogger<FeatureDataCopier> logger)
{
    private readonly Turns _copying = new();

    #region Functionality

    /// <summary>
    /// Copies the data of the lambda into the feature as it is now, so trying
    /// the feature cannot touch what the lambda's visitors keep.
    /// </summary>
    /// <remarks>
    /// The workspace and the database can be gigabytes, so the capabilities
    /// copy away from the reactor, in the feature's turn to be copied - not
    /// in its turn to change, which a save would wait for meanwhile. One that
    /// fails fails the copy: a feature without its copy of the data would
    /// work on the lambda's own, so what asked for it takes it back.
    /// </remarks>
    /// <param name="active">The capabilities keeping data that are switched on for the lambda</param>
    public async ValueTask CopyAsync(long lambdaId, long featureId, IReadOnlyList<IStatefulCapability> active, CancellationToken cancellation = default)
    {
        using var turn = await _copying.TakeAsync(featureId, cancellation);

        var (source, target) = (new DataScope(lambdaId), new DataScope(lambdaId, featureId));

        // the database so the preview can change its records - and its
        // schema - and the secrets so it can call what the lambda calls,
        // without the lambda's visitors noticing
        foreach (var capability in active)
        {
            await capability.CopyAsync(source, target, cancellation);
        }
    }

    /// <summary>
    /// Removes a feature's copy of the data wherever the capabilities keep it,
    /// letting go of the connections to its database before its folder goes.
    /// </summary>
    /// <remarks>
    /// Of every capability that keeps data, switched on or not, since one may
    /// have been switched off since the copy was made. One that fails is
    /// logged and does not keep the others from removing theirs: what asks
    /// for this has ended the feature, or is taking it back, and cannot wait
    /// for a system that is not there.
    /// </remarks>
    public async ValueTask RemoveAsync(long lambdaId, long featureId)
    {
        var scope = new DataScope(lambdaId, featureId);

        foreach (var capability in capabilities.Installed.OfType<IStatefulCapability>())
        {
            try
            {
                await capability.DeleteScopeAsync(scope);
            }
            catch (Exception e)
            {
                logger.LogError(e, "Failed to remove the copy of capability {Capability} of feature #{FeatureId} of lambda #{LambdaId}", capability.Id, featureId, lambdaId);

                // nothing asks for it again: the operator's to remove by hand
                problems.Notice(ProblemNotices.DraftData(capability.Id, lambdaId, featureId, e.Message));
            }
        }
    }

    #endregion

}
