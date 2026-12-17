using System.Text;

using GenHTTP.Api.Protocol;

using GenHTTP.Lambda.Infrastructure;

namespace GenHTTP.Lambda.Tests.Diagnostics;

/// <summary>
/// The values of headers that repeat, made a string once: read as they were
/// read before, and shared.
/// </summary>
[TestClass]
public sealed class HeaderStringsTests
{

    private const string Agent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    [TestMethod]
    public void AValueSentAgainIsTheStringMadeTheFirstTime()
    {
        var strings = new HeaderStrings();

        var first = strings.Of(Arrived(Agent), 200, trim: true);
        var again = strings.Of(Arrived(Agent), 200, trim: true);

        Assert.AreEqual(Agent, first, "read as sent");
        Assert.AreSame(first, again, "shared by the requests that send it");

        // whoever sends many values gets them all read, however they share the places kept
        for (var i = 0; i < 1000; i++)
        {
            var made = $"agent {i}";

            Assert.AreEqual(made, strings.Of(Arrived(made), 200, trim: true), "read as sent, whichever it pushed out");
        }

        Assert.AreEqual(Agent, strings.Of(Arrived(Agent), 200, trim: true), "and the first again, after it may have been pushed out");
    }

    [TestMethod]
    public void AValueIsReadAsItsStringWas()
    {
        var strings = new HeaderStrings();

        // as the agent of a caller was: trimmed, nothing where blank, cut to the length kept
        Assert.AreEqual("curl/8.5", strings.Of(Arrived("  curl/8.5 "), 200, trim: true));
        Assert.IsNull(strings.Of(Arrived("   "), 200, trim: true), "blanks are no agent");
        Assert.IsNull(strings.Of(Arrived(""), 200, trim: true), "nor is nothing");
        Assert.IsNull(strings.Of(null, 200, trim: true), "nor a header not sent");
        Assert.AreEqual(new string('a', 200), strings.Of(Arrived(new string('a', 300)), 200, trim: true));

        // as the hints of a browser were: cut, but kept as sent
        Assert.AreEqual(" ?0 ", strings.Of(Arrived(" ?0 "), 200, trim: false));
        Assert.AreEqual("", strings.Of(Arrived(""), 200, trim: false), "a hint sent empty is one sent");

        // the same value read two ways is read each way
        Assert.AreEqual("?0", strings.Of(Arrived(" ?0 "), 200, trim: true), "kept as read the other way, it is read this way");
        Assert.AreEqual(" ?", strings.Of(Arrived(" ?0 "), 2, trim: false), "and cut to what is asked");

        // what is no ASCII is read as GenHTTP reads it, and so is a value too long for the stack
        foreach (var sent in new[] { "Bücher-Agent/1.0", "  " + new string('b', 2000) + "  " })
        {
            var arrived = Arrived(sent);

            var before = arrived.ToString().Trim();

            Assert.AreEqual(before.Length <= 200 ? before : before[..200], strings.Of(arrived, 200, trim: true), $"'{sent[..10]}…' reads differently");
        }
    }

    private static ByteString Arrived(string value) => new(Encoding.UTF8.GetBytes(value));

}
