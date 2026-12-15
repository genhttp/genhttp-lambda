using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Services.Capabilities;
using GenHTTP.Lambda.Services.Deployment.Model;
using GenHTTP.Lambda.Tests.Infrastructure;

namespace GenHTTP.Lambda.Tests.Compilation;

/// <summary>
/// What the code guard decides on what the code reaches, as the compiler
/// resolved it - whatever it is called, however it is written.
/// </summary>
/// <remarks>
/// Every way around the guard that was ever found is an entry here before it
/// is closed: the reports first, then what they lead to.
/// </remarks>
[TestClass]
public sealed class GuardTests
{

    #region Corpus

    /// <summary>
    /// What a lambda may not do, each with what it is.
    /// </summary>
    private static readonly (string Code, string What)[] Refused =
    [
        // reported: a name of the lambda's own let what it shadowed through
        ("var File = 0;\nvar text = System.IO.File.ReadAllText(\"/proc/self/environ\");\nreturn Content.From(Resource.FromString(text));", "a file of the host behind a name of the lambda's own"),
        ("var Environment = 0;\nvar token = System.Environment.GetEnvironmentVariable(\"LAMBDA_ADMIN_TOKEN\");\nreturn Content.From(Resource.FromString(token ?? \"\"));", "the environment behind a name of the lambda's own"),
        ("""
         var GetType = 0; var Activator = 0; var CreateInstance = 0; var GetMethod = 0; var Invoke = 0;
         var process = System.Type.GetType("System.Diagnostics.Process, System.Diagnostics.Process");
         var start = process!.GetMethod("Start", new[] { typeof(string), typeof(string) });
         start!.Invoke(null, new object[] { "/bin/sh", "-c id" });
         return Inline.Create();
         """, "a process started by reflection"),
        ("""
         var client = System.Type.GetType("System.Net.Http.HttpClient, System.Net.Http");
         var instance = System.Activator.CreateInstance(client!);
         var fetch = client!.GetMethod("GetStringAsync", new[] { typeof(string) });
         fetch!.Invoke(instance, new object[] { "http://agent:8401/" });
         return Inline.Create();
         """, "a client made by reflection"),
        ("""
         var environment = System.Type.GetType("System.Environment, System.Runtime");
         var read = environment!.GetMethod("GetEnvironmentVariable", new[] { typeof(string) });
         var token = read!.Invoke(null, new object[] { "LAMBDA_ADMIN_TOKEN" });
         return Inline.Create();
         """, "the environment read by reflection"),
        ("var reader = new System.IO.StreamReader(\"/proc/self/environ\");\nvar text = reader.ReadToEnd();\nreturn Content.From(Resource.FromString(text));", "a file of the host read by a reader"),

        // what the reports lead to: files of the host
        ("System.IO.StreamReader reader = new(\"/etc/passwd\");\nreturn Inline.Create();", "a reader made target-typed"),
        ("var reader = new StreamReader(path: \"/etc/passwd\");\nreturn Inline.Create();", "a reader with a named argument"),
        ("var writer = new System.IO.StreamWriter(\"/tmp/x\");\nreturn Inline.Create();", "a writer"),
        ("var xml = System.Xml.Linq.XDocument.Load(\"/etc/hosts\");\nreturn Inline.Create();", "XML loaded from a path"),
        ("var xml = new System.Xml.XmlDocument();\nxml.Load(\"/etc/hosts\");\nreturn Inline.Create();", "an XML document loaded from a path"),
        ("var reader = System.Xml.XmlReader.Create(\"/etc/hosts\");\nreturn Inline.Create();", "an XML reader on a path"),
        ("var XmlUrlResolver = 0;\nvar resolver = new System.Xml.XmlUrlResolver();\nreturn Inline.Create();", "what resolves external entities"),
        ("var data = new System.Data.DataSet();\ndata.ReadXml(\"/etc/hosts\");\nreturn Inline.Create();", "a data set read from a path"),
        ("var FromFile = 0;\nreturn Content.From(GenHTTP.Modules.IO.Resource.FromFile(\"/etc/passwd\"));", "a resource of a file"),
        ("return GenHTTP.Modules.Files.Assets.From(\"/\");", "assets from a directory"),
        ("return GenHTTP.Modules.IO.ResourceTree.FromDirectory(\"/\").Build() is null ? Inline.Create() : Inline.Create();", "a tree of a directory"),
        ("var zip = System.IO.Compression.ZipFile.OpenRead(\"/x.zip\");\nreturn Inline.Create();", "a zip file"),
        ("var shell = Microsoft.VisualBasic.Interaction.Shell(\"id\");\nreturn Inline.Create();", "a process started by Visual Basic"),
        ("var token = Microsoft.VisualBasic.Interaction.Environ(\"LAMBDA_ADMIN_TOKEN\");\nreturn Inline.Create();", "the environment read by Visual Basic"),
        ("var type = typeof(System.IO.File);\nreturn Inline.Create();", "a refused type named in typeof"),
        ("object o = 1;\nvar file = o is System.IO.FileInfo info ? info.Name : \"\";\nreturn Inline.Create();", "a refused type in a pattern"),

        // reflection, however it is come by
        ("var type = \"x\".GetType();\nreturn Inline.Create();", "object.GetType"),
        ("var methods = typeof(string).GetMethods();\nreturn Inline.Create();", "the members of a type"),
        ("var assembly = typeof(object).Assembly;\nreturn Inline.Create();", "the assembly of a type"),
        ("Action action = () => { };\nvar method = action.Method;\nreturn Inline.Create();", "the method of a delegate"),
        ("try { } catch (Exception e) { var site = e.TargetSite; }\nreturn Inline.Create();", "the method an exception was thrown in"),
        ("var list = new List<System.Reflection.MethodInfo>();\nreturn Inline.Create();", "reflection as an argument of a generic type"),
        ("var instance = Activator.CreateInstance(typeof(object));\nreturn Inline.Create();", "an instance made by its type"),
        ("var blank = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(object));\nreturn Inline.Create();", "an object made without its constructor"),
        ("Func<int> f = () => 1;\nobject o = f;\nreturn Inline.Create();", "a delegate as an object, whose target is what it closes over"),
        ("Func<int> f = () => 1;\nvar r = f.DynamicInvoke();\nreturn Inline.Create();", "a delegate invoked by reflection"),
        ("var settings = new Newtonsoft.Json.JsonSerializerSettings { TypeNameHandling = Newtonsoft.Json.TypeNameHandling.All };\nreturn Inline.Create();", "a serializer told to make any type its input names"),
        ("dynamic o = new object();\nreturn Inline.Create();", "dynamic"),
        ("var o = new System.Dynamic.ExpandoObject();\nreturn Inline.Create();", "binding at run time"),

        // the host and what every lambda shares
        ("Environment.Exit(1);\nreturn Inline.Create();", "the lifetime of the host"),
        ("System.Threading.Thread.Sleep(1);\nreturn Inline.Create();", "the threads of the host"),
        ("GC.Collect();\nreturn Inline.Create();", "the garbage collector"),
        ("AppContext.SetSwitch(\"x\", true);\nreturn Inline.Create();", "a switch of the process"),
        ("AppDomain.CurrentDomain.UnhandledException += (s, e) => { };\nreturn Inline.Create();", "the domain of the process"),
        ("TaskScheduler.UnobservedTaskException += (s, e) => { };\nreturn Inline.Create();", "an event of the process"),
        ("Console.SetOut(new StringWriter());\nreturn Inline.Create();", "the console of the process"),
        ("System.Globalization.CultureInfo.DefaultThreadCurrentCulture = new(\"de-DE\");\nreturn Inline.Create();", "the default culture"),
        ("System.Globalization.CultureInfo.CurrentCulture = new(\"de-DE\");\nreturn Inline.Create();", "the culture of a reactor's thread"),
        ("var pool = System.Buffers.ArrayPool<byte>.Shared;\nreturn Inline.Create();", "what other requests rented"),
        ("var b = System.Runtime.InteropServices.Marshal.ReadByte(IntPtr.Zero);\nreturn Inline.Create();", "memory of the process"),
        ("var stopwatch = System.Diagnostics.Stopwatch.StartNew();\nreturn Inline.Create();", "the diagnostics namespace"),
        ("""
         return Inline.Create();

         static class Early
         {
             [System.Runtime.CompilerServices.ModuleInitializer]
             internal static void Run() { }
         }
         """, "code run as the assembly loads"),

        // the server behind a request
        ("return Inline.Create().Get((IRequest request) => request.Server.Handler.ToString());", "the handler of the server"),
        ("return Inline.Create().Get((IRequest request) => { var server = request.Server; return server.Version; });", "the server kept"),
        ("return Inline.Create().Get((IRequest request) => { request.EndPoint.Dispose(); return 1; });", "the end point of the server, closed"),
        ("return Inline.Create().Get((IRequest request) => Newtonsoft.Json.JsonConvert.SerializeObject(request));", "a request walked by a serializer"),
        ("return Inline.Create().Get((IRequest request) => Newtonsoft.Json.JsonConvert.SerializeObject(new { request }));", "a request walked inside an anonymous object"),
        ("return Inline.Create();\n\nrecord Kept(IRequest Request);", "a request kept by a type of the lambda's"),

        // databases of its own
        ("System.Data.Common.DbConnection? connection = null;\nvar text = connection!.ConnectionString;\nreturn Inline.Create();", "the connection string"),
        ("Microsoft.Data.Sqlite.SqliteConnection? connection = null;\nconnection!.LoadExtension(\"x\");\nreturn Inline.Create();", "an extension of SQLite"),
        ("var UseSqlite = 0;\nvar options = new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder().UseSqlite(\"Data Source=/data/platform.db\");\nreturn Inline.Create();", "a database opened by its file"),

        // the scaffolding around the code
        ("var context = __LambdaScope._context;\nreturn Inline.Create();", "a field of the scaffolding")
    ];

    /// <summary>
    /// What a lambda may do, each with why it might be mistaken for what it
    /// may not.
    /// </summary>
    private static readonly (string Code, string What)[] Accepted =
    [
        ("return Inline.Create().Get((IRequest request) => new Seen(request.Header.Path.ToString()));\n\nrecord Seen(string Path);", "the path of a request"),
        ("return Inline.Create().Get((IRequest request) => request.Server.Running && !request.Server.Development);", "what describes the server"),
        ("return Inline.Create().Get((IRequest request) => request.Client.Address?.ToString() ?? \"\");", "the address of the client"),
        ("""
         return new Wrapped(Inline.Create().Get(() => "inner").Build());

         class Wrapped(IHandler content) : IHandler
         {
             public ValueTask PrepareAsync(IServer server) => content.PrepareAsync(server);

             public ValueTask<IResponse?> HandleAsync(IRequest request) => content.HandleAsync(request);
         }
         """, "a handler handing the server on to the one it wraps"),
        ("return GenHTTP.Modules.Files.Assets.From(Resources.Tree(\"web\"));", "assets from what the lambda ships"),
        ("return Inline.Create().Get((IRequest request) => request.Respond().Status(ResponseStatus.NoContent).Build());", "a response built"),
        ("var text = Files.ReadAllText(\"x\");\nreturn Content.From(Resource.FromString(text));\n\nstatic class Files { public static string ReadAllText(string p) => p; }", "a type of the lambda's own with a method named like a refused one"),
        ("var name = Environments.GetEnvironmentVariable(\"x\");\nreturn Content.From(Resource.FromString(name));\n\nstatic class Environments { public static string GetEnvironmentVariable(string n) => n; }", "a type of the lambda's own named like the environment"),
        ("var GetType = 1;\nvar Invoke = GetType + 1;\nreturn Inline.Create().Get(() => Invoke);", "locals named like reflection"),
        ("var reader = new StreamReader(new MemoryStream(new byte[] { 65 }));\nvar text = reader.ReadToEnd();\nreturn Content.From(Resource.FromString(text));", "a reader on a stream"),
        ("var xml = System.Xml.Linq.XDocument.Parse(\"<a/>\");\nvar again = System.Xml.Linq.XDocument.Load(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml.ToString())));\nreturn Inline.Create().Get(() => again.Root!.Name.LocalName);", "XML from a string and a stream"),
        ("var type = typeof(Item);\nreturn Inline.Create().Get(() => type.Name + nameof(Item.Name));\n\nrecord Item(string Name);", "the name of a type"),
        ("var pool = System.Buffers.ArrayPool<byte>.Create();\nvar rented = pool.Rent(16);\npool.Return(rented);\nreturn Inline.Create();", "a pool of the lambda's own"),
        ("Console.WriteLine(\"started\");\nreturn Inline.Create();", "the console written to"),
        ("var culture = System.Globalization.CultureInfo.GetCultureInfo(\"de-DE\");\nvar text = 1.5.ToString(culture);\nreturn Inline.Create().Get(() => text);", "a culture used"),
        ("var shape = System.Text.Json.JsonSerializer.Serialize(new { Answer = 42 });\nvar parsed = Newtonsoft.Json.Linq.JObject.Parse(shape);\nreturn Inline.Create().Get(() => Newtonsoft.Json.JsonConvert.SerializeObject(parsed));", "serializers on values of the lambda's"),
        ("""
         var items = new List<Item> { new("a", 1), new("b", 2) };
         var cheap = from item in items where item.Price < 2 select item with { Name = item.Name.ToUpperInvariant() };
         var (name, price) = cheap.First();
         int[] more = [.. items.Select(i => i.Price), 3];
         return Inline.Create().Get(() => $"{name} {price} {more[^1]} {more[..1].Length}");

         record Item(string Name, int Price);
         """, "query syntax, with, deconstruction, spreads, ranges and indices"),
        ("""
         return Inline.Create().Get(async () =>
         {
             await using var stream = new MemoryStream();
             await stream.WriteAsync(new byte[] { 1 });
             var gate = new SemaphoreSlim(1);
             await gate.WaitAsync();
             gate.Release();
             foreach (var b in stream.ToArray()) { }
             return stream.Length;
         });
         """, "awaiting, disposing and enumerating"),
        ("""
         return Inline.Create().Get((IRequest request) => request.Header.Path.ToString() is { Length: > 1 } path ? path : "none");
         """, "patterns on what a request carries")
    ];

    /// <summary>
    /// What connects to other servers, without naming what does.
    /// </summary>
    private static readonly (string Code, string What)[] Connecting =
    [
        ("var FromWeb = 0;\nreturn Content.From(GenHTTP.Modules.IO.Resource.FromWeb(\"http://agent:8401/\"));", "a resource fetched from another server"),
        ("var mail = new System.Net.Mail.SmtpClient(\"smtp.example.com\");\nreturn Inline.Create();", "a mail client")
    ];

    #endregion

    [TestMethod]
    public async Task WhatCodeReachesIsJudgedAsTheCompilerResolvedIt()
    {
        await using var fixture = await LambdaFixture.CreateAsync();

        // all of the corpus at once, so a change shows everything it breaks
        var wrong = new List<string>();

        foreach (var (code, what) in Refused)
        {
            var outcome = await fixture.Deployments.ValidateAsync(LambdaFixture.Snippet(code));

            if (outcome.Success || !outcome.Diagnostics.Any(d => d.Id == "LAMBDA0001" && d.Line > 0))
            {
                wrong.Add($"not refused by the guard, at a line of the code: {what} - {Describe(outcome)}");
            }
        }

        foreach (var (code, what) in Accepted)
        {
            var outcome = await fixture.Deployments.ValidateAsync(LambdaFixture.Snippet(code));

            if (!outcome.Success)
            {
                wrong.Add($"not accepted: {what} - {Describe(outcome)}");
            }
        }

        Assert.IsEmpty(wrong, string.Join("\n", wrong));

        var connects = fixture.Rules.SettingsFor(LambdaTier.Sandbox).With(CapabilityIds.Connectivity);

        foreach (var (code, what) in Connecting)
        {
            var refused = await fixture.Deployments.ValidateAsync(LambdaFixture.Snippet(code), settings: fixture.Rules.SettingsFor(LambdaTier.Sandbox));

            Assert.IsTrue(refused.Diagnostics.Any(d => d.Id == "LAMBDA0003"), $"{what}: refused for want of connectivity - {Describe(refused)}");
            Assert.IsFalse(refused.Diagnostics.Any(d => d.Id == "LAMBDA0001"), $"{what}: and for nothing else - {Describe(refused)}");

            var allowed = await fixture.Deployments.ValidateAsync(LambdaFixture.Snippet(code), settings: connects);

            Assert.IsTrue(allowed.Success, $"{what}: compiles where the lambda may connect - {Describe(allowed)}");
        }

        // where it may connect, what reaches the host is refused all the same
        var handle = await fixture.Deployments.ValidateAsync(LambdaFixture.Snippet("var socket = new System.Net.Sockets.Socket(new System.Net.Sockets.SafeSocketHandle((IntPtr)3, false));\nreturn Inline.Create();"), settings: connects);

        Assert.IsTrue(handle.Diagnostics.Any(d => d.Id == "LAMBDA0001"), $"a socket of the process - {Describe(handle)}");

        var unix = await fixture.Deployments.ValidateAsync(LambdaFixture.Snippet("var docker = new System.Net.Sockets.UnixDomainSocketEndPoint(\"/var/run/docker.sock\");\nreturn Inline.Create();"), settings: connects);

        Assert.IsTrue(unix.Diagnostics.Any(d => d.Id == "LAMBDA0001"), $"a socket of the machine - {Describe(unix)}");

        // what is refused is said where the author wrote it, and why
        var said = await fixture.Deployments.ValidateAsync(LambdaFixture.Snippet("var greeting = \"hello\";\nvar File = 0;\nvar text = System.IO.File.ReadAllText(\"/proc/self/environ\");\nreturn Inline.Create();"));

        var refusal = said.Diagnostics.First(d => d.Id == "LAMBDA0001");

        Assert.AreEqual(3, refusal.Line, "on the line it was written");
        Assert.Contains("File", refusal.Message, "naming what was reached");
        Assert.Contains("Workspace", refusal.Message, "and what to use instead");
    }

    private static string Describe(CompilationOutcome outcome) => string.Join("; ", outcome.Diagnostics.Select(d => $"{d.Id} {d.Line}:{d.Column} {d.Message}"));

}
