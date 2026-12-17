using Microsoft.CodeAnalysis;

namespace GenHTTP.Lambda.Services.Deployment.Compilation;

internal static partial class HostGuard
{

    #region Available

    /// <summary>
    /// Assemblies a lambda may use whole, by their names or what they start
    /// with: what a lambda is built on, all of it meant for it.
    /// </summary>
    /// <remarks>
    /// What is refused in them is refused all the same (<see cref="Namespaces"/>,
    /// <see cref="Types"/>, <see cref="Members"/>). The capabilities' own
    /// assemblies - the database's client, connectivity's - are decided by
    /// their surfaces (<see cref="SurfaceGuard"/>).
    /// </remarks>
    private static readonly string[] WholeAssemblies =
    [
        "GenHTTP", ReferenceProvider.Contracts, "Microsoft.EntityFrameworkCore", "Evolve", "Microsoft.Data.Sqlite", "Npgsql"
    ];

    /// <summary>
    /// Namespaces of .NET and of what GenHTTP and Entity Framework use in
    /// turn that a lambda may use whole - that namespace, not those below it
    /// - since everything in them is fine, or what is not is refused by name.
    /// </summary>
    /// <remarks>
    /// A type .NET adds to one of these later is available with it; a
    /// namespace not here, of which <see cref="Listed"/> lists nothing, is
    /// not available at all, however harmless it may be - until somebody
    /// assessed it.
    /// </remarks>
    private static readonly HashSet<string> WholeNamespaces = new(StringComparer.Ordinal)
    {
        "System.Buffers", "System.Buffers.Binary", "System.Buffers.Text", "System.CodeDom.Compiler",
        "System.Collections", "System.Collections.Concurrent", "System.Collections.Frozen", "System.Collections.Generic", "System.Collections.Immutable",
        "System.Collections.ObjectModel", "System.Collections.Specialized",
        "System.ComponentModel.DataAnnotations", "System.ComponentModel.DataAnnotations.Schema",
        "System.Data", "System.Data.Common", "System.Data.SqlTypes", "System.Diagnostics.CodeAnalysis", "System.Drawing",
        "System.Formats.Asn1", "System.Formats.Tar", "System.Globalization", "System.IO.Compression", "System.IO.Pipelines", "System.Linq",
        "System.Net.Http.Json", "System.Net.Mail", "System.Net.Mime", "System.Net.Security", "System.Net.ServerSentEvents", "System.Net.Sockets",
        "System.Numerics", "System.Numerics.Colors", "System.Security.Authentication", "System.Security.Claims",
        "System.Text", "System.Text.Encodings.Web", "System.Text.Json", "System.Text.Json.Nodes", "System.Text.Json.Schema",
        "System.Text.Json.Serialization", "System.Text.Json.Serialization.Metadata", "System.Text.RegularExpressions", "System.Text.Unicode",
        "System.Threading.Channels", "System.Threading.Tasks", "System.Threading.Tasks.Dataflow", "System.Threading.Tasks.Sources",
        "System.Timers", "System.Transactions", "System.Web",
        "System.Xml", "System.Xml.Linq", "System.Xml.Schema", "System.Xml.Serialization", "System.Xml.XPath",

        // what GenHTTP and Entity Framework are built on in turn, and serve
        // lambdas as they are: templates, caches, logging, tokens, the
        // serializers of its formats
        "Cottle", "Cottle.Builtins", "Cottle.Documents", "Cottle.Exceptions", "Cottle.Functions", "Cottle.Settings", "Cottle.Stores", "Cottle.Values",
        "Microsoft.Extensions.Caching.Distributed", "Microsoft.Extensions.Caching.Memory", "Microsoft.Extensions.Logging",
        "Microsoft.Extensions.Logging.Abstractions", "Microsoft.Extensions.Options", "Microsoft.Extensions.Primitives",
        "Microsoft.IdentityModel.JsonWebTokens", "Microsoft.IdentityModel.Tokens", "System.IdentityModel.Tokens.Jwt",
        "Newtonsoft.Json", "Newtonsoft.Json.Bson", "Newtonsoft.Json.Converters", "Newtonsoft.Json.Linq",
        "ProtoBuf", "ProtoBuf.WellKnownTypes",
        "YamlDotNet.Core", "YamlDotNet.Core.Events", "YamlDotNet.RepresentationModel", "YamlDotNet.Serialization",
        "YamlDotNet.Serialization.NamingConventions"
    };

    /// <summary>
    /// What a lambda may use of the namespaces only some of which is fine,
    /// type by type, by their metadata names - a nested type with the type
    /// it is in.
    /// </summary>
    /// <remarks>
    /// A type .NET adds to one of these later is not available until it is
    /// listed here, or in <see cref="Unlisted"/> as considered and refused:
    /// the tests fail on a type in neither. Of the compiler's services, what
    /// code names writing the C# it is meant to - awaiting, the caller's
    /// name, a cancellation of an iterator; not what changes how code is
    /// loaded, laid out, bound or called.
    /// </remarks>
    private static readonly Dictionary<string, HashSet<string>> Listed = new(StringComparer.Ordinal)
    {
        ["Newtonsoft.Json.Serialization"] =
        [
            "CamelCaseNamingStrategy", "CamelCasePropertyNamesContractResolver", "DefaultContractResolver", "DefaultNamingStrategy",
            "ErrorContext", "ErrorEventArgs", "IContractResolver", "KebabCaseNamingStrategy", "NamingStrategy", "OnErrorAttribute",
            "SnakeCaseNamingStrategy"
        ],
        ["System"] =
        [
            "AccessViolationException", "Action", "Action`1", "Action`10", "Action`11", "Action`12", "Action`13", "Action`14", "Action`15",
            "Action`16", "Action`2", "Action`3", "Action`4", "Action`5", "Action`6", "Action`7", "Action`8", "Action`9", "AggregateException",
            "ApplicationException", "ArgumentException", "ArgumentNullException", "ArgumentOutOfRangeException", "ArithmeticException", "Array",
            "ArraySegment`1", "ArrayTypeMismatchException", "AsyncCallback", "Attribute", "AttributeTargets", "AttributeUsageAttribute",
            "BadImageFormatException", "Base64FormattingOptions", "BitConverter", "Boolean", "Buffer", "Byte", "Char", "CharEnumerator",
            "CLSCompliantAttribute", "Comparison`1", "Console", "ConsoleCancelEventArgs", "ConsoleCancelEventHandler", "ConsoleColor", "ConsoleKey",
            "ConsoleKeyInfo", "ConsoleModifiers", "ConsoleSpecialKey", "ContextStaticAttribute", "Convert", "Converter`2", "CultureAwareComparer",
            "DataMisalignedException", "DateOnly", "DateTime", "DateTimeKind", "DateTimeOffset", "DayOfWeek", "DBNull", "Decimal", "Delegate",
            "DivideByZeroException", "DllNotFoundException", "Double", "DuplicateWaitObjectException", "EntryPointNotFoundException", "Enum",
            "EventArgs", "EventHandler", "EventHandler`1", "EventHandler`2", "Exception", "ExecutionEngineException", "FieldAccessException",
            "FileStyleUriParser", "FlagsAttribute", "FormatException", "FormattableString", "FtpStyleUriParser", "Func`1", "Func`10", "Func`11",
            "Func`12", "Func`13", "Func`14", "Func`15", "Func`16", "Func`17", "Func`2", "Func`3", "Func`4", "Func`5", "Func`6", "Func`7", "Func`8",
            "Func`9", "GenericUriParser", "GenericUriParserOptions", "GopherStyleUriParser", "Guid", "Half", "HashCode", "HttpStyleUriParser",
            "IAsyncDisposable", "IAsyncResult", "ICloneable", "IComparable", "IComparable`1", "IConvertible", "ICustomFormatter", "IDisposable",
            "IEquatable`1", "IFormatProvider", "IFormattable", "Index", "IndexOutOfRangeException", "InsufficientExecutionStackException",
            "InsufficientMemoryException", "Int128", "Int16", "Int32", "Int64", "IntPtr", "InvalidCastException", "InvalidOperationException",
            "InvalidProgramException", "InvalidTimeZoneException", "IObservable`1", "IObserver`1", "IParsable`1", "IProgress`1", "ISpanFormattable",
            "ISpanParsable`1", "IUtf8SpanFormattable", "IUtf8SpanParsable`1", "Lazy`1", "Lazy`2", "LdapStyleUriParser", "MarshalByRefObject", "Math",
            "MathF", "MemberAccessException", "Memory`1", "MemoryExtensions", "MethodAccessException", "MidpointRounding", "MissingFieldException",
            "MissingMemberException", "MissingMethodException", "MulticastDelegate", "MulticastNotSupportedException", "NetPipeStyleUriParser",
            "NetTcpStyleUriParser", "NewsStyleUriParser", "NonSerializedAttribute", "NotFiniteNumberException", "NotImplementedException",
            "NotSupportedException", "Nullable", "Nullable`1", "NullReferenceException", "Object", "ObjectDisposedException", "ObsoleteAttribute",
            "OperatingSystem", "OperationCanceledException", "OrdinalComparer", "OutOfMemoryException", "OverflowException", "ParamArrayAttribute",
            "PlatformID", "PlatformNotSupportedException", "Predicate`1", "Progress`1", "Random", "Range", "RankException", "ReadOnlyMemory`1",
            "ReadOnlySpan`1", "SByte", "SequencePosition", "SerializableAttribute", "Single", "Span`1", "StackOverflowException", "String",
            "StringComparer", "StringComparison", "StringNormalizationExtensions", "StringSplitOptions", "SystemException", "ThreadStaticAttribute",
            "TimeOnly", "TimeoutException", "TimeProvider", "TimeSpan", "TimeZone", "TimeZoneInfo", "TimeZoneNotFoundException", "Tuple", "Tuple`1",
            "Tuple`2", "Tuple`3", "Tuple`4", "Tuple`5", "Tuple`6", "Tuple`7", "Tuple`8", "TupleExtensions", "Type", "TypeAccessException", "TypeCode",
            "TypeInitializationException", "TypeLoadException", "TypeUnloadedException", "UInt128", "UInt16", "UInt32", "UInt64", "UIntPtr",
            "UnauthorizedAccessException", "Uri", "UriBuilder", "UriComponents", "UriCreationOptions", "UriFormat", "UriFormatException",
            "UriHostNameType", "UriKind", "UriParser", "UriPartial", "UriTypeConverter", "ValueTuple", "ValueTuple`1", "ValueTuple`2", "ValueTuple`3",
            "ValueTuple`4", "ValueTuple`5", "ValueTuple`6", "ValueTuple`7", "ValueTuple`8", "ValueType", "Version", "Void", "WeakReference",
            "WeakReference`1"
        ],
        ["System.ComponentModel"] =
        [
            "AsyncCompletedEventArgs", "AsyncCompletedEventHandler", "BindingList`1", "BrowsableAttribute", "CancelEventArgs", "CancelEventHandler",
            "CategoryAttribute", "DataErrorsChangedEventArgs", "DefaultValueAttribute", "DescriptionAttribute", "DisplayNameAttribute",
            "EditorBrowsableAttribute", "EditorBrowsableState", "HandledEventArgs", "HandledEventHandler", "IChangeTracking", "IDataErrorInfo",
            "IEditableObject", "INotifyDataErrorInfo", "INotifyPropertyChanged", "INotifyPropertyChanging", "InvalidEnumArgumentException",
            "IRevertibleChangeTracking", "ISupportInitialize", "ListChangedEventArgs", "ListChangedEventHandler", "ListChangedType",
            "ListSortDirection", "ProgressChangedEventArgs", "ProgressChangedEventHandler", "PropertyChangedEventArgs", "PropertyChangedEventHandler",
            "PropertyChangingEventArgs", "PropertyChangingEventHandler", "ReadOnlyAttribute", "Win32Exception"
        ],
        ["System.IO"] =
        [
            "BinaryReader", "BinaryWriter", "BufferedStream", "DirectoryNotFoundException", "EndOfStreamException", "EnumerationOptions",
            "FileAccess", "FileAttributes", "FileLoadException", "FileMode", "FileNotFoundException", "FileOptions", "FileShare",
            "InvalidDataException", "IOException", "MatchCasing", "MatchType", "MemoryStream", "Path", "PathTooLongException", "ReadOnlyMemoryStream",
            "SearchOption", "SeekOrigin", "Stream", "StreamReader", "StreamWriter", "StringReader", "StringStream", "StringWriter", "TextReader",
            "TextWriter", "UnixFileMode", "WritableMemoryStream"
        ],
        ["System.Net"] =
        [
            "AuthenticationSchemes", "Cookie", "CookieCollection", "CookieContainer", "CookieException", "CookieVariant", "CredentialCache",
            "DecompressionMethods", "DnsEndPoint", "EndPoint", "HttpRequestHeader", "HttpResponseHeader", "HttpStatusCode", "HttpVersion",
            "ICredentials", "ICredentialsByHost", "IPAddress", "IPEndPoint", "IPNetwork", "IWebProxy", "NetworkCredential", "TransportContext",
            "WebHeaderCollection", "WebProxy", "WebUtility"
        ],
        ["System.Net.WebSockets"] =
        [
            "ValueWebSocketReceiveResult", "WebSocket", "WebSocketCloseStatus", "WebSocketCreationOptions", "WebSocketDeflateOptions",
            "WebSocketError", "WebSocketException", "WebSocketMessageFlags", "WebSocketMessageType", "WebSocketReceiveResult", "WebSocketState",
            "WebSocketStream"
        ],
        ["System.Runtime.CompilerServices"] =
        [
            "CallerArgumentExpressionAttribute", "CallerFilePathAttribute", "CallerLineNumberAttribute", "CallerMemberNameAttribute",
            "ConditionalWeakTable`2", "ConfiguredAsyncDisposable", "ConfiguredCancelableAsyncEnumerable`1", "ConfiguredTaskAwaitable",
            "ConfiguredTaskAwaitable`1", "ConfiguredValueTaskAwaitable", "ConfiguredValueTaskAwaitable`1", "DefaultInterpolatedStringHandler",
            "EnumeratorCancellationAttribute", "FormattableStringFactory", "ICriticalNotifyCompletion", "INotifyCompletion", "IsExternalInit",
            "IStrongBox", "ITuple", "RuntimeFeature", "StrongBox`1", "SwitchExpressionException", "TaskAwaiter", "TaskAwaiter`1", "ValueTaskAwaiter",
            "ValueTaskAwaiter`1", "YieldAwaitable"
        ],
        ["System.Runtime.ExceptionServices"] =
        [
            "ExceptionDispatchInfo"
        ],
        ["System.Runtime.Serialization"] =
        [
            "CollectionDataContractAttribute", "DataContractAttribute", "DataContractSerializer", "DataContractSerializerExtensions",
            "DataContractSerializerSettings", "DataMemberAttribute", "DateTimeFormat", "EmitTypeInformation", "EnumMemberAttribute",
            "ExtensionDataObject", "IDeserializationCallback", "IExtensibleDataObject", "IgnoreDataMemberAttribute", "InvalidDataContractException",
            "IObjectReference", "ISerializable", "KnownTypeAttribute", "OnDeserializedAttribute", "OnDeserializingAttribute", "OnSerializedAttribute",
            "OnSerializingAttribute", "OptionalFieldAttribute", "SerializationException", "SerializationInfo", "StreamingContext",
            "StreamingContextStates", "XmlObjectSerializer"
        ],
        ["System.Runtime.Serialization.Json"] =
        [
            "DataContractJsonSerializer", "DataContractJsonSerializerExtensions", "DataContractJsonSerializerSettings", "JsonReaderWriterFactory"
        ],
        ["System.Security"] =
        [
            "SecurityException"
        ],
        ["System.Security.Cryptography"] =
        [
            "Aes", "AesCcm", "AesCryptoServiceProvider", "AesGcm", "AesManaged", "AsnEncodedData", "AsnEncodedDataCollection",
            "AsnEncodedDataEnumerator", "AsymmetricAlgorithm", "AsymmetricKeyExchangeDeformatter", "AsymmetricKeyExchangeFormatter",
            "AsymmetricSignatureDeformatter", "AsymmetricSignatureFormatter", "AuthenticationTagMismatchException", "ChaCha20Poly1305", "CipherMode",
            "CompositeMLDsa", "CompositeMLDsaAlgorithm", "CompositeMLKem", "CompositeMLKemAlgorithm", "CryptographicException",
            "CryptographicOperations", "CryptographicUnexpectedOperationException", "CryptoStream", "CryptoStreamMode", "DeriveBytes", "DES",
            "DESCryptoServiceProvider", "DSA", "DSACryptoServiceProvider", "DSAParameters", "DSASignatureDeformatter", "DSASignatureFormat",
            "DSASignatureFormatter", "ECAlgorithm", "ECCurve", "ECDiffieHellman", "ECDiffieHellmanKeyDerivationFunction", "ECDiffieHellmanPublicKey",
            "ECDsa", "ECKeyXmlFormat", "ECParameters", "ECPoint", "FromBase64Transform", "FromBase64TransformMode", "HashAlgorithm",
            "HashAlgorithmName", "HKDF", "HMAC", "HMACMD5", "HMACSHA1", "HMACSHA256", "HMACSHA384", "HMACSHA3_256", "HMACSHA3_384", "HMACSHA3_512",
            "HMACSHA512", "Hpke", "HpkeAead", "HpkeKdf", "HpkeKem", "HpkeRecipient", "HpkeSender", "HpkeSuite", "ICryptoTransform",
            "ICspAsymmetricAlgorithm", "IncrementalHash", "KeyedHashAlgorithm", "KeySizes", "Kmac128", "Kmac256", "KmacXof128", "KmacXof256",
            "MaskGenerationMethod", "MD5", "MD5CryptoServiceProvider", "MLDsa", "MLDsaAlgorithm", "MLKem", "MLKemAlgorithm", "Oid", "OidCollection",
            "OidEnumerator", "OidGroup", "PaddingMode", "PasswordDeriveBytes", "PbeEncryptionAlgorithm", "PbeParameters", "PemEncoding", "PemFields",
            "PKCS1MaskGenerationMethod", "RandomNumberGenerator", "RC2", "RC2CryptoServiceProvider", "Rfc2898DeriveBytes", "Rijndael",
            "RijndaelManaged", "RNGCryptoServiceProvider", "RSA", "RSACryptoServiceProvider", "RSAEncryptionPadding", "RSAEncryptionPaddingMode",
            "RSAOAEPKeyExchangeDeformatter", "RSAOAEPKeyExchangeFormatter", "RSAParameters", "RSAPKCS1KeyExchangeDeformatter",
            "RSAPKCS1KeyExchangeFormatter", "RSAPKCS1SignatureDeformatter", "RSAPKCS1SignatureFormatter", "RSASignaturePadding",
            "RSASignaturePaddingMode", "SHA1", "SHA1CryptoServiceProvider", "SHA1Managed", "SHA256", "SHA256CryptoServiceProvider", "SHA256Managed",
            "SHA384", "SHA384CryptoServiceProvider", "SHA384Managed", "SHA3_256", "SHA3_384", "SHA3_512", "SHA512", "SHA512CryptoServiceProvider",
            "SHA512Managed", "Shake128", "Shake256", "SlhDsa", "SlhDsaAlgorithm", "SP800108HmacCounterKdf", "SymmetricAlgorithm", "ToBase64Transform",
            "TripleDES", "TripleDESCryptoServiceProvider", "X25519DiffieHellman"
        ],
        ["System.Threading"] =
        [
            "AsyncFlowControl", "AsyncLocal`1", "AsyncLocalValueChangedArgs`1", "AutoResetEvent", "Barrier", "BarrierPostPhaseException",
            "CancellationToken", "CancellationTokenRegistration", "CancellationTokenSource", "ContextCallback", "CountdownEvent", "EventResetMode",
            "ExecutionContext", "Interlocked", "ITimer", "LazyInitializer", "LazyThreadSafetyMode", "Lock", "LockCookie", "LockRecursionException",
            "LockRecursionPolicy", "ManualResetEvent", "ManualResetEventSlim", "Monitor", "PeriodicTimer", "ReaderWriterLock", "ReaderWriterLockSlim",
            "SemaphoreFullException", "SemaphoreSlim", "SendOrPostCallback", "SpinLock", "SpinWait", "SynchronizationLockException", "ThreadLocal`1",
            "Timeout", "Timer", "TimerCallback", "Volatile", "WaitHandle"
        ]
    };

    /// <summary>
    /// What of the namespaces of <see cref="Listed"/> was considered and is
    /// not available to a lambda - the host, its process and its threads,
    /// reflection, native code and handles, what binds or loads by a name.
    /// </summary>
    /// <remarks>
    /// Refused as not listed; kept so that a type nobody looked at is told
    /// from one that was refused (<see cref="Unresolved"/>).
    /// </remarks>
    private static readonly Dictionary<string, HashSet<string>> Unlisted = new(StringComparer.Ordinal)
    {
        ["Newtonsoft.Json.Serialization"] =
        [
            "DefaultSerializationBinder", "DiagnosticsTraceWriter", "DynamicValueProvider", "ExpressionValueProvider", "ExtensionDataGetter",
            "ExtensionDataSetter", "IAttributeProvider", "IReferenceResolver", "ISerializationBinder", "ITraceWriter", "IValueProvider",
            "JsonArrayContract", "JsonContainerContract", "JsonContract", "JsonDictionaryContract", "JsonDynamicContract",
            "JsonISerializableContract", "JsonLinqContract", "JsonObjectContract", "JsonPrimitiveContract", "JsonProperty",
            "JsonPropertyCollection", "JsonStringContract", "MemoryTraceWriter", "ObjectConstructor`1", "ReflectionAttributeProvider",
            "ReflectionValueProvider", "SerializationCallback", "SerializationErrorCallback"
        ],
        ["System"] =
        [
            "Activator", "AppContext", "AppDomain", "AppDomainSetup", "AppDomainUnloadedException", "ApplicationId", "ArgIterator",
            "AssemblyLoadEventArgs", "AssemblyLoadEventHandler", "CannotUnloadAppDomainException", "ContextBoundObject", "ContextMarshalException",
            "Environment", "EnvironmentVariableTarget", "GC", "GCCollectionMode", "GCGenerationInfo", "GCKind", "GCMemoryInfo",
            "GCNotificationStatus", "IServiceProvider", "LoaderOptimization", "LoaderOptimizationAttribute", "LocalDataStoreSlot", "ModuleHandle",
            "MTAThreadAttribute", "ResolveEventArgs", "ResolveEventHandler", "RuntimeArgumentHandle", "RuntimeFieldHandle", "RuntimeMethodHandle",
            "RuntimeTypeHandle", "STAThreadAttribute", "TypedReference", "UnhandledExceptionEventArgs", "UnhandledExceptionEventHandler",
            "UnitySerializationHolder"
        ],
        ["System.ComponentModel"] =
        [
            "AddingNewEventArgs", "AddingNewEventHandler", "AmbientValueAttribute", "ArrayConverter", "AsyncOperation", "AsyncOperationManager",
            "AttributeCollection", "AttributeProviderAttribute", "BackgroundWorker", "BaseNumberConverter", "BindableAttribute", "BindableSupport",
            "BindingDirection", "BooleanConverter", "ByteConverter", "CharConverter", "CollectionChangeAction", "CollectionChangeEventArgs",
            "CollectionChangeEventHandler", "CollectionConverter", "ComplexBindingPropertiesAttribute", "Component", "ComponentCollection",
            "ComponentConverter", "ComponentEditor", "ComponentResourceManager", "Container", "ContainerFilterService", "CultureInfoConverter",
            "CustomTypeDescriptor", "DataObjectAttribute", "DataObjectFieldAttribute", "DataObjectMethodAttribute", "DataObjectMethodType",
            "DateOnlyConverter", "DateTimeConverter", "DateTimeOffsetConverter", "DecimalConverter", "DefaultBindingPropertyAttribute",
            "DefaultEventAttribute", "DefaultPropertyAttribute", "DesignerAttribute", "DesignerCategoryAttribute", "DesignerSerializationVisibility",
            "DesignerSerializationVisibilityAttribute", "DesignOnlyAttribute", "DesignTimeVisibleAttribute", "DoubleConverter", "DoWorkEventArgs",
            "DoWorkEventHandler", "EditorAttribute", "EnumConverter", "EventDescriptor", "EventDescriptorCollection", "EventHandlerList",
            "ExpandableObjectConverter", "ExtenderProvidedPropertyAttribute", "GuidConverter", "HalfConverter", "IBindingList", "IBindingListView",
            "ICancelAddNew", "IComNativeDescriptorHandler", "IComponent", "IContainer", "ICustomTypeDescriptor", "IExtenderProvider",
            "IIntellisenseBuilder", "IListSource", "ImmutableObjectAttribute", "INestedContainer", "INestedSite", "InheritanceAttribute",
            "InheritanceLevel", "InitializationEventAttribute", "InstallerTypeAttribute", "InstanceCreationEditor", "Int128Converter",
            "Int16Converter", "Int32Converter", "Int64Converter", "InvalidAsynchronousStateException", "IRaiseItemChangedEvents", "ISite",
            "ISupportInitializeNotification", "ISynchronizeInvoke", "ITypeDescriptorContext", "ITypedList", "License", "LicenseContext",
            "LicenseException", "LicenseManager", "LicenseProvider", "LicenseProviderAttribute", "LicenseUsageMode", "LicFileLicenseProvider",
            "ListBindableAttribute", "ListSortDescription", "ListSortDescriptionCollection", "LocalizableAttribute",
            "LookupBindingPropertiesAttribute", "MarshalByValueComponent", "MaskedTextProvider", "MaskedTextResultHint", "MemberDescriptor",
            "MergablePropertyAttribute", "MultilineStringConverter", "NestedContainer", "NotifyParentPropertyAttribute", "NullableConverter",
            "ParenthesizePropertyNameAttribute", "PasswordPropertyTextAttribute", "PropertyDescriptor", "PropertyDescriptorCollection",
            "PropertyTabAttribute", "PropertyTabScope", "ProvidePropertyAttribute", "RecommendedAsConfigurableAttribute", "ReferenceConverter",
            "RefreshEventArgs", "RefreshEventHandler", "RefreshProperties", "RefreshPropertiesAttribute", "RunInstallerAttribute",
            "RunWorkerCompletedEventArgs", "RunWorkerCompletedEventHandler", "SByteConverter", "SettingsBindableAttribute", "SingleConverter",
            "StringConverter", "SyntaxCheck", "TimeOnlyConverter", "TimeSpanConverter", "ToolboxItemAttribute", "ToolboxItemFilterAttribute",
            "ToolboxItemFilterType", "TypeConverter", "TypeConverterAttribute", "TypeDescriptionProvider", "TypeDescriptionProviderAttribute",
            "TypeDescriptor", "TypeListConverter", "UInt128Converter", "UInt16Converter", "UInt32Converter", "UInt64Converter", "VersionConverter",
            "WarningException"
        ],
        ["System.IO"] =
        [
            "Directory", "DirectoryInfo", "DriveInfo", "DriveNotFoundException", "DriveType", "ErrorEventArgs", "ErrorEventHandler", "File",
            "FileHandleType", "FileInfo", "FileStream", "FileStreamOptions", "FileSystemAclExtensions", "FileSystemEventArgs",
            "FileSystemEventHandler", "FileSystemInfo", "FileSystemWatcher", "HandleInheritability", "InternalBufferOverflowException",
            "NotifyFilters", "RandomAccess", "RenamedEventArgs", "RenamedEventHandler", "UnmanagedMemoryAccessor", "UnmanagedMemoryStream",
            "WaitForChangedResult", "WatcherChangeTypes"
        ],
        ["System.Net"] =
        [
            "AuthenticationSchemeSelector", "HttpListener", "HttpListenerBasicIdentity", "HttpListenerContext", "HttpListenerException",
            "HttpListenerPrefixCollection", "HttpListenerRequest", "HttpListenerResponse", "HttpListenerTimeoutManager", "IWebProxyScript",
            "PathList", "SocketAddress"
        ],
        ["System.Net.WebSockets"] =
        [
            "HttpListenerWebSocketContext", "WebSocketContext"
        ],
        ["System.Runtime.CompilerServices"] =
        [
            "AccessedThroughPropertyAttribute", "AsyncHelpers", "AsyncIteratorMethodBuilder", "AsyncIteratorStateMachineAttribute",
            "AsyncMethodBuilderAttribute", "AsyncStateMachineAttribute", "AsyncTaskMethodBuilder", "AsyncTaskMethodBuilder`1",
            "AsyncValueTaskMethodBuilder", "AsyncValueTaskMethodBuilder`1", "AsyncVoidMethodBuilder", "CallConvCdecl", "CallConvFastcall",
            "CallConvMemberFunction", "CallConvStdcall", "CallConvSuppressGCTransition", "CallConvSwift", "CallConvThiscall", "CallSite",
            "CallSite`1", "CallSiteBinder", "CallSiteHelpers", "CallSiteOps", "Closure", "CollectionBuilderAttribute", "CompilationRelaxations",
            "CompilationRelaxationsAttribute", "CompilerFeatureRequiredAttribute", "CompilerGeneratedAttribute", "CompilerGlobalScopeAttribute",
            "CompilerLoweringPreserveAttribute", "CompilerMarshalOverride", "ContractHelper", "CppInlineNamespaceAttribute",
            "CreateNewOnMetadataUpdateAttribute", "CustomConstantAttribute", "DateTimeConstantAttribute", "DebugInfoGenerator",
            "DecimalConstantAttribute", "DefaultDependencyAttribute", "DependencyAttribute", "DisablePrivateReflectionAttribute",
            "DisableRuntimeMarshallingAttribute", "DiscardableAttribute", "DynamicAttribute", "ExtensionAttribute", "ExtensionMarkerAttribute",
            "FixedAddressValueTypeAttribute", "FixedBufferAttribute", "HasCopySemanticsAttribute", "IAsyncStateMachine", "IDispatchConstantAttribute",
            "IndexerNameAttribute", "InlineArray10`1", "InlineArray11`1", "InlineArray12`1", "InlineArray13`1", "InlineArray14`1", "InlineArray15`1",
            "InlineArray16`1", "InlineArray2`1", "InlineArray3`1", "InlineArray4`1", "InlineArray5`1", "InlineArray6`1", "InlineArray7`1",
            "InlineArray8`1", "InlineArray9`1", "InlineArrayAttribute", "InternalsVisibleToAttribute", "InterpolatedStringHandlerArgumentAttribute",
            "InterpolatedStringHandlerAttribute", "IRuntimeVariables", "IsBoxed", "IsByRefLikeAttribute", "IsByValue", "IsClosedTypeAttribute",
            "IsConst", "IsCopyConstructed", "IsExplicitlyDereferenced", "IsImplicitlyDereferenced", "IsJitIntrinsic", "IsLong", "IsPinned",
            "IsReadOnlyAttribute", "IsSignUnspecifiedByte", "IsUdtReturn", "IsUnmanagedAttribute", "IsVolatile", "IteratorStateMachineAttribute",
            "IUnion", "IUnknownConstantAttribute", "LoadHint", "MemorySafetyRulesAttribute", "MetadataUpdateDeletedAttribute",
            "MetadataUpdateOriginalTypeAttribute", "MethodCodeType", "MethodImplAttribute", "MethodImplOptions", "ModuleInitializerAttribute",
            "NativeCppClassAttribute", "NullableAttribute", "NullableContextAttribute", "NullablePublicOnlyAttribute",
            "OverloadResolutionPriorityAttribute", "ParamCollectionAttribute", "PoolingAsyncValueTaskMethodBuilder",
            "PoolingAsyncValueTaskMethodBuilder`1", "PreserveBaseOverridesAttribute", "ReadOnlyCollectionBuilder`1", "ReferenceAssemblyAttribute",
            "RefSafetyRulesAttribute", "RequiredAttributeAttribute", "RequiredMemberAttribute", "RequiresLocationAttribute", "RuleCache`1",
            "RuntimeAsyncMethodGenerationAttribute", "RuntimeCompatibilityAttribute", "RuntimeHelpers", "RuntimeOps", "RuntimeWrappedException", "ScopedRefAttribute",
            "ScopelessEnumAttribute", "SkipLocalsInitAttribute", "SpecialNameAttribute", "StateMachineAttribute", "StringFreezingAttribute",
            "SuppressIldasmAttribute", "TupleElementNamesAttribute", "TypeForwardedFromAttribute", "TypeForwardedToAttribute", "UnionAttribute",
            "Unsafe", "UnsafeAccessorAttribute", "UnsafeAccessorKind", "UnsafeAccessorTypeAttribute", "UnsafeValueTypeAttribute"
        ],
        ["System.Runtime.ExceptionServices"] =
        [
            "ExceptionHandling", "FirstChanceExceptionEventArgs", "HandleProcessCorruptedStateExceptionsAttribute"
        ],
        ["System.Runtime.Serialization"] =
        [
            "ContractNamespaceAttribute", "DataContractResolver", "DeserializationToken", "ExportOptions", "Formatter", "FormatterConverter",
            "FormatterServices", "IFormatter", "IFormatterConverter", "ISafeSerializationData", "ISerializationSurrogate",
            "ISerializationSurrogateProvider", "ISerializationSurrogateProvider2", "ISurrogateSelector", "JsonFormatGeneratorStatics",
            "ObjectIDGenerator", "ObjectManager", "SafeSerializationEventArgs", "SerializationBinder", "SerializationEntry",
            "SerializationEventHandler", "SerializationInfoEnumerator", "SerializationObjectManager", "SurrogateSelector", "TypeLoadExceptionHolder",
            "XmlSerializableServices", "XPathQueryGenerator", "XsdDataContractExporter"
        ],
        ["System.Runtime.Serialization.Json"] =
        [
            "IXmlJsonReaderInitializer", "IXmlJsonWriterInitializer"
        ],
        ["System.Security"] =
        [
            "AllowPartiallyTrustedCallersAttribute", "IPermission", "ISecurityEncodable", "IStackWalk", "PartialTrustVisibilityLevel",
            "PermissionSet", "SecureString", "SecureStringMarshal", "SecurityCriticalAttribute", "SecurityCriticalScope", "SecurityElement",
            "SecurityRulesAttribute", "SecurityRuleSet", "SecuritySafeCriticalAttribute", "SecurityTransparentAttribute",
            "SecurityTreatAsSafeAttribute", "SuppressUnmanagedCodeSecurityAttribute", "UnverifiableCodeAttribute", "VerificationException"
        ],
        ["System.Security.Cryptography"] =
        [
            "AesCng", "CngAlgorithm", "CngAlgorithmGroup", "CngExportPolicies", "CngKey", "CngKeyBlobFormat", "CngKeyCreationOptions",
            "CngKeyCreationParameters", "CngKeyHandleOpenOptions", "CngKeyOpenOptions", "CngKeyUsages", "CngProperty", "CngPropertyCollection",
            "CngPropertyOptions", "CngProvider", "CngUIPolicy", "CngUIProtectionLevels", "CompositeMLDsaCng", "CompositeMLKemCng", "CryptoConfig",
            "CspKeyContainerInfo", "CspParameters", "CspProviderFlags", "DSACng", "DSAOpenSsl", "ECDiffieHellmanCng", "ECDiffieHellmanCngPublicKey",
            "ECDiffieHellmanOpenSsl", "ECDsaCng", "ECDsaOpenSsl", "KeyNumber", "MLDsaCng", "MLDsaOpenSsl", "MLKemCng", "MLKemOpenSsl", "RSACng",
            "RSAOpenSsl", "SafeEvpPKeyHandle", "SignatureDescription", "SlhDsaCng", "SlhDsaOpenSsl", "TripleDESCng", "X25519DiffieHellmanCng",
            "X25519DiffieHellmanOpenSsl"
        ],
        ["System.Threading"] =
        [
            "AbandonedMutexException", "ApartmentState", "CompressedStack", "EventWaitHandle", "EventWaitHandleAcl", "HostExecutionContext",
            "HostExecutionContextManager", "IOCompletionCallback", "IThreadPoolWorkItem", "Mutex", "MutexAcl", "NamedWaitHandleOptions",
            "NativeOverlapped", "Overlapped", "ParameterizedThreadStart", "PreAllocatedOverlapped", "RegisteredWaitHandle", "Semaphore",
            "SemaphoreAcl", "SynchronizationContext", "Thread", "ThreadAbortException", "ThreadExceptionEventArgs", "ThreadExceptionEventHandler",
            "ThreadingAclExtensions", "ThreadInterruptedException", "ThreadPool", "ThreadPoolBoundHandle", "ThreadPriority", "ThreadStart",
            "ThreadStartException", "ThreadState", "ThreadStateException", "WaitCallback", "WaitHandleCannotBeOpenedException",
            "WaitHandleExtensions", "WaitOrTimerCallback"
        ]
    };

    /// <summary>
    /// Whether a type is among what a lambda may use of what it is compiled
    /// against - or is its own, or a capability's, which is not decided here.
    /// </summary>
    private static bool IsAvailable(Microsoft.CodeAnalysis.Compilation compilation, INamedTypeSymbol type)
    {
        var outer = type.OriginalDefinition;

        while (outer.ContainingType != null)
        {
            outer = outer.ContainingType;
        }

        if (outer.TypeKind == TypeKind.Error || outer.ContainingAssembly is not { } assembly || IsOwn(compilation, outer))
        {
            return true;
        }

        var name = assembly.Name;

        if (WholeAssemblies.Any(w => name == w || name.StartsWith(w + ".", StringComparison.Ordinal)))
        {
            return true;
        }

        var space = outer.ContainingNamespace.ToDisplayString();

        return WholeNamespaces.Contains(space) || Listed.TryGetValue(space, out var types) && types.Contains(outer.MetadataName);
    }

    /// <summary>
    /// The namespaces and types the lists name, each to resolve
    /// (<see cref="Unresolved"/>).
    /// </summary>
    private static IEnumerable<(string Namespace, string? Type)> AvailableEntries()
        => WholeNamespaces.Select(n => (n, (string?)null))
                          .Concat(Listed.Concat(Unlisted).SelectMany(l => l.Value.Select(t => (l.Key, (string?)t))));

    #endregion

}
