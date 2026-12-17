using GenHTTP.Lambda.Services.Background;

namespace GenHTTP.Lambda.Tests.Operator;

/// <summary>
/// When a job of the platform failing is a problem, and when its success
/// ends one.
/// </summary>
[TestClass]
public sealed class JobStreakTests
{

    [TestMethod]
    public void FailingInARowIsAProblemAndASuccessEndsIt()
    {
        var streak = new JobStreak();

        Assert.IsTrue(streak.Succeeded(), "the first success of a server ends what may be left from before it");
        Assert.IsFalse(streak.Succeeded(), "and the next ones end nothing");

        for (var failed = 1; failed < JobStreak.Problem; failed++)
        {
            Assert.IsFalse(streak.Failed(), $"failing {failed} time(s) in a row is no problem yet");
        }

        Assert.IsTrue(streak.Failed(), $"failing {JobStreak.Problem} times in a row is");
        Assert.IsTrue(streak.Failed(), "and stays one");
        Assert.AreEqual(JobStreak.Problem + 1, streak.InARow);

        Assert.IsTrue(streak.Succeeded(), "a success after failures ends it");
        Assert.AreEqual(0, streak.InARow);

        Assert.IsFalse(streak.Failed(), "and the count starts again");
        Assert.IsTrue(streak.Succeeded(), "a success after a failure ends whatever may be");
    }

}
