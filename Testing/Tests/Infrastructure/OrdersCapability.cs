using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.Loader;

using Acme.Orders;

using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Api.Capabilities;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace GenHTTP.Lambda.Tests.Infrastructure;

/// <summary>
/// A capability a host adds: the order system of an organization, which
/// lambdas reach as <c>Orders</c> and which keeps data for each of them.
/// </summary>
/// <remarks>
/// A fake of a system outside the process, the way the tests fake one: it
/// keeps nothing but the count it answers with, and writes down what the
/// platform asked of it, so a test can see which data it was told to copy,
/// keep or delete. Besides its contract - a package of the host's, among the
/// assemblies of the process - it hands lambdas an assembly it loads itself,
/// as one loading a plugin would, which the process has not.
/// </remarks>
/// <param name="enabledByDefault">Whether a lambda has it until its owner decides otherwise - a system that keeps something of a lambda's from its first order on, say</param>
/// <param name="bound">Whether lambdas reach the system through a member of their own, or only get the library it brings - how the shop writes its orders</param>
public sealed class OrdersCapability(bool enabledByDefault = true, bool bound = true) : IStatefulCapability, ICapabilityBuilder
{

    /// <summary>
    /// What the capability is called.
    /// </summary>
    public const string Key = "orders";

    /// <summary>
    /// The source of the contract, which a project exported from a lambda
    /// carries in place of a package - as it was compiled into its assembly.
    /// </summary>
    public static string ContractSource { get; } = ReadContract();

    /// <summary>
    /// What a project exported from a lambda implements the contract with:
    /// a count read from the environment.
    /// </summary>
    public const string LocalSource = """
        namespace Platform;

        /// <summary>The orders, here: as many as ORDERS says.</summary>
        public sealed class LocalOrders : Acme.Orders.IOrders
        {
            public System.Threading.Tasks.Task<int> CountAsync()
                => System.Threading.Tasks.Task.FromResult(int.TryParse(System.Environment.GetEnvironmentVariable("ORDERS"), out var count) ? count : 0);
        }

        """;

    /// <summary>
    /// How the shop says a number of orders: the assembly the capability
    /// loads itself, and the source an exported project carries of it.
    /// </summary>
    public const string FormattingSource = """
        namespace Acme.Orders.Formatting;

        /// <summary>How the shop says a number of orders.</summary>
        public static class OrderFormat
        {
            public static string Of(int count) => count == 1 ? "1 order" : $"{count} orders";

            /// <summary>The number as the order system keeps it, which its surface refuses.</summary>
            public static string Raw(int count) => count.ToString();
        }

        """;

    /// <summary>
    /// What the assembly of the formatting holds besides, which the surface of
    /// the capability does not offer.
    /// </summary>
    private const string LedgerSource = """
        namespace Acme.Orders.Ledger;

        public static class Books
        {
            public static int Total => 3;
        }

        """;

    /// <summary>
    /// Compiled once per process: an assembly of a name is loaded once.
    /// </summary>
    private static readonly Lazy<Assembly> Formatting = new(EmitFormatting);

    #region Get-/Setters

    /// <summary>
    /// How many orders there are.
    /// </summary>
    public int Count { get; set; } = 3;

    /// <summary>
    /// What the platform asked of it, in order: <c>copy 4 4/7</c>, <c>delete 4/7</c>, <c>delete all 4</c>.
    /// </summary>
    public ConcurrentQueue<string> Calls { get; } = new();

    /// <summary>
    /// Why the order system does not answer, while it does not: what it is
    /// asked to delete then fails, as a system that is down fails it.
    /// </summary>
    public string? Unreachable { get; set; }

    public string Id => Key;

    public CapabilityInfo Info { get; } = new("Orders", "The orders of the shop, as its order system keeps them.", RequestHint: "which orders the app shows, and to whom");

    public CapabilityCompilation Compilation => bound
        ? new([Formatting.Value], ["Acme.Orders", "Acme.Orders.Formatting"], Surface, new CapabilityBinding("Orders", typeof(IOrders)))
        : new([Formatting.Value], ["Acme.Orders.Formatting"], Surface);

    /// <summary>
    /// The formatting, and not the ledger beside it in its assembly; nor the
    /// number as the order system keeps it.
    /// </summary>
    private static CapabilitySurface Surface => new([], ["Acme.Orders.Formatting"], [], CapabilityClaim.Nothing,
                                                    [Formatting.Value.GetType("Acme.Orders.Formatting.OrderFormat")!.GetMethod("Raw")!]);

    public CapabilityExport Export => bound
        ? new([], [new CapabilityFile("Orders/IOrders.cs", ContractSource), new CapabilityFile("Orders/LocalOrders.cs", LocalSource),
                   new CapabilityFile("Orders/OrderFormat.cs", FormattingSource)],
              "new LocalOrders()")
        : new([], [new CapabilityFile("Orders/OrderFormat.cs", FormattingSource)]);

    public bool EnabledByDefault => enabledByDefault;

    #endregion

    #region Functionality

    public ICapability Build(CapabilityContext context) => this;

    public string Guide(CapabilityGuideContext context) => "The orders of the shop: `await Orders.CountAsync()`.";

    public object? Bind(DataScope scope) => new OrdersStub(() => Count, () => Calls.Enqueue($"sever {Of(scope)}"));

    public ValueTask ActivateAsync(DataScope scope, CancellationToken cancellation = default) => Record($"activate {Of(scope)}");

    public ValueTask DeactivateAsync(long lambdaId, CancellationToken cancellation = default) => Record($"deactivate {lambdaId}");

    public ValueTask CopyAsync(DataScope source, DataScope target, CancellationToken cancellation = default) => Record($"copy {Of(source)} {Of(target)}");

    public ValueTask DeleteScopeAsync(DataScope scope, CancellationToken cancellation = default)
        => Unreachable is { } down ? throw new IOException(down) : Record($"delete {Of(scope)}");

    public ValueTask DeleteAllAsync(long lambdaId, CancellationToken cancellation = default)
        => Unreachable is { } down ? throw new IOException(down) : Record($"delete all {lambdaId}");

    public ValueTask<CapabilityUsage> UsageAsync(DataScope scope, CancellationToken cancellation = default)
    {
        Calls.Enqueue($"usage {Of(scope)}");
        return ValueTask.FromResult(new CapabilityUsage(0, Count));
    }

    #endregion

    #region Helpers

    private ValueTask Record(string call)
    {
        Calls.Enqueue(call);
        return ValueTask.CompletedTask;
    }

    private static Assembly EmitFormatting()
    {
        var directory = Path.Combine(Path.GetTempPath(), "genhttp-lambda-tests", $"formatting-{Guid.NewGuid():n}");

        Directory.CreateDirectory(directory);

        var file = Path.Combine(directory, "Acme.Orders.Formatting.dll");

        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                                                                                      .Where(p => Path.GetFileName(p) is "System.Runtime.dll" or "System.Private.CoreLib.dll")
                                                                                      .Select(p => MetadataReference.CreateFromFile(p));

        var emitted = CSharpCompilation.Create("Acme.Orders.Formatting", [CSharpSyntaxTree.ParseText(FormattingSource), CSharpSyntaxTree.ParseText(LedgerSource)], references,
                                               new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary))
                                       .Emit(file);

        if (!emitted.Success)
        {
            throw new InvalidOperationException("The formatting of the orders does not compile: " + string.Join("; ", emitted.Diagnostics));
        }

        return AssemblyLoadContext.Default.LoadFromAssemblyPath(file);
    }

    private static string ReadContract()
    {
        using var stream = typeof(OrdersCapability).Assembly.GetManifestResourceStream("Acme.Orders.IOrders.cs")!;

        using var reader = new StreamReader(stream);

        return reader.ReadToEnd().ReplaceLineEndings("\n");
    }

    private static string Of(DataScope scope) => scope.FeatureId is { } feature ? $"{scope.LambdaId}/{feature}" : $"{scope.LambdaId}";

    #endregion

}
