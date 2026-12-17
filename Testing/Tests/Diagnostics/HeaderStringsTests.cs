using System.Text;

using GenHTTP.Api.Protocol;

using GenHTTP.Lambda.Infrastructure;

namespace GenHTTP.Lambda.Tests.Diagnostics;

/// <summary>
/// The values of headers that repeat, read into a string once: as the
/// reading asked for reads them, and shared.
/// </summary>
[TestClass]
public sealed class HeaderStringsTests
{

    private const string Agent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    [TestMethod]
    public void AValueSentAgainIsTheStringReadTheFirstTime()
    {
        var strings = new HeaderStrings();

        var first = strings.Of(Arrived(Agent), Plain);
        var again = strings.Of(Arrived(Agent), Plain);

        Assert.AreEqual(Agent, first, "read as the reading reads it");
        Assert.AreSame(first, again, "shared by the requests that send it");

        // whoever sends many values gets them all read, however they share the places kept
        for (var i = 0; i < 1000; i++)
        {
            var made = $"agent {i}";

            Assert.AreEqual(made, strings.Of(Arrived(made), Plain), "read as sent, whichever it pushed out");
        }

        Assert.AreEqual(Agent, strings.Of(Arrived(Agent), Plain), "and the first again, after it may have been pushed out");

        // too long to be kept, it is read every time
        var lengthy = new string('a', 2000);

        Assert.AreEqual(lengthy, strings.Of(Arrived(lengthy), Plain));
        Assert.AreEqual(lengthy, strings.Of(Arrived(lengthy), Plain));

        Assert.IsNull(strings.Of(null, Plain), "a header not sent is not read");
    }

    [TestMethod]
    public void TheSameValueReadTwoWaysIsReadEachWay()
    {
        var strings = new HeaderStrings();

        Assert.AreEqual(" ?0 ", strings.Of(Arrived(" ?0 "), Plain));
        Assert.AreEqual("?0", strings.Of(Arrived(" ?0 "), Trimmed), "kept as read the one way, it is read the other");
        Assert.AreEqual(" ?0 ", strings.Of(Arrived(" ?0 "), Plain), "and the first way again");

        Assert.IsNull(strings.Of(Arrived("   "), Trimmed), "a reading may make nothing of a value");
        Assert.IsNull(strings.Of(Arrived("   "), Trimmed), "and that is kept too");
    }

    private static string Plain(ByteString sent) => sent.ToString();

    private static string? Trimmed(ByteString sent) => string.IsNullOrWhiteSpace(sent.ToString()) ? null : sent.ToString().Trim();

    private static ByteString Arrived(string value) => new(Encoding.UTF8.GetBytes(value));

}
