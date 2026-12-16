namespace Acme.Orders.Exposing;

/// <summary>
/// A contract that hands a lambda what it may not use: the client of another
/// capability, and an assembly, which reflection reaches the host through.
/// </summary>
/// <remarks>
/// Never installed for lambdas: the platform refuses to start with a
/// capability bound to it, saying which member hands over what.
/// </remarks>
public interface IExposingOrders
{
    System.Net.Http.HttpClient Client { get; }

    System.Threading.Tasks.Task<System.Reflection.Assembly> OriginAsync();
}
