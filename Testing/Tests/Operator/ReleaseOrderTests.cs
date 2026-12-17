using GenHTTP.Lambda.Services.Problems;

namespace GenHTTP.Lambda.Tests.Operator;

/// <summary>
/// Which of two releases is the newer, as a problem is taken for healed
/// while an installation is updated.
/// </summary>
[TestClass]
public sealed class ReleaseOrderTests
{

    [TestMethod]
    public void ReleasesAreOrderedAsSemanticVersions()
    {
        // each older than the next
        string[] ordered = ["0.9.0", "0.17.0-beta", "0.17.0-beta.2", "0.17.0-beta.10", "0.17.0-rc.1", "0.17.0", "0.17.1", "0.18.0", "1.0.0"];

        for (var i = 0; i < ordered.Length - 1; i++)
        {
            Assert.IsLessThan(0, ReleaseOrder.Compare(ordered[i], ordered[i + 1]), $"{ordered[i]} comes before {ordered[i + 1]}");
            Assert.IsGreaterThan(0, ReleaseOrder.Compare(ordered[i + 1], ordered[i]), $"{ordered[i + 1]} comes after {ordered[i]}");
        }

        foreach (var (left, right) in new[] { ("0.17.0", "0.17.0"), ("0.17.0+abc", "0.17.0+def"), ("v0.17.0", "0.17.0"), ("0.17", "0.17.0") })
        {
            Assert.AreEqual(0, ReleaseOrder.Compare(left, right), $"{left} is the release {right} is");
        }

        Assert.AreEqual("0.18.0", ReleaseOrder.Newer("0.18.0", "0.9.0"), "by number, not as text");
        Assert.AreEqual("0.18.0", ReleaseOrder.Newer("0.9.0", "0.18.0"));
    }

    [TestMethod]
    public void AReleaseNamedOddlyIsOrderedRatherThanRefused()
    {
        // older than every release, so what it builds heals nothing a release saw fail
        Assert.IsGreaterThan(0, ReleaseOrder.Compare("0.0.1", "development"), "a build named by its host is older than any release");
        Assert.IsLessThan(0, ReleaseOrder.Compare("development", "0.0.1"));
        Assert.IsGreaterThan(0, ReleaseOrder.Compare("0.17.0", null), "and so is one without a name");
        Assert.AreEqual(0, ReleaseOrder.Compare(null, ""), "nothing is nothing");
    }

}
