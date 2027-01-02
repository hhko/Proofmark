using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;

namespace Proofmark.Cli;

/// <summary>
/// 프로세스마다 하나로 정해지는 값이 답에 드러날 수 있는가(Q683). 한 프로세스에서 되풀이해도 값이 같으므로, 거기 기댄 약한 property는 되풀이로 걸러지지 않는다.
/// 그런 값은 세 곳에서만 나온다: 프로세스마다 다른 해시의 씨앗, 메모리의 주소, 그리고 새로 뽑은 값을 정적 필드에 담아 둔 것. 본문마다 값이 어디서 왔는지 따라가(<see cref="Body.Follow"/>) 그것이 드러나는 자리를 찾는다.
/// <list type="bullet">
/// <item>해시로 넣고 찾기만 하는 것은 드러내지 않는다. 늘어놓거나, 늘어놓을 수 있는 형식(IEnumerable, object)으로 건네면 드러낸다고 본다.</item>
/// <item>키의 해시가 어느 프로세스에서나 같으면 차례도 같다. 사용자의 형식은 그 GetHashCode를 따라가 안다.</item>
/// <item>GetHashCode의 안은 보지 않는다. 그 값은 표를 찾는 데 쓰이고, 직접 묻는 자리는 따로 센다.</item>
/// </list>
/// .NET의 컬렉션은 본문이 아니라 이름으로 가린다: 거의 모두가 가상 메서드로 키의 해시를 물어, 본문을 따라가면 차례가 늘 같은 List까지 해시에 닿는다. 차례가 늘 같다고 확인한 것만 적었으므로,
/// 적지 않은 것(새 판의 컬렉션)은 고르지 않을 뿐 우연히 증명되지 않는다.
/// </summary>
internal sealed partial class ClosedCode
{
    const string SetOnce = "can see a value that is set once per process: ";

    /// <summary>본 메서드마다, 그 안에서 드러나는 것.</summary>
    readonly Dictionary<Node, Flow> flows = [];

    readonly Dictionary<Node, bool> touches = [];
    readonly Dictionary<(Code, int), bool> touchesAt = [];

    /// <summary>
    /// 드러나는 자리 하나와, 부를 때마다 달라지는 값을 더 찾았는지. <paramref name="draws"/>는 이미 그런 값에 닿는지다.
    /// 새로 뽑는 값도, 해시나 그 차례나 주소를 얻는 멤버도 닿지 않으면 드러날 것이 없으므로 본문을 따라가지 않는다. 거의 모든 property가 그렇다.
    /// </summary>
    (string? Reason, PropertyReach More) SettledIn(Node[] roots, bool draws)
    {
        List<Node> nodes = [.. Reached(roots, at => IsHash(at) ? [] : seen[at].Next).Where(static at => !at.IsBlank && at.Handle.Kind == HandleKind.MethodDefinition && !IsHash(at))];
        if (!draws && !nodes.Any(Touches)) return (null, PropertyReach.None);
        var more = PropertyReach.None;
        HashSet<string> loaded = [with(StringComparer.Ordinal)];
        List<(string Field, string Reason)> kept = [];
        List<(Node Method, Shape Given)> handed = [];
        string? listsText = null;
        var compares = false;
        foreach (var node in nodes)
        {
            var flow = FlowOf(node);
            if (flow.Reason is { } reason) return (SetOnce + reason, more);
            if (flow.DrawsStatic) more |= PropertyReach.Varies;
            loaded.UnionWith(flow.Loads);
            kept.AddRange(flow.Kept);
            listsText ??= flow.ListsText;
            compares |= flow.Compares;
            if (flow.Gives is { } given) handed.Add((node, given));
        }

        // 부르는 곳을 보지 못했으면 누가 늘어놓는지 모른다.
        foreach (var (node, given) in handed)
        {
            if (taken.Contains(node)) continue;
            var reason = Listed(PlaceOf(node.Code.Reader, (MethodDefinitionHandle)node.Handle), given);
            if (ListingOf(given) == Listing.ByHash) return (SetOnce + reason, more);
            listsText ??= reason;
        }

        foreach (var (field, reason) in kept) if (loaded.Contains(field)) return (SetOnce + reason, more);
        return (compares && listsText is not null ? SetOnce + listsText : null, more);
    }

    /// <summary>해시나, 해시로 늘어설 수 있는 컬렉션이나, 주소나, Random을 얻는 본문인가. 그런 컬렉션은 그 형식의 멤버로만 만들어진다. 씨앗을 준 Random은 정적 필드에 살 때만 부를 때마다 다르므로 여기서 가린다.</summary>
    bool Touches(Node node)
    {
        if (touches.TryGetValue(node, out var known)) return known;
        var (code, reader) = (node.Code, node.Code.Reader);
        var method = reader.GetMethodDefinition((MethodDefinitionHandle)node.Handle);
        if (method.RelativeVirtualAddress == 0) return touches[node] = false;
        // ELEMENT_TYPE_PTR: 포인터를 수로 바꾸는 명령에는 토큰이 없다.
        var locals = code.Pe.GetMethodBody(method.RelativeVirtualAddress).LocalSignature;
        if (reader.GetBlobBytes(method.Signature).Contains((byte)0x0F) || (!locals.IsNil && reader.GetBlobBytes(reader.GetStandaloneSignature(locals).Signature).Contains((byte)0x0F))) return touches[node] = true;
        return touches[node] = Tokens(node).Any(one => one.Operation is 0x28 or 0x6F or 0x73 or 0xFE06 or 0xFE07 && (touchesAt.TryGetValue((code, one.Token), out var before) ? before : touchesAt[(code, one.Token)] = At(one.Token)));

        bool At(int token)
        {
            var handle = MetadataTokens.EntityHandle(token);
            if (handle.Kind == HandleKind.MethodSpecification) handle = reader.GetMethodSpecification((MethodSpecificationHandle)handle).Method;
            if (handle.Kind == HandleKind.MethodDefinition) return reader.StringComparer.Equals(reader.GetMethodDefinition((MethodDefinitionHandle)handle).Name, "GetHashCode");
            if (handle.Kind != HandleKind.MemberReference) return false;
            var member = reader.GetMemberReference((MemberReferenceHandle)handle);
            if (reader.StringComparer.Equals(member.Name, "GetHashCode")) return true;
            if (ParentOf(reader, member) is not { Kind: HandleKind.TypeReference } parent) return false;
            var name = IdTypes.Instance.GetTypeFromReference(reader, (TypeReferenceHandle)parent, 0)!;
            return name is "System.Random" or "System.HashCode" or "System.RuntimeTypeHandle" or "System.IntPtr" or "System.UIntPtr" or "System.Runtime.InteropServices.GCHandle" or "System.Runtime.CompilerServices.Unsafe" || ListingOf(new(name, [])) != Listing.Steady;
        }
    }

    /// <summary><see cref="Flow.Gives"/>를 부르는 곳에서 이어 본 메서드.</summary>
    readonly HashSet<Node> taken = [];

    static string Listed(string place, Shape type) => $"{place} can list a {TableIn(type).Name.Split('`')[0]}, which is in the order of its hashes";

    static bool IsHash(Node node) => node.Handle.Kind == HandleKind.MethodDefinition && NameIn(node) == "GetHashCode";

    /// <summary>본문 하나를 따라가 안 것. 부르는 쪽은 <see cref="Returns"/>, <see cref="Into"/>, <see cref="IntoStatic"/>에 제 인자를 넣어 본다.</summary>
    sealed class Flow
    {
        /// <summary>여기서 드러나는 것의 까닭 하나.</summary>
        public string? Reason { get; set; }

        /// <summary>정적 필드에 사는 Random에서 뽑는다. 씨앗을 정했어도 부를 때마다 다음 값이 나온다.</summary>
        public bool DrawsStatic { get; set; }

        /// <summary>읽는 정적 필드.</summary>
        public HashSet<string> Loads { get; } = [with(StringComparer.Ordinal)];

        /// <summary>새로 뽑은 값을 담는 정적 필드. 누가 읽어야 드러난다.</summary>
        public List<(string Field, string Reason)> Kept { get; } = [];

        /// <summary>글이 키인 ConcurrentDictionary와 Frozen*을 늘어놓는다. 견주개를 넘기지 않으면 차례가 늘 같다(GitHub의 Windows와 Ubuntu, 새 프로세스 100개).</summary>
        public string? ListsText { get; set; }

        /// <summary>글이 키인 그런 컬렉션을 견주개를 넘겨 만든다.</summary>
        public bool Compares { get; set; }

        public ulong Returns { get; set; }

        /// <summary>돌려주는 형식보다 더 아는 것: 실은 해시로 늘어서는 컬렉션이다. 받은 쪽이 늘어놓는지 본다.</summary>
        public Shape? Gives { get; set; }

        public ulong[] Into { get; } = new ulong[Origins.Params];

        public ulong IntoStatic { get; set; }

        /// <summary>무엇을 보고 예외를 던지는가.</summary>
        public ulong Throws { get; set; }
    }

    Flow FlowOf(Node method)
    {
        if (flows.TryGetValue(method, out var before)) return before;
        // 스스로를 부르면 아직 아무것도 모르는 것을 받는다.
        var flow = flows[method] = new();
        if (method.Code.Reader.GetMethodDefinition((MethodDefinitionHandle)method.Handle).RelativeVirtualAddress != 0) new Body(this, method).Follow(flow);
        return flow;
    }

    // ---- 해시가 늘 같은 것 ----

    /// <summary>값의 해시가 어느 프로세스에서나 같은 .NET의 구조체(새 프로세스 100개에서 확인). 적지 않은 것은 다르다고 본다.</summary>
    static readonly HashSet<string> SteadyHashes =
    [
        "Boolean", "Char", "SByte", "Byte", "Int16", "UInt16", "Int32", "UInt32", "Int64", "UInt64", "Single", "Double", "IntPtr", "UIntPtr",
        "System.Boolean", "System.Char", "System.SByte", "System.Byte", "System.Int16", "System.UInt16", "System.Int32", "System.UInt32", "System.Int64", "System.UInt64", "System.Single", "System.Double", "System.IntPtr", "System.UIntPtr",
        "System.Decimal", "System.Guid", "System.DateTime", "System.DateTimeOffset", "System.DateOnly", "System.TimeOnly", "System.TimeSpan", "System.Half", "System.Text.Rune", "System.DayOfWeek",
    ];

    readonly Dictionary<Node, bool> steadyHash = [];

    bool HasSteadyHash(Shape type) => SteadyHashes.Contains(type.Name) || (type is { Name: "System.Nullable`1", Args: [var inner] } && HasSteadyHash(inner)) || (type.Home is { } home && HasSteadyHash(home, type.Args));

    /// <summary>사용자의 형식: 열거형이거나, 제 GetHashCode가 늘 같은 해시만 부른다. 물려받을 수 있는 클래스는 실제로 무엇이 올지 모른다.</summary>
    bool HasSteadyHash(Node type, System.Collections.Immutable.ImmutableArray<Shape> given)
    {
        // 제네릭 형식의 답은 인자마다 다르다. 보지 않는다.
        if (given.Length > 0) return false;
        if (steadyHash.TryGetValue(type, out var known)) return known;
        steadyHash[type] = false;
        var definition = Definition(type);
        if (IsOfFramework(type.Code, definition.BaseType, "System", "Enum")) return steadyHash[type] = true;
        if ((definition.Attributes & System.Reflection.TypeAttributes.Sealed) == 0) return false;
        return Methods(type, "GetHashCode").FirstOrDefault(one => type.Code.Reader.GetMethodDefinition((MethodDefinitionHandle)one.Handle).GetParameters().Count == 0) is { Code: not null } own && (steadyHash[type] = new Body(this, own).IsSteady([]));
    }

    // ---- 해시의 차례로 늘어서는 컬렉션 ----

    enum Listing
    {
        Steady,

        /// <summary>글이 키이고, 견주개를 넘기지 않으면 늘 같다.</summary>
        Text,
        ByHash,
    }

    /// <summary>늘어놓는 차례가 늘 같은(넣은 차례나 정렬한 차례) .NET의 컬렉션과, 컬렉션이 아닌 것.</summary>
    static readonly Dictionary<string, string[]> Ordered = new(StringComparer.Ordinal)
    {
        ["System.Collections"] = ["ArrayList", "BitArray", "CaseInsensitiveComparer", "CollectionBase", "Comparer", "DictionaryEntry", "Queue", "ReadOnlyCollectionBase", "SortedList", "Stack", "StructuralComparisons", "I*"],
        ["System.Collections.Generic"] = ["CollectionExtensions", "Comparer`1", "Dictionary`2", "EqualityComparer`1", "HashSet`1", "KeyNotFoundException", "KeyValuePair", "KeyValuePair`2", "LinkedList`1", "LinkedListNode`1", "List`1", "OrderedDictionary`2", "PriorityQueue`2", "Queue`1", "ReferenceEqualityComparer",
            "SortedDictionary`2", "SortedList`2", "SortedSet`1", "Stack`1", "I*"],
        ["System.Collections.ObjectModel"] = ["*"],
        ["System.Collections.Specialized"] = ["BitVector32", "ListDictionary", "NameObjectCollectionBase", "NameValueCollection", "OrderedDictionary", "StringCollection", "StringEnumerator", "NotifyCollectionChanged*", "I*"],
        // ConcurrentBag은 스레드마다 목록을 두지만, 일을 나눠 띄우는 property는 시간을 보는 것이라 어차피 고르지 않는다.
        ["System.Collections.Concurrent"] = ["ConcurrentQueue`1", "ConcurrentStack`1", "ConcurrentBag`1", "BlockingCollection`1", "Partitioner*", "OrderablePartitioner*", "EnumerablePartitionerOptions", "I*"],
        ["System.Collections.Immutable"] = ["ImmutableArray*", "ImmutableList*", "ImmutableQueue*", "ImmutableStack*", "ImmutableSorted*", "ImmutableInterlocked", "I*"],
    };

    readonly Dictionary<Node, bool> inheritsTable = [];

    /// <summary>해시로 늘어서는 컬렉션에서 나와 그 차례를 그대로 가진 것(키의 모음, LINQ가 이어 준 것, 목록). 안에 그 컬렉션을 둔다.</summary>
    const string InOrder = "~";

    static Shape TableIn(Shape type) => type is { Name: InOrder, Args: [var table] } ? table : type;

    Listing ListingOf(Shape type)
    {
        type = TableIn(type);
        if (type.Home is { } home) return InheritsTable(home) ? Listing.ByHash : Listing.Steady;
        var name = type.Name;
        if (name == "System.Runtime.CompilerServices.ConditionalWeakTable`2") return Listing.ByHash;
        if (!name.StartsWith("System.Collections", StringComparison.Ordinal)) return Listing.Steady;
        // 안에 든 형식 가운데 Builder만 컬렉션이다. 나머지(열거자, 키의 모음)는 바깥의 것에서 얻는 자리에서 센다.
        if (name.IndexOf('+') is > 0 and var inner)
        {
            if (!name.EndsWith("+Builder", StringComparison.Ordinal)) return Listing.Steady;
            name = name[..inner];
        }

        var dot = name.LastIndexOf('.');
        if (Ordered.TryGetValue(name[..dot], out var known) && known.Any(one => Fits(name.AsSpan(dot + 1), one))) return Listing.Steady;
        if (type.Args is not [var key, ..]) return Listing.ByHash;
        if (HasSteadyHash(key)) return Listing.Steady;
        return key.Name == "String" && name[(dot + 1)..] is "ConcurrentDictionary`2" or "FrozenDictionary`2" or "FrozenSet`1" ? Listing.Text : Listing.ByHash;
    }

    /// <summary>끝의 *은 나머지가 무엇이든 맞고, I*은 인터페이스다.</summary>
    static bool Fits(ReadOnlySpan<char> name, string one) => one == "I*" ? name is ['I', >= 'A' and <= 'Z', ..] : one[^1] == '*' ? name.StartsWith(one.AsSpan(..^1)) : name.SequenceEqual(one);

    /// <summary>해시로 늘어서는 .NET의 컬렉션을 물려받은 사용자의 형식인가.</summary>
    bool InheritsTable(Node type)
    {
        if (inheritsTable.TryGetValue(type, out var known)) return known;
        inheritsTable[type] = false;
        var above = Definition(type).BaseType;
        if (above.IsNil) return false;
        return inheritsTable[type] = new Shapes(this, type.Code) is var shapes && (above.Kind switch
        {
            HandleKind.TypeDefinition => shapes.GetTypeFromDefinition(type.Code.Reader, (TypeDefinitionHandle)above, 0),
            HandleKind.TypeReference => shapes.GetTypeFromReference(type.Code.Reader, (TypeReferenceHandle)above, 0),
            _ => shapes.GetTypeFromSpecification(type.Code.Reader, new([], []), (TypeSpecificationHandle)above, 0),
        }) is var shape && ListingOf(shape) != Listing.Steady;
    }

    /// <summary>해시로 늘어서는 컬렉션의 멤버 가운데 차례를 드러내지 않는 것: 만들고, 넣고, 찾고, 모음으로 견준다. 적지 않은 것은 드러낸다고 본다.</summary>
    static readonly HashSet<string> Finds =
    [
        ".ctor", "Add", "TryAdd", "Contains", "ContainsKey", "TryGetValue", "TryGetKey", "ContainsValue", "TryGetAlternateLookup", "GetAlternateLookup", "get_Item", "set_Item", "Remove", "TryRemove", "Clear", "get_Count", "get_IsEmpty",
        "GetOrAdd", "AddOrUpdate", "TryUpdate", "GetValue", "GetOrCreateValue", "SetItem", "GetValueRefOrNullRef", "Create", "CreateBuilder", "CreateRange", "ToBuilder", "ToImmutable", "GetValueOrDefault", "get_Empty", "WithComparer", "WithComparers",
        "AddRange", "RemoveRange", "SetItems", "Union", "Except", "Intersect", "SymmetricExcept", "UnionWith", "ExceptWith", "IntersectWith", "SymmetricExceptWith",
        "SetEquals", "IsSubsetOf", "IsSupersetOf", "IsProperSubsetOf", "IsProperSupersetOf", "Overlaps", "Equals", "GetType", "Synchronized",
        "get_Comparer", "get_KeyComparer", "set_KeyComparer", "get_ValueComparer", "set_ValueComparer", "get_EqualityComparer", "get_IsReadOnly", "get_IsFixedSize", "get_IsSynchronized", "get_SyncRoot",
        "OnClear", "OnClearComplete", "OnGet", "OnInsert", "OnInsertComplete", "OnRemove", "OnRemoveComplete", "OnSet", "OnSetComplete", "OnValidate",
    ];

    /// <summary>늘어놓아도 답이 차례에 달리지 않는 LINQ.</summary>
    static readonly HashSet<string> Counts = ["Count", "LongCount", "Any", "All", "Contains", "Min", "Max", "Sum", "Order", "OrderDescending", "TryGetNonEnumeratedCount"];

    /// <summary>받은 차례를 그대로 이어 주는 LINQ. 끝에 무엇을 하는지를 본다.</summary>
    static readonly HashSet<string> Passes = ["Where", "Select", "SelectMany", "OfType", "Cast", "AsEnumerable", "Distinct", "ToList", "ToArray"];

    /// <summary>그렇게 이어진 것에 물어도 차례가 드러나지 않는 멤버.</summary>
    static readonly HashSet<string> Sizes = ["get_Count", "Contains", "ContainsKey", "get_IsReadOnly", "Equals", "GetType"];

    /// <summary>차례를 보지 않는 단언.</summary>
    static readonly HashSet<string> OrderFree =
    [
        "Contains", "DoesNotContain", "Empty", "NotEmpty", "IsEmpty", "IsNotEmpty", "HasCount", "IsNull", "IsNotNull", "Null", "NotNull", "AreEquivalent", "AreNotEquivalent", "Equivalent", "EquivalentTo", "IsEquivalentTo", "IsNotEquivalentTo",
        "Subset", "Superset", "ProperSubset", "ProperSuperset", "IsSubsetOf", "IsNotSubsetOf", "SubsetOf", "SupersetOf", "Same", "NotSame", "AreSame", "AreNotSame", "IsInstanceOfType", "IsType", "IsAssignableFrom", "Count", "AllItemsAreUnique", "AllItemsAreNotNull",
    ];

    /// <summary>객체의 주소나, 주소에서 나온 수를 주는 .NET의 멤버.</summary>
    static bool GivesAddress(Callee called) => (called.Parent.Name, called.Name) switch
    {
        ("System.RuntimeTypeHandle", "get_Value" or "ToIntPtr") or ("System.Runtime.CompilerServices.Unsafe", "ByteOffset") => true,
        ("System.Runtime.InteropServices.GCHandle", "ToIntPtr" or "AddrOfPinnedObject" or "op_Explicit") => called.Gives.Name is "IntPtr",
        ("IntPtr" or "UIntPtr" or "System.IntPtr" or "System.UIntPtr", ".ctor" or "op_Explicit") => called.Takes is [{ Name: "*" }],
        _ => false,
    };
}
