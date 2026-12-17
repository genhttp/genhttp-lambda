using GenHTTP.Lambda.Services.Diagnostics;

namespace GenHTTP.Lambda.Tests.Diagnostics;

/// <summary>
/// The callers the log names, one for every visitor.
/// </summary>
[TestClass]
public sealed class LogCallersTests
{

    [TestMethod]
    public void AVisitorIsNamedByTheSameCallerAsBefore()
    {
        var callers = new LogCallers();

        // as the requests of a visitor have them: the agent and the domain the same strings
        var agent = new string("Mozilla/5.0 (X11; Linux x86_64)".AsSpan());
        var domain = new string("quiz.genhttp.run".AsSpan());

        var first = callers.Of("203.0.113.7", agent, "CH", null, domain);

        Assert.AreSame(first, callers.Of(new string("203.0.113.7".AsSpan()), agent, "CH", null, domain), "the same visitor again, the address read anew");

        Assert.AreEqual("203.0.113.7", first.Address);
        Assert.AreEqual(agent, first.Agent);
        Assert.AreEqual("CH", first.Country);
        Assert.IsNull(first.Place);
        Assert.AreEqual(domain, first.Domain);

        // whatever differs is somebody else, named as they are
        var other = callers.Of("203.0.113.8", agent, "CH", null, domain);

        Assert.AreEqual("203.0.113.8", other.Address, "another address");
        Assert.AreEqual("DE", callers.Of("203.0.113.7", agent, "DE", null, domain).Country, "another country");
        Assert.AreEqual("Zürich", callers.Of("203.0.113.7", agent, "CH", "Zürich", domain).Place, "another place");
        Assert.IsNull(callers.Of("203.0.113.7", agent, "CH", null, null).Domain, "no domain");
        Assert.IsNull(callers.Of(null, null, null, null, null).Agent, "nothing known");

        // an agent that is not the string shared is named all the same, by a caller of its own
        var copy = new string(agent.AsSpan());

        var named = callers.Of("203.0.113.7", copy, "CH", null, domain);

        Assert.AreEqual(agent, named.Agent);
        Assert.AreSame(copy, named.Agent);

        // many visitors take turns at the places kept, each named as they are
        for (var i = 0; i < 1000; i++)
        {
            var address = $"198.51.100.{i % 256}";

            Assert.AreEqual(address, callers.Of(address, agent, "CH", null, domain).Address);
        }
    }

}
