namespace Acme.Orders;

/// <summary>The orders of the shop, as its order system keeps them.</summary>
public interface IOrders
{
    System.Threading.Tasks.Task<int> CountAsync();
}
