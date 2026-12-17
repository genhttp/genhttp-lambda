using GenHTTP.Lambda.Services.Deployment.Model;

namespace GenHTTP.Lambda.Tests.Capabilities;

/// <summary>
/// What a lambda is built with is compared by what it says, not by which
/// instance says it: serving reads the settings anew whenever what it holds
/// about a lambda goes stale, and a build - or a build that failed - is kept
/// for the settings it was made with.
/// </summary>
[TestClass]
public sealed class BuildSettingsTests
{

    [TestMethod]
    public void SettingsReadTwiceAreTheSame()
    {
        var first = new BuildSettings(["workspace", "database"], ["database"]);
        var again = new BuildSettings(["database", "workspace"], ["database"]);

        Assert.IsTrue(first == again, "the same capabilities, in another order, are the same settings");
        Assert.IsFalse(first != again);
        Assert.AreEqual(first.GetHashCode(), again.GetHashCode());

        var other = new BuildSettings(["workspace"], ["database"]);

        Assert.IsFalse(first == other, "granted less is other settings");
        Assert.IsTrue(first != other);

        Assert.IsTrue(other.Covers(first), "a build made with less serves where more is granted");
        Assert.IsFalse(first.Covers(other), "but not where something it was built with was taken away");

        Assert.IsTrue(first.Covers(first), "a build serves the settings it was made with");

        var some = new BuildSettings(["connectivity", "workspace"], []);

        Assert.IsTrue(some.Covers(new BuildSettings(["agent", "connectivity", "database", "workspace"], [])), "granted more on either side of what it has");
        Assert.IsFalse(some.Covers(new BuildSettings(["agent", "connectivity", "database"], [])), "the last of what it has taken away");
        Assert.IsFalse(some.Covers(new BuildSettings(["database", "workspace"], [])), "the first of what it has taken away");
        Assert.IsTrue(new BuildSettings([], []).Covers(some), "a build granted nothing serves wherever nothing is switched off");
        Assert.IsFalse(some.Covers(new BuildSettings(["connectivity", "workspace"], ["workspace"])), "nor where its owner switched something off since");

        BuildSettings? none = null;

        Assert.IsTrue(none == null);
        Assert.IsFalse(first == none);
    }

}
