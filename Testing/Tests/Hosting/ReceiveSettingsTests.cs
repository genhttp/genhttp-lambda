using GenHTTP.Lambda.Server;

namespace GenHTTP.Lambda.Tests.Hosting;

/// <summary>
/// How many reads the io_uring engine shares per reactor, as the environment
/// says - within what the engine can take.
/// </summary>
/// <remarks>
/// The environment belongs to the whole process, so these change it alone,
/// after the others, and put back what was there.
/// </remarks>
[TestClass]
[DoNotParallelize]
public sealed class ReceiveSettingsTests
{
    private const string Variable = "LAMBDA_RECEIVE_BUFFERS";

    private string? _before;

    [TestInitialize]
    public void Remember()
    {
        _before = Environment.GetEnvironmentVariable(Variable);
        Environment.SetEnvironmentVariable(Variable, null);
    }

    [TestCleanup]
    public void Restore() => Environment.SetEnvironmentVariable(Variable, _before);

    [TestMethod]
    public void WithoutBeingToldAReactorSharesAThousandReads()
    {
        Assert.AreEqual(1024, LambdaSettings.FromEnvironment().Server.Receiving());
    }

    [TestMethod]
    public void AReactorSharesTheReadsItIsTold()
    {
        Environment.SetEnvironmentVariable(Variable, "4096");

        Assert.AreEqual(4096, LambdaSettings.FromEnvironment().Server.Receiving());
    }

    [TestMethod]
    public void NumbersTheEngineCannotTakeAreRoundedUpToAPowerOfTwo()
    {
        Environment.SetEnvironmentVariable(Variable, "1000");

        Assert.AreEqual(1024, LambdaSettings.FromEnvironment().Server.Receiving());
    }

    [TestMethod]
    public void TooFewOrTooManyAreKeptWithinWhatTheEngineTakes()
    {
        Environment.SetEnvironmentVariable(Variable, "10");

        Assert.AreEqual(64, LambdaSettings.FromEnvironment().Server.Receiving(), "too few reads are raised to 64");

        Environment.SetEnvironmentVariable(Variable, "100000");

        Assert.AreEqual(32768, LambdaSettings.FromEnvironment().Server.Receiving(), "too many reads are lowered to 32768");
    }

}
