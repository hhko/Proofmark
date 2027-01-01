using System.Reflection.Metadata;

namespace Proofmark.Cli;

/// <summary>
/// 메모리 안의 일만 하는 .NET의 멤버(#275). 이것만 쓰는 코드는 구현과 함께 돌려도 서로 방해할 길이 없고, 새로 불러온 어셈블리에서 돌려도 같다. 아는 것만 허락한다: 목록에 없는 멤버를 하나라도 쓰면
/// 닫히지 않은 것이다. 어느 코드가 무엇을 쓰는지는 <see cref="ClosedCode"/>가 따라간다.
/// </summary>
internal static class Closed
{
    /// <summary>모든 형식을 허락하는 네임스페이스(그 아래까지).</summary>
    static readonly string[] Spaces = ["System.Collections", "System.Text.RegularExpressions", "System.Text.Unicode", "System.Text.Encodings", "System.Numerics", "System.Globalization", "System.Buffers", "System.Threading.Tasks", "System.Threading.Channels",
        "System.Runtime.Intrinsics", "System.Diagnostics.CodeAnalysis", "System.Runtime.ExceptionServices", "System.Diagnostics.Metrics", "System.Diagnostics.Contracts"];

    /// <summary>네임스페이스에서 허락하는 형식. 별표는 그 앞이나 뒤만 본다.</summary>
    static readonly Dictionary<string, string[]> Types = new(StringComparer.Ordinal)
    {
        ["System"] =
        [
            "Object", "ValueType", "Enum", "Boolean", "Char*", "String*", "FormattableString", "Byte", "SByte", "Int*", "UInt*", "Half", "Single", "Double", "Decimal", "DBNull", "Guid", "Version", "Index", "Range", "HashCode",
            "Nullable*", "Tuple*", "ValueTuple*", "Array*", "Span*", "ReadOnlySpan*", "Memory*", "ReadOnlyMemory*", "SequencePosition", "Buffer", "BitConverter", "Convert", "Math*", "Random", "Date*", "Time*", "Uri*", "*UriParser",
            "Lazy*", "WeakReference*", "GC*", "Progress*", "ConsoleKeyInfo", "MarshalByRefObject", "ContextBoundObject",
            "Action*", "Func*", "Predicate*", "Comparison*", "Converter*", "AsyncCallback", "EventHandler*", "*EventHandler", "*EventArgs", "*Exception", "*Attribute",
            "IAsync*", "ICloneable", "IComparable*", "IConvertible", "ICustomFormatter", "IDisposable", "IEquatable*", "IFormat*", "IObserv*", "IParsable*", "IProgress*", "IServiceProvider", "ISpan*", "IUtf8*",
        ],
        ["System.Linq"] = ["*"],
        ["System.Text"] = ["*"],
        ["System.Runtime.CompilerServices"] = ["Async*", "Task*", "Value*", "Configured*", "IAsync*", "INotify*", "ICritical*", "Default*", "Defensive*", "Iterator*", "Unsafe", "Runtime*", "Is*", "Inline*", "ConditionalWeakTable", "StrongBox", "ITuple", "Tuple*", "Switch*", "Compiler*", "YieldAwaitable", "FormattableStringFactory"],
        ["System.Diagnostics"] = ["Stopwatch", "Debug", "UnreachableException", "Activity", "ActivitySource", "TagList", "ActivityContext"],
        ["System.Runtime.InteropServices"] = ["MemoryMarshal", "CollectionsMarshal", "ImmutableCollectionsMarshal", "GCHandle", "OSPlatform"],
        ["System.Security.Cryptography"] = ["SHA*", "MD5", "HMAC*", "RandomNumberGenerator", "CryptographicOperations", "HashAlgorithm", "IncrementalHash"],
        ["System.IO"] = ["MemoryStream", "StringReader", "StringWriter", "TextReader", "TextWriter", "Stream", "BinaryReader", "BinaryWriter", "IOException", "EndOfStreamException", "InvalidDataException", "FileNotFoundException", "DirectoryNotFoundException"],
        // 로거를 부르는 쪽과 아무 일도 하지 않는 로거. 로거가 하는 일은 인터페이스 뒤에 있고, 그 코드는 ClosedCode가 따라간다. 진짜 로거를 만드는 것(LoggerFactory, 콘솔과 이벤트 로그)은 같은 네임스페이스에 있지만 적지 않는다.
        ["Microsoft.Extensions.Logging"] = ["ILogger", "ILoggerFactory", "ILoggerProvider", "IExternalScopeProvider", "ISupportExternalScope", "EventId", "LogLevel", "LogDefineOptions", "LoggerExtensions", "LoggerFactoryExtensions", "LoggerMessage", "LoggerMessageAttribute", "LoggerExternalScopeProvider", "Logger"],
        ["Microsoft.Extensions.Logging.Abstractions"] = ["NullLogger", "NullLoggerFactory", "NullLoggerProvider", "LogEntry"],
        // 주소와 글을 셈하는 것. 이름을 물어보거나(Dns) 보내는 것(Socket, SmtpClient, HttpClient)은 같은 네임스페이스에 있지만 적지 않는다.
        ["System.Net"] = ["IPAddress", "IPEndPoint", "IPNetwork", "EndPoint", "WebUtility"],
        ["System.Net.Http"] = ["HttpMethod"],
        ["System.Net.Mail"] = ["MailAddress", "MailAddressCollection"],
        ["System.Web"] = ["HttpUtility"],
        ["System.Drawing"] = ["Color", "ColorTranslator", "Point", "PointF", "Size", "SizeF", "Rectangle", "RectangleF"],
        ["System.Security.Claims"] = ["Claim", "ClaimsIdentity", "ClaimTypes", "ClaimValueTypes"],
        ["System.Security.Principal"] = ["IIdentity", "IPrincipal", "GenericIdentity", "GenericPrincipal"],
        ["System.Runtime.Serialization"] = ["SerializationInfo", "SerializationException", "StreamingContext", "ISerializable"],
        // 경로를 받는 Load, Save, Create는 Opens가 막는다. 받은 글에서 사용자의 형식을 만드는 것(XmlSerializer, JsonSerializer)과 바깥의 파일을 찾아 읽는 것(XmlUrlResolver)은 적지 않는다.
        ["System.Xml.Linq"] = ["XName", "XNamespace", "XObject", "XNode", "XContainer", "XElement", "XAttribute", "XDocument", "XDocumentType", "XDeclaration", "XText", "XCData", "XComment", "XProcessingInstruction", "XNodeEqualityComparer", "XNodeDocumentOrderComparer", "XObjectChangeEventArgs", "Extensions"],
        ["System.Xml"] = ["XmlConvert", "XmlException", "XmlQualifiedName", "XmlNameTable", "NameTable", "XmlNamespaceManager", "IXmlLineInfo", "IXmlNamespaceResolver", "XmlReader", "XmlWriter", "XmlWriterSettings"],
        ["System.Text.Json"] = ["JsonDocument", "JsonElement", "JsonProperty", "JsonEncodedText", "JsonException", "JsonDocumentOptions", "JsonReaderOptions", "JsonReaderState", "JsonWriterOptions", "Utf8JsonReader", "Utf8JsonWriter"],
        ["System.ComponentModel"] = ["INotifyPropertyChanged", "PropertyChangedEventArgs", "PropertyChangedEventHandler", "InvalidEnumArgumentException", "Win32Exception"],
    };

    /// <summary>멤버까지 보아야 하는 형식. 적은 것만 허락한다.</summary>
    static readonly Dictionary<string, string[]> Members = new(StringComparer.Ordinal)
    {
        ["System.Environment"] = ["get_NewLine", "get_ProcessorCount", "get_CurrentManagedThreadId", "get_TickCount", "get_TickCount64", "get_Is64BitProcess"],
        ["System.Activator"] = ["CreateInstance`1"],
        // 대리자의 형식 자신과 그 Invoke는 괜찮다. Delegate의 정적 메서드는 리플렉션이다.
        ["System.Delegate"] = ["Combine", "Remove", "op_Equality", "op_Inequality", "Equals", "get_Target"],
        // 모듈이나 주소로 다른 형식을 찾아 주는 것은 없다. 그렇게 찾은 형식의 이름은 IL에 없다.
        ["System.RuntimeTypeHandle"] = ["get_Value", "ToIntPtr", "op_Equality", "op_Inequality", "Equals", "GetHashCode"],
        ["System.Type"] = ["GetTypeFromHandle", "op_Equality", "op_Inequality", "Equals", "GetHashCode", "ToString", "get_FullName", "get_Namespace", "get_IsValueType", "get_IsEnum", "get_IsClass", "get_IsGenericType", "GetTypeCode", "IsAssignableFrom", "IsInstanceOfType", "get_BaseType", "get_TypeHandle", "get_Assembly"],
        ["System.Console"] = ["Write", "WriteLine", "get_Out", "get_Error", "SetOut", "SetError"],
        ["System.Reflection.MemberInfo"] = ["get_Name", "op_Equality", "op_Inequality"],
        ["System.Runtime.CompilerServices.RuntimeHelpers"] = ["InitializeArray", "GetHashCode", "Equals", "EnsureSufficientExecutionStack", "TryEnsureSufficientExecutionStack", "IsReferenceOrContainsReferences", "CreateSpan", "GetSubArray", "get_OffsetToStringData"],
        ["System.IO.Path"] = ["Combine", "Join", "GetFileName", "GetFileNameWithoutExtension", "GetExtension", "GetDirectoryName", "ChangeExtension", "GetInvalidFileNameChars", "GetInvalidPathChars", "IsPathRooted", "IsPathFullyQualified", "GetPathRoot", "HasExtension", "EndsInDirectorySeparator", "TrimEndingDirectorySeparator",
            "DirectorySeparatorChar", "AltDirectorySeparatorChar", "PathSeparator", "VolumeSeparatorChar"],
        // 어느 운영체제인가. 그 판을 묻는 것은 이 컴퓨터에 달렸으므로 적지 않는다.
        ["System.OperatingSystem"] = ["IsOSPlatform", "IsWindows", "IsLinux", "IsMacOS", "IsMacCatalyst", "IsAndroid", "IsIOS", "IsTvOS", "IsWatchOS", "IsBrowser", "IsWasi", "IsFreeBSD"],
        ["System.Runtime.InteropServices.RuntimeInformation"] = ["IsOSPlatform"],
        // 지금 사용자를 묻는 것(Current)과 그것을 정하는 두 대리자는 적지 않는다.
        ["System.Security.Claims.ClaimsPrincipal"] = [".ctor", "AddIdentity", "AddIdentities", "Clone", "CreateClaimsIdentity", "FindAll", "FindFirst", "HasClaim", "IsInRole", "WriteTo", "get_Claims", "get_Identities", "get_Identity", "get_CustomSerializationData"],
        // 어셈블리에 든 글만 읽는다. GetObject와 GetResourceSet은 자료에 적힌 형식을 만든다.
        ["System.Resources.ResourceManager"] = [".ctor", "GetString", "get_BaseName", "get_IgnoreCase", "set_IgnoreCase"],
        // 스키마와 XmlResolver는 바깥의 파일을 읽는 길이다.
        ["System.Xml.XmlReaderSettings"] = [".ctor", "Clone", "Reset", "get_Async", "set_Async", "get_CheckCharacters", "set_CheckCharacters", "get_CloseInput", "set_CloseInput", "get_ConformanceLevel", "set_ConformanceLevel", "get_DtdProcessing", "set_DtdProcessing",
            "get_IgnoreComments", "set_IgnoreComments", "get_IgnoreProcessingInstructions", "set_IgnoreProcessingInstructions", "get_IgnoreWhitespace", "set_IgnoreWhitespace", "get_MaxCharactersFromEntities", "set_MaxCharactersFromEntities", "get_MaxCharactersInDocument", "set_MaxCharactersInDocument"],
    };

    /// <summary>System.Threading에서 이름을 주면 다른 프로세스와 함께 쓰는 형식.</summary>
    static readonly string[] Named = ["Mutex", "Semaphore", "EventWaitHandle"];

    /// <summary>.NET이나 테스트 프레임워크의 멤버 하나. 허락한 것이면 null이다.</summary>
    public static string? OfFramework(MetadataReader reader, MemberReference member, TypeReferenceHandle parent, IReadOnlySet<string> tools)
    {
        var (space, outer, name, assembly) = Of(reader, parent);
        if (assembly == "Proofmark") return null;
        var called = reader.GetString(member.Name);
        if (assembly is not null && tools.Contains(assembly)) return Asserts(assembly, space, outer, called) ? null : $"uses {space}.{outer}.{called} of the test framework";
        return Allows(reader, space, outer, name, called, member) ? null : $"uses {NameOf(reader, parent)}.{called}";
    }

    /// <summary>사용자에게 보일 형식의 이름. 중첩한 형식은 맨 바깥과 맨 안의 이름만 적는다.</summary>
    public static string NameOf(MetadataReader reader, TypeReferenceHandle type) => Of(reader, type) is var (space, outer, name, _) ? $"{(space.Length == 0 ? "" : space + ".")}{outer}{(name == outer ? "" : "+" + name)}" : "";

    /// <summary>
    /// 메모리 안에서 끝나는 단언인가. xUnit과 TUnit의 단언 어셈블리와 MSTest의 Assert는 글로 받은 경로로 파일을 열지 않는다(IL에서 확인). NUnit은 단언과 나머지가 한 어셈블리에 있고 파일을 여는 단언도 있어 하나하나 적는다.
    /// 단언이 읽는 사용자의 속성은 <see cref="ClosedCode"/>가 따라간다.
    /// </summary>
    static bool Asserts(string assembly, string space, string outer, string called) => assembly switch
    {
        "TUnit.Assertions" or "xunit.v3.assert" or "xunit.assert" => true,
        // 예외를 받아 두는 것과 시험의 취소 토큰. 시험을 찾고 돌리는 나머지는 파일과 프로세스를 쓴다. 프레임워크가 돌지 않는 새 프로세스에서는 취소되지 않는 토큰이다(4.0.4의 IL에서 확인).
        "xunit.v3.core" => (space, outer, called) is ("Xunit", "Record", "Exception" or "ExceptionAsync") or ("Xunit", "TestContext", "get_Current") or ("Xunit", "ITestContext", "get_CancellationToken"),
        "nunit.framework" or "nunit.framework.legacy" => space switch
        {
            "NUnit.Framework.Constraints" => !NUnitOutside.Contains(called) && !OutsideConstraints.Any(name => outer.StartsWith(name, StringComparison.Ordinal)),
            // 우리 생성기가 사례마다 부르는 것(IsolateNUnit). 메모리 안의 문맥만 바꾼다.
            "NUnit.Framework.Internal" or "NUnit.Framework.Interfaces" => (outer, called) is ("TestExecutionContext", ".ctor" or "get_CurrentContext" or "get_CurrentResult" or "Dispose") or ("TestResult", "get_PendingFailures" or "get_AssertionResults") or ("AssertionResult", _),
            _ => !NUnitOutside.Contains(called) && NUnitAsserts.Contains(outer),
        },
        _ => outer.EndsWith("Assert", StringComparison.Ordinal) || outer.StartsWith("Assert", StringComparison.Ordinal),
    };

    /// <summary>디스크를 보거나(Exist), 사용자의 특성을 만들거나(Attribute), 값을 적었다가 다시 만드는(Serializable) NUnit의 멤버.</summary>
    static readonly HashSet<string> NUnitOutside = ["get_Exist", "Attribute", "get_XmlSerializable", "get_BinarySerializable"];

    /// <summary>그런 멤버가 만드는 제약. 이름의 앞부분이다.</summary>
    static readonly string[] OutsideConstraints = ["File", "Directory", "Directories", "EmptyDirectory", "Attribute", "XmlSerializable", "BinarySerializable"];

    static readonly HashSet<string> NUnitAsserts = ["Is", "Has", "Does", "Contains", "Throws", "Assert", "Assume", "AssertionException", "MultipleAssertException", "ClassicAssert", "CollectionAssert", "StringAssert"];

    /// <summary>TUnit의 생성기가 앱이 뜰 때 부르는 등록. 프레임워크를 시작하지 않으면 아무도 읽지 않는 표에 넣을 뿐이고, 넘긴 대리자를 부르지 않는다.</summary>
    public static bool Registers(MetadataReader reader, TypeReferenceHandle parent, string called, IReadOnlySet<string> tools)
    {
        var (space, outer, _, assembly) = Of(reader, parent);
        return assembly == "TUnit.Core" && tools.Contains(assembly)
            && (space, outer, called) switch
            {
                ("TUnit.Core", "SourceRegistrar", _) => called == "set_IsEnabled" || called.StartsWith("Register", StringComparison.Ordinal),
                ("TUnit.Core", "Sources", _) => true,
                ("TUnit.Core", "HookRegistrationIndices", _) => called.StartsWith("GetNext", StringComparison.Ordinal),
                ("TUnit.Core", "PropertySourceRegistry", _) => called == "Register",
                ("TUnit.Core.StaticProperties", "StaticPropertyRegistry", _) => called == "Register",
                ("TUnit.Core.StaticProperties", "StaticPropertyMetadata", _) => called == ".ctor" || called.StartsWith("set_", StringComparison.Ordinal),
                // 등록을 시작한다고 남기는 디버그 글
                ("TUnit.Core", "GlobalContext", "get_Current" or "get_GlobalLogger") or ("TUnit.Core.Logging", "LoggingExtensions", "LogDebug") => true,
                _ => false,
            };
    }

    /// <summary>등록의 인자를 만드는 .NET의 멤버: 형식을 가리키는 것과 대리자. 이름만 보므로, .NET의 어셈블리에 있는지는 부르는 쪽이 본다.</summary>
    public static bool Names(MetadataReader reader, TypeReferenceHandle parent, string called)
    {
        var (space, outer, _, _) = Of(reader, parent);
        return (space, outer, called) is ("System", "Type", "GetTypeFromHandle" or "get_Assembly" or "get_TypeHandle") or ("System.Runtime.CompilerServices", "RuntimeHelpers", "RunClassConstructor")
            || (space == "System" && called == ".ctor" && outer.StartsWith("Func`", StringComparison.Ordinal));
    }

    /// <summary>
    /// 같은 코드를 다시 돌려도 결과가 달라질 수 있거나, 나란히 도는 다른 property가 볼 수 있는 멤버인가. <see cref="PropertyReach.Timed"/>는 시간이나 함께 도는 것에서 알 수 있는 것, <see cref="PropertyReach.Varies"/>는 난수와 해시처럼 시간은 아닌 것이다. 잠들기만 하는 것(Thread.Sleep)은 들지 않는다: 잠든 시간은 시계나 다른 것과의 경주로만 드러나고, 그것은 따로 센다.
    /// 해시는 <c>GetHashCode</c>를 정의하는 데 쓰면 세지 않는다(<paramref name="hashes"/>): 그 값은 표를 찾는 데만 쓰이고, 표의 순서에 드러나는 형식은 따로 센다.
    /// </summary>
    public static PropertyReach Varies(MetadataReader reader, MemberReference member, TypeReferenceHandle parent, bool hashes)
    {
        var (space, outer, _, _) = Of(reader, parent);
        var called = reader.GetString(member.Name);
        bool Empty() => member.GetKind() == MemberReferenceKind.Method && reader.GetBlobBytes(member.Signature) is [0x20, 0, ..];
        if (called == "GetHashCode" || (space == "System" && outer == "HashCode")) return hashes ? PropertyReach.None : PropertyReach.Varies;
        return (space, outer, called) switch
        {
            // 기다렸다가 다시 보거나 오늘과 견주는 단언
            ("NUnit.Framework.Constraints", "DelayedConstraint", _) or ("NUnit.Framework.Constraints", _, "After") => PropertyReach.Timed,
            _ when space.StartsWith("TUnit.Assertions", StringComparison.Ordinal) && Clocks.Any(name => called.StartsWith(name, StringComparison.Ordinal)) => PropertyReach.Timed,
            ("System.Diagnostics", "Stopwatch" or "Activity" or "ActivitySource", _) => PropertyReach.Timed,
            ("System", "DateTime" or "DateTimeOffset", "get_Now" or "get_UtcNow" or "get_Today") => PropertyReach.Timed,
            // 가짜 시계의 기반 클래스를 만드는 것뿐이다.
            ("System", "TimeProvider", ".ctor") => PropertyReach.None,
            ("System", "TimeProvider" or "GC" or "WeakReference" or "WeakReference`1" or "Progress`1", _) => PropertyReach.Timed,
            ("System", "Environment", "get_TickCount" or "get_TickCount64" or "get_CurrentManagedThreadId" or "get_CpuUsage") => PropertyReach.Timed,
            // 쓴 CPU 시간과 메모리
            ("System", "AppDomain", "get_MonitoringTotalProcessorTime" or "get_MonitoringTotalAllocatedMemorySize" or "get_MonitoringSurvivedMemorySize") => PropertyReach.Timed,
            ("System.Diagnostics", "Process" or "PerformanceCounter", _) or ("System.Timers", _, _) => PropertyReach.Timed,
            // 때가 되면 돌아오거나 알리는 것
            ("System.Net.Sockets", "Socket", "Poll" or "Select") or ("System.Net.NetworkInformation", "Ping", _) or ("System.IO", "FileSystemWatcher", _) => PropertyReach.Timed,
            // 출력을 바꿔치기하면 나란히 도는 것의 글까지 거기로 간다.
            ("System", "Console", _) => PropertyReach.Shares,
            ("System.Threading", "Thread", "Sleep") => PropertyReach.None,
            // 여럿을 함께 기다리면 깨어나는 차례가 그때그때 다르다.
            ("System.Threading.Tasks", "Task", "Delay") => PropertyReach.Varies,
            ("System", "Random", ".ctor") when Empty() => PropertyReach.Varies,
            ("System", "Random", "get_Shared") => PropertyReach.Varies,
            ("System", "Guid", "NewGuid" or "CreateVersion7") => PropertyReach.Varies,
            ("System.Threading", "Interlocked" or "Volatile" or "Lock" or "AsyncLocal`1" or "ThreadLocal`1" or "CancellationToken" or "LazyInitializer", _) => PropertyReach.None,
            ("System.Threading", "Monitor", "Enter" or "Exit") => PropertyReach.None,
            ("System.Threading.Tasks", "TaskCompletionSource" or "TaskCompletionSource`1", _) => PropertyReach.None,
            // 끝났는지 묻는 것(IsCompleted, IsFaulted, Exception)은 여기 없다: 늦게 끝나는 것만 알아채는 약한 property가 있다. await는 TaskAwaiter에게 묻는다.
            ("System.Threading.Tasks", "Task" or "Task`1" or "ValueTask" or "ValueTask`1", "GetAwaiter" or "ConfigureAwait" or "FromResult" or "FromException" or "get_CompletedTask" or "get_Result" or "AsTask" or "WhenAll" or ".ctor") => PropertyReach.None,
            ("System.Threading" or "System.Threading.Tasks" or "System.Threading.Channels" or "System.Diagnostics.Metrics", _, _) => PropertyReach.Timed,
            ("System.Runtime.CompilerServices", "YieldAwaitable", _) => PropertyReach.Timed,
            ("System.Linq", "ParallelEnumerable" or "ParallelQuery" or "ParallelQuery`1", _) => PropertyReach.Timed,
            ("System.Linq", "Enumerable", "Shuffle") => PropertyReach.Varies,
            ("System.Security.Cryptography", "RandomNumberGenerator", _) => PropertyReach.Varies,
            ("System.Security.Cryptography", _, ".ctor") when outer.StartsWith("HMAC", StringComparison.Ordinal) && Empty() => PropertyReach.Varies,
            ("System.Collections.Concurrent" or "System.Collections.Frozen", _, _) => PropertyReach.Varies,
            ("System.Collections", "Hashtable", _) => PropertyReach.Varies,
            ("System.Collections.Immutable", _, _) when outer.StartsWith("ImmutableDictionary", StringComparison.Ordinal) || outer.StartsWith("ImmutableHashSet", StringComparison.Ordinal) => PropertyReach.Varies,
            ("System.Buffers", _, _) when outer.StartsWith("ArrayPool", StringComparison.Ordinal) || outer.StartsWith("MemoryPool", StringComparison.Ordinal) => PropertyReach.Varies,
            ("System.Runtime.CompilerServices", _, _) when outer.StartsWith("ConditionalWeakTable", StringComparison.Ordinal) => PropertyReach.Varies,
            _ => PropertyReach.None,
        };
    }

    /// <summary>시계를 보는 TUnit의 단언. 이름의 앞부분이다(1.96.0의 IL에서 확인).</summary>
    static readonly string[] Clocks = ["CompletesWithin", "WaitsFor", "Eventually", "IsToday", "IsNotToday", "IsInFuture", "IsInPast"];

    /// <summary>
    /// 테스트가 기다리는 시간의 한도를 스스로 두는 데 쓸 수 있는 멤버인가(<see cref="PropertyReach.Limits"/>): 시계를 읽거나, 기다리는 부름에 시간의 길이를 넘긴다. 한도 없이 기다리는 것(인자 없는 Wait)과 일을 나눠
    /// 띄우는 것(Task.Run)은 아니다. 애매하면 그렇다고 본다: 아니라고 보면 제 한도까지 기다린 뒤 단언하는 맞는 property를 그 전에 끊고, 그렇다고 보면 끝나지 않는 것에 몇 초를 더 쓸 뿐이다.
    /// </summary>
    public static bool Limits(MetadataReader reader, MemberReference member, TypeReferenceHandle parent)
    {
        if (member.GetKind() != MemberReferenceKind.Method) return false;
        var (space, outer, _, _) = Of(reader, parent);
        var called = reader.GetString(member.Name);
        return (space, outer) switch
        {
            ("System.Diagnostics", "Stopwatch") or ("System", "TimeProvider") or ("System.Timers", _) => true,
            // TimeSpan이나 DateTime으로 셈만 하는 것은 기다리지 않는다.
            ("System", _) => called is "get_Now" or "get_UtcNow" or "get_Today" or "get_TickCount" or "get_TickCount64",
            // 만드는 것은 때를 알리는 것만이다. 나머지의 수는 자리의 수나 스택의 크기다.
            ("System.Threading", _) when called == ".ctor" => outer is "CancellationTokenSource" or "Timer" or "PeriodicTimer" && Definitions.TakesTime(member, counts: true),
            _ => Definitions.TakesTime(member, counts: Waits.Any(word => called.Contains(word, StringComparison.Ordinal))),
        };
    }

    /// <summary>때가 되면 저절로 취소되는 토큰을 만드는 .NET의 멤버인가. 부르는 쪽이 취소해야 취소되는 것은 아니다.</summary>
    public static bool CancelsLater(MetadataReader reader, MemberReference member) =>
        Of(reader, (TypeReferenceHandle)member.Parent) is ("System.Threading", "CancellationTokenSource", _, _) && (reader.StringComparer.Equals(member.Name, "CancelAfter") || (reader.StringComparer.Equals(member.Name, ".ctor") && Definitions.TakesTime(member, counts: true)));

    /// <summary>이 말이 이름에 든 메서드가 받는 수는 기다리는 시간이다.</summary>
    static readonly string[] Waits = ["Wait", "TryEnter", "Join", "Sleep", "Delay", "Spin", "Change", "CancelAfter", "Acquire", "Timeout", "Poll", "Select", "After", "Within", "Retry", "Eventually"];

    /// <summary>시각이나 시간의 길이를 주고받으면 시계가 되는 .NET의 형식인가: 파일의 시각, 프로세스를 기다리는 시간, 연결의 제한 시간. DateTime 자신처럼 계산만 하는 것은 아니다.</summary>
    public static bool TellsTime(MetadataReader reader, TypeReferenceHandle parent) => Of(reader, parent).Space is var space && (space is "System.IO" or "System.Diagnostics" || space.StartsWith("System.Net", StringComparison.Ordinal));

    /// <summary>.NET의 기반 형식이 물려준 멤버를 부르는 것.</summary>
    public static bool IsAllowed(MetadataReader reader, TypeReferenceHandle parent, string called)
    {
        var (space, outer, _, _) = Of(reader, parent);
        return IsAllowed(space, outer, called);
    }

    static bool IsAllowed(string space, string outer, string called)
    {
        if (Makes(space, outer, called, takesText: true)) return false;
        if (Members.TryGetValue(space + "." + outer, out var known)) return known.Contains(called);
        return Spaces.Any(s => space.StartsWith(s, StringComparison.Ordinal) && (space.Length == s.Length || space[s.Length] == '.')) || (Types.TryGetValue(space, out var types) && types.Any(t => Fits(t, outer)));
    }

    /// <summary>
    /// 인자 없는 생성자로 만들어도 메모리 안의 일뿐인 형식인가. System.Threading에서는 운영체제의 것을 여는 형식(Mutex)도 이름 없이 만드는 코드를 허락하므로, 틀린 코드가 만들 것은 따로 적는다.
    /// </summary>
    public static bool CanMake(Type type) => !type.IsNested && type.Namespace is { } space
        && (space == "System.Threading" ? type.Name is "CancellationTokenSource" or "Lock" or "ManualResetEventSlim" or "ReaderWriterLock" or "ReaderWriterLockSlim" : IsAllowed(space, type.Name, ".ctor"));

    /// <summary>목록에 적은 이름에 맞는가. 제네릭 형식은 이름 뒤에 형식 인자의 수가 붙는다.</summary>
    static bool Fits(string listed, string name) => listed[^1] == '*' ? name.AsSpan().StartsWith(listed.AsSpan(..^1)) : listed[0] == '*' ? name.AsSpan().EndsWith(listed.AsSpan(1))
        : name.StartsWith(listed, StringComparison.Ordinal) && (name.Length == listed.Length || name[listed.Length] == '`');

    static (string Space, string Outer, string Name, string? Assembly) Of(MetadataReader reader, TypeReferenceHandle handle)
    {
        var type = reader.GetTypeReference(handle);
        var (space, name) = (type.Namespace.IsNil ? "" : reader.GetString(type.Namespace), reader.GetString(type.Name));
        var (scope, outer) = (type.ResolutionScope, name);
        while (scope.Kind == HandleKind.TypeReference)
        {
            var above = reader.GetTypeReference((TypeReferenceHandle)scope);
            (space, outer, scope) = (above.Namespace.IsNil ? "" : reader.GetString(above.Namespace), reader.GetString(above.Name), above.ResolutionScope);
        }

        return (space, outer, name, scope.Kind == HandleKind.AssemblyReference ? reader.GetString(reader.GetAssemblyReference((AssemblyReferenceHandle)scope).Name) : null);
    }

    static bool Allows(MetadataReader reader, string space, string outer, string name, string called, MemberReference member)
    {
        if (Makes(space, outer, called, TakesText(reader, member))) return false;
        // 셋째 인자는 자료를 담을 사용자의 형식이다. .NET이 만들므로 부르는 쪽의 IL에는 그 생성자가 없다.
        if ((space, outer, called) is ("System.Resources", "ResourceManager", ".ctor") && reader.GetBlobBytes(member.Signature)[1] > 2) return false;
        if (Members.TryGetValue(space + "." + outer, out var known)) return known.Contains(called) || (known.Contains(called + "`1") && member.GetKind() == MemberReferenceKind.Method && reader.GetBlobBytes(member.Signature)[0] == 0x10);
        if (Spaces.Any(s => space.StartsWith(s, StringComparison.Ordinal) && (space.Length == s.Length || space[s.Length] == '.'))) return true;
        if (Types.TryGetValue(space, out var types)) return types.Any(t => Fits(t, outer)) || (space == "System.IO" && outer is "StreamReader" or "StreamWriter" && !TakesText(reader, member));
        return space == "System.Threading" && !outer.EndsWith("Acl", StringComparison.Ordinal) && outer != "ThreadPoolBoundHandle" && !(Named.Contains(outer) && TakesText(reader, member));
    }

    /// <summary>
    /// 허락한 네임스페이스에 있지만 사용자의 형식을 만드는 .NET의 멤버인가: 붙은 특성을 찾는 것은 그 생성자와 속성을 부르고, 이름을 받는 Create는 그 이름의 형식을 만든다. 부르는 쪽의 IL에는 그 형식이 없다.
    /// </summary>
    static bool Makes(string space, string outer, string called, bool takesText) =>
        Opens(space, called, takesText) ||
        (space == "System" && outer == "Attribute" && called is "GetCustomAttribute" or "GetCustomAttributes" or "IsDefined") || (space == "System.Security.Cryptography" && called == "Create" && takesText);

    /// <summary>받은 글을 경로로 보고 파일을 여는 XML의 멤버인가. 글 자체를 읽는 것은 Parse다.</summary>
    static bool Opens(string space, string called, bool takesText) => takesText && space is "System.Xml" or "System.Xml.Linq" && called is "Load" or "Save" or "Create";

    /// <summary>문자열을 받는가. 이름이나 경로를 주면 이 프로세스 밖의 것을 연다.</summary>
    static bool TakesText(MetadataReader reader, MemberReference member) => reader.GetBlobBytes(member.Signature).Contains((byte)0x0E);
}
