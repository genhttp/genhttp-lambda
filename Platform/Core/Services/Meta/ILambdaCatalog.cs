using GenHTTP.Lambda.Data.Entities;
using GenHTTP.Lambda.Services.Meta.Model;

namespace GenHTTP.Lambda.Services.Meta;

/// <summary>
/// Creates, reads, lists, counts, deletes and sweeps lambdas.
/// </summary>
public interface ILambdaCatalog
{

    /// <summary>
    /// Creates a new lambda, generating a public key if none was requested and
    /// seeding it with the given template (the default one if none was named).
    /// </summary>
    /// <param name="view">How its editor opens for somebody who has not chosen a view of their own</param>
    ValueTask<LambdaInfo> CreateAsync(string? publicKey, string? template = null, EditorView view = EditorView.Full, VersionAuthor? author = null,
                                      CancellationToken cancellation = default);

    /// <summary>
    /// Reads a lambda by the private key of its editor.
    /// </summary>
    ValueTask<LambdaInfo?> GetAsync(string privateKey, CancellationToken cancellation = default);

    /// <summary>
    /// Changes how the editor of the lambda opens for somebody who has not
    /// chosen a view of their own.
    /// </summary>
    ValueTask<LambdaInfo> ChangeViewAsync(string privateKey, EditorView view, VersionAuthor? author = null, CancellationToken cancellation = default);

    /// <summary>
    /// Removes the lambda, its versions and its workspace.
    /// </summary>
    /// <param name="origin">Who is asking: the operator may delete a lambda they blocked, its owner may not</param>
    ValueTask DeleteAsync(string privateKey, VersionOrigin? origin = null);

    /// <summary>
    /// One page of the lambdas on the installation, narrowed and ordered as asked.
    /// </summary>
    /// <remarks>
    /// An order by what is counted in memory (<see cref="LambdaOrder.Requests"/>,
    /// <see cref="LambdaOrder.Errors"/>) is not the catalog's to know: it lists
    /// those the newest first, and <see cref="ListRankedAsync"/> is given the counts.
    /// </remarks>
    ValueTask<LambdaPage> ListAsync(LambdaQuery query, int skip = 0, int take = int.MaxValue, CancellationToken cancellation = default);

    /// <summary>
    /// One page of the lambdas on the installation, narrowed as asked and
    /// ordered by a rank the caller holds - by public key, the highest first,
    /// a lambda without one as zero, the newest first among equals.
    /// </summary>
    /// <remarks>
    /// For what the platform counts in memory rather than keeps: the matched
    /// lambdas are ranked by their keys and only the page is read in full, so
    /// the page is still cut from everything the filters left.
    /// </remarks>
    ValueTask<LambdaPage> ListRankedAsync(LambdaQuery query, IReadOnlyDictionary<string, long> ranks, int skip = 0, int take = int.MaxValue,
                                          CancellationToken cancellation = default);

    /// <summary>
    /// Which of the platform's features a lambda uses, for the operator's page of it.
    /// </summary>
    ValueTask<LambdaUses> GetUsesAsync(string privateKey, CancellationToken cancellation = default);

    /// <summary>
    /// Counts the lambdas, the deployed ones and the versions kept for them.
    /// </summary>
    ValueTask<LambdaCounts> CountAsync(CancellationToken cancellation = default);

    /// <summary>
    /// What has been happening on the installation, counted by day, oldest first.
    /// </summary>
    /// <param name="days">How far back to go</param>
    ValueTask<EventHistory> GetEventsAsync(int days, CancellationToken cancellation = default);

    /// <summary>
    /// Undeploys and removes lambdas that have outlived their tier.
    /// </summary>
    ValueTask<MaintenanceReport> RunMaintenanceAsync(DateTime now, CancellationToken cancellation = default);

}
