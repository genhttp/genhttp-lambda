using Acme.Orders;

using GenHTTP.Lambda.Api.Capabilities;

namespace GenHTTP.Lambda.Tests.Infrastructure;

/// <summary>
/// What <see cref="OrdersCapability"/> hands a lambda: the order system, as
/// far as a test needs one.
/// </summary>
/// <remarks>
/// It leads to the capability, which the host made: severed as its platform
/// is gone, it lets go of it and refuses, as a binding of the host's should.
/// </remarks>
/// <param name="count">What the system answers with</param>
/// <param name="severed">Told once it is severed</param>
public sealed class OrdersStub(Func<int> count, Action severed) : IOrders, ISeverable
{
    private Func<int>? _count = count;

    public Task<int> CountAsync() => _count is { } answer ? Task.FromResult(answer()) : throw new InvalidOperationException("The orders are not available here.");

    public void Sever()
    {
        _count = null;
        severed();
    }

}
