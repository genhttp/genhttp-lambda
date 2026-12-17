using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Text;

using GenHTTP.Lambda.Services.Deployment.Model;
using GenHTTP.Lambda.Services.Guide;
using GenHTTP.Lambda.Tests.Infrastructure;

using Microsoft.Extensions.DependencyInjection;

namespace GenHTTP.Lambda.Tests.Capabilities;

/// <summary>
/// End-to-end acceptance and security tests for the implicit <c>Serializer</c>
/// platform capability (<c>ILambdaSerialization</c>): JSON, XML, YAML and
/// ProtoBuf round-trips, safe DOM trees, hardened bounds, runtime type
/// validation, CodeGuard guidance and standalone project export.
/// </summary>
[TestClass]
public sealed class SerializationCapabilityTests
{

    #region Acceptance

    /// <summary>
    /// Deploys a real lambda using <c>Serializer</c> across JSON, XML, YAML and
    /// ProtoBuf (in both <c>lambda.cs</c> and a helper file without extra
    /// usings), exercises its HTTP endpoints, and verifies its exported project
    /// builds cleanly with <c>LocalSerializer.cs</c>.
    /// </summary>
    [TestMethod]
    public async Task ALambdaSerializesAndParsesJsonXmlYamlAndProtobufThroughTheImplicitCapability()
    {
        await using var fixture = await LambdaFixture.CreateAsync();

        var lambda = await fixture.CreateLambdaAsync("ser-demo");

        var snippet = """
            return Inline.Create()
                .Get("json", async () => await SerializationHelper.RoundTripJsonAsync())
                .Get("xml", async () => await SerializationHelper.RoundTripXmlAsync())
                .Get("yaml", async () => await SerializationHelper.RoundTripYamlAsync())
                .Get("protobuf", async () => await SerializationHelper.RoundTripProtobufAsync())
                .Get("dom", () => SerializationHelper.InspectDom());
            """;

        var helper = """"
            public enum Priority { Low = 1, High = 2 }

            public sealed record NoteRecord(
                [property: SerializedName("note_title")] string Title,
                Priority Level,
                JsonData Meta,
                [property: SerializedIgnore] string Secret = "hidden");

            [SerializedName("item_entry")]
            public sealed class EntryModel
            {
                [SerializedName("display_name")]
                [SerializedOrder(1)]
                public string Name { get; set; } = "";

                [SerializedOrder(2)]
                public int Count { get; set; }

                [SerializedOrder(3)]
                public List<string> Tags { get; set; } = [];

                [SerializedIgnore]
                public string InternalNote { get; set; } = "ignored";
            }

            public sealed record RoundTripSummary(bool Ok, string Detail);

            public static class SerializationHelper
            {
                public static async Task<RoundTripSummary> RoundTripJsonAsync()
                {
                    var meta = JsonData.FromObject([
                        new KeyValuePair<string, JsonData>("active", JsonData.FromBoolean(true)),
                        new KeyValuePair<string, JsonData>("score", JsonData.FromNumber(99.5))
                    ]);

                    var note = new NoteRecord("Hello", Priority.High, meta, "top-secret");
                    var opts = new JsonOptions(Indented: true, EnumsAsStrings: true, IgnoreNulls: true, AllowTrailingCommas: true, AllowComments: true);

                    var text = Serializer.Json.Serialize(note, opts);
                    var bytes = Serializer.Json.SerializeBytes(note, opts);

                    await using var stream = new MemoryStream();
                    await Serializer.Json.SerializeAsync(stream, note, opts);
                    stream.Position = 0;

                    var fromString = Serializer.Json.Deserialize<NoteRecord>(text, opts)!;
                    var fromBytes = Serializer.Json.Deserialize<NoteRecord>(bytes.AsSpan(), opts)!;
                    var fromStream = (await Serializer.Json.DeserializeAsync<NoteRecord>(stream, opts))!;

                    var parsed = Serializer.Json.Parse(text, opts);
                    var fromTree = Serializer.Json.Deserialize<NoteRecord>(parsed, opts)!;
                    var anon = Serializer.Json.Serialize(new { Echo = "pong" });

                    var ok = text.Contains("\"note_title\"") && !text.Contains("top-secret") && text.Contains("\"High\"")
                          && fromString.Title == "Hello" && fromString.Level == Priority.High && fromString.Meta["active"]?.AsBoolean() == true
                          && fromBytes.Title == "Hello" && fromStream.Title == "Hello" && fromTree.Title == "Hello"
                          && anon == "{\"echo\":\"pong\"}";

                    return new RoundTripSummary(ok, $"{fromString.Title}:{fromString.Level}:{parsed["meta"]?["score"]?.AsDouble()}");
                }

                public static async Task<RoundTripSummary> RoundTripXmlAsync()
                {
                    var entry = new EntryModel { Name = "Widget", Count = 7, Tags = ["a", "b"], InternalNote = "secret" };
                    var opts = new XmlOptions(Indented: true, OmitDeclaration: false);

                    var xml = Serializer.Xml.Serialize(entry, opts);
                    var bytes = Serializer.Xml.SerializeBytes(entry, opts);

                    await using var stream = new MemoryStream();
                    await Serializer.Xml.SerializeAsync(stream, entry, opts);
                    stream.Position = 0;

                    var fromString = Serializer.Xml.Deserialize<EntryModel>(xml, opts)!;
                    var fromBytes = Serializer.Xml.Deserialize<EntryModel>(bytes.AsSpan(), opts)!;
                    var fromStream = (await Serializer.Xml.DeserializeAsync<EntryModel>(stream, opts))!;

                    var tree = new XmlData("feed", attributes: new Dictionary<string, string> { ["lang"] = "en" },
                                           elements: [new XmlData("item", "first", new Dictionary<string, string> { ["id"] = "1" }),
                                                      new XmlData("item", "second", new Dictionary<string, string> { ["id"] = "2" })],
                                           @namespace: "https://example.test/ns");

                    var formatted = Serializer.Xml.Format(tree, XmlOptions.Pretty);
                    var reparsed = Serializer.Xml.Parse(formatted);
                    var reparsedBytes = Serializer.Xml.Parse(Encoding.UTF8.GetBytes(formatted).AsSpan());

                    await using var xmlStream = new MemoryStream(Encoding.UTF8.GetBytes(formatted));
                    var reparsedStream = await Serializer.Xml.ParseAsync(xmlStream);

                    var ok = xml.Contains("display_name") && !xml.Contains("secret")
                          && fromString.Name == "Widget" && fromString.Count == 7 && fromString.Tags.Count == 2
                          && fromBytes.Name == "Widget" && fromStream.Name == "Widget"
                          && reparsed.Name == "feed" && reparsed.Namespace == "https://example.test/ns"
                          && reparsed.Attribute("lang") == "en" && reparsed.Element("item")?.Value == "first"
                          && reparsed.ElementsNamed("item").Count == 2 && reparsed.Descendants("item").Count() == 2
                          && reparsedBytes.Name == "feed" && reparsedStream.Name == "feed";

                    return new RoundTripSummary(ok, $"{fromString.Name}:{reparsed.ElementsNamed("item").Count}");
                }

                public static async Task<RoundTripSummary> RoundTripYamlAsync()
                {
                    var entry = new EntryModel { Name = "Gadget", Count = 12, Tags = ["x", "y"], InternalNote = "secret" };
                    var opts = new YamlOptions(Naming: YamlNaming.Underscored, IgnoreUnmatchedProperties: true, OmitNulls: true);

                    var yaml = Serializer.Yaml.Serialize(entry, opts);
                    var bytes = Serializer.Yaml.SerializeBytes(entry, opts);

                    await using var stream = new MemoryStream();
                    await Serializer.Yaml.SerializeAsync(stream, entry, opts);
                    stream.Position = 0;

                    var fromString = Serializer.Yaml.Deserialize<EntryModel>(yaml + "\nextra_ignored: true\n", opts)!;
                    var fromBytes = Serializer.Yaml.Deserialize<EntryModel>(bytes.AsSpan(), opts)!;
                    var fromStream = (await Serializer.Yaml.DeserializeAsync<EntryModel>(stream, opts))!;

                    var doc = "title: Demo\ncount: 42\nratio: 3.5\nflag: true\nempty: null\nquoted: \"123\"\nlist:\n  - one\n  - two\n";
                    var parsed = Serializer.Yaml.Parse(doc);
                    var parsedBytes = Serializer.Yaml.Parse(Encoding.UTF8.GetBytes(doc).AsSpan());

                    await using var yamlStream = new MemoryStream(Encoding.UTF8.GetBytes(doc));
                    var parsedStream = await Serializer.Yaml.ParseAsync(yamlStream);

                    var ok = yaml.Contains("display_name") && !yaml.Contains("secret")
                          && fromString.Name == "Gadget" && fromString.Count == 12 && fromBytes.Name == "Gadget" && fromStream.Name == "Gadget"
                          && parsed["title"]?.AsString() == "Demo" && parsed["count"]?.AsInt32() == 42
                          && parsed["ratio"]?.AsDouble() == 3.5 && parsed["flag"]?.AsBoolean() == true
                          && parsed["empty"]?.IsNull == true && parsed["quoted"]?.AsString() == "123"
                          && parsed["list"]?[1]?.AsString() == "two"
                          && parsedBytes["count"]?.AsInt32() == 42 && parsedStream["title"]?.AsString() == "Demo";

                    return new RoundTripSummary(ok, $"{fromString.Name}:{parsed["count"]?.AsInt32()}");
                }

                public static async Task<RoundTripSummary> RoundTripProtobufAsync()
                {
                    var entry = new EntryModel { Name = "Binary", Count = 99, Tags = ["p1", "p2"], InternalNote = "secret" };

                    var bytes = Serializer.Protobuf.Serialize(entry);

                    await using var stream = new MemoryStream();
                    await Serializer.Protobuf.SerializeAsync(stream, entry);
                    stream.Position = 0;

                    var fromArray = Serializer.Protobuf.Deserialize<EntryModel>(bytes)!;
                    var fromSpan = Serializer.Protobuf.Deserialize<EntryModel>(bytes.AsSpan())!;
                    var fromStream = (await Serializer.Protobuf.DeserializeAsync<EntryModel>(stream))!;

                    var ok = bytes.Length > 0
                          && fromArray.Name == "Binary" && fromArray.Count == 99 && fromArray.Tags.Count == 2 && fromArray.InternalNote == "ignored"
                          && fromSpan.Name == "Binary" && fromStream.Name == "Binary";

                    return new RoundTripSummary(ok, $"{fromArray.Name}:{bytes.Length}");
                }

                public static RoundTripSummary InspectDom()
                {
                    var guid = Guid.NewGuid();
                    var when = new DateTimeOffset(2026, 12, 17, 20, 0, 0, TimeSpan.Zero);
                    var raw = $$"""{"name":"Ada","age":36,"big":9000000000,"price":19.95,"id":"{{guid}}","at":"{{when:O}}","tags":["c#","net"],"nil":null}""";

                    var data = Serializer.Json.Parse(raw);
                    var found = data.TryGetProperty("name", out var nameNode);

                    var ok = found && nameNode?.AsString() == "Ada"
                          && data.Get("NAME", ignoreCase: true)?.AsString() == "Ada"
                          && data["age"]?.AsInt32() == 36
                          && data["big"]?.AsInt64() == 9_000_000_000L
                          && data["price"]?.AsDecimal() == 19.95m
                          && data["id"]?.AsGuid() == guid
                          && data["at"]?.AsDateTimeOffset() == when
                          && data["at"]?.AsDateTime() != null
                          && data["tags"]?.IsArray == true && data["tags"]?.Count == 2 && data["tags"]?[0]?.AsString() == "c#"
                          && data["nil"]?.IsNull == true && data.IsObject && data.Count == 8;

                    return new RoundTripSummary(ok, data.RawJson);
                }
            }
            """";

        await fixture.DeployAsync(lambda.PrivateKey, [new LambdaFile("lambda.cs", snippet), new LambdaFile("SerializationHelper.cs", helper)]);

        foreach (var route in new[] { "json", "xml", "yaml", "protobuf", "dom" })
        {
            using var response = await fixture.GetAsync($"{lambda.PublicUrl}{route}");
            var body = await response.Content.ReadAsStringAsync();

            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, $"route /{route} returned {response.StatusCode}: {body}");
            Assert.Contains("\"ok\":true", body, $"route /{route} did not pass round-trip: {body}");
        }

        // Exported standalone project using Serializer builds cleanly with LocalSerializer.cs
        using var export = await fixture.GetAsync($"/api/v1/lambdas/{lambda.PrivateKey}/export");
        Assert.AreEqual(HttpStatusCode.OK, export.StatusCode);

        var tempDir = Path.Combine(Path.GetTempPath(), "genhttp-lambda-tests", $"ser-export-{Guid.NewGuid():n}");

        try
        {
            using var zip = new ZipArchive(await export.Content.ReadAsStreamAsync());
            zip.ExtractToDirectory(tempDir);

            var projectDir = Path.Combine(tempDir, "ser-demo");
            Assert.IsTrue(File.Exists(Path.Combine(projectDir, "Platform", "Capabilities", "LocalSerializer.cs")), "export carries LocalSerializer.cs");

            var start = new ProcessStartInfo("dotnet", "build -c Release -nologo -clp:ErrorsOnly")
            {
                WorkingDirectory = projectDir,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            using var process = Process.Start(start)!;
            var stdout = await process.StandardOutput.ReadToEndAsync();
            var stderr = await process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();

            Assert.AreEqual(0, process.ExitCode, $"Exported lambda using Serializer failed to build:\n{stdout}\n{stderr}");
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    #endregion

    #region Hardening & Defense in Depth

    /// <summary>
    /// Verifies hardened platform defaults and defense in depth inside a real
    /// deployed lambda: XXE/DTD prohibition, clamped nesting depth, YAML
    /// alias-bomb node limits, runtime type validation rejecting non-lambda
    /// types and <c>object</c> deserialization, clear CodeGuard diagnostics
    /// pointing to <c>Serializer</c>, and <c>platform_guide</c> documentation +
    /// 28 KB budget.
    /// </summary>
    [TestMethod]
    public async Task ThePlatformEnforcesHardenedDefaultsBoundsAndRuntimeTypeValidation()
    {
        await using var fixture = await LambdaFixture.CreateAsync();

        var lambda = await fixture.CreateLambdaAsync("ser-hardening");

        var code = """"
            return Inline.Create().Get("check", () =>
            {
                var failed = new List<string>();

                void ExpectThrows(string name, Action action)
                {
                    try
                    {
                        action();
                        failed.Add(name);
                    }
                    catch (Exception)
                    {
                    }
                }

                // 1. XML DTD / XXE is always prohibited in both Deserialize and Parse
                var xxe = "<?xml version=\"1.0\"?><!DOCTYPE foo [<!ENTITY xxe SYSTEM \"file:///etc/passwd\">]><SafeDto><Name>&xxe;</Name></SafeDto>";
                ExpectThrows("xml-xxe-deserialize", () => Serializer.Xml.Deserialize<SafeDto>(xxe));
                ExpectThrows("xml-xxe-parse", () => Serializer.Xml.Parse(xxe));

                // 2. Nesting depth is clamped to 64 even when caller asks for 500
                var deepJson = new string('[', 80) + "1" + new string(']', 80);
                ExpectThrows("json-depth", () => Serializer.Json.Parse(deepJson, new JsonOptions(MaxDepth: 500)));

                var deepXml = string.Concat(Enumerable.Repeat("<a>", 80)) + "x" + string.Concat(Enumerable.Repeat("</a>", 80));
                ExpectThrows("xml-depth", () => Serializer.Xml.Parse(deepXml, new XmlOptions(MaxDepth: 500)));

                var deepYaml = "a: " + new string('[', 80) + "1" + new string(']', 80);
                ExpectThrows("yaml-depth", () => Serializer.Yaml.Parse(deepYaml, new YamlOptions(MaxDepth: 500)));

                // 3. YAML alias bomb (billion laughs) is stopped by the node cap
                var yamlBomb =
                    "a: &a [\"x\", \"x\", \"x\", \"x\", \"x\", \"x\", \"x\", \"x\", \"x\", \"x\"]\n" +
                    "b: &b [*a, *a, *a, *a, *a, *a, *a, *a, *a, *a]\n" +
                    "c: &c [*b, *b, *b, *b, *b, *b, *b, *b, *b, *b]\n" +
                    "d: &d [*c, *c, *c, *c, *c, *c, *c, *c, *c, *c]\n" +
                    "e: &e [*d, *d, *d, *d, *d, *d, *d, *d, *d, *d]\n" +
                    "f: [*e, *e, *e, *e, *e, *e, *e, *e, *e, *e]\n";
                ExpectThrows("yaml-alias-bomb", () => Serializer.Yaml.Parse(yamlBomb));

                // 4. Runtime type validation rejects object deserialization, BCL types, and poisoned object dictionaries
                ExpectThrows("json-deserialize-object", () => Serializer.Json.Deserialize<object>("{}"));
                ExpectThrows("json-deserialize-stream", () => Serializer.Json.Deserialize<MemoryStream>("{}"));
                ExpectThrows("xml-deserialize-stream", () => Serializer.Xml.Deserialize<MemoryStream>("<x/>"));
                ExpectThrows("yaml-deserialize-stream", () => Serializer.Yaml.Deserialize<MemoryStream>("a: 1"));
                ExpectThrows("protobuf-deserialize-stream", () => Serializer.Protobuf.Deserialize<MemoryStream>(Array.Empty<byte>()));
                ExpectThrows("json-deserialize-holder-stream", () => Serializer.Json.Deserialize<HolderWithStream>("{}"));
                ExpectThrows("json-deserialize-derived-bcl", () => Serializer.Json.Deserialize<DerivedStream>("{}"));
                ExpectThrows("json-serialize-poisoned-dict", () => Serializer.Json.Serialize(new Dictionary<string, object?> { ["ok"] = "hi", ["bad"] = new MemoryStream() }));
                ExpectThrows("protobuf-duplicate-order", () => Serializer.Protobuf.Serialize(new DuplicateOrderDto { A = "1", B = "2" }));

                // Safe Dictionary<string, object?> still serializes cleanly
                var safeDict = Serializer.Json.Serialize(new Dictionary<string, object?> { ["ok"] = "hi", ["count"] = 3 });
                if (!safeDict.Contains("\"ok\":\"hi\""))
                {
                    failed.Add("safe-dict");
                }

                return new HardeningOutcome(failed.Count == 0, string.Join(",", failed));
            });

            public sealed class SafeDto { public string Name { get; set; } = ""; }

            public sealed class HolderWithStream { public MemoryStream? Stream { get; set; } }

            public sealed class DerivedStream : MemoryStream { }

            public sealed class DuplicateOrderDto
            {
                [SerializedOrder(1)] public string A { get; set; } = "";
                [SerializedOrder(1)] public string B { get; set; } = "";
            }

            public sealed record HardeningOutcome(bool Ok, string Failed);
            """";

        await fixture.DeployAsync(lambda.PrivateKey, code);

        using var response = await fixture.GetAsync($"{lambda.PublicUrl}check");
        var body = await response.Content.ReadAsStringAsync();

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, body);
        Assert.Contains("\"ok\":true", body, $"Hardening checks failed: {body}");

        // 5. Compile-time diagnostics point explicitly to Serializer and platform_guide, serialization
        foreach (var legacy in new[]
                 {
                     "using System.Text.Json;\nreturn Inline.Create();",
                     "using Newtonsoft.Json;\nreturn Inline.Create();",
                     "using System.Xml;\nreturn Inline.Create();",
                     "using YamlDotNet.Serialization;\nreturn Inline.Create();",
                     "using ProtoBuf;\nreturn Inline.Create();",
                     "using System.Runtime.Serialization;\nreturn Inline.Create();"
                 })
        {
            var outcome = await fixture.Deployments.ValidateAsync(LambdaFixture.Snippet(legacy));

            Assert.IsFalse(outcome.Success, $"legacy serializer usage must not compile: {legacy}");
            Assert.IsTrue(outcome.Diagnostics.Any(d => d.Id == "LAMBDA0001" && d.Message.Contains("Serializer.Json") && d.Message.Contains("platform_guide, serialization")),
                          $"expected clear diagnostic pointing to Serializer for '{legacy}', got: {string.Join("; ", outcome.Diagnostics.Select(d => $"{d.Id}: {d.Message}"))}");
        }

        // 6. platform_guide documents ## serialization and stays within 28,000 bytes
        var guide = await fixture.Platform.Services.GetRequiredService<IGuideService>().WriteAsync("https://example.test");
        var bytes = Encoding.UTF8.GetByteCount(guide);

        Assert.Contains("## serialization", guide);
        Assert.Contains("Serializer.Json", guide);
        Assert.Contains("Serializer.Xml", guide);
        Assert.Contains("Serializer.Yaml", guide);
        Assert.Contains("Serializer.Protobuf", guide);
        Assert.IsTrue(bytes <= 28_000, $"platform_guide exceeded 28,000 bytes: {bytes} bytes");
    }

    #endregion

}
