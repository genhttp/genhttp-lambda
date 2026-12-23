using System.ComponentModel.DataAnnotations;

using GenHTTP.Api.Content.Documentation;
using GenHTTP.Api.Protocol;

using GenHTTP.Lambda.Configuration;
using GenHTTP.Lambda.Infrastructure;
using GenHTTP.Lambda.Services.Blocking;
using GenHTTP.Lambda.Services.Meta;

using GenHTTP.Modules.Mcp;

using Microsoft.Extensions.Logging;

namespace GenHTTP.Lambda.Mcp;

/// <summary>
/// Address blocks, for the operator.
/// </summary>
internal sealed class SecurityOperatorTools(OperatorToolRunner runner, IAddressBlocks blocks, LambdaOptions options,
                                          ILogger<SecurityOperatorTools> logger)
{

    #region Tools

    [Tool("list_address_blocks", Title = "List the blocked addresses", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Summary("The blocked addresses, newest first: each refused before anything else is done for it, on the platform and at every lambda, apart from the administration panel and this endpoint - and let go of two weeks after it was blocked. With the lambda it was blocked with, the reason and what it refused since the server came up, and caller: the address this call came from, as a block would cover it.")]
    public ValueTask<object> ListAddressBlocks(IRequest request)
        => runner.RunAsync(request, OperatorSteps.Of("list_address_blocks"), () => BlocksAsync(request));

    [Tool("remove_address_block", Title = "Lift an address block", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Summary("Lifts the block of an address, by its id from list_address_blocks, before it lapses by itself. The lambda it was blocked with stays as it is.")]
    public ValueTask<object> RemoveAddressBlock(IRequest request,
                                                [Summary("The id of the block, from list_address_blocks."), Range(1, long.MaxValue)] long id)
        => runner.RunAsync(request, OperatorSteps.Of("remove_address_block", about: $"#{id}"), () => RemoveBlockAsync(id));

    #endregion

    #region Implementation

    private ValueTask<object> BlocksAsync(IRequest request)
    {
        logger.LogInformation("Listed address blocks by operator");

        return ValueTask.FromResult<object>(new
        {
            blocks = blocks.List().Select(b => new { b.Id, b.Address, b.Reason, lambda = b.PublicKey, b.Created, b.Expires, b.Refused, b.LastRefused }),
            caller = NetworkAddress.CallerRange(request, options)
        });
    }

    private async ValueTask<object> RemoveBlockAsync(long id)
    {
        if (!await blocks.RemoveAsync(id))
        {
            throw LambdaException.NotFound($"There is no block #{id}. It may have been lifted already, or let go of by itself.");
        }

        logger.AddressBlockRemoved(id);

        return new { ok = true, removed = id };
    }

    #endregion

}
