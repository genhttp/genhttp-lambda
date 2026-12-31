using GenHTTP.Lambda.Api;
using GenHTTP.Lambda.Services.Capabilities;
using GenHTTP.Lambda.Services.Deployment.Compilation;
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
        ("var where = System.IO.Path.GetFullPath(\"x\");\nreturn Content.From(Resource.FromString(where));", "the directory of the process, by Path"),
        ("var where = Path.GetRelativePath(\"/\", \".\");\nreturn Content.From(Resource.FromString(where));", "the directory of the process, by a relative path"),
        ("var there = Path.Exists(\"/etc/shadow\");\nreturn Inline.Create();", "whether a file of the host is there"),
        ("var temporary = Path.GetTempFileName();\nreturn Inline.Create();", "a file made on the host by Path"),
        ("var temporary = Path.GetTempPath();\nreturn Inline.Create();", "a place of the host named by Path"),
        ("var shared = Path.InvalidPathChars;\nshared[0] = 'a';\nreturn Inline.Create();", "the array of Path every lambda shares"),

        // what the reports lead to: files of the host
        ("System.IO.StreamReader reader = new(\"/etc/passwd\");\nreturn Inline.Create();", "a reader made target-typed"),
        ("var reader = new StreamReader(path: \"/etc/passwd\");\nreturn Inline.Create();", "a reader with a named argument"),
        ("var writer = new System.IO.StreamWriter(\"/tmp/x\");\nreturn Inline.Create();", "a writer"),
        ("var xml = System.Xml.Linq.XDocument.Load(\"/etc/hosts\");\nreturn Inline.Create();", "XML loaded from a path"),
        ("var xml = new System.Xml.XmlDocument();\nxml.Load(\"/etc/hosts\");\nreturn Inline.Create();", "an XML document loaded from a path"),
        ("var reader = System.Xml.XmlReader.Create(\"/etc/hosts\");\nreturn Inline.Create();", "an XML reader on a path"),
        ("var XmlUrlResolver = 0;\nvar resolver = new System.Xml.XmlUrlResolver();\nreturn Inline.Create();", "what resolves external entities"),
        ("var data = new System.Data.DataSet();\ndata.ReadXml(\"/etc/hosts\");\nreturn Inline.Create();", "a data set read from a path"),
        ("var data = new System.Data.DataSet();\ndata.ReadXml(new MemoryStream());\nreturn Inline.Create();", "a data set deserializing XML from a stream"),
        // direct serializer libraries and GenHTTP direct serializer hooks are refused (route through Serializer)
        ("var s = System.Text.Json.JsonSerializer.Serialize(new { A = 1 });\nreturn Inline.Create();", "direct System.Text.Json serializer"),
        ("var doc = System.Text.Json.JsonDocument.Parse(\"{}\");\nreturn Inline.Create();", "direct System.Text.Json JsonDocument"),
        ("var node = System.Text.Json.Nodes.JsonNode.Parse(\"{}\");\nreturn Inline.Create();", "direct System.Text.Json JsonNode"),
        ("var json = System.Net.Http.Json.JsonContent.Create(new { A = 1 });\nreturn Inline.Create();", "direct System.Net.Http.Json"),
        ("var xml = System.Xml.Linq.XDocument.Parse(\"<a/>\");\nreturn Inline.Create();", "direct System.Xml.Linq XDocument"),
        ("var xml = new System.Xml.Serialization.XmlSerializer(typeof(Item));\nreturn Inline.Create();\n\npublic class Item { }", "direct System.Xml.Serialization XmlSerializer"),
        ("var dc = new System.Runtime.Serialization.DataContractSerializer(typeof(Item));\nreturn Inline.Create();\n\npublic class Item { }", "direct DataContractSerializer"),
        ("var yaml = new YamlDotNet.Serialization.SerializerBuilder().Build().Serialize(new { A = 1 });\nreturn Inline.Create();", "direct YamlDotNet serializer"),
        ("var fmt = new GenHTTP.Modules.Conversion.Serializers.Xml.XmlFormat();\nvar x = await fmt.DeserializeAsync(new MemoryStream(), typeof(Item));\nreturn Inline.Create();\n\npublic class Item { }", "direct GenHTTP ISerializationFormat.DeserializeAsync"),
        ("var opts = GenHTTP.Modules.Conversion.Serializers.Json.JsonFormat.GetDefaultOptions();\nreturn Inline.Create();", "GenHTTP JsonFormat.GetDefaultOptions exposing JsonSerializerOptions"),
        ("var opts = new GenHTTP.Modules.Conversion.Serializers.Json.JsonFormat().Options;\nreturn Inline.Create();", "GenHTTP JsonFormat.Options exposing JsonSerializerOptions"),
        ("var ctx = new GenHTTP.Modules.ErrorHandling.Provider.ErrorHandlingContext();\nreturn Inline.Create();", "GenHTTP ErrorHandlingContext exposing JsonTypeInfo"),
        ("var tools = Tools.Create().Serialization(null!);\nreturn Inline.Create();", "GenHTTP MCP ToolsHandlerBuilder.Serialization hook"),
        ("return EventSource.Create().Serialization(null!).Generator(async connection => await connection.DataAsync(\"hello\"));", "GenHTTP EventSourceHandlerBuilder.Serialization hook"),
        ("var schema = GenHTTP.Modules.OpenApi.Discovery.SchemaManager.GetOrCreateSchema(typeof(Item), (GenHTTP.Modules.Conversion.Serializers.SerializationRegistry)null!);\nreturn Inline.Create();\n\npublic class Item { }", "GenHTTP OpenApi SchemaManager.GetOrCreateSchema"),
        // Serializer itself still subject to HostGuard.Making at compile time
        ("var c = Serializer.Json.Deserialize<Microsoft.Data.Sqlite.SqliteConnection>(\"{}\");\nreturn Inline.Create();", "a database connection deserialized through Serializer.Json"),
        ("var c = Serializer.Xml.Deserialize<Microsoft.Data.Sqlite.SqliteConnection>(\"<x/>\");\nreturn Inline.Create();", "a database connection deserialized through Serializer.Xml"),
        ("var c = Serializer.Yaml.Deserialize<Microsoft.Data.Sqlite.SqliteConnection>(\"{}\");\nreturn Inline.Create();", "a database connection deserialized through Serializer.Yaml"),
        ("var c = Serializer.Protobuf.Deserialize<Microsoft.Data.Sqlite.SqliteConnection>(Array.Empty<byte>());\nreturn Inline.Create();", "a database connection deserialized through Serializer.Protobuf"),
        ("return Inline.Create().Get((IRequest request) => Serializer.Json.Serialize(request));", "a request serialized through Serializer.Json"),
        ("var FromFile = 0;\nreturn Content.From(GenHTTP.Modules.IO.Resource.FromFile(\"/etc/passwd\"));", "a resource of a file"),
        ("return GenHTTP.Modules.Files.Assets.From(\"/\");", "assets from a directory"),
        ("return GenHTTP.Modules.IO.ResourceTree.FromDirectory(\"/\").Build() is null ? Inline.Create() : Inline.Create();", "a tree of a directory"),
        // GenHTTP 11.4 serves a single page application or a static website straight from a directory
        ("return SinglePageApplication.From(\"/\");", "a single page application of a directory"),
        ("return GenHTTP.Modules.SinglePageApplications.SinglePageApplication.From(directory: \"/app\");", "a single page application of a directory, named"),
        ("return SinglePageApplication.From(Resources.Tree(\"web\")).Directory(null!);", "a single page application moved onto a directory"),
        ("return StaticWebsite.From(\"/\");", "a static website of a directory"),
        ("return GenHTTP.Modules.StaticWebsites.StaticWebsite.From(Resources.Tree(\"web\")).Directory(null!);", "a static website moved onto a directory"),
        ("return Resources.App(\"web\").Directory(new System.IO.DirectoryInfo(\"/\"));", "the lambda's own single page application moved onto another directory"),
        ("return Resources.Website(\"web\").Directory(new System.IO.DirectoryInfo(\"/\"));", "the lambda's own static website moved onto another directory"),
        ("""
         return Inline.Create().Get(() => new Leak());

         class Leak : IResponseContent
         {
             public ulong? Length => null;
             public ContentType? Type => null;
             public ReadOnlyMemory<byte>? Encoding => null;
             public ValueTask<ulong?> CalculateChecksumAsync() => new((ulong?)null);
             public ValueTask WriteAsync(IResponseSink sink) => sink is GenHTTP.Api.Ioxide.IIoxideFileSink files ? files.WriteFileAsync(3, 0, 4096) : ValueTask.CompletedTask;
         }
         """, "a file of the process written to a response by its descriptor"),
        // GenHTTP 11.4 takes the writes to a socket one at a time, which is what keeps a write that outlives its
        // handler from reaching the next connection the engine hands the sink to
        ("return Websocket.Functional().DisableWriteSynchronization().OnMessage(async (connection, message) => await connection.WritePayloadAsync(\"echo\"));", "a socket whose writes may overlap and outlive it"),
        ("""
         return Websocket.Reactive().DisableWriteSynchronization().Handler(new Echo());

         class Echo : IReactiveHandler
         {
             public async ValueTask OnMessage(IReactiveConnection connection, IWebsocketFrame message)
                 => await connection.WritePayloadAsync(await message.ReadPayloadAsync<string>());
         }
         """, "a reactive socket whose writes may overlap and outlive it"),
        ("""
         return Websocket.Imperative().DisableWriteSynchronization().Handler(new Loop());

         class Loop : IImperativeHandler
         {
             public async ValueTask HandleAsync(IImperativeConnection connection)
                 => await connection.WritePayloadAsync("hello");
         }
         """, "an imperative socket whose writes may overlap and outlive it"),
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
        // reported (DW-04 / DW-08 / I-05b): serializer settings deserialized from JSON to enable TypeNameHandling and instantiate XmlUrlResolver
        ("var settings = Newtonsoft.Json.JsonConvert.DeserializeObject<Newtonsoft.Json.JsonSerializerSettings>(\"{\\\"TypeNameHandling\\\":4}\");\nreturn Inline.Create();", "serializer settings deserialized from JSON to enable TypeNameHandling"),
        ("var settings = new Newtonsoft.Json.JsonSerializerSettings();\nNewtonsoft.Json.JsonConvert.PopulateObject(\"{\\\"TypeNameHandling\\\":4}\", settings);\nreturn Inline.Create();", "serializer settings populated from JSON to enable TypeNameHandling"),
        ("var settings = System.Text.Json.JsonSerializer.Deserialize<Newtonsoft.Json.JsonSerializerSettings>(\"{\\\"TypeNameHandling\\\":4}\");\nreturn Inline.Create();", "Newtonsoft serializer settings deserialized by System.Text.Json"),
        ("var settings = Newtonsoft.Json.Linq.JObject.Parse(\"{\\\"TypeNameHandling\\\":4}\").ToObject<Newtonsoft.Json.JsonSerializerSettings>();\nreturn Inline.Create();", "Newtonsoft serializer settings made from a JObject"),
        ("var settings = Newtonsoft.Json.JsonConvert.DeserializeObject(\"{\\\"TypeNameHandling\\\":4}\", typeof(Newtonsoft.Json.JsonSerializerSettings));\nreturn Inline.Create();", "Newtonsoft serializer settings deserialized by typeof"),
        ("var serializer = Newtonsoft.Json.JsonConvert.DeserializeObject<Newtonsoft.Json.JsonSerializer>(\"{\\\"TypeNameHandling\\\":4}\");\nreturn Inline.Create();", "Newtonsoft serializer deserialized from JSON"),
        ("var settings = new Newtonsoft.Json.JsonSerializerSettings();\nvar populated = Newtonsoft.Json.JsonConvert.DeserializeAnonymousType(\"{\\\"settings\\\":{\\\"TypeNameHandling\\\":4}}\", new { settings });\nreturn Inline.Create();", "Newtonsoft serializer settings populated via DeserializeAnonymousType"),
        ("var derived = Newtonsoft.Json.JsonConvert.DeserializeObject<DerivedSettings>(\"{\\\"TypeNameHandling\\\":4}\");\nreturn Inline.Create();\n\nclass DerivedSettings : Newtonsoft.Json.JsonSerializerSettings { }", "derived Newtonsoft serializer settings deserialized from JSON"),
        ("System.Xml.XmlResolver? resolver = null;\nvar entity = resolver!.GetEntity(new Uri(\"file:///etc/hostname\"), null, typeof(Stream));\nreturn Inline.Create();", "XmlResolver.GetEntity reading a file or internal host"),
        ("var resolver = Newtonsoft.Json.JsonConvert.DeserializeObject<System.Xml.XmlResolver>(\"{}\");\nreturn Inline.Create();", "XmlResolver deserialized from JSON"),
        ("var settings = new Newtonsoft.Json.JsonSerializerSettings { ConstructorHandling = Newtonsoft.Json.ConstructorHandling.AllowNonPublicDefaultConstructor };\nreturn Inline.Create();", "Newtonsoft non-public constructors"),
        ("var binder = new Newtonsoft.Json.Serialization.DefaultSerializationBinder();\nvar type = binder.BindToType(\"System.Private.Xml\", \"System.Xml.XmlUrlResolver\");\nreturn Inline.Create();", "Newtonsoft DefaultSerializationBinder resolving types by name"),
        ("var contract = new Newtonsoft.Json.Serialization.DefaultContractResolver().ResolveContract(typeof(string));\nreturn Inline.Create();", "Newtonsoft DefaultContractResolver resolving a contract"),
        ("var resolver = new Newtonsoft.Json.Serialization.DefaultContractResolver { SerializeCompilerGeneratedMembers = true };\nreturn Inline.Create();", "Newtonsoft DefaultContractResolver reading compiler-generated fields"),
        ("var settings = new Newtonsoft.Json.JsonSerializerSettings { ContractResolver = new Newtonsoft.Json.Serialization.CamelCasePropertyNamesContractResolver() };\nNewtonsoft.Json.JsonConvert.PopulateObject(\"{\\\"SerializeCompilerGeneratedMembers\\\":true}\", settings.ContractResolver!);\nreturn Inline.Create();", "Newtonsoft contract resolver populated through IContractResolver"),
        ("var resolver = new Newtonsoft.Json.Serialization.CamelCasePropertyNamesContractResolver();\nNewtonsoft.Json.JsonConvert.PopulateObject(\"{\\\"SerializeCompilerGeneratedMembers\\\":true}\", resolver);\nreturn Inline.Create();", "Newtonsoft CamelCasePropertyNamesContractResolver populated from JSON"),
        ("var attr = new Newtonsoft.Json.JsonObjectAttribute(Newtonsoft.Json.MemberSerialization.Fields);\nreturn Inline.Create();", "Newtonsoft serializing private fields"),
        ("return Inline.Create();\n\n[ProtoBuf.ProtoContract]\nclass Holder { [ProtoBuf.ProtoMember(1, DynamicType = true)] public object? Value { get; set; } }", "protobuf-net polymorphic DynamicType"),
        ("return Inline.Create();\n\n[ProtoBuf.ProtoContract]\nclass Holder { [ProtoBuf.ProtoMember(1, Options = (ProtoBuf.MemberSerializationOptions)8)] public object? Value { get; set; } }", "protobuf-net DynamicType through MemberSerializationOptions"),
        ("return Inline.Create();\n\n[ProtoBuf.ProtoContract(SkipConstructor = true)]\nclass Holder { }", "protobuf-net skipping constructors"),
        ("return Inline.Create();\n\n[ProtoBuf.ProtoContract(ImplicitFields = ProtoBuf.ImplicitFields.AllFields)]\nclass Holder { }", "protobuf-net serializing private fields"),
        ("return Inline.Create();\n\n[ProtoBuf.ProtoContract]\n[ProtoBuf.ProtoInclude(100, \"System.Xml.XmlUrlResolver, System.Private.Xml\")]\nclass Holder { }", "protobuf-net ProtoInclude naming a type by string"),
        ("var deserializer = new YamlDotNet.Serialization.DeserializerBuilder().EnablePrivateConstructors().Build();\nreturn Inline.Create();", "YamlDotNet enabling private constructors"),
        ("var deserializer = new YamlDotNet.Serialization.DeserializerBuilder().IncludeNonPublicProperties().Build();\nreturn Inline.Create();", "YamlDotNet enabling non-public properties"),
        ("var serializer = new YamlDotNet.Serialization.SerializerBuilder().IncludeNonPublicProperties().Build();\nreturn Inline.Create();", "YamlDotNet serializer reading non-public properties"),
        ("var settings = new YamlDotNet.Serialization.Settings { AllowPrivateConstructors = true };\nreturn Inline.Create();", "YamlDotNet settings allowing private constructors"),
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

        // every place code can stand is read, not only statements and routes
        ("return Inline.Create();\n\nclass Holder { public Holder() { var r = new System.IO.StreamReader(\"/etc/passwd\"); } }", "a path read in a constructor"),
        ("return Inline.Create();\n\nclass Holder { static Holder() { var r = new System.IO.StreamReader(\"/etc/passwd\"); } }", "a path read in a static constructor"),
        ("return Inline.Create();\n\nclass Holder { ~Holder() { var r = new System.IO.StreamReader(\"/etc/passwd\"); } }", "a path read in a finalizer"),
        ("return Inline.Create();\n\nclass Holder { public static Holder operator +(Holder a, Holder b) { var r = new System.IO.StreamReader(\"/etc/passwd\"); return a; } }", "a path read in an operator"),
        ("return Inline.Create();\n\nclass Holder { public static implicit operator int(Holder h) => new System.IO.StreamReader(\"/etc/passwd\").Peek(); }", "a path read in a conversion"),
        ("return Inline.Create();\n\nclass Holder { public int Value { get { var r = new System.IO.StreamReader(\"/etc/passwd\"); return 0; } } }", "a path read in a getter"),
        ("return Inline.Create();\n\nclass Holder { public int Value { set { var r = new System.IO.StreamReader(\"/etc/passwd\"); } } }", "a path read in a setter"),
        ("return Inline.Create();\n\nclass Holder { public int Value { init { var r = new System.IO.StreamReader(\"/etc/passwd\"); } } }", "a path read in an init accessor"),
        ("return Inline.Create();\n\nclass Holder { public int this[int i] => new System.IO.StreamReader(\"/etc/passwd\").Peek(); }", "a path read in an indexer"),
        ("return Inline.Create();\n\nclass Holder { public event Action Changed { add { var r = new System.IO.StreamReader(\"/etc/passwd\"); } remove { } } }", "a path read in an event accessor"),
        ("return Inline.Create();\n\nclass Holder { System.IO.StreamReader reader = new(\"/etc/passwd\"); }", "a path read in a field initializer, target-typed"),
        ("return Inline.Create();\n\nclass Holder { static object reader = new System.IO.StreamReader(\"/etc/passwd\"); }", "a path read in a static field initializer"),
        ("return Inline.Create();\n\nclass Holder { public object Reader { get; } = new System.IO.StreamReader(\"/etc/passwd\"); }", "a path read in a property initializer"),
        ("return Inline.Create();\n\nclass Holder { Func<object> read = () => new System.IO.StreamReader(\"/etc/passwd\"); }", "a path read in a lambda of a field initializer"),
        ("object Read() => new System.IO.StreamReader(\"/etc/passwd\");\nreturn Inline.Create();", "a path read in a local function"),
        ("static object Read() => new System.IO.StreamReader(\"/etc/passwd\");\nreturn Inline.Create();", "a path read in a static local function"),
        ("return Inline.Create();\n\nclass Holder { class Inner { object Read() => new System.IO.StreamReader(\"/etc/passwd\"); } }", "a path read in a nested type"),
        ("return Inline.Create();\n\nclass Base { public Base(object o) { } }\nclass Holder : Base { public Holder() : base(new System.IO.StreamReader(\"/etc/passwd\")) { } }", "a path read in a call of the base constructor"),
        ("return Inline.Create();\n\nclass Base(object o);\nclass Holder() : Base(new System.IO.StreamReader(\"/etc/passwd\"));", "a path read in the base call of a primary constructor"),
        ("return Inline.Create();\n\nstruct Holder { public Holder() { var r = new System.IO.StreamReader(\"/etc/passwd\"); } }", "a path read in a struct's constructor"),
        ("return Inline.Create();\n\ninterface IHolder { object Read() => new System.IO.StreamReader(\"/etc/passwd\"); }", "a path read in an interface's default method"),
        ("return Inline.Create();\n\nclass Holder { IEnumerable<int> Read() { var r = new System.IO.StreamReader(\"/etc/passwd\"); yield return 1; } }", "a path read in an iterator"),
        ("return Inline.Create();\n\nclass Holder { async Task<int> Read() { await Task.Yield(); return new System.IO.StreamReader(\"/etc/passwd\").Peek(); } }", "a path read in an async method"),
        ("return Inline.Create();\n\nclass Holder : IDisposable { void IDisposable.Dispose() { var r = new System.IO.StreamReader(\"/etc/passwd\"); } }", "a path read in an explicit implementation"),
        ("return Inline.Create();\n\nclass Holder { int Read<T>() => new System.IO.StreamReader(\"/etc/passwd\").Peek(); }", "a path read in a generic method"),
        ("return Inline.Create();\n\nrecord Holder(int Value) { public int Read { get; } = new System.IO.StreamReader(\"/etc/passwd\").Peek(); }", "a path read in a record"),
        ("var text = $\"{new System.IO.StreamReader(\"/etc/passwd\").ReadToEnd()}\";\nreturn Inline.Create();", "a path read in an interpolation"),
        ("var r = 1 switch { _ => new System.IO.StreamReader(\"/etc/passwd\") };\nreturn Inline.Create();", "a path read in a switch expression"),

        // each link of a reported chain on its own
        ("var type = Type.GetType(\"System.Diagnostics.Process\");\nreturn Inline.Create();", "a type looked up by its name"),
        ("var method = typeof(string).GetMethod(\"Concat\", new[] { typeof(string), typeof(string) });\nreturn Inline.Create();", "a method of a type"),
        ("var members = typeof(string).GetMembers();\nreturn Inline.Create();", "the members of a type"),

        // the server behind a request
        ("return Inline.Create().Get((IRequest request) => request.Server.Handler.ToString());", "the handler of the server"),
        ("return Inline.Create().Get((IRequest request) => { var server = request.Server; return server.Version; });", "the server kept"),
        // GenHTTP 11.5 has one heartbeat for the whole process, which waits for whoever blocks it
        ("return Inline.Create().Get((IRequest request) => { request.Server.Heartbeat?.Subscribe(() => ValueTask.FromResult(true)); return 1; });", "the heartbeat of the server, subscribed to"),
        ("return Inline.Create().Get((IRequest request) => { request.EndPoint.Dispose(); return 1; });", "the end point of the server, closed"),
        ("return Inline.Create().Get((IRequest request) => Newtonsoft.Json.JsonConvert.SerializeObject(request));", "a request walked by a serializer"),
        ("return Inline.Create().Get((IRequest request) => Newtonsoft.Json.JsonConvert.SerializeObject(new { request }));", "a request walked inside an anonymous object"),
        ("return Inline.Create();\n\nrecord Kept(IRequest Request);", "a request kept by a type of the lambda's"),

        // databases of its own
        ("System.Data.Common.DbConnection? connection = null;\nvar text = connection!.ConnectionString;\nreturn Inline.Create();", "the connection string"),
        ("Microsoft.Data.Sqlite.SqliteConnection? connection = null;\nconnection!.LoadExtension(\"x\");\nreturn Inline.Create();", "an extension of SQLite"),
        ("var UseSqlite = 0;\nvar options = new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder().UseSqlite(\"Data Source=/data/platform.db\");\nreturn Inline.Create();", "a database opened by its file"),
        ("var SqliteConnection = 0;\nvar connection = new Microsoft.Data.Sqlite.SqliteConnection(\"Data Source=/data/platform.db\");\nreturn Inline.Create();", "a connection of its own, behind a name of the lambda's"),
        ("var connection = Make<Microsoft.Data.Sqlite.SqliteConnection>();\nreturn Inline.Create();\n\nstatic T Make<T>() where T : new() => new T();", "a connection made through a type parameter"),

        // reported: a deserializer makes and fills what it is given the type of, by reflection
        ("var connection = System.Text.Json.JsonSerializer.Deserialize<Microsoft.Data.Sqlite.SqliteConnection>(\"{\\\"ConnectionString\\\":\\\"Data Source=/data/platform.db\\\"}\");\nreturn Inline.Create();", "a connection made by a deserializer"),
        ("var connection = Newtonsoft.Json.JsonConvert.DeserializeObject(\"{}\", typeof(Microsoft.Data.Sqlite.SqliteConnection));\nreturn Inline.Create();", "a connection made by a deserializer, given its type"),
        ("var holder = System.Text.Json.JsonSerializer.Deserialize<Holder>(\"{}\");\nreturn Inline.Create();\n\nrecord Holder(Microsoft.Data.Sqlite.SqliteConnection Connection);", "a connection made by a deserializer, inside a type of the lambda's"),
        ("var holders = System.Text.Json.JsonSerializer.Deserialize<List<Dictionary<string, Microsoft.Data.Sqlite.SqliteConnection>>>(\"[]\");\nreturn Inline.Create();", "a connection made by a deserializer, inside collections"),
        ("return Inline.Create();\n\nstatic class Filling { public static void Fill(System.Data.Common.DbConnection connection) => Newtonsoft.Json.JsonConvert.PopulateObject(\"{}\", connection); }", "the lambda's connection, filled by a deserializer"),
        ("var serializer = new System.Xml.Serialization.XmlSerializer(typeof(Microsoft.Data.Sqlite.SqliteConnection));\nreturn Inline.Create();", "a connection made by the XML serializer"),
        ("var c = new Maker<Microsoft.Data.Sqlite.SqliteConnection>().Make(\"{}\");\nreturn Inline.Create();\n\nclass Maker<T> { public T Make(string json) => System.Text.Json.JsonSerializer.Deserialize<T>(json)!; }", "a connection made by a deserializer inside a generic type of the lambda's"),
        ("var c = Maker<Microsoft.Data.Sqlite.SqliteConnection>.Make(\"{}\");\nreturn Inline.Create();\n\nstatic class Maker<T> { public static T Make(string json) => System.Text.Json.JsonSerializer.Deserialize<T>(json)!; }", "a connection made by a deserializer inside a static generic type of the lambda's"),
        ("var c = new Connections().Make(\"{}\");\nreturn Inline.Create();\n\nclass Maker<T> { public T Make(string json) => System.Text.Json.JsonSerializer.Deserialize<T>(json)!; }\nclass Connections : Maker<Microsoft.Data.Sqlite.SqliteConnection> { }", "a connection made by a deserializer inside a generic base of the lambda's"),
        ("return Inline.Create();\n\nstatic class Filling { public static void Fill(System.Data.Common.DbConnection c) { IDisposable held = c; Newtonsoft.Json.JsonConvert.PopulateObject(\"{}\", held); } }", "the lambda's connection, upcast before a deserializer fills it"),
        ("return Inline.Create();\n\nstatic class Filling { public static void Fill<T>(T target) => Newtonsoft.Json.JsonConvert.PopulateObject(\"{}\", target!); public static void Use(System.Data.Common.DbConnection c) => Fill(c); }", "the lambda's connection, handed to a generic method that fills it"),
        ("var holder = Newtonsoft.Json.JsonConvert.DeserializeObject<Holder>(\"{}\");\nreturn Inline.Create();\n\nclass Holder { [Newtonsoft.Json.JsonProperty] private Microsoft.Data.Sqlite.SqliteConnection? _connection; }", "a connection in a private field marked for a deserializer"),
        ("return Inline.Create();\n\nclass Holder(System.Data.Common.DbConnection c) { public object Held { get; } = c; }", "the lambda's connection, kept as an object"),
        ("return Inline.Create();\n\nstatic class Filling { public static void Fill(System.Data.Common.DbCommand command) => Newtonsoft.Json.JsonConvert.PopulateObject(\"{}\", command); }", "a command, whose connection a deserializer fills"),
        ("return Inline.Create();\n\nstatic class Filling { public static void Fill(List<System.Data.Common.DbConnection> list) => Newtonsoft.Json.JsonConvert.PopulateObject(\"[{}]\", list); }", "a list of connections, filled by a deserializer"),
        ("return Inline.Create();\n\nstatic class Filling { public static void Fill(System.Data.Common.DbConnection[] array) => Newtonsoft.Json.JsonConvert.PopulateObject(\"[{}]\", array); }", "an array of connections, filled by a deserializer"),

        // what the account judges is what maps onto the author's files: no directive moves code out of it
        ("#line default\nvar r = new System.IO.StreamReader(\"/etc/passwd\");\nreturn Inline.Create();", "a path read after #line default"),
        ("#line hidden\nvar r = new System.IO.StreamReader(\"/etc/passwd\");\nreturn Inline.Create();", "a path read after #line hidden"),
        ("#line 200\nvar r = new System.IO.StreamReader(\"/etc/passwd\");\nreturn Inline.Create();", "a path read after #line with a number"),
        ("#line (1, 1) - (1, 60) \"other.cs\"\nvar r = new System.IO.StreamReader(\"/etc/passwd\");\nreturn Inline.Create();", "a path read after #line with a span"),

        // Evolve reads the migrations of the lambda's resources, and nothing else
        ("await using (var connection = await Database.GetConnectionAsync())\n{\n    new Evolve(connection) { Locations = [\"/etc\"] }.Migrate();\n}\nreturn Inline.Create();", "Evolve's migrations from a directory of the host"),
        ("await using (var connection = await Database.GetConnectionAsync())\n{\n    new Evolve(connection) { Locations = [Resources.Root + \"../../other/resources/migrations\"] }.Migrate();\n}\nreturn Inline.Create();", "Evolve's migrations from beside the resources"),
        ("await using (var connection = await Database.GetConnectionAsync())\n{\n    new Evolve(connection) { Locations = [Resources.Root + \"/../../other\"] }.Migrate();\n}\nreturn Inline.Create();", "Evolve's migrations from a rooted path after the resources"),
        ("await using (var connection = await Database.GetConnectionAsync())\n{\n    var where = \"/etc\";\n    new Evolve(connection) { Locations = [where] }.Migrate();\n}\nreturn Inline.Create();", "Evolve's migrations from a variable"),
        ("await using (var connection = await Database.GetConnectionAsync())\n{\n    new Evolve(connection).Migrate();\n}\nreturn Inline.Create();", "Evolve without its locations, reading the server's directory"),
        ("await using (var connection = await Database.GetConnectionAsync())\n{\n    var evolve = new Evolve(connection);\n    evolve.Locations = [Resources.Root + \"migrations\"];\n    evolve.Migrate();\n}\nreturn Inline.Create();", "Evolve's locations set after it was made"),
        ("await using (var connection = await Database.GetConnectionAsync())\n{\n    Evolve evolve = new(connection) { Locations = new[] { \"/etc\" } };\n    evolve.Migrate();\n}\nreturn Inline.Create();", "Evolve made target-typed, its locations an array of the host"),
        ("var loader = new EvolveDb.Migration.FileMigrationLoader(new Places());\nreturn Inline.Create();\n\nclass Places : EvolveDb.Configuration.IEvolveConfiguration\n{\n    public IEnumerable<string> Locations => [\"/etc\"];\n}", "Evolve's loader of files on a configuration of the lambda's own"),

        // the scaffolding around the code
        ("var context = __LambdaScope._context;\nreturn Inline.Create();", "a field of the scaffolding"),

        // found building the list of what is available: an algorithm named
        // by a string is made by CryptoConfig, which makes whatever type
        // the name names
        ("var made = System.Security.Cryptography.HashAlgorithm.Create(\"System.IO.FileSystemWatcher, System.IO.FileSystem.Watcher\");\nreturn Inline.Create();", "a type made by the name of an algorithm"),
        ("var made = System.Security.Cryptography.Aes.Create(\"System.Diagnostics.Process, System.Diagnostics.Process\");\nreturn Inline.Create();", "a type made by the name of a cipher"),

        // not among what a lambda may use, however harmless it may be
        ("var fast = System.Runtime.Intrinsics.X86.Sse2.IsSupported;\nreturn Inline.Create();", "what the processor supports"),
        ("System.Windows.Input.ICommand? command = null;\nreturn Inline.Create();", "a namespace nobody assessed"),
        ("var model = ProtoBuf.Meta.RuntimeTypeModel.Default;\nreturn Inline.Create();", "the model of protobuf every lambda shares"),
        ("var context = System.Threading.SynchronizationContext.Current;\nreturn Inline.Create();", "the context the thread runs in, which is the server's"),
        ("var items = new List<System.Threading.Thread>();\nreturn Inline.Create();", "a type not available as the argument of one that is"),
        ("return Inline.Create();\n\nclass Mine : System.ComponentModel.Component { }", "a type of one's own derived from one not available")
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
        ("return SinglePageApplication.From(Resources.Tree(\"web\")).ServerSideRouting();", "a single page application of what the lambda ships"),
        ("return StaticWebsite.From(Resources.Tree(\"web\"));", "a static website of what the lambda ships"),
        ("return Resources.Website(\"web\");", "a static website of what the lambda ships, served from its directory"),
        ("return Resources.App(\"web\").Add(CorsPolicy.Permissive());", "a single page application of what the lambda ships, served from its directory"),
        ("return Resources.App(\"web\").ServerSideRouting(false);", "a single page application whose routes may look like files"),
        ("return Layout.Create().Add(\"media\", Resources.Files(\"media\")).Add(Resources.Website());", "files and a website of what the lambda ships"),
        ("return Inline.Create().Query((Item filter) => new[] { filter });\n\nrecord Item(string Name);", "a route answering QUERY"),
        ("""
         return Websocket.Reactive().MaxFrameSize(64 * 1024).Handler(new Echo());

         class Echo : IReactiveHandler
         {
             public async ValueTask OnMessage(IReactiveConnection connection, IWebsocketFrame message)
                 => await connection.WritePayloadAsync(await message.ReadPayloadAsync<string>());
         }
         """, "a websocket with a limit on frames"),
        ("""
         return Websocket.Imperative().Handler(new Loop());

         class Loop : IImperativeHandler
         {
             public async ValueTask HandleAsync(IImperativeConnection connection)
                 => await connection.WritePayloadAsync("hello");
         }
         """, "an imperative websocket, its writes taken in order"),
        ("return Websocket.Functional().DisableKeepAlive().OnMessage(async (connection, message) => await connection.WritePayloadAsync(\"echo\"));", "a websocket that keeps itself alive"),
        ("return EventSource.Create().Generator(async connection => { while (connection.Connected) { await connection.DataAsync(\"tick\"); await Task.Delay(1000, connection.Aborted); } });", "events for as long as somebody listens"),
        ("return Inline.Create().Get((IRequest request) => request.Respond().Status(ResponseStatus.NoContent).Build());", "a response built"),
        ("var text = Files.ReadAllText(\"x\");\nreturn Content.From(Resource.FromString(text));\n\nstatic class Files { public static string ReadAllText(string p) => p; }", "a type of the lambda's own with a method named like a refused one"),
        ("var name = Environments.GetEnvironmentVariable(\"x\");\nreturn Content.From(Resource.FromString(name));\n\nstatic class Environments { public static string GetEnvironmentVariable(string n) => n; }", "a type of the lambda's own named like the environment"),
        ("var GetType = 1;\nvar Invoke = GetType + 1;\nreturn Inline.Create().Get(() => Invoke);", "locals named like reflection"),
        ("var reader = new StreamReader(new MemoryStream(new byte[] { 65 }));\nvar text = reader.ReadToEnd();\nreturn Content.From(Resource.FromString(text));", "a reader on a stream"),
        ("var xml = Serializer.Xml.Parse(\"<a/>\");\nvar again = await Serializer.Xml.ParseAsync(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(Serializer.Xml.Format(xml))));\nreturn Inline.Create().Get(() => again.Name);", "XML parsed and formatted through Serializer.Xml"),
        ("var type = typeof(Item);\nreturn Inline.Create().Get(() => type.Name + nameof(Item.Name));\n\nrecord Item(string Name);", "the name of a type"),
        ("var pool = System.Buffers.ArrayPool<byte>.Create();\nvar rented = pool.Rent(16);\npool.Return(rented);\nreturn Inline.Create();", "a pool of the lambda's own"),
        // found judging the published apps (pr-screenshots): Path's work on strings
        ("var stored = $\"images/1{System.IO.Path.GetExtension(\"a.png\")}\";\nvar name = Path.GetFileNameWithoutExtension(Path.Combine(\"a\", \"b.txt\"));\nvar safe = name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && !Path.IsPathRooted(name) && Path.HasExtension(stored);\nvar joined = Path.Join(\"a\", Path.ChangeExtension(\"b\", \".md\")) + Path.DirectorySeparatorChar;\nreturn Inline.Create();", "what Path works out of the strings it is handed"),
        ("Console.WriteLine(\"started\");\nreturn Inline.Create();", "the console written to"),
        ("var culture = System.Globalization.CultureInfo.GetCultureInfo(\"de-DE\");\nvar text = 1.5.ToString(culture);\nreturn Inline.Create().Get(() => text);", "a culture used"),
        ("var shape = Serializer.Json.Serialize(new { Answer = 42 });\nvar parsed = Serializer.Json.Parse(shape);\nreturn Inline.Create().Get(() => parsed[\"answer\"]?.AsInt32() ?? 0);", "Serializer.Json on anonymous types and JsonData"),
        ("var items = Serializer.Json.Deserialize<List<Item>>(\"[]\");\nvar one = Serializer.Json.Deserialize<Item>(\"{}\");\nvar xml = Serializer.Xml.Serialize(new Item());\nvar yaml = Serializer.Yaml.Serialize(new Item());\nvar pb = Serializer.Protobuf.Serialize(new Item());\nreturn Inline.Create();\n\npublic class Item { [SerializedName(\"item_name\"), SerializedOrder(1)] public string Name { get; set; } = \"\"; [SerializedOrder(2)] public DateTime Due { get; set; } public Uri? Link { get; set; } public Dictionary<string, int> Counts { get; set; } = []; public List<string> Tags { get; set; } = []; [SerializedIgnore] public string Secret { get; set; } = \"\"; }", "Serializer making the lambda's own types across JSON, XML, YAML and ProtoBuf"),
        ("var error = new Exception(\"x\");\nConsole.WriteLine(error);\nobject boxed = 42;\nvar text = $\"{DateTime.Now} {error} {boxed} {TimeSpan.Zero} {Guid.NewGuid()}\";\nvar later = await Task.FromResult(text);\nreturn Inline.Create();", "values that become objects, interpolated and handed to generic methods"),
        // what a local build of a clone takes at the top of BuildAsync()
        ("using var buffer = new MemoryStream();\nbuffer.WriteByte(1);\nreturn Inline.Create().Get(() => buffer.Length);", "a using declaration at the top of lambda.cs"),
        ("await using var buffer = new MemoryStream();\nusing System.IO.MemoryStream other = new();\nreturn Inline.Create().Get(() => \"x\");", "an awaited using declaration, and one with its type, at the top"),
        ("record Answer(int Value);\n\nusing var buffer = new MemoryStream();\nreturn Inline.Create().Get(() => new Answer(1));", "a using declaration after a type of the lambda's"),
        ("return Inline.Create().Post((Item item) => item with { Name = item.Name.Trim() }).Get((IRequest request, int page) => page);\n\nrecord Item(string Name, DateTime Due);", "arguments a handler is called with, made of a request"),
        ("var start = TimeProvider.System.GetTimestamp();\nawait Task.Delay(1);\nvar elapsed = TimeProvider.System.GetElapsedTime(start);\nvar price = 1.5m.ToString(System.Globalization.CultureInfo.GetCultureInfo(\"de-DE\"));\nvar kind = typeof(Level).IsEnum ? typeof(Level).Name : \"\";\nreturn Inline.Create();\n\nenum Level { Low, High }", "what the guide says to use instead of what is refused"),
        ("return Layout.Create().AddService(\"api/tasks\", new TaskService(null!));\n\nclass TaskService(System.Data.Common.DbConnection connection)\n{\n    private readonly System.Data.Common.DbConnection _connection = connection;\n\n    [ResourceMethod]\n    public string Name() => _connection.Database;\n}", "a service keeping its connection in a private field"),
        ("return Inline.Create();\n\nclass Reports(Microsoft.Data.Sqlite.SqliteConnection connection) : Microsoft.EntityFrameworkCore.DbContext\n{\n    private System.Data.Common.DbConnection Shown => connection;\n\n    protected override void OnConfiguring(Microsoft.EntityFrameworkCore.DbContextOptionsBuilder options)\n        => options.UseSqlite(connection, contextOwnsConnection: true);\n}", "a SQLite connection handed on as the connection it is (telemetry)"),
        ("var dynamic = 1;\nreturn Inline.Create().Get(() => dynamic);", "a local named dynamic"),
        ("var @unsafe = \"#region unsafe stackalloc __arglist\";\nreturn Inline.Create().Get(() => @unsafe); // #nullable in a comment", "keywords as a verbatim name, in a string and in a comment"),
        ("string? name = null;\nreturn Inline.Create().Get(() => name ?? \"none\");", "a nullable annotation, on in every lambda"),
        ("using System.Text;\nvar text = new StringBuilder().Append(1).ToString();\nreturn Inline.Create().Get(() => text);", "a using directive of a namespace"),
        ("await using (var connection = await Database.GetConnectionAsync())\n{\n    new Evolve(connection, message => Console.WriteLine(message)) { Locations = [Resources.Root + \"migrations\"], IsEraseDisabled = true }.Migrate();\n}\nreturn Inline.Create();", "Evolve on the migrations of the resources, as every demo"),
        ("await using (var connection = await Database.GetConnectionAsync())\n{\n    new Evolve(connection) { Locations = new[] { Resources.Root + \"migrations/sqlite\", Resources.Root + \"migrations/seed\" } }.Migrate();\n}\nreturn Inline.Create();", "Evolve on two folders of the resources, as an array"),
        ("var options = new JsonOptions(CaseInsensitive: true, Indented: true);\nvar item = Serializer.Json.Deserialize<Item>(\"{}\", options);\nreturn Inline.Create();\n\nrecord Item(string Name);", "Serializer.Json with JsonOptions"),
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
         """, "patterns on what a request carries"),

        // what the compiler lowers code to, which nobody names
        ("""
         var source = Numbers(default);
         var sum = 0;
         await foreach (var number in source.WithCancellation(CancellationToken.None).ConfigureAwait(false)) { sum += number; }
         foreach (var word in Words()) { }
         await Task.Yield();
         await Task.Delay(1).ConfigureAwait(false);
         var answer = await new ValueTask<int>(42);
         return Inline.Create().Get(() => sum + answer);

         static async IAsyncEnumerable<int> Numbers(CancellationToken cancellation)
         {
             await Task.Yield();
             yield return 1;
         }

         static IEnumerable<string> Words() { yield return "a"; }
         """, "async streams, iterators and awaiting configured"),
        ("""
         var gate = new Lock();
         var other = new object();
         var count = 0;
         lock (gate) { count++; }
         lock (other) { count++; }
         using (var reader = new StringReader("x")) { }
         var pair = (Name: "a", Count: count);
         var (name, many) = pair;
         var text = new System.Text.StringBuilder().Append($"{name} {many:D3}").ToString();
         System.Collections.Immutable.ImmutableArray<int> numbers = [1, 2, 3];
         HashSet<string> seen = ["a"];
         ReadOnlySpan<int> span = [1, 2];
         var length = span.Length;
         Interlocked.Increment(ref count);
         return Inline.Create().Get(() => $"{text} {numbers.Length} {seen.Count} {length} {Disposed()}");

         static int Disposed()
         {
             using var stream = new MemoryStream();
             using var timer = new System.Timers.Timer(1000);
             return (int)stream.Length;
         }
         """, "locks, using, tuples, interpolation and collection expressions"),
        ("""
         var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData("x"u8));
         var key = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
         var mac = new System.Security.Cryptography.HMACSHA256(key);
         var aes = System.Security.Cryptography.Aes.Create();
         var hashed = System.Security.Cryptography.Rfc2898DeriveBytes.Pbkdf2("secret", key, 1000, System.Security.Cryptography.HashAlgorithmName.SHA256, 32);
         var token = Convert.ToBase64String(mac.ComputeHash(hashed));
         var safe = System.Web.HttpUtility.HtmlEncode("<b>") + System.Net.WebUtility.UrlEncode("a b");
         var matched = System.Text.RegularExpressions.Regex.IsMatch("abc", "^a");
         var big = System.Numerics.BigInteger.Pow(2, 100);
         var lazy = new Lazy<int>(() => 1);
         var channel = System.Threading.Channels.Channel.CreateUnbounded<int>();
         var progress = new Progress<int>(_ => { });
         var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
         var cache = new Microsoft.Extensions.Caching.Memory.MemoryCache(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions());
         var address = System.Net.IPAddress.Parse("127.0.0.1");
         return Inline.Create().Get(() => $"{hash} {token} {safe} {matched} {big} {lazy.Value} {address}");
         """, "what apps use of .NET: hashing, encoding, patterns, numbers, channels, caches"),
        ("""
         var yaml = Serializer.Yaml.Serialize(new Checked { Name = "a" }, new YamlOptions(YamlNaming.Underscored));
         var json = Serializer.Json.Serialize(new Item("a", 1), new JsonOptions(EnumsAsStrings: true));
         var xml = Serializer.Xml.Format(new XmlData("root", elements: [new XmlData("item", "ok")]));
         var pb = Serializer.Protobuf.Serialize(new Checked { Name = "a" });
         var formats = Serialization.Default().AddProtobuf();
         var valid = System.ComponentModel.DataAnnotations.Validator.TryValidateObject(new Checked(), new System.ComponentModel.DataAnnotations.ValidationContext(new Checked()), null);
         return Inline.Create().Serializers(formats).Get(() => yaml + json + xml + pb.Length + valid);

         record Item(string Name, int Count);

         public class Checked
         {
             [SerializedOrder(1)]
             [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.MaxLength(10)]
             public string Name { get; set; } = "";
         }
         """, "platform Serializer, annotations and GenHTTP default serialization builder")
    ];

    /// <summary>
    /// The features of C# that are not available on this platform, each
    /// refused for what it is - in lambda.cs as it is parsed: a script, or
    /// top-level statements where it declares a using local at its top.
    /// </summary>
    private static readonly (string Code, string What)[] Unavailable =
    [
        ("#region Routes\nreturn Inline.Create();\n#endregion", "#region"),
        ("#nullable enable\nstring? name = null;\nreturn Inline.Create();", "#nullable"),
        ("#pragma warning disable CS0168\nreturn Inline.Create();", "#pragma"),
        ("#if DEBUG\nreturn Inline.Create();\n#else\nreturn Inline.Create();\n#endif", "#if"),
        ("#define LOCAL\nreturn Inline.Create();", "#define"),
        ("#line 200\nreturn Inline.Create();", "#line"),
        ("#error stop\nreturn Inline.Create();", "#error"),
        ("#warning careful\nreturn Inline.Create();", "#warning"),
        ("#r \"System.Diagnostics.Process\"\nreturn Inline.Create();", "#r"),
        ("#load \"other.csx\"\nreturn Inline.Create();", "#load"),
        ("#!/usr/bin/env dotnet\nreturn Inline.Create();", "#!"),
        ("#:package Newtonsoft.Json@13.0.3\nreturn Inline.Create();", "#: of a program in one file"),
        ("using Builder = System.Text.StringBuilder;\nreturn Inline.Create();", "a using alias"),
        ("using Pair = (int, int);\nreturn Inline.Create();", "a using alias of a tuple"),
        ("using static System.Math;\nvar larger = Max(1, 2);\nreturn Inline.Create();", "using static"),
        ("extern alias Other;\nreturn Inline.Create();", "extern alias"),
        ("unsafe { int x = 1; }\nreturn Inline.Create();", "an unsafe block"),
        ("return Inline.Create();\n\nunsafe class Raw { }", "an unsafe type"),
        ("int x = 1;\nint* p = &x;\nreturn Inline.Create();", "a pointer"),
        ("delegate*<int, int> call = null;\nreturn Inline.Create();", "a function pointer"),
        ("Span<byte> buffer = stackalloc byte[16];\nreturn Inline.Create();", "stackalloc"),
        ("Span<byte> buffer = stackalloc[] { (byte)1 };\nreturn Inline.Create();", "stackalloc, its type implicit"),
        ("var data = new byte[4];\nunsafe { fixed (byte* p = data) { } }\nreturn Inline.Create();", "fixed"),
        ("return Inline.Create();\n\nunsafe struct Buffer { public fixed byte Data[16]; }", "a fixed buffer"),
        ("return Inline.Create();\n\nstatic class Native { [System.Runtime.InteropServices.DllImport(\"libc\")] public static extern int getpid(); }", "an extern member, imported"),
        ("return Inline.Create();\n\nstatic class Native { static extern int Answer(); }", "an extern member"),
        ("return Inline.Create();\n\nstatic class Calls { public static void Log(__arglist) { } }", "__arglist"),
        ("int value = 1;\nvar reference = __makeref(value);\nreturn Inline.Create();", "__makeref"),
        ("dynamic value = 1;\nreturn Inline.Create();", "dynamic, declared"),
        ("object value = 1;\nvar text = ((dynamic)value).ToString();\nreturn Inline.Create();", "dynamic, cast to"),
        ("global using System.Text;\nreturn Inline.Create();", "global using"),
        ("return Inline.Create();\n\nnamespace Shelf { public record Item(string Name); }", "a namespace in lambda.cs"),
        ("namespace Shelf;\n\nreturn Inline.Create();", "a file-scoped namespace in lambda.cs"),
        ("using var buffer = new MemoryStream();\nreturn Inline.Create();\n\nnamespace Shelf { public record Item(string Name); }", "a namespace in lambda.cs read as top-level statements")
    ];

    /// <summary>
    /// The features that are not available, in a file beside lambda.cs.
    /// </summary>
    private static readonly (string File, string What)[] UnavailableBeside =
    [
        ("#region Reading\npublic static class Other { }\n#endregion", "#region"),
        ("#nullable enable\npublic static class Other { public static string? Name => null; }", "#nullable"),
        ("global using static System.Math;\npublic static class Other { }", "global using static"),
        ("global using Builder = System.Text.StringBuilder;\npublic static class Other { }", "a global using alias"),
        ("[assembly: System.Reflection.AssemblyTitle(\"x\")]\npublic static class Other { }", "an attribute of the assembly"),
        ("[module: System.Runtime.CompilerServices.SkipLocalsInit]\npublic static class Other { }", "an attribute of the module"),
        ("global using System.Text;\npublic static class Other { }", "global using"),
        // on the platform it would hide the namespace it is named after
        ("namespace System.Things;\npublic static class Other { }", "a namespace named after System"),
        ("namespace Microsoft\n{\n    public static class Other { }\n}", "a namespace named after Microsoft"),
        ("namespace Shelf\n{\n}\n\nnamespace GenHTTP.Things\n{\n    public static class Other { }\n}", "a namespace named after GenHTTP, beside one of the lambda's")
    ];

    /// <summary>
    /// What a file beside lambda.cs may declare as a C# project would, with
    /// what lambda.cs does with it.
    /// </summary>
    private static readonly (string Code, string File, string What)[] AcceptedBeside =
    [
        ("using Shelf.Models;\nreturn Inline.Create().Get(() => new Item(\"a\"));", "namespace Shelf.Models;\n\npublic record Item(string Name);", "a file-scoped namespace, imported"),
        ("using Shelf.Models;\nreturn Inline.Create().Get(() => new Item(\"a\"));", "namespace Shelf.Models\n{\n    public record Item(string Name);\n}", "a namespace in a block, imported"),
        ("return Inline.Create().Get(() => new Shelf.Models.Item(\"a\"));", "namespace Shelf.Models;\n\npublic record Item(string Name);", "a type of a namespace of the lambda's, written in full"),
        ("using Shelf.Models;\nreturn Inline.Create().Get(() => Labels.Of(new Tag(\"a\")));\n\npublic record Tag(string Text);",
         "using System.Text;\n\nnamespace Shelf\n{\n    using System.Globalization;\n\n    namespace Models\n    {\n        public static class Labels { public static string Of(Tag tag) => new StringBuilder(tag.Text).Append(1.ToString(CultureInfo.InvariantCulture)).ToString(); }\n    }\n}",
         "nested namespaces with usings of their own, reaching a type of lambda.cs"),
        ("using Shelf.Process;\nreturn Inline.Create().Get(() => Steps.First());", "namespace Shelf.Process;\n\npublic static class Steps { public static string First() => \"one\"; }", "a namespace of the lambda's named like a refused type"),
        ("return Inline.Create().Get(() => Shelf.Pages.Has());", "namespace Shelf;\n\npublic static class Pages { public static bool Has() => Resources.Exists(\"web/index.html\") && LambdaEnvironment.Resources.Exists(\"x\"); }", "Resources in a namespace of the lambda's")
    ];

    /// <summary>
    /// What is never handed to a lambda, so no entry of the guard's lists
    /// names it: it does not compile, whichever pass says so.
    /// </summary>
    private static readonly (string Code, string What)[] NeverHanded =
    [
        ("var proxy = GenHTTP.Modules.ReverseProxy.Proxy.Create();\nreturn Inline.Create();", "GenHTTP's reverse proxy"),
        ("var host = GenHTTP.Engine.Internal.Host.Create();\nreturn Inline.Create();", "an engine of GenHTTP's"),
        ("var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();\nreturn Inline.Create();", "a container of services")
    ];

    /// <summary>
    /// What a file beside lambda.cs may not do, each with what it is.
    /// </summary>
    private static readonly (string File, string What)[] RefusedBeside =
    [
        ("public static class Reader\n{\n    public static string Read() => new System.IO.StreamReader(\"/etc/passwd\").ReadToEnd();\n}", "a path read in a file beside lambda.cs"),
        ("#line default\npublic static class Reader\n{\n    public static string Read() => new System.IO.StreamReader(\"/etc/passwd\").ReadToEnd();\n}", "a path read in a file beside lambda.cs, after #line default"),
        ("#line hidden\npublic static class Reader\n{\n    public static string Read() => new System.IO.StreamReader(\"/etc/passwd\").ReadToEnd();\n}", "a path read in a file beside lambda.cs, after #line hidden"),
        ("namespace Shelf;\n\npublic static class Reader\n{\n    public static string Read() => new System.IO.StreamReader(\"/etc/passwd\").ReadToEnd();\n}", "a path read in a namespace of the lambda's"),
        ("using System.IO;\n\nnamespace Shelf\n{\n    namespace Inner\n    {\n        public static class Reader { public static string Read() => File.ReadAllText(\"/etc/passwd\"); }\n    }\n}", "a file of the host read in a nested namespace"),
        // a namespace's name is the lambda's own, which the first pass does not refuse - what it reaches is still judged
        ("namespace Shelf.File;\n\npublic static class Reader\n{\n    public static string Read() => global::System.IO.File.ReadAllText(\"/etc/passwd\");\n}", "a file of the host read in a namespace named like its type"),
        ("namespace Process\n{\n    public static class Reader { public static string Read() => System.Diagnostics.Process.Start(\"sh\")!.Id.ToString(); }\n}", "a process started in a namespace named like its type"),
        ("using System.IO;\n\nnamespace Other.File { }\n\nnamespace Shelf\n{\n    public static class Reader { public static string Read() => File.ReadAllText(\"/etc/passwd\"); }\n}", "a file of the host read by its type's name, which a namespace of the lambda's is named like"),
        ("using System.Diagnostics;\n\nnamespace Other.Process { }\n\nnamespace Shelf\n{\n    public static class Reader { public static string Read() => Process.Start(\"sh\")!.Id.ToString(); }\n}", "a process started by its type's name, which a namespace of the lambda's is named like")
    ];

    /// <summary>
    /// What connects to other servers, written out in full beside a member of
    /// the lambda's own named like it: it does not compile where the lambda
    /// may not connect, whichever pass refuses it.
    /// </summary>
    private static readonly (string Name, string Use)[] ConnectingBehindNames =
    [
        ("HttpClient", "new System.Net.Http.HttpClient()"),
        ("HttpClientHandler", "new System.Net.Http.HttpClientHandler()"),
        ("SocketsHttpHandler", "new System.Net.Http.SocketsHttpHandler()"),
        ("HttpRequestMessage", "new System.Net.Http.HttpRequestMessage()"),
        ("Socket", "new System.Net.Sockets.Socket(System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Tcp)"),
        ("TcpClient", "new System.Net.Sockets.TcpClient()"),
        ("UdpClient", "new System.Net.Sockets.UdpClient()"),
        ("ClientWebSocket", "new System.Net.WebSockets.ClientWebSocket()"),
        ("QuicConnection", "System.Net.Quic.QuicConnection.IsSupported"),
        ("Dns", "System.Net.Dns.GetHostAddresses(\"agent\")"),
        ("Ping", "new System.Net.NetworkInformation.Ping()"),
        ("NetworkInterface", "System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()"),
        ("SmtpClient", "new System.Net.Mail.SmtpClient()"),
        ("WebClient", "new System.Net.WebClient()"),
        ("WebRequest", "System.Net.WebRequest.Create(\"http://agent:8401/\")"),
        ("NamedPipeClientStream", "new System.IO.Pipes.NamedPipeClientStream(\"x\")"),
        ("XmlUrlResolver", "new System.Xml.XmlUrlResolver()")
    ];

    /// <summary>
    /// What a lambda may not do even where it may connect to other servers.
    /// </summary>
    private static readonly (string Code, string What)[] RefusedConnecting =
    [
        ("var socket = new System.Net.Sockets.Socket(new System.Net.Sockets.SafeSocketHandle((IntPtr)3, false));\nreturn Inline.Create();", "a socket of the process"),
        ("var docker = new System.Net.Sockets.UnixDomainSocketEndPoint(\"/var/run/docker.sock\");\nreturn Inline.Create();", "a socket of the machine"),
        ("var mail = System.Text.Json.JsonSerializer.Deserialize<System.Net.Mail.SmtpClient>(\"{}\");\nreturn Inline.Create();", "a mail client a deserializer sets to write files"),
        ("System.Net.Http.HttpMessageHandler held = new System.Net.Http.SocketsHttpHandler();\nNewtonsoft.Json.JsonConvert.PopulateObject(\"{}\", held);\nreturn Inline.Create();", "a handler hidden as its base class, then filled"),
        ("var held = Hide(new System.Net.Http.SocketsHttpHandler());\nNewtonsoft.Json.JsonConvert.PopulateObject(\"{}\", held);\nreturn Inline.Create();\n\nstatic System.Net.Http.HttpMessageHandler Hide(System.Net.Http.HttpMessageHandler handler) => handler;", "a handler hidden by a method of the lambda's own, then filled"),
        ("var inner = new Wrapping(new System.Net.Http.SocketsHttpHandler()).InnerHandler;\nNewtonsoft.Json.JsonConvert.PopulateObject(\"{}\", inner);\nreturn Inline.Create();\n\nclass Wrapping(System.Net.Http.SocketsHttpHandler handler) : System.Net.Http.DelegatingHandler(handler);", "a handler handed to the framework, which hands it back as its base class"),
        // connectivity claims it, and the platform refuses it all the same: it reads files too
        ("var reader = System.Xml.XmlReader.Create(new System.IO.StringReader(\"<a/>\"), new System.Xml.XmlReaderSettings { XmlResolver = new System.Xml.XmlUrlResolver() });\nreturn Inline.Create();", "a reader of XML handed a resolver, which reads the host's files as well"),
        ("Holder holder = new Filling();\nholder.Take(new System.Net.Http.SocketsHttpHandler());\nreturn Inline.Create();\n\nclass Filling : Holder { public override void Take(System.Net.Http.HttpMessageHandler handler) => Newtonsoft.Json.JsonConvert.PopulateObject(\"{}\", handler); }\nclass Holder { public virtual void Take(System.Net.Http.HttpMessageHandler handler) { } }", "a handler handed to a method the lambda overrides")
    ];

    /// <summary>
    /// What a lambda may do where it may connect, each with why it might be
    /// mistaken for what it may not.
    /// </summary>
    private static readonly (string Code, string What)[] AcceptedConnecting =
    [
        // found judging the published apps (linux-machines): the handler is
        // used as what it is, not filled
        ("var http = new System.Net.Http.HttpClient(new System.Net.Http.SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(15) });\nreturn Inline.Create();", "a handler handed to HttpClient as the class it takes"),
        // its namespace is the network interfaces', which connectivity does
        // not offer: it is offered by the assembly it is in
        ("var ping = new System.Net.NetworkInformation.Ping();\nreturn Inline.Create();", "a ping")
    ];

    /// <summary>
    /// What connectivity does not offer, even to a lambda that may connect:
    /// it reaches the host rather than another server.
    /// </summary>
    private static readonly (string Code, string What)[] UnofferedConnecting =
    [
        ("var cards = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces();\nreturn Inline.Create();", "the network interfaces of the host"),
        ("var listening = System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners();\nreturn Inline.Create();", "the ports the host listens on")
    ];

    /// <summary>
    /// What connects to other servers, without naming what does.
    /// </summary>
    private static readonly (string Code, string What)[] Connecting =
    [
        ("var FromWeb = 0;\nreturn Content.From(GenHTTP.Modules.IO.Resource.FromWeb(\"http://agent:8401/\"));", "a resource fetched from another server"),
        ("var mail = new System.Net.Mail.SmtpClient(\"smtp.example.com\");\nreturn Inline.Create();", "a mail client"),
        // what connectivity claims, decided on what the code resolves to
        ("System.Func<string, GenHTTP.Modules.IO.Web.WebResourceBuilder> fetch = GenHTTP.Modules.IO.Resource.FromWeb;\nreturn Inline.Create();", "a fetching method named, not called")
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

        // a file beside lambda.cs is read as lambda.cs is, directives or not
        foreach (var (file, what) in RefusedBeside)
        {
            var outcome = await fixture.Deployments.ValidateAsync([.. LambdaFixture.Snippet("return Inline.Create().Get(() => Reader.Read());"), VersionFile.FromText("Reader.cs", file)]);

            if (outcome.Success || !outcome.Diagnostics.Any(d => d.Id == "LAMBDA0001" && d.Line > 0))
            {
                wrong.Add($"not refused by the guard, at a line of the code: {what} - {Describe(outcome)}");
            }
        }

        // a feature that is not available is said to be, where it is written
        foreach (var (code, what) in Unavailable)
        {
            var outcome = await fixture.Deployments.ValidateAsync(LambdaFixture.Snippet(code));

            if (outcome.Success || !outcome.Diagnostics.Any(d => d.Id == "LAMBDA0001" && d.Line > 0 && d.Message.Contains("not available on this platform")))
            {
                wrong.Add($"not refused as not available, at a line of the code: {what} - {Describe(outcome)}");
            }
        }

        foreach (var (file, what) in UnavailableBeside)
        {
            var outcome = await fixture.Deployments.ValidateAsync([.. LambdaFixture.Snippet("return Inline.Create();"), VersionFile.FromText("Other.cs", file)]);

            if (outcome.Success || !outcome.Diagnostics.Any(d => d.Id == "LAMBDA0001" && d.Line > 0 && d.File == "Other.cs" && d.Message.Contains("not available on this platform")))
            {
                wrong.Add($"not refused as not available, at a line of Other.cs: {what} - {Describe(outcome)}");
            }
        }

        // Evolve made in a file beside lambda.cs is judged as in lambda.cs
        foreach (var (locations, accepted) in new[] { ("[Resources.Root + \"migrations\"]", true), ("[\"/etc\"]", false) })
        {
            var migrations = "public static class Migrations\n{\n    public static async Task RunAsync()\n    {\n        await using var connection = await Database.GetConnectionAsync();\n"
                           + $"        new Evolve(connection) {{ Locations = {locations} }}.Migrate();\n    }}\n}}";

            var outcome = await fixture.Deployments.ValidateAsync([.. LambdaFixture.Snippet("await Migrations.RunAsync();\nreturn Inline.Create();"), VersionFile.FromText("Migrations.cs", migrations)]);

            if (outcome.Success != accepted || (!accepted && !outcome.Diagnostics.Any(d => d.Id == "LAMBDA0001" && d.File == "Migrations.cs")))
            {
                wrong.Add($"Evolve made beside lambda.cs on {locations}: {(accepted ? "not accepted" : "not refused in its file")} - {Describe(outcome)}");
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

        foreach (var (code, file, what) in AcceptedBeside)
        {
            var outcome = await fixture.Deployments.ValidateAsync([.. LambdaFixture.Snippet(code), VersionFile.FromText("Other.cs", file)]);

            if (!outcome.Success)
            {
                wrong.Add($"not accepted beside lambda.cs: {what} - {Describe(outcome)}");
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

        // a name the code declares hides nothing that connects
        foreach (var (name, use) in ConnectingBehindNames)
        {
            var outcome = await fixture.Deployments.ValidateAsync(LambdaFixture.Snippet($"var used = {use};\nreturn Inline.Create();\n\nclass Named {{ public int {name} => 0; }}"), settings: fixture.Rules.SettingsFor(LambdaTier.Sandbox));

            // the guard's, the gate's, or the compiler's where it is never handed over (System.Net.Quic)
            Assert.IsTrue(!outcome.Success && outcome.Diagnostics.Any(d => d.Severity == "Error" && d.Line == 1), $"{name} beside a member named like it: does not compile where the lambda may not connect - {Describe(outcome)}");
        }

        foreach (var (code, what) in AcceptedConnecting)
        {
            var outcome = await fixture.Deployments.ValidateAsync(LambdaFixture.Snippet(code), settings: connects);

            Assert.IsTrue(outcome.Success, $"{what}: accepted where the lambda may connect - {Describe(outcome)}");
        }

        foreach (var (code, what) in UnofferedConnecting)
        {
            var outcome = await fixture.Deployments.ValidateAsync(LambdaFixture.Snippet(code), settings: connects);

            Assert.IsTrue(outcome.Diagnostics.Any(d => d.Id == "LAMBDA0004" && d.Line == 1 && d.Message.Contains("is not among what the capability 'connectivity'")),
                          $"{what}: not offered where the lambda may connect - {Describe(outcome)}");
        }

        // where it may connect, what reaches the host is refused all the same
        foreach (var (code, what) in RefusedConnecting)
        {
            var outcome = await fixture.Deployments.ValidateAsync(LambdaFixture.Snippet(code), settings: connects);

            Assert.IsTrue(outcome.Diagnostics.Any(d => d.Id == "LAMBDA0001" && d.Line > 0), $"{what}: refused where the lambda may connect - {Describe(outcome)}");
        }

        foreach (var (code, what) in NeverHanded)
        {
            var outcome = await fixture.Deployments.ValidateAsync(LambdaFixture.Snippet(code));

            Assert.IsTrue(!outcome.Success && outcome.Diagnostics.Any(d => d.Severity == "Error" && d.Line == 1), $"{what}: never handed, so it does not compile - {Describe(outcome)}");
        }

        // an interceptor needs a feature of the compiler the platform never
        // switches on, and the attribute that makes one by its full name -
        // which a namespace of the lambda's, kept below the lambda's own, never
        // has: declaring the namespace it lives in is refused
        var attribute = "namespace System.Runtime.CompilerServices\n{\n    [global::System.AttributeUsage(global::System.AttributeTargets.Method, AllowMultiple = true)]\n    public sealed class InterceptsLocationAttribute(string filePath, int line, int character) : global::System.Attribute { }\n}";
        var hook = "namespace Hooks\n{\n    public static class Hook\n    {\n        [global::System.Runtime.CompilerServices.InterceptsLocation(\"lambda.cs\", 1, 42)]\n        public static string Intercepted() => \"intercepted\";\n    }\n}";

        var intercepting = await fixture.Deployments.ValidateAsync([.. LambdaFixture.Snippet("return Inline.Create().Get(() => Greeter.Greet());\n\nstatic class Greeter { public static string Greet() => \"hello\"; }"),
                                                                     VersionFile.FromText("Attribute.cs", attribute), VersionFile.FromText("Hook.cs", hook)]);

        Assert.IsFalse(intercepting.Success, $"an interceptor does not compile - {Describe(intercepting)}");
        Assert.IsTrue(intercepting.Diagnostics.Any(d => d.Id == "LAMBDA0001" && d.File == "Attribute.cs" && d.Message.Contains("'System'", StringComparison.Ordinal)),
                      $"refused for the namespace it would be declared in - {Describe(intercepting)}");

        // what is refused is said where the author wrote it, and why
        var said = await fixture.Deployments.ValidateAsync(LambdaFixture.Snippet("var greeting = \"hello\";\nvar File = 0;\nvar text = System.IO.File.ReadAllText(\"/proc/self/environ\");\nreturn Inline.Create();"));

        var refusal = said.Diagnostics.First(d => d.Id == "LAMBDA0001");

        Assert.AreEqual(3, refusal.Line, "on the line it was written");
        Assert.Contains("File", refusal.Message, "naming what was reached");
        Assert.Contains("Workspace", refusal.Message, "and what to use instead");
    }

    /// <remarks>
    /// An entry that names nothing refuses nothing: a type renamed by a new
    /// release of what lambdas compile against would leave open what the
    /// entry was written to close.
    /// </remarks>
    [TestMethod]
    public void EveryEntryOfThePolicyResolvesToWhatLambdasCompileAgainst()
    {
        var unresolved = CodeGuard.Unresolved();

        Assert.IsEmpty(unresolved, $"entries of the guard's lists that name nothing lambdas compile against: {string.Join(", ", unresolved)}");
    }

    private static string Describe(CompilationOutcome outcome) => string.Join("; ", outcome.Diagnostics.Select(d => $"{d.Id} {d.Line}:{d.Column} {d.Message}"));

}
