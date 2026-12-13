using Acme.Orders;

namespace GenHTTP.Lambda.Tests.Infrastructure;

/// <summary>
/// What <see cref="OrdersCapability"/> hands a lambda: the order system, as
/// far as a test needs one.
/// </summary>
public sealed class OrdersStub(Func<int> count) : IOrders
{

    public Task<int> CountAsync() => Task.FromResult(count());

}
