using GenHTTP.Lambda.Services.Deployment.Model;

using Microsoft.CodeAnalysis;

namespace GenHTTP.Lambda.Services.Deployment.Compilation;

/// <summary>
/// The pass of the code guard that judges what the code reaches, as the
/// compiler resolved it (<see cref="CodeReach"/>): the files of the host,
/// its process and environment, reflection, state every lambda of the
/// process shares, native code - and the scaffolding the platform generates
/// around the lambda.
/// </summary>
/// <remarks>
/// <para>
/// Nothing here depends on how the code spells a name. A type is the type
/// of that full name in an assembly that is not the lambda's own - a type the
/// lambda declares is its own, whatever it is called - and a member is
/// found along what it overrides, so a refused member is refused through
/// every class that inherits it. The pass that reads the text
/// (<see cref="SyntaxGuard"/>) went around by declaring a name of one's own
/// (<c>var File = 0;</c>) and could not see what a name resolved to at all
/// (<c>new StreamReader("/proc/self/environ")</c>, <c>Type.GetType(...)</c>).
/// </para>
/// <para>
/// Reflection is closed off by what it hands out rather than by its entry
/// points, which are many: an expression whose type is - at any depth - a
/// type of <c>System.Reflection</c> or a runtime handle is refused, however
/// it was come by (a delegate's <c>Method</c>, an exception's
/// <c>TargetSite</c>), and of <see cref="Type"/> only what describes a type
/// may be used.
/// </para>
/// <para>
/// State of the process is what every lambda shares: writing a static
/// property or field, or subscribing to a static event, of anything but the
/// lambda's own types is refused, and so are the few calls that set such
/// state or hand out what other requests used.
/// </para>
/// </remarks>
internal static partial class HostGuard
{

    #region Reasons

    private const string Files = "the files of the host are off limits - use Workspace for what the lambda keeps and Resources for what it ships, and read a body or another stream";

    private const string Host = "the process of the host and its environment are off limits";

    private const string Reflection = "reflection is disabled";

    private const string Shared = "it changes or reads what every lambda of the process shares";

    private const string Native = "native code and memory are off limits";

    private const string Listening = "a lambda answers requests through its handler and listens on no port of the host";

    private const string Server = "the server behind a request is the platform's, not the lambda's";

    private const string Database = "use Database.GetConnectionAsync() for the lambda's own database, and a context of Entity Framework on that connection";

    private const string Certificates = "certificates and key stores of the host are off limits";

    private const string Scaffolding = "it is part of the code the platform generates around the lambda";

    private const string Dynamic = "binding at run time goes around what a lambda may use";

    /// <summary>
    /// The feature <c>dynamic</c>, refused in the words of the features that
    /// are not available (<see cref="FeatureGuard"/>) rather than as what it
    /// reaches.
    /// </summary>
    private const string Late = "dynamic";

    private const string Proxying = "a lambda serves what it makes and passes no request on to another server";

    private const string Kept = "a request, the server and its end points are used while a request is handled - read what is needed off them, and keep or hand on that instead";

    private const string Unclassified = "the guard cannot tell what it reaches, so it is refused";

    private const string NotListed = "it is not among what a lambda may use of what the platform is built on";

    #endregion

    #region Rules

    /// <summary>
    /// Namespaces nothing of which a lambda may reach - neither a member nor a
    /// type named - with what is below them.
    /// </summary>
    /// <remarks>
    /// Only what a lambda is compiled against: an entry naming nothing there
    /// refuses nothing (<see cref="Unresolved"/>). What is never handed to a
    /// lambda - the engines, GenHTTP's dependency injection and reverse
    /// proxy - is kept out by <see cref="ReferenceProvider"/>; an interceptor
    /// needs a feature of the compiler the platform never switches on, so
    /// the attribute that would make one is the lambda's own and does nothing.
    /// </remarks>
    private static readonly (string Namespace, string Reason)[] Namespaces =
    [
        ("System.Reflection", Reflection),
        ("System.Runtime.Loader", Reflection),
        ("System.Resources", Reflection),
        ("System.ComponentModel.Design", Reflection),
        ("System.Runtime.Serialization.Formatters", Reflection),
        ("System.Linq.Expressions", Reflection),
        ("Namotion.Reflection", Reflection),
        ("System.Runtime.InteropServices", Native),
        ("System.Diagnostics", Host),
        ("Microsoft.Win32", Host),
        ("System.Security.AccessControl", Host),
        ("System.Security.Principal", Host),
        ("Microsoft.Extensions.DependencyModel", Host),
        ("System.IO.Pipes", Host),
        ("System.Security.Cryptography.X509Certificates", Certificates),
        ("System.IO.MemoryMappedFiles", Files),
        ("System.IO.Enumeration", Files),
        ("System.IO.IsolatedStorage", Files),
        ("System.Xml.Xsl", Files),
        ("NJsonSchema", Files),
        ("NSwag", Files),
        ("SharpCompress", Files),
        ("GenHTTP.Modules.IO.FileSystem", Files),
        ("GenHTTP.Modules.IO.Embedded", Files),
        ("Microsoft.IdentityModel.Logging", Shared),
        ("GenHTTP.Api.Ioxide", Server),
        // Interaction.Shell, Interaction.Environ, FileSystem, late binding
        ("Microsoft.VisualBasic", Host),
        ("Microsoft.CSharp", Dynamic),
        ("System.Dynamic", Dynamic),
        ("System.Xml.Resolvers", Files),
        ("Microsoft.Extensions.DependencyInjection", Reflection),
        ("SQLitePCL", Native),
        ("Microsoft.CodeAnalysis", Reflection)
    ];

    /// <summary>
    /// Namespaces below a refused one that a lambda may use all the same.
    /// </summary>
    /// <remarks>
    /// The attributes that tell the compiler what may be null.
    /// </remarks>
    private static readonly string[] Exceptions = ["System.Diagnostics.CodeAnalysis"];

    /// <summary>
    /// Namespaces whose types are refused wherever they turn up, as what an
    /// expression is included: what reflection hands out.
    /// </summary>
    private static readonly string[] AnywhereNamespaces = ["System.Reflection", "System.Runtime.Loader"];

    /// <summary>
    /// Types refused wherever they turn up, as what an expression is included,
    /// by their full metadata names.
    /// </summary>
    private static readonly Dictionary<string, string> Anywhere = new(StringComparer.Ordinal)
    {
        ["System.RuntimeTypeHandle"] = Reflection,
        ["System.RuntimeMethodHandle"] = Reflection,
        ["System.RuntimeFieldHandle"] = Reflection,
        ["System.ModuleHandle"] = Reflection,
        ["System.RuntimeArgumentHandle"] = Reflection,
        ["System.TypedReference"] = Reflection,
        ["System.ArgIterator"] = Reflection,
        ["System.IServiceProvider"] = Reflection,
        // has a serializer make any type an input names, or invoke non-public constructors
        ["Newtonsoft.Json.TypeNameHandling"] = Reflection,
        ["Newtonsoft.Json.ConstructorHandling"] = Reflection,
        ["ProtoBuf.MemberSerializationOptions"] = Reflection
    };

    /// <summary>
    /// Types none of whose members a lambda may reach, and which it may not
    /// name either, by their full metadata names - but for what
    /// <see cref="Assessed"/> lists.
    /// </summary>
    private static readonly Dictionary<string, string> Types = new(StringComparer.Ordinal)
    {
        ["System.IO.File"] = Files,
        ["System.IO.FileInfo"] = Files,
        ["System.IO.Directory"] = Files,
        ["System.IO.DirectoryInfo"] = Files,
        ["System.IO.DriveInfo"] = Files,
        ["System.IO.FileSystemInfo"] = Files,
        ["System.IO.FileSystemWatcher"] = Files,
        ["System.IO.FileStream"] = Files,
        ["System.IO.Path"] = Files,
        ["System.IO.RandomAccess"] = Files,
        ["System.IO.UnmanagedMemoryStream"] = Native,
        ["System.IO.Compression.ZipFile"] = Files,
        ["System.IO.Compression.ZipFileExtensions"] = Files,
        ["System.Formats.Tar.TarFile"] = Files,
        ["System.Xml.XmlResolver"] = Files,
        ["System.Xml.XmlUrlResolver"] = Files,
        ["System.Xml.XmlSecureResolver"] = Files,
        ["System.Environment"] = Host,
        ["System.AppContext"] = Host,
        ["System.AppDomain"] = Host,
        ["System.Runtime.GCSettings"] = Host,
        ["System.Runtime.ProfileOptimization"] = Host,
        ["System.Runtime.ControlledExecution"] = Host,
        ["System.GC"] = Host,
        ["System.Threading.Thread"] = Host,
        ["System.Threading.ThreadPool"] = Host,
        ["System.Threading.ThreadPoolBoundHandle"] = Host,
        // named, they are shared with every process of the machine
        ["System.Threading.Mutex"] = Host,
        ["System.Threading.Semaphore"] = Host,
        ["System.Threading.EventWaitHandle"] = Host,
        ["System.Activator"] = Reflection,
        ["System.ComponentModel.TypeDescriptor"] = Reflection,
        ["System.ComponentModel.TypeDescriptionProvider"] = Reflection,
        ["System.ComponentModel.MemberDescriptor"] = Reflection,
        ["System.ComponentModel.PropertyDescriptor"] = Reflection,
        ["System.ComponentModel.EventDescriptor"] = Reflection,
        ["System.Security.Cryptography.CryptoConfig"] = Reflection,
        ["System.Runtime.Serialization.FormatterServices"] = Reflection,
        ["System.Runtime.Serialization.SerializationBinder"] = Reflection,
        ["System.Runtime.Serialization.DataContractResolver"] = Reflection,
        ["Newtonsoft.Json.Serialization.DefaultSerializationBinder"] = Reflection,
        ["Newtonsoft.Json.Serialization.ISerializationBinder"] = Reflection,
        ["Newtonsoft.Json.Serialization.ReflectionValueProvider"] = Reflection,
        ["Newtonsoft.Json.Serialization.ExpressionValueProvider"] = Reflection,
        ["Newtonsoft.Json.Serialization.DynamicValueProvider"] = Reflection,
        ["Newtonsoft.Json.Serialization.IValueProvider"] = Reflection,
        ["Newtonsoft.Json.Serialization.ReflectionAttributeProvider"] = Reflection,
        ["Newtonsoft.Json.Serialization.IAttributeProvider"] = Reflection,
        ["Newtonsoft.Json.Serialization.DiagnosticsTraceWriter"] = Host,
        ["ProtoBuf.Serializer+GlobalOptions"] = Shared,
        ["ProtoBuf.ProtoSurrogateAttribute"] = Reflection,
        ["System.Runtime.CompilerServices.RuntimeHelpers"] = Native,
        ["System.Runtime.CompilerServices.Unsafe"] = Native,
        ["System.Runtime.CompilerServices.ModuleInitializerAttribute"] = Native,
        ["System.Runtime.CompilerServices.UnsafeAccessorAttribute"] = Native,
        ["System.Runtime.CompilerServices.SkipLocalsInitAttribute"] = Native,
        ["System.Runtime.CompilerServices.InlineArrayAttribute"] = Native,
        ["System.Runtime.CompilerServices.MethodImplAttribute"] = Native,
        ["System.Runtime.CompilerServices.AsyncMethodBuilderAttribute"] = Native,
        ["System.Runtime.CompilerServices.CollectionBuilderAttribute"] = Native,
        ["System.Security.Cryptography.CspParameters"] = Certificates,
        ["System.Security.Cryptography.CngKey"] = Certificates,
        ["System.Security.Cryptography.CngProvider"] = Certificates,
        ["System.Net.HttpListener"] = Listening,
        ["System.Net.Sockets.TcpListener"] = Listening,
        ["System.Net.Quic.QuicListener"] = Listening,
        // a socket on a path is a file of the host
        ["System.Net.Sockets.UnixDomainSocketEndPoint"] = Files,
        // reads file: addresses as well as fetching
        ["System.Net.WebClient"] = Files,
        ["System.Net.WebRequest"] = Files,
        ["System.Net.FileWebRequest"] = Files,
        ["System.Net.HttpWebRequest"] = Files,
        ["System.Net.FtpWebRequest"] = Files,
        ["System.Net.Sockets.SendPacketsElement"] = Files,
        // a socket made of a handle of the process is any socket of the process
        ["System.Net.Sockets.SafeSocketHandle"] = Host,
        // an address of any family, a path among them
        ["System.Net.SocketAddress"] = Files,
        ["System.IO.FileSystemAclExtensions"] = Files,
        ["System.Runtime.CompilerServices.CallSite"] = Dynamic,
        ["System.Runtime.CompilerServices.CallSite`1"] = Dynamic,
        ["System.Runtime.CompilerServices.CallSiteBinder"] = Dynamic,
        ["System.Net.ServicePointManager"] = Shared,
        ["System.Net.ServicePoint"] = Shared,
        ["System.Data.Common.DbProviderFactories"] = Database,
        ["System.Data.Common.DbProviderFactory"] = Database,
        ["System.Data.Common.DbDataSource"] = Database,
        ["Microsoft.Data.Sqlite.SqliteFactory"] = Database,
        ["Microsoft.Data.Sqlite.SqliteConnectionStringBuilder"] = Database,
        ["Microsoft.EntityFrameworkCore.Infrastructure.AccessorExtensions"] = Database,
        ["Microsoft.EntityFrameworkCore.Infrastructure.RelationalOptionsExtension"] = Database,
        ["Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptionsBuilderInfrastructure"] = Database,
        ["Npgsql.NpgsqlConnectionStringBuilder"] = Database,
        ["Npgsql.NpgsqlDataSource"] = Database,
        ["Npgsql.NpgsqlDataSourceBuilder"] = Database,
        ["Npgsql.NpgsqlSlimDataSourceBuilder"] = Database,
        ["Npgsql.NpgsqlMultiHostDataSource"] = Database
    };

    /// <summary>
    /// What of <see cref="Type"/> a lambda may use: what describes a type,
    /// and nothing that leads to its members, its assembly or another type.
    /// </summary>
    private static readonly HashSet<string> TypeMembers = new(StringComparer.Ordinal)
    {
        "Name", "FullName", "Namespace", "ToString", "Equals", "GetHashCode", "op_Equality", "op_Inequality",
        "IsAbstract", "IsArray", "IsClass", "IsConstructedGenericType", "IsEnum", "IsGenericType", "IsGenericTypeDefinition", "IsInterface",
        "IsNested", "IsPrimitive", "IsPublic", "IsSealed", "IsValueType", "ContainsGenericParameters",
        "IsAssignableFrom", "IsAssignableTo", "IsInstanceOfType", "IsSubclassOf", "IsEquivalentTo",
        "GetGenericArguments", "GenericTypeArguments", "GetGenericTypeDefinition", "GetEnumNames", "GetEnumUnderlyingType", "IsEnumDefined",
        "GetTypeCode", "EmptyTypes"
    };

    /// <summary>
    /// Members of a type of <see cref="Types"/> a lambda may reach all the
    /// same: each assessed, and reaching nothing of the host.
    /// </summary>
    /// <remarks>
    /// An allow-list within the type, so that a member the framework adds
    /// later is refused with its type until somebody looked at it. Of
    /// <c>Path</c>, what works on the string it is handed - every app that
    /// tells a file's type by its name needs <c>GetExtension</c>; what
    /// resolves against the directory of the process (<c>GetFullPath</c>,
    /// <c>GetRelativePath</c>), looks at the disk (<c>Exists</c>,
    /// <c>GetTempFileName</c>) or names a place of the host
    /// (<c>GetTempPath</c>) stays refused, as does <c>InvalidPathChars</c>,
    /// an array every lambda shares.
    /// </remarks>
    internal static readonly Dictionary<string, HashSet<string>> Assessed = new(StringComparer.Ordinal)
    {
        ["System.IO.Path"] =
        [
            "GetExtension", "GetFileName", "GetFileNameWithoutExtension", "GetDirectoryName", "GetPathRoot", "ChangeExtension",
            "HasExtension", "Combine", "Join", "TryJoin", "IsPathRooted", "IsPathFullyQualified", "EndsInDirectorySeparator",
            "TrimEndingDirectorySeparator", "GetInvalidFileNameChars", "GetInvalidPathChars", "GetRandomFileName",
            "DirectorySeparatorChar", "AltDirectorySeparatorChar", "PathSeparator", "VolumeSeparatorChar"
        ]
    };

    /// <summary>
    /// Members refused by themselves, by the full metadata name of the type
    /// that declares them and their name - or only some of their overloads,
    /// or only writing them.
    /// </summary>
    private static readonly ILookup<(string Type, string Name), Rule> Members = new Rule[]
    {
        new("System.Object", "GetType", Reflection),
        new("System.Delegate", "CreateDelegate", Reflection),
        new("System.Delegate", "DynamicInvoke", Reflection),

        new("System.Console", "SetOut", Shared), new("System.Console", "SetError", Shared), new("System.Console", "SetIn", Shared),
        new("System.Console", "Out", Shared), new("System.Console", "Error", Shared), new("System.Console", "In", Shared),
        new("System.Console", "OpenStandardInput", Shared), new("System.Console", "OpenStandardOutput", Shared), new("System.Console", "OpenStandardError", Shared),
        new("System.Threading.SynchronizationContext", "SetSynchronizationContext", Shared),
        // what other requests rented and gave back is in there, uncleared
        new("System.Buffers.ArrayPool`1", "Shared", Shared + " - ArrayPool<T>.Create() makes a pool of the lambda's own"),
        new("System.Buffers.MemoryPool`1", "Shared", Shared),
        new("System.Text.Encoding", "RegisterProvider", Shared),
        new("System.UriParser", "Register", Shared),
        new("System.Globalization.CultureInfo", "ClearCachedData", Shared),
        new("System.TimeZoneInfo", "ClearCachedData", Shared),

        new("System.IO.StreamReader", ".ctor", Files, Overloads.PathFirst),
        new("System.IO.StreamWriter", ".ctor", Files, Overloads.PathFirst),
        new("System.Xml.XmlReader", "Create", Files, Overloads.PathFirst),
        new("System.Xml.XmlWriter", "Create", Files, Overloads.PathFirst),
        new("System.Xml.XmlTextReader", ".ctor", Files, Overloads.PathFirst),
        new("System.Xml.XmlTextWriter", ".ctor", Files, Overloads.PathFirst),
        new("System.Xml.XmlDocument", "Load", Files, Overloads.PathFirst),
        new("System.Xml.XmlDocument", "Save", Files, Overloads.PathFirst),
        new("System.Xml.XmlDataDocument", "Load", Files, Overloads.PathFirst),
        // what resolves types or non-public members for serializers
        new("Newtonsoft.Json.JsonSerializerSettings", "Binder", Reflection),
        new("Newtonsoft.Json.JsonSerializerSettings", "SerializationBinder", Reflection),
        new("Newtonsoft.Json.JsonSerializer", "Binder", Reflection),
        new("Newtonsoft.Json.JsonSerializer", "SerializationBinder", Reflection),
        new("Newtonsoft.Json.MemberSerialization", "Fields", Reflection),
        new("Newtonsoft.Json.Serialization.IContractResolver", "ResolveContract", Reflection),
        new("Newtonsoft.Json.Serialization.DefaultContractResolver", "ResolveContract", Reflection),
        new("Newtonsoft.Json.Serialization.DefaultContractResolver", "DefaultMembersSearchFlags", Reflection),
        new("Newtonsoft.Json.Serialization.DefaultContractResolver", "SerializeCompilerGeneratedMembers", Reflection),
        new("Newtonsoft.Json.Serialization.DefaultContractResolver", "IgnoreSerializableAttribute", Reflection),
        new("Newtonsoft.Json.Serialization.DefaultContractResolver", "IgnoreSerializableInterface", Reflection),
        new("ProtoBuf.ProtoMemberAttribute", "DynamicType", Reflection),
        new("ProtoBuf.ProtoContractAttribute", "SkipConstructor", Reflection),
        new("ProtoBuf.ImplicitFields", "AllFields", Reflection),
        new("ProtoBuf.ProtoIncludeAttribute", ".ctor", Reflection, Overloads.SecondString),
        new("ProtoBuf.ProtoReader", "ReadType", Reflection),
        new("ProtoBuf.ProtoReader+State", "ReadType", Reflection),
        new("YamlDotNet.Serialization.BuilderSkeleton`1", "EnablePrivateConstructors", Reflection),
        new("YamlDotNet.Serialization.BuilderSkeleton`1", "IncludeNonPublicProperties", Reflection),
        new("YamlDotNet.Serialization.Settings", "AllowPrivateConstructors", Reflection),

        // reads the migrations of whatever directories a configuration of the lambda's own names
        new("EvolveDb.Migration.FileMigrationLoader", ".ctor", Files),
        new("System.Xml.Schema.XmlSchemaCollection", "Add", Files, Overloads.TwoStrings),
        new("System.Xml.Linq.XDocument", "Load", Files, Overloads.PathFirst),
        new("System.Xml.Linq.XDocument", "Save", Files, Overloads.PathFirst),
        new("System.Xml.Linq.XElement", "Load", Files, Overloads.PathFirst),
        new("System.Xml.Linq.XElement", "Save", Files, Overloads.PathFirst),
        new("System.Xml.Linq.XStreamingElement", "Save", Files, Overloads.PathFirst),
        new("System.Xml.XPath.XPathDocument", ".ctor", Files, Overloads.PathFirst),
        new("System.Xml.Schema.XmlSchemaSet", "Add", Files, Overloads.TwoStrings),
        new("System.Data.DataSet", "ReadXml", Files, Overloads.PathFirst), new("System.Data.DataSet", "WriteXml", Files, Overloads.PathFirst),
        new("System.Data.DataSet", "ReadXmlSchema", Files, Overloads.PathFirst), new("System.Data.DataSet", "WriteXmlSchema", Files, Overloads.PathFirst),
        new("System.Data.DataSet", "InferXmlSchema", Files, Overloads.PathFirst),
        new("System.Data.DataTable", "ReadXml", Files, Overloads.PathFirst), new("System.Data.DataTable", "WriteXml", Files, Overloads.PathFirst),
        new("System.Data.DataTable", "ReadXmlSchema", Files, Overloads.PathFirst), new("System.Data.DataTable", "WriteXmlSchema", Files, Overloads.PathFirst),
        new("System.Net.Mail.Attachment", ".ctor", Files, Overloads.PathFirst),
        new("System.Net.Mail.AlternateView", ".ctor", Files, Overloads.PathFirst),
        new("System.Net.Mail.LinkedResource", ".ctor", Files, Overloads.PathFirst),
        new("System.Net.Mail.SmtpClient", "PickupDirectoryLocation", Files),
        new("System.Net.Mail.SmtpClient", "DeliveryMethod", Files, Overloads.Writing),
        new("System.Formats.Tar.TarEntry", "ExtractToFile", Files),
        new("System.Formats.Tar.TarEntry", "ExtractToFileAsync", Files),
        new("System.Formats.Tar.TarWriter", "WriteEntry", Files, Overloads.PathFirst),
        new("System.Formats.Tar.TarWriter", "WriteEntryAsync", Files, Overloads.PathFirst),
        new("System.Net.Sockets.Socket", "SendFile", Files), new("System.Net.Sockets.Socket", "SendFileAsync", Files),
        new("System.Net.Sockets.Socket", "BeginSendFile", Files),
        new("System.Net.Sockets.Socket", ".ctor", Host, Overloads.HandleFirst),

        new("System.Net.Sockets.Socket", "Bind", Listening), new("System.Net.Sockets.Socket", "Listen", Listening),
        new("System.Net.Sockets.Socket", "Accept", Listening), new("System.Net.Sockets.Socket", "AcceptAsync", Listening),
        new("System.Net.Sockets.Socket", "BeginAccept", Listening),
        new("System.Net.Sockets.UdpClient", ".ctor", Listening, Overloads.PortFirst),

        new("System.Data.Common.DbConnection", "ConnectionString", Database),
        new("System.Data.Common.DbConnection", "ChangeDatabase", Database),
        new("System.Data.IDbConnection", "ConnectionString", Database),
        new("System.Data.IDbConnection", "ChangeDatabase", Database),
        new("Microsoft.Data.Sqlite.SqliteConnection", "LoadExtension", Database),
        new("Microsoft.Data.Sqlite.SqliteConnection", "EnableExtensions", Database),
        new("Microsoft.Data.Sqlite.SqliteConnection", "ClearPool", Database),
        new("Microsoft.Data.Sqlite.SqliteConnection", "ClearAllPools", Database),
        new("Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions", "SetConnectionString", Database),
        new("Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions", "GetConnectionString", Database),
        new("Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions", "SetDbConnection", Database),
        new("Microsoft.EntityFrameworkCore.DbContextOptionsBuilder", "UseInternalServiceProvider", Database),
        new("Microsoft.EntityFrameworkCore.DbContextOptionsBuilder", "UseApplicationServiceProvider", Database),
        new("Microsoft.EntityFrameworkCore.DbContextOptionsBuilder", "UseRootApplicationServiceProvider", Database),
        new("Microsoft.EntityFrameworkCore.DbContextOptionsBuilder", "ReplaceService", Database),
        new("Microsoft.EntityFrameworkCore.DbContextOptionsBuilder", "UseMemoryCache", Database),
        new("Microsoft.EntityFrameworkCore.DbContextOptionsBuilder`1", "UseInternalServiceProvider", Database),
        new("Microsoft.EntityFrameworkCore.DbContextOptionsBuilder`1", "UseApplicationServiceProvider", Database),
        new("Microsoft.EntityFrameworkCore.DbContextOptionsBuilder`1", "UseRootApplicationServiceProvider", Database),
        new("Microsoft.EntityFrameworkCore.DbContextOptionsBuilder`1", "ReplaceService", Database),
        new("Microsoft.EntityFrameworkCore.DbContextOptionsBuilder`1", "UseMemoryCache", Database),
        new("Microsoft.EntityFrameworkCore.DbContextOptions", "FindExtension", Database),
        new("Microsoft.EntityFrameworkCore.DbContextOptions", "GetExtension", Database),
        new("Microsoft.EntityFrameworkCore.DbContextOptions", "Extensions", Database),
        new("Microsoft.EntityFrameworkCore.DbContextOptions", "WithExtension", Database),
        new("Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptions", "FindExtension", Database),
        new("Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptions", "Extensions", Database),
        new("Microsoft.EntityFrameworkCore.Infrastructure.IInfrastructure`1", "Instance", Database),
        new("Microsoft.EntityFrameworkCore.SqliteDbContextOptionsBuilderExtensions", "UseSqlite", Database, Overloads.WithoutConnection),
        new("Npgsql.NpgsqlConnection", "CloneWith", Database),
        new("Npgsql.NpgsqlConnection", "Clone", Database),
        new("System.ICloneable", "Clone", Database, Overloads.OfConnection),

        new("GenHTTP.Modules.IO.Resource", "FromFile", Files),
        new("GenHTTP.Modules.IO.Resource", "FromAssembly", Files),
        new("GenHTTP.Modules.IO.ResourceTree", "FromDirectory", Files),
        new("GenHTTP.Modules.IO.ResourceTree", "FromAssembly", Files),
        new("GenHTTP.Modules.Files.Assets", "From", Files, Overloads.PathFirst),
        new("GenHTTP.Modules.Files.Asset", "From", Files, Overloads.PathFirst),
        // what the workspace hands out is one of these, made on a directory of its own
        new("GenHTTP.Modules.Files.Multi.FileAssetsBuilder", ".ctor", Files),
        new("GenHTTP.Modules.Files.Multi.FileAssetsHandler", ".ctor", Files),
        new("GenHTTP.Modules.LoadBalancing.Provider.LoadBalancerBuilder", "Proxy", Proxying),

        new("GenHTTP.Api.Infrastructure.IServer", "Handler", Server),
        new("GenHTTP.Api.Infrastructure.IServer", "Properties", Server),
        new("GenHTTP.Api.Infrastructure.IServer", "Logging", Server),
        new("GenHTTP.Api.Infrastructure.IServer", "EndPoints", Server),
        new("GenHTTP.Api.Infrastructure.IServer", "StartAsync", Server),
        new("System.IAsyncDisposable", "DisposeAsync", Server, Overloads.OfServer),
        new("GenHTTP.Api.Infrastructure.IEndPoint", "Dispose", Server),
        new("System.IDisposable", "Dispose", Server, Overloads.OfEndPoint)
    }
    // an algorithm named by a string is made by CryptoConfig, which makes
    // whatever type the name names - each declares its own Create(string)
    .Concat(new[]
    {
        "HashAlgorithm", "KeyedHashAlgorithm", "HMAC", "MD5", "SHA1", "SHA256", "SHA384", "SHA512", "SymmetricAlgorithm", "Aes", "DES",
        "TripleDES", "RC2", "Rijndael", "AsymmetricAlgorithm", "RSA", "DSA", "ECDsa", "ECDiffieHellman", "RandomNumberGenerator"
    }.Select(t => new Rule($"System.Security.Cryptography.{t}", "Create", Reflection, Overloads.ByName)))
    .ToLookup(r => (r.Type, r.Name));

    /// <summary>
    /// What leads from a request to the server and the platform behind it,
    /// by public getters alone - so what a serializer that reads every
    /// property it finds would reach.
    /// </summary>
    /// <remarks>
    /// Such a value is used for what it is read for and is not handed on as
    /// something else: converted to <c>object</c>, it is one call away from
    /// <c>JsonConvert.SerializeObject</c>; kept by a type of the lambda's, one
    /// conversion away. The server and its end points are read for the few
    /// things that describe them, and not at all otherwise.
    /// </remarks>
    private static readonly Dictionary<string, HashSet<string>?> Leading = new(StringComparer.Ordinal)
    {
        ["GenHTTP.Api.Protocol.IRequest"] = null,
        ["GenHTTP.Api.Infrastructure.IPropertyBag"] = null,
        ["GenHTTP.Api.Infrastructure.IServer"] = new(StringComparer.Ordinal) { "Running", "Development", "Version", "ServerEngine" },
        ["GenHTTP.Api.Infrastructure.IEndPoint"] = new(StringComparer.Ordinal) { "Address", "Port", "Secure", "DualStack", "Protocols" },
        ["GenHTTP.Api.Infrastructure.IEndPointCollection"] = []
    };

    #endregion

    #region Functionality

    /// <summary>
    /// Judges what the code reaches, and returns a refusal for everything it
    /// may not.
    /// </summary>
    /// <param name="surfaces">What the lambda may reach of the capabilities, asked after the policy</param>
    internal static IReadOnlyList<CompilationDiagnostic> Inspect(Microsoft.CodeAnalysis.Compilation compilation, IReadOnlyList<Reach> reached, SurfaceGuard surfaces)
    {
        var findings = new List<CompilationDiagnostic>();

        var seen = new HashSet<(int Line, int Column, string Message)>();

        // what the compiler binds to nothing it refuses itself, saying what is wrong
        var broken = new Lazy<bool>(() => compilation.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error));

        var making = new Making(compilation);

        foreach (var reach in reached)
        {
            if (Judge(compilation, reach, surfaces, broken, making) is not var (id, reason, found, through))
            {
                continue;
            }

            var span = reach.Location.GetMappedLineSpan();

            var shown = found ?? reach.Symbol;

            var what = shown != null ? $"'{Display(shown)}' is not available inside a lambda ({reason})"
                     : $"'{Excerpt(reach.Location)}' is not available inside a lambda ({reason})";

            // what a surface refuses it says whole
            var message = id != "LAMBDA0001" ? reason
                        : reason == Late ? FeatureGuard.Message("'dynamic'", "use a type, or JsonElement and JsonNode for JSON of no fixed shape")
                        : through != null ? $"{what} - reached here without being named: what is handed '{Display(through)}' here may make and fill it by reflection, as a serializer does."
                        : reach.Kind == ReachKind.Implicit ? $"{what} - reached here without being named."
                        : $"{what}.";

            var line = span.StartLinePosition.Line + 1;
            var column = span.StartLinePosition.Character + 1;

            if (seen.Add((line, column, message)))
            {
                findings.Add(new CompilationDiagnostic("Error", id, message, line, column, span.HasMappedPath ? span.Path : null));
            }

            // what the platform refuses may be a capability's as well - XML
            // loaded from an address, which may be a file - and is said to be:
            // asking for the capability alone would not do
            if (id == "LAMBDA0001" && reach.Symbol != null && surfaces.Wanting(reach.Symbol) is var (wanting, said) && seen.Add((line, column, said)))
            {
                findings.Add(new CompilationDiagnostic("Error", wanting, said, line, column, span.HasMappedPath ? span.Path : null));
            }
        }

        return findings;
    }

    #endregion

    #region Judging

    private static (string Id, string Reason, ISymbol? What, ITypeSymbol? Through)? Judge(Microsoft.CodeAnalysis.Compilation compilation, Reach reach, SurfaceGuard surfaces, Lazy<bool> broken, Making making)
    {
        if (!CodeReach.IsWritten(reach.Location))
        {
            return null;
        }

        var refused = reach.Kind switch
        {
            ReachKind.Dynamic => Late,
            ReachKind.Unclassified => broken.Value ? null : Unclassified,
            ReachKind.Result => reach.Symbol is ITypeSymbol result ? Refused(compilation, result, anywhere: true) ?? Consumed(result, reach.Consumer) : null,
            ReachKind.Converted => reach.Symbol is ITypeSymbol to && reach.Receiver is { } from ? HandedOn(from, to) : null,
            ReachKind.Kept => reach.Symbol is ITypeSymbol kept && Leads(kept) ? Kept : null,
            ReachKind.Type => reach.Symbol is ITypeSymbol type ? Refused(compilation, type, anywhere: false) : null,
            ReachKind.Described => null,
            _ => reach.Symbol != null ? Member(compilation, reach.Symbol, reach.Kind, reach.Receiver) : null
        };

        if (refused != null)
        {
            return ("LAMBDA0001", refused, null, null);
        }

        if (Handed(reach, making) is var (found, why, through))
        {
            return ("LAMBDA0001", why, found, through);
        }

        if (Unavailable(compilation, reach, surfaces) is var (missing, shown))
        {
            return ("LAMBDA0001", NotListed, shown ? missing : null, null);
        }

        if (reach.Symbol != null && surfaces.Judge(reach.Symbol) is var (id, said))
        {
            return (id, said, null, null);
        }

        return null;
    }

    /// <summary>
    /// Whether code may name a type or member - reached on the given type -
    /// as far as can be told without the code around it: what the editor's
    /// completions offer, so that they never offer what is refused.
    /// </summary>
    internal static bool Offers(Microsoft.CodeAnalysis.Compilation compilation, ISymbol symbol, ITypeSymbol? receiver, SurfaceGuard surfaces)
    {
        ReachKind? kind = symbol switch
        {
            ITypeSymbol => ReachKind.Type,
            IMethodSymbol => ReachKind.Invoked,
            IEventSymbol => ReachKind.Subscribed,
            IPropertySymbol or IFieldSymbol => ReachKind.Read,
            _ => null
        };

        if (kind is not { } how)
        {
            return true;
        }

        var on = receiver != null && !SymbolEqualityComparer.Default.Equals(receiver, symbol.ContainingType) ? receiver : null;

        var reach = new Reach(symbol, how, Location.None, on);

        var refused = symbol is ITypeSymbol type ? Refused(compilation, type, anywhere: false) : Member(compilation, symbol, how, on);

        return refused == null && Unavailable(compilation, reach, surfaces) == null && surfaces.Judge(symbol) == null;
    }

    /// <summary>
    /// The type a reach leads to that is not among what a lambda may use
    /// (<see cref="IsAvailable"/>), and whether to name it rather than what
    /// was reached - or nothing where all of it is.
    /// </summary>
    /// <remarks>
    /// Asked of what the code names and calls, not of what an expression
    /// merely is: what a member it may call returns is judged as it is
    /// used in turn.
    /// </remarks>
    private static (INamedTypeSymbol Type, bool Shown)? Unavailable(Microsoft.CodeAnalysis.Compilation compilation, Reach reach, SurfaceGuard surfaces)
    {
        if (reach.Symbol is not { } reached || reach.Kind is ReachKind.Result or ReachKind.Converted or ReachKind.Kept or ReachKind.Described
                                                             or ReachKind.Dynamic or ReachKind.Unclassified)
        {
            return null;
        }

        if (reached is ITypeSymbol type)
        {
            return Unavailable(compilation, type, surfaces) is { } named ? (named, true) : null;
        }

        // of a type, what describes it is decided by itself (TypeMembers)
        if (surfaces.Decides(reached) || IsTypeReceiver(compilation, Normalize(reached), reach.Receiver))
        {
            return null;
        }

        if (reached is IMethodSymbol { IsGenericMethod: true } generic)
        {
            foreach (var argument in generic.TypeArguments)
            {
                if (Unavailable(compilation, argument, surfaces) is { } named)
                {
                    return (named, true);
                }
            }
        }

        if (OwnerOf(Normalize(reached)) is not { } owner || Unavailable(compilation, owner, surfaces) is not { } missing)
        {
            return null;
        }

        // what a type it may use inherits is part of that type: a connection
        // disposed of plainly is disposed of as the component it derives from
        if (reach.Receiver is INamedTypeSymbol receiver && Inherits(receiver, owner))
        {
            return Unavailable(compilation, receiver, surfaces) is { } through ? (through, true) : null;
        }

        return (missing, !missing.OriginalDefinition.Equals(owner.OriginalDefinition, SymbolEqualityComparer.Default));
    }

    private static bool Inherits(INamedTypeSymbol type, INamedTypeSymbol from)
    {
        var target = from.OriginalDefinition;

        for (var current = type.BaseType; current != null; current = current.BaseType)
        {
            if (current.OriginalDefinition.Equals(target, SymbolEqualityComparer.Default))
            {
                return true;
            }
        }

        return type.AllInterfaces.Any(i => i.OriginalDefinition.Equals(target, SymbolEqualityComparer.Default));
    }

    private static INamedTypeSymbol? Unavailable(Microsoft.CodeAnalysis.Compilation compilation, ITypeSymbol type, SurfaceGuard surfaces)
    {
        switch (type)
        {
            case IArrayTypeSymbol array:
                return Unavailable(compilation, array.ElementType, surfaces);

            case INamedTypeSymbol named:
                if (!IsAvailable(compilation, named) && !surfaces.Decides(named))
                {
                    return named;
                }

                foreach (var argument in named.TypeArguments)
                {
                    if (Unavailable(compilation, argument, surfaces) is { } missing)
                    {
                        return missing;
                    }
                }

                return named.ContainingType != null ? Unavailable(compilation, named.ContainingType, surfaces) : null;

            default:
                return null;
        }
    }

    /// <summary>
    /// Why a member may not be reached this way, or nothing where it may.
    /// </summary>
    private static string? Member(Microsoft.CodeAnalysis.Compilation compilation, ISymbol reached, ReachKind kind, ITypeSymbol? receiver)
    {
        // what a generic method is called with is checked as named - and
        // a request is not handed to one that is not GenHTTP's as what it
        // is not
        if (reached is IMethodSymbol { IsGenericMethod: true } generic)
        {
            foreach (var argument in generic.TypeArguments)
            {
                if (Refused(compilation, argument, anywhere: false) is { } why)
                {
                    return why;
                }

                if (Leads(argument) && !IsGenHttp(OwnerOf(Normalize(generic))))
                {
                    return Kept;
                }
            }
        }

        var member = Normalize(reached);

        var owner = OwnerOf(member);

        if (owner == null)
        {
            return null;
        }

        if (IsOwn(compilation, owner))
        {
            return CodeReach.IsGenerated(member) && !IsSurface(member) ? Scaffolding : null;
        }

        // of a type, what describes it - whichever class declares the member
        if (IsTypeReceiver(compilation, member, receiver))
        {
            return TypeMembers.Contains(member.Name) ? null : Reflection;
        }

        if (Refused(compilation, owner, anywhere: false) is { } refused && !IsAssessed(owner, member))
        {
            return refused;
        }

        foreach (var candidate in Chain(member))
        {
            if (OwnerOf(candidate) is not { } declaring)
            {
                continue;
            }

            foreach (var rule in Members[(FullName(declaring), candidate.Name)])
            {
                if (rule.Applies(reached, kind, receiver))
                {
                    return rule.Reason;
                }
            }
        }

        if (member.IsStatic && kind is ReachKind.Written or ReachKind.Subscribed)
        {
            return Shared;
        }

        return null;
    }

    /// <summary>
    /// Why a type may not be used, or nothing where it may - looked at to
    /// any depth: an array's elements, a generic type's arguments, the
    /// types it is nested in.
    /// </summary>
    /// <param name="anywhere">Whether only what is refused wherever it turns up applies, as for what an expression is</param>
    private static string? Refused(Microsoft.CodeAnalysis.Compilation compilation, ITypeSymbol type, bool anywhere)
    {
        switch (type)
        {
            case IArrayTypeSymbol array:
                return Refused(compilation, array.ElementType, anywhere);

            case IPointerTypeSymbol or IFunctionPointerTypeSymbol:
                return Native;

            case { TypeKind: TypeKind.Dynamic }:
                return Late;

            case INamedTypeSymbol named:
                if (IsOwn(compilation, named))
                {
                    if (CodeReach.IsGenerated(named) && named.Name != SourceBuilder.EnvironmentType)
                    {
                        return Scaffolding;
                    }
                }
                else if (named.TypeKind != TypeKind.Error)
                {
                    var name = FullName(named.OriginalDefinition);

                    var space = NamespaceOf(named);

                    if (Anywhere.TryGetValue(name, out var always))
                    {
                        return always;
                    }

                    if (AnywhereNamespaces.Any(n => Contains(n, space)))
                    {
                        return Reflection;
                    }

                    if (!anywhere)
                    {
                        if (Types.TryGetValue(name, out var refused))
                        {
                            return refused;
                        }

                        if (!Exceptions.Any(e => Contains(e, space)) && Namespaces.FirstOrDefault(n => Contains(n.Namespace, space)) is { Reason: { } reason })
                        {
                            return reason;
                        }
                    }
                }

                foreach (var argument in named.TypeArguments)
                {
                    if (Refused(compilation, argument, anywhere) is { } why)
                    {
                        return why;
                    }
                }

                return named.ContainingType != null ? Refused(compilation, named.ContainingType, anywhere) : null;

            default:
                return null;
        }
    }

    /// <summary>
    /// Why the value of an expression may not be used for what it is, or
    /// nothing where it may: the server and its end points are read for
    /// what describes them only.
    /// </summary>
    private static string? Consumed(ITypeSymbol type, ISymbol? consumer)
    {
        if (type is not INamedTypeSymbol named || Guarded(named) is not { } allowed)
        {
            return null;
        }

        // read for what describes it, or handed on as itself - to a handler
        // it wraps, or code of the lambda's, which is judged in turn
        if (consumer is IParameterSymbol || consumer != null && allowed.Contains(consumer.Name))
        {
            return null;
        }

        return Server;
    }

    /// <summary>
    /// The members a value of the type may be used for, where it is one that
    /// is used for some only.
    /// </summary>
    private static HashSet<string>? Guarded(INamedTypeSymbol type)
    {
        foreach (var candidate in type.AllInterfaces.Prepend(type))
        {
            if (Leading.TryGetValue(FullName(candidate.OriginalDefinition), out var allowed) && allowed != null)
            {
                return allowed;
            }
        }

        return null;
    }

    /// <summary>
    /// Why a value may not be converted to the given type, or nothing where
    /// it may: what leads to the server stays what it is, and a delegate,
    /// whose target is what it closes over, does not become an object.
    /// </summary>
    private static string? HandedOn(ITypeSymbol from, ITypeSymbol to)
    {
        if (Leads(from) && !Leads(to))
        {
            return Kept;
        }

        if (to.SpecialType == SpecialType.System_Object && (from.TypeKind == TypeKind.Delegate || from.SpecialType is SpecialType.System_Delegate or SpecialType.System_MulticastDelegate))
        {
            return Reflection;
        }

        return null;
    }

    /// <summary>
    /// Whether a value of the type leads to the server by public getters -
    /// as itself, an element, an argument of a generic type or a property of
    /// an anonymous one.
    /// </summary>
    private static bool Leads(ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol array => Leads(array.ElementType),
        INamedTypeSymbol { IsAnonymousType: true } anonymous => anonymous.GetMembers().OfType<IPropertySymbol>().Any(p => Leads(p.Type)),
        // the arguments of a delegate's type are what it takes and returns, not what it holds
        INamedTypeSymbol { TypeKind: TypeKind.Delegate } => false,
        INamedTypeSymbol named => named.AllInterfaces.Prepend(named).Any(t => Leading.ContainsKey(FullName(t.OriginalDefinition))) || named.TypeArguments.Any(Leads),
        _ => false
    };

    private static bool IsGenHttp(INamedTypeSymbol? type) => type != null && Contains("GenHTTP", NamespaceOf(type));

    private static bool IsAssessed(INamedTypeSymbol owner, ISymbol member)
        => Assessed.TryGetValue(FullName(owner.OriginalDefinition), out var members) && members.Contains(member.Name);

    /// <summary>
    /// Why a type of .NET is refused wherever it turns up, by the lists alone,
    /// or nothing where it is not - with its type arguments, elements and
    /// outer types, as <see cref="Refused(Microsoft.CodeAnalysis.Compilation, ITypeSymbol, bool)"/>
    /// judges what the code reaches.
    /// </summary>
    internal static string? RefusedAnywhere(Type type)
    {
        if (type.IsByRef || type.IsArray)
        {
            return RefusedAnywhere(type.GetElementType()!);
        }

        if (type.IsPointer || type.IsFunctionPointer)
        {
            return Native;
        }

        if (type.IsGenericParameter)
        {
            return null;
        }

        var definition = type.IsGenericType ? type.GetGenericTypeDefinition() : type;

        if (Anywhere.TryGetValue(definition.FullName ?? string.Empty, out var always))
        {
            return always;
        }

        var outermost = definition;

        while (outermost.DeclaringType != null)
        {
            outermost = outermost.DeclaringType;
        }

        if (AnywhereNamespaces.Any(n => Contains(n, outermost.Namespace ?? string.Empty)))
        {
            return Reflection;
        }

        return type.IsGenericType ? type.GetGenericArguments().Select(RefusedAnywhere).FirstOrDefault(r => r != null) : null;
    }

    #endregion

    #region Helpers

    /// <summary>
    /// A member as it is declared: an extension method as the static method
    /// it is, a generic one as its definition.
    /// </summary>
    private static ISymbol Normalize(ISymbol symbol) => symbol switch
    {
        IMethodSymbol method => (method.ReducedFrom ?? method).OriginalDefinition,
        _ => symbol.OriginalDefinition
    };

    /// <summary>
    /// The type a member belongs to - for a member of an extension block,
    /// the static class the block is declared in.
    /// </summary>
    private static INamedTypeSymbol? OwnerOf(ISymbol member)
    {
        var owner = member.ContainingType;

        while (owner is { TypeKind: TypeKind.Extension })
        {
            owner = owner.ContainingType;
        }

        return owner?.OriginalDefinition;
    }

    /// <summary>
    /// A member, and what it overrides or implements explicitly, all the way up.
    /// </summary>
    private static IEnumerable<ISymbol> Chain(ISymbol member)
    {
        for (ISymbol? current = member; current != null; current = Overridden(current))
        {
            yield return current;

            foreach (var implemented in Implemented(current))
            {
                yield return implemented.OriginalDefinition;
            }
        }

        static ISymbol? Overridden(ISymbol symbol) => symbol switch
        {
            IMethodSymbol method => method.OverriddenMethod?.OriginalDefinition,
            IPropertySymbol property => property.OverriddenProperty?.OriginalDefinition,
            IEventSymbol @event => @event.OverriddenEvent?.OriginalDefinition,
            _ => null
        };

        static IEnumerable<ISymbol> Implemented(ISymbol symbol) => symbol switch
        {
            IMethodSymbol method => method.ExplicitInterfaceImplementations,
            IPropertySymbol property => property.ExplicitInterfaceImplementations,
            IEventSymbol @event => @event.ExplicitInterfaceImplementations,
            _ => []
        };
    }

    /// <summary>
    /// Whether a member of the generated scaffolding is one the code may use:
    /// what it reaches the platform through - <c>Workspace</c>,
    /// <c>Database</c>, the members of its capabilities - and what configures
    /// a context of Entity Framework on its connection.
    /// </summary>
    /// <remarks>
    /// Every property the scaffolding declares is one of those - the
    /// members of the environment and the shortcuts to them, the entry's
    /// private ones included - and none of its fields, which hold what
    /// implements them.
    /// </remarks>
    private static bool IsSurface(ISymbol member) => member switch
    {
        IPropertySymbol => true,
        IMethodSymbol { MethodKind: MethodKind.PropertyGet } => true,
        IMethodSymbol { Name: "UseDatabase" } => true,
        _ => false
    };

    /// <summary>
    /// Whether a member is reached on a <see cref="Type"/> - read off one, or
    /// a static member of it.
    /// </summary>
    private static bool IsTypeReceiver(Microsoft.CodeAnalysis.Compilation compilation, ISymbol member, ITypeSymbol? receiver)
    {
        var type = compilation.GetTypeByMetadataName("System.Type");

        if (type == null)
        {
            return false;
        }

        if (member.IsStatic)
        {
            return SymbolEqualityComparer.Default.Equals(OwnerOf(member), type);
        }

        return Is(receiver, type);
    }

    /// <summary>
    /// Whether a type is the given one, derives from it or implements it.
    /// </summary>
    private static bool Is(ITypeSymbol? type, INamedTypeSymbol wanted)
    {
        if (type == null)
        {
            return false;
        }

        for (var current = type; current != null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current.OriginalDefinition, wanted))
            {
                return true;
            }
        }

        return type.AllInterfaces.Any(i => SymbolEqualityComparer.Default.Equals(i.OriginalDefinition, wanted));
    }

    private static bool IsOwn(Microsoft.CodeAnalysis.Compilation compilation, ISymbol symbol)
        => SymbolEqualityComparer.Default.Equals(symbol.ContainingAssembly, compilation.Assembly);

    /// <summary>
    /// The full metadata name of a type: its namespace, the types it is
    /// nested in, separated by '+', and its arity.
    /// </summary>
    internal static string FullName(INamedTypeSymbol type)
    {
        var name = type.MetadataName;

        for (var outer = type.ContainingType; outer != null; outer = outer.ContainingType)
        {
            name = $"{outer.MetadataName}+{name}";
        }

        var space = NamespaceOf(type);

        return space.Length == 0 ? name : $"{space}.{name}";
    }

    private static string NamespaceOf(INamedTypeSymbol type)
    {
        var outermost = type;

        while (outermost.ContainingType != null)
        {
            outermost = outermost.ContainingType;
        }

        return outermost.ContainingNamespace is { IsGlobalNamespace: false } space ? space.ToDisplayString() : string.Empty;
    }

    private static bool Contains(string outer, string space) => space == outer || space.StartsWith(outer + ".", StringComparison.Ordinal);

    internal static string Display(ISymbol symbol) => symbol.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat);

    /// <summary>
    /// What the author wrote where something is reached, shortened to a line.
    /// </summary>
    private static string Excerpt(Location location)
    {
        var text = location.SourceTree?.GetText().ToString(location.SourceSpan) ?? string.Empty;

        text = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        return text.Length > 60 ? text[..57] + "..." : text;
    }

    #endregion

    /// <summary>
    /// Which overloads or uses of a member a rule refuses.
    /// </summary>
    private enum Overloads
    {
        /// <summary>Every one.</summary>
        All,

        /// <summary>Those that take a path or an address as their first argument, as its name says.</summary>
        PathFirst,

        /// <summary>Those that take a handle of the process.</summary>
        HandleFirst,

        /// <summary>Those that take no connection, but a connection string or nothing.</summary>
        WithoutConnection,

        /// <summary>A connection cloned, which takes its connection string along.</summary>
        OfConnection,

        /// <summary>Those that take two strings: a namespace and where to load it from.</summary>
        TwoStrings,

        /// <summary>Those that bind to a port: a number or an end point first.</summary>
        PortFirst,

        /// <summary>Only writing it.</summary>
        Writing,

        /// <summary>Disposing of the server behind a request, which the interface it is called through names.</summary>
        OfServer,

        /// <summary>Disposing of an end point of the server.</summary>
        OfEndPoint,

        /// <summary>Those that take only a string: what to make, by its name.</summary>
        ByName,

        /// <summary>Those whose second parameter is a string naming a type to resolve at run time.</summary>
        SecondString
    }

    /// <summary>
    /// A member refused by itself.
    /// </summary>
    private sealed record Rule(string Type, string Name, string Reason, Overloads Which = Overloads.All)
    {

        internal bool Applies(ISymbol reached, ReachKind kind, ITypeSymbol? receiver)
        {
            var parameters = reached is IMethodSymbol method ? (method.ReducedFrom ?? method).Parameters : [];

            return Which switch
            {
                Overloads.PathFirst => parameters.Length > 0 && IsPath(parameters[0]),
                Overloads.HandleFirst => parameters.Length > 0 && parameters[0].Type.Name is "SafeSocketHandle" or "SocketInformation",
                Overloads.WithoutConnection => !parameters.Any(p => p.Type.Name == "DbConnection"),
                Overloads.OfConnection => receiver is INamedTypeSymbol connection && Derives(connection, "System.Data.Common.DbConnection"),
                Overloads.TwoStrings => parameters.Length >= 2 && parameters[0].Type.SpecialType == SpecialType.System_String
                                     && parameters[1].Type.SpecialType == SpecialType.System_String,
                Overloads.PortFirst => parameters.Length > 0 && (parameters[0].Type.SpecialType == SpecialType.System_Int32 || parameters[0].Type.Name == "IPEndPoint"),
                Overloads.Writing => kind == ReachKind.Written,
                Overloads.OfServer => Receives(receiver, "GenHTTP.Api.Infrastructure.IServer"),
                Overloads.OfEndPoint => Receives(receiver, "GenHTTP.Api.Infrastructure.IEndPoint"),
                Overloads.ByName => parameters.Length == 1 && parameters[0].Type.SpecialType == SpecialType.System_String,
                Overloads.SecondString => parameters.Length >= 2 && parameters[1].Type.SpecialType == SpecialType.System_String,
                _ => true
            };
        }

        /// <summary>
        /// Whether a parameter takes a path or an address, as its name says:
        /// <c>path</c>, <c>fileName</c>, <c>inputUri</c>, <c>url</c> - and not
        /// a fragment of XML or a name.
        /// </summary>
        private static bool IsPath(IParameterSymbol parameter)
            => (parameter.Type.SpecialType == SpecialType.System_String || parameter.Type.Name is "Uri" or "FileInfo" or "DirectoryInfo")
            && (parameter.Name.Contains("path", StringComparison.OrdinalIgnoreCase) || parameter.Name.Contains("file", StringComparison.OrdinalIgnoreCase)
             || parameter.Name.Contains("uri", StringComparison.OrdinalIgnoreCase) || parameter.Name.Contains("url", StringComparison.OrdinalIgnoreCase)
             || parameter.Name.Contains("directory", StringComparison.OrdinalIgnoreCase));

        private static bool Derives(INamedTypeSymbol type, string name)
        {
            for (var current = type; current != null; current = current.BaseType)
            {
                if (FullName(current.OriginalDefinition) == name)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool Receives(ITypeSymbol? receiver, string type)
            => receiver is INamedTypeSymbol named
            && (FullName(named.OriginalDefinition) == type || named.AllInterfaces.Any(i => FullName(i.OriginalDefinition) == type));

    }

}
