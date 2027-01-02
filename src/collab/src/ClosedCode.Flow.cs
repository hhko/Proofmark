using System.Collections.Immutable;
using System.Numerics;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;

namespace Proofmark.Cli;

/// <summary>본문의 명령을 차례로 보며 값이 어디서 왔는지 따라간다(<see cref="SettledIn"/>).</summary>
internal sealed partial class ClosedCode
{
    /// <summary>
    /// 값이 온 곳. 비트마다 하나이고 여럿일 수 있다. 새로 뽑은 값, 정적 필드에 사는 물건, 뽑는 물건(Random), 인자, 인자에서 뽑은 값, 이 본문이 만든 물건.
    /// 인자와 만든 물건이 비트보다 많으면 마지막 것을 함께 쓴다. 그러면 더 많이 드러난다고 볼 뿐이다.
    /// </summary>
    static class Origins
    {
        public const int Params = 13, Sites = 34;

        public const ulong Fresh = 1, Static = 2, Source = 4;

        const int FirstSite = 3 + 2 * Params;

        public const ulong AllParams = ((1UL << Params) - 1) << 3, AllDrawn = AllParams << Params, AllSites = ((1UL << Sites) - 1) << FirstSite;

        /// <summary>부르는 쪽에도 뜻이 있는 것.</summary>
        public const ulong Outside = Fresh | Static | Source | AllParams | AllDrawn;

        public static ulong Param(int index) => 1UL << (3 + Math.Min(index, Params - 1));

        public static ulong Site(int index) => 1UL << (FirstSite + Math.Min(index, Sites - 1));

        public static IEnumerable<int> ParamsIn(ulong mask) => Bits(mask & AllParams, 3);

        public static IEnumerable<int> DrawnIn(ulong mask) => Bits(mask & AllDrawn, 3 + Params);

        public static IEnumerable<int> SitesIn(ulong mask) => Bits(mask & AllSites, FirstSite);

        static IEnumerable<int> Bits(ulong mask, int first)
        {
            for (; mask != 0; mask &= mask - 1) yield return BitOperations.TrailingZeroCount(mask) - first;
        }
    }

    /// <summary>스택에 있는 값. Function은 대리자가 부를 메서드, Local은 그 지역 변수의 주소라는 뜻(없으면 -1), Maker는 그것을 준 멤버의 이름이다.</summary>
    readonly record struct Value(Shape? Type, ulong From, Node? Function = null, int Local = -1, string? Maker = null)
    {
        public Value() : this(null, 0)
        {
        }
    }

    /// <summary>부르는 멤버와, 우리가 보는 코드면 그 본문들. Kinds는 .NET의 멤버가 시간이거나 부를 때마다 달라지는가다.</summary>
    sealed record Invoked(Callee Callee, bool IsInstance, List<Node> Targets, PropertyReach Kinds, bool IsOurs);

    readonly Dictionary<(Code, int), Invoked?> invoked = [];
    readonly Dictionary<Code, ILookup<string, Node>> virtuals = [];

    /// <summary>가상 메서드를 부르면 돌 수 있는 것: 이름과 인자의 수가 같은 것. 너무 많으면 모르는 것으로 둔다.</summary>
    List<Node> Implementations(string name, int parameters)
    {
        const int Most = 16;
        List<Node> found = [];
        foreach (var code in Codes)
        {
            if (!virtuals.TryGetValue(code, out var all)) virtuals[code] = all = OverridableOf(code).ToLookup(static one => one.Name, one => new Node(code, MetadataTokens.MethodDefinitionHandle(one.Row)), StringComparer.Ordinal);
            found.AddRange(all[name].Where(one => one.Code.Reader.GetMethodDefinition((MethodDefinitionHandle)one.Handle) is var method && method.RelativeVirtualAddress != 0 && code.Reader.GetBlobReader(method.Signature) is var blob && CountOf(blob) == parameters));
            if (found.Count > Most) return [];
        }

        return found;

        static int CountOf(BlobReader signature)
        {
            if (signature.ReadSignatureHeader().IsGeneric) signature.ReadCompressedInteger();
            return signature.ReadCompressedInteger();
        }
    }

    sealed partial class Body
    {
        readonly Dictionary<int, List<Value>> waiting = [];
        readonly List<(int From, int To, ulong Mask)> regions = [];
        readonly Dictionary<int, int> made = [];
        readonly ulong[] contents = new ulong[Origins.Sites];
        readonly List<(string Field, string Name, ulong Mask)> stored = [];
        ImmutableArray<ExceptionRegion> handlers = [];
        Value[] held = [];
        List<Value> stack = [];
        Flow flow = null!;
        int now;

        bool IsInstance => own.Header.IsInstance;

        // ---- 해시 ----

        /// <summary>GetHashCode의 본문이 어느 프로세스에서나 같은 값을 내는가: 늘 같은 해시만 묻고, 모르는 것을 부르지 않는다.</summary>
        public bool IsSteady(HashSet<Node> met)
        {
            for (var at = 0; at < steps.Count; at++)
            {
                // 바뀔 수 있는 정적 필드. 주소도 그렇다.
                if (steps[at].Operation is 0x7E or 0x7F && MetadataTokens.EntityHandle(steps[at].Value) is { Kind: HandleKind.FieldDefinition } field && (reader.GetFieldDefinition((FieldDefinitionHandle)field).Attributes & FieldAttributes.InitOnly) == 0) return false;
                if (steps[at].Operation == 0x29) return false;
                if (InvokedAt(at) is not { } called) continue;
                if (called.Callee.Name == "GetHashCode" && !called.IsOurs)
                {
                    if (!all.HasSteadyHash(Asked(at, called.Callee))) return false;
                }
                else if (called.Callee.Parent.Name == "System.HashCode" || called.Kinds != PropertyReach.None || GivesAddress(called.Callee)) return false;
                else if (called.IsOurs)
                {
                    if (steps[at].Operation == 0x6F && called.Targets.Any(static one => (one.Code.Reader.GetMethodDefinition((MethodDefinitionHandle)one.Handle).Attributes & (MethodAttributes.Virtual | MethodAttributes.Final)) == MethodAttributes.Virtual)) return false;
                    foreach (var target in called.Targets) if (met.Add(target) && !new Body(all, target).IsSteady(met)) return false;
                }
            }

            return true;
        }

        /// <summary>해시를 묻는 것의 형식: constrained가 적은 것, 견주개의 형식 인자, 아니면 그 멤버의 형식.</summary>
        Shape Asked(int at, Callee called)
        {
            if (at > 0 && steps[at - 1].Operation == 0xFE16 && TypeOf(MetadataTokens.EntityHandle(steps[at - 1].Value)) is { } constrained) return constrained;
            return called.Takes is [_] && called.Parent.Args is [var compared] ? compared : called.Parent;
        }

        Invoked? InvokedAt(int at)
        {
            if (steps[at].Operation is not (0x28 or 0x6F or 0x73 or 0xFE06 or 0xFE07)) return null;
            var token = steps[at].Value;
            return all.invoked.TryGetValue((code, token), out var known) ? known : all.invoked[(code, token)] = Look();

            Invoked? Look()
            {
                if (CalleeAt(at) is not { } callee) return null;
                var member = MetadataTokens.EntityHandle(token);
                if (member.Kind == HandleKind.MethodSpecification) member = reader.GetMethodSpecification((MethodSpecificationHandle)member).Method;
                if (member.Kind == HandleKind.MethodDefinition) return new(callee, (reader.GetMethodDefinition((MethodDefinitionHandle)member).Attributes & MethodAttributes.Static) == 0, [new(code, member)], PropertyReach.None, true);
                var named = reader.GetMemberReference((MemberReferenceHandle)member);
                var isInstance = reader.GetBlobReader(named.Signature).ReadSignatureHeader().IsInstance;
                if (ParentOf(reader, named) is not { } parent) return new(callee, isInstance, [], PropertyReach.None, false);
                if (all.NodeOf(code, parent) is { } type)
                {
                    List<Node> targets = [];
                    _ = all.Own(code, MetadataTokens.GetToken(member), type, targets);
                    return new(callee, isInstance, [.. targets.Where(one => one.Code.Reader.GetMethodDefinition((MethodDefinitionHandle)one.Handle).GetParameters().Count <= callee.Takes.Length)], PropertyReach.None, true);
                }

                return new(callee, isInstance, [], parent.Kind == HandleKind.TypeReference ? Closed.Varies(reader, named, (TypeReferenceHandle)parent) : PropertyReach.None, false);
            }
        }

        // ---- 따라가기 ----

        /// <summary>본문을 두 번 지난다. 뒤에서 담은 것을 앞에서 읽는 것(고리)은 둘째에 보인다.</summary>
        public void Follow(Flow into)
        {
            flow = into;
            held = [.. locals.Select(static type => new Value(type, 0))];
            handlers = code.Pe.GetMethodBody(reader.GetMethodDefinition(handle).RelativeVirtualAddress).ExceptionRegions;
            for (var pass = 0; pass < 2; pass++)
            {
                waiting.Clear();
                stored.Clear();
                foreach (var region in handlers)
                {
                    if (region.Kind is ExceptionRegionKind.Catch or ExceptionRegionKind.Filter) waiting[region.HandlerOffset] = [new()];
                    if (region.Kind == ExceptionRegionKind.Filter) waiting[region.FilterOffset] = [new()];
                }

                stack = [];
                var isLive = true;
                for (now = 0; now < steps.Count; now++)
                {
                    if (waiting.TryGetValue(steps[now].At, out var arrived)) stack = isLive && stack.Count == arrived.Count ? [.. stack.Zip(arrived, Merge)] : [.. arrived];
                    else if (!isLive) stack = [];
                    isLive = Step();
                }
            }

            foreach (var (field, name, mask) in stored)
            {
                var whole = Whole(mask);
                if ((whole & Origins.Fresh) != 0) flow.Kept.Add((field, $"{name} keeps a value that {Place} makes anew in each process, such as a random number, a new GUID, or the time"));
                flow.IntoStatic |= whole & (Origins.AllParams | Origins.AllDrawn);
            }
        }

        Value Merge(Value one, Value other) => new(one.Type is { } type && all.ListingOf(type) != Listing.Steady ? type : other.Type ?? one.Type, one.From | other.From, one.Function ?? other.Function, one.Local >= 0 ? one.Local : other.Local, one.Maker ?? other.Maker);

        Value Pop()
        {
            if (stack.Count == 0) return new();
            var top = stack[^1];
            stack.RemoveAt(stack.Count - 1);
            return top;
        }

        void Push(Shape? type, ulong from = 0) => stack.Add(new(type, from));

        /// <summary>만든 물건에 담긴 것까지 모두.</summary>
        ulong Whole(ulong mask)
        {
            for (var met = 0UL; (mask & Origins.AllSites & ~met) is not 0 and var left;)
            {
                met |= left;
                foreach (var site in Origins.SitesIn(left)) mask |= contents[site];
            }

            return mask & Origins.Outside;
        }

        ulong Make(ulong content)
        {
            if (!made.TryGetValue(now, out var site)) made[now] = site = made.Count;
            contents[Math.Min(site, Origins.Sites - 1)] |= content;
            return Origins.Site(site);
        }

        /// <summary>지금의 명령이 도는지가 무엇에 달렸는가: 새로 뽑은 값을 보고 상수를 고르면 그 상수도 뽑은 것이다.</summary>
        ulong Control()
        {
            var mask = 0UL;
            foreach (var (from, to, one) in regions) if (steps[now].At >= from && steps[now].At < to) mask |= one;
            return mask;
        }

        void Branch(ulong mask, int to)
        {
            mask = Whole(mask) & (Origins.Fresh | Origins.AllDrawn);
            if (mask == 0) return;
            var here = steps[now].At;
            // 예외를 던지는지가 그 값에 달렸을 수 있다. 그러면 try의 나머지와 그것을 받는 곳이 도는지도 그렇다.
            MayThrow(mask);
            if (to <= here)
            {
                Add(to, here + 1);
                return;
            }

            var before = index[to] - 1;
            // 갈래의 끝이 다른 갈래를 건너뛰면 거기까지, 돌아가면 나머지 모두가 그 값에 달렸다.
            if (before > now && steps[before].To > to) to = steps[before].To;
            else if (before > now && steps[before].Operation == 0x2A) to = int.MaxValue;
            Add(here, to);

            void Add(int from, int end) => Depend(from, end, mask);
        }

        void Depend(int from, int end, ulong mask)
        {
            if (!regions.Contains((from, end, mask))) regions.Add((from, end, mask));
        }

        void MayThrow(ulong mask)
        {
            var here = steps[now].At;
            foreach (var region in handlers) if (region.Kind is ExceptionRegionKind.Catch or ExceptionRegionKind.Filter && here >= region.TryOffset && here < region.TryOffset + region.TryLength) Depend(here, region.HandlerOffset + region.HandlerLength, mask);
        }

        void Wait(int to)
        {
            if (to <= steps[now].At) return;
            waiting[to] = waiting.TryGetValue(to, out var before) && before.Count == stack.Count ? [.. before.Zip(stack, Merge)] : [.. stack];
        }

        /// <summary>물건에 값을 담는다.</summary>
        void Store(Value target, ulong value)
        {
            value |= Control();
            if (target.Local >= 0) held[target.Local] = held[target.Local] with { From = held[target.Local].From | value };
            foreach (var site in Origins.SitesIn(target.From)) contents[site] |= value;
            var whole = Whole(value);
            foreach (var param in Origins.ParamsIn(target.From)) flow.Into[param] |= whole;
            if ((target.From & Origins.Static) == 0) return;
            if ((whole & Origins.Fresh) != 0) Say($"{Place} keeps a value that is made anew in each process, such as a random number, a new GUID, or the time, in something that a static field holds");
            flow.IntoStatic |= whole & (Origins.AllParams | Origins.AllDrawn);
        }

        void Say(string reason) => flow.Reason ??= reason;

        /// <summary>값이 다른 형식의 자리로 간다. 해시로 늘어서는 컬렉션을 늘어놓을 수 있는 형식으로 건네거나, 포인터를 수로 적으면 드러난다.</summary>
        void Pass(Value value, Shape? to)
        {
            if (value.Type is not { } type || to is null) return;
            if (type.Name == "*" && to.Name is "IntPtr" or "UIntPtr" or "Int64" or "UInt64") Say($"it reads an address as a number in {Place}");
            if (to.Name == type.Name || to.Name == "&") return;
            List(type);
        }

        void List(Shape type)
        {
            switch (all.ListingOf(type))
            {
                case Listing.ByHash:
                    Say(Listed());
                    break;
                case Listing.Text:
                    flow.ListsText ??= Listed();
                    break;
            }

            string Listed() => ClosedCode.Listed(Place, type);
        }

        /// <summary>명령 하나. 다음 명령으로 이어지면 참이다.</summary>
        bool Step()
        {
            var (_, operation, value, to) = steps[now];
            if (Local(now) is var (slot, isLoad))
            {
                // ldloca.s, ldloca
                if (isLoad) stack.Add(operation is 0x12 or 0xFE0D ? held[slot] with { Type = new("&", [locals[slot]]), Local = slot } : held[slot]);
                else
                {
                    var one = Pop();
                    var type = one.Type is { } given && all.ListingOf(given) != Listing.Steady ? given : held[slot].Type;
                    if (one.Type?.Name == "*") Pass(one, locals[slot]);
                    held[slot] = new(type, held[slot].From | one.From | Control(), held[slot].Function ?? one.Function, -1, one.Maker ?? held[slot].Maker);
                }

                return true;
            }

            switch (operation)
            {
                // 하는 일이 없는 것과 앞붙이
                case 0x00 or 0x01 or 0xFE12 or 0xFE13 or 0xFE14 or 0xFE16 or 0xFE19 or 0xFE1E:
                    return true;
                case >= 0x02 and <= 0x05:
                    Argument(operation - 0x02, isAddress: false);
                    return true;
                case 0x0E or 0xFE09:
                    Argument(value, isAddress: false);
                    return true;
                case 0x0F or 0xFE0A:
                    Argument(value, isAddress: true);
                    return true;
                case 0x10 or 0xFE0B or 0x26 or 0xFE11:
                    Pop();
                    return true;
                case 0x14:
                    Push(null, Control());
                    return true;
                case >= 0x15 and <= 0x23 or 0x72 or 0xD0 or 0xFE00 or 0xFE1C:
                    Push(new(operation == 0x72 ? "String" : "Int32", []), Control());
                    return true;
                case 0x25:
                    stack.Add(stack.Count > 0 ? stack[^1] : new());
                    return true;
                case 0x7A:
                    flow.Throws |= Whole(Control());
                    return false;
                case 0x27 or 0xFE1A or 0xDC:
                    return false;
                case 0x28 or 0x6F or 0x73:
                    Call();
                    return true;
                case 0x29:
                    // 고른 코드에는 없다.
                    return false;
                case 0x2A:
                    if (own.ReturnType.Name != "Void")
                    {
                        var given = Pop();
                        if (given.Type is { } type && type.Name != own.ReturnType.Name && all.ListingOf(type) != Listing.Steady) flow.Gives ??= type;
                        else Pass(given, own.ReturnType);
                        flow.Returns |= Whole(given.From | Control());
                    }

                    return false;
                case 0x2B or 0x38:
                    Wait(After(now) + Offset(operation, value));
                    return false;
                case 0xDD or 0xDE:
                    stack = [];
                    Wait(After(now) + Offset(operation, value));
                    return false;
                case 0x2C or 0x2D or 0x39 or 0x3A:
                    Jump(Pop().From, After(now) + Offset(operation, value));
                    return true;
                case >= 0x2E and <= 0x37 or >= 0x3B and <= 0x44:
                    Jump(Pop().From | Pop().From, After(now) + Offset(operation, value));
                    return true;
                case 0x45:
                    var chosen = Pop().From;
                    foreach (var target in Cases()) Jump(chosen, target);
                    return true;
                case >= 0x46 and <= 0x50 or 0x71:
                    var read = Pop();
                    stack.Add(read.Local >= 0 ? held[read.Local] : read with { Type = read.Type is { Name: "&", Args: [var inner] } ? inner : null, Maker = null });
                    return true;
                case >= 0x51 and <= 0x57 or 0xDF or 0x81 or 0x70:
                    var written = Pop();
                    var place = Pop();
                    Pass(written, place.Type is { Name: "&", Args: [var at] } ? at : null);
                    Store(place, written.From);
                    return true;
                case >= 0x58 and <= 0x64 or >= 0xD6 and <= 0xDB or >= 0xFE01 and <= 0xFE05:
                    var (right, left) = (Pop(), Pop());
                    // 포인터에 수를 더한 것은 포인터다.
                    Push(operation is 0x58 or 0x59 && left.Type?.Name == "*" && right.Type?.Name != "*" ? left.Type : new("Int32", []), Copied(left.From | right.From));
                    return true;
                case 0xD3 or 0xE0 when stack.Count > 0 && stack[^1].Type?.Name is "&" or "*":
                    stack.Add(new(new("*", []), Pop().From));
                    return true;
                case 0x65 or 0x66 or >= 0x67 and <= 0x6E or 0x76 or >= 0x82 and <= 0x8B or >= 0xB3 and <= 0xBA or 0xC3 or >= 0xD1 and <= 0xD5 or 0xE0 or 0x8E:
                    var number = Pop();
                    if (number.Type?.Name == "*") Say($"it reads an address as a number in {Place}");
                    Push(new("Int32", []), Copied(number.From));
                    return true;
                case 0x74 or 0x75 or 0xA5:
                    var cast = Pop();
                    var target2 = TypeOf(MetadataTokens.EntityHandle(value));
                    Pass(cast, target2);
                    stack.Add(cast with { Type = target2 ?? cast.Type });
                    return true;
                case 0x79 or 0x8C or 0xC2 or 0xC6 or 0xFE1D:
                    return true;
                case 0x7B or 0x7C:
                    var holder = Pop();
                    Push(operation == 0x7C ? new("&", FieldOf(value) is { } inside ? [inside] : []) : FieldOf(value), holder.From | (holder.Local >= 0 ? held[holder.Local].From : 0));
                    return true;
                case 0x7D:
                    var kept = Pop();
                    var owner = Pop();
                    Pass(kept, FieldOf(value));
                    Store(owner, kept.From);
                    return true;
                case 0x7E or 0x7F:
                    LoadStatic(value, operation == 0x7F);
                    return true;
                case 0x80:
                    StoreStatic(value, Pop());
                    return true;
                case 0x8D:
                    Pop();
                    Push(TypeOf(MetadataTokens.EntityHandle(value)) is { } element ? new("[]", [element]) : null, Make(0));
                    return true;
                case 0x8F or >= 0x90 and <= 0x9A or 0xA3:
                    Pop();
                    var array = Pop();
                    if (array.Type is { Name: InOrder } listed) List(listed);
                    var item = array.Type is { Name: "[]", Args: [var of] } ? of : null;
                    Push(operation == 0x8F ? new("&", item is null ? [] : [item]) : item, item is { } known ? Copied(array.From, known) : array.From);
                    return true;
                case >= 0x9B and <= 0xA2 or 0xA4:
                    var put = Pop();
                    Pop();
                    var row = Pop();
                    Pass(put, row.Type is { Name: "[]", Args: [var wanted] } ? wanted : null);
                    Store(row, put.From);
                    return true;
                case 0xFE06 or 0xFE07:
                    if (operation == 0xFE07) Pop();
                    stack.Add(new(new("*()", []), 0, InvokedAt(now) is { IsOurs: true, Targets: [var target3, ..] } ? target3 : null));
                    return true;
                case 0xFE0F:
                    Pop();
                    Push(new("*", []), Make(0));
                    return true;
                case 0xFE15:
                    Pop();
                    return true;
                case 0xFE17 or 0xFE18:
                    Pop();
                    var source = Pop();
                    Store(Pop(), source.From);
                    return true;
                default:
                    return true;
            }

            void Jump(ulong mask, int target)
            {
                Wait(target);
                Branch(mask, target);
            }
        }

        static int Offset(int operation, int value) => operation is >= 0x2B and <= 0x37 or 0xDE ? (sbyte)value : value;

        int After(int at) => at + 1 < steps.Count ? steps[at + 1].At : int.MaxValue / 2;

        /// <summary>switch가 뛰는 자리들.</summary>
        IEnumerable<int> Cases()
        {
            var il = code.Pe.GetMethodBody(reader.GetMethodDefinition(handle).RelativeVirtualAddress).GetILBytes()!;
            var (first, after) = (steps[now].At + 1, After(now));
            for (var one = BitConverter.ToInt32(il, first); one > 0; one--) yield return after + BitConverter.ToInt32(il, first + 4 * one);
        }

        void Argument(int at, bool isAddress)
        {
            var type = IsInstance && at == 0 ? shapes.GetTypeFromDefinition(reader, reader.GetMethodDefinition(handle).GetDeclaringType(), 0) : own.ParameterTypes[at - (IsInstance ? 1 : 0)];
            stack.Add(new(isAddress ? new("&", [type]) : type, Origins.Param(at)));
        }

        /// <summary>값 자체를 옮기는 것이면 어디에 살았는지는 따라오지 않는다.</summary>
        ulong Copied(ulong mask) => Whole(mask) & ~Origins.Static;

        ulong Copied(ulong mask, Shape type) => type.IsStruct || type.Name == "String" ? Copied(mask) : mask;

        // ---- 정적 필드 ----

        /// <summary>우리가 보는 어셈블리의 정적 필드의 이름. 컴파일러가 람다를 담아 두는 것과 .NET의 것이면 null이다.</summary>
        (string Key, string Name)? StaticOf(int token)
        {
            var field = MetadataTokens.EntityHandle(token);
            Node owner;
            string name;
            if (field.Kind == HandleKind.FieldDefinition)
            {
                var definition = reader.GetFieldDefinition((FieldDefinitionHandle)field);
                (owner, name) = (new(code, definition.GetDeclaringType()), reader.GetString(definition.Name));
            }
            else
            {
                var member = reader.GetMemberReference((MemberReferenceHandle)field);
                if (ParentOf(reader, member) is not { } parent || all.NodeOf(code, parent) is not { } found) return null;
                (owner, name) = (found, reader.GetString(member.Name));
            }

            var type = SourceName(owner.Code.Reader, (TypeDefinitionHandle)owner.Handle);
            if (SharedFields.IsGenerated(owner.Code.Reader.GetString(Definition(owner).Name))) return null;
            var written = name.StartsWith('<') && name.IndexOf('>') is > 1 and var end ? name[1..end] : name;
            return ($"{owner.Code.Name}/{MetadataTokens.GetRowNumber(owner.Handle)}/{name}", $"the static {type}.{written}");
        }

        void LoadStatic(int token, bool isAddress)
        {
            var type = FieldOf(token);
            var field = StaticOf(token);
            if (field is { } known) flow.Loads.Add(known.Key);
            var from = field is not null && (isAddress || type is not ({ IsStruct: true } or { Name: "String" })) ? Origins.Static : 0;
            Push(isAddress ? new("&", type is null ? [] : [type]) : type, from);
        }

        void StoreStatic(int token, Value value)
        {
            var type = FieldOf(token);
            Pass(value, type);
            // 생성기는 사례마다 새로 부른다. 담아 둔 것은 값이 아니다.
            if (StaticOf(token) is var (key, name) && type?.Name.StartsWith("Proofmark.Gen", StringComparison.Ordinal) != true) stored.Add((key, name, value.From | Control()));
        }

        // ---- 부르기 ----

        void Call()
        {
            if (InvokedAt(now) is not { } called)
            {
                // 이름을 모르는 멤버(배열의 것). 서명만큼 꺼낸다.
                if (MetadataTokens.EntityHandle(steps[now].Value) is { Kind: HandleKind.MemberReference } unknown)
                {
                    var signature = reader.GetMemberReference((MemberReferenceHandle)unknown).DecodeMethodSignature(shapes, new([], []));
                    for (var left = signature.ParameterTypes.Length + (signature.Header.IsInstance && steps[now].Operation != 0x73 ? 1 : 0); left > 0; left--) Pop();
                    if (signature.ReturnType.Name != "Void" || steps[now].Operation == 0x73) Push(signature.ReturnType);
                }

                return;
            }

            var callee = called.Callee;
            var isNew = steps[now].Operation == 0x73;
            var given = new Value[callee.Takes.Length + (called.IsInstance ? 1 : 0)];
            for (var at = given.Length - 1; at >= (isNew ? 1 : 0); at--) given[at] = Pop();
            if (isNew) given[0] = new(callee.Gives, Make(0));
            See(called, given);
            if (isNew && IsDelegate(callee) && given is [_, var target, { Function: var function }])
            {
                if (function is { } called2 && all.FlowOf(called2) is { Gives: { } listed }) List(listed);
                // 대리자는 부르면 그 결과를 주는 물건이다. 새로 뽑는 것이면 뽑는 물건이다.
                var gives = function is { } one ? Whole(Called(one, target.From, 0)) : 0;
                stack.Add(new(callee.Gives, target.From | Make((gives & ~Origins.Fresh) | ((gives & Origins.Fresh) != 0 ? Origins.Source : 0)), function));
                return;
            }

            // 대리자의 Invoke에는 본문이 없다. 부르면 나오는 것은 대리자가 지니고 있다.
            var result = callee.Name == "Invoke" && IsDelegate(callee.Parent) ? Ask(given[0].From) | given.Skip(1).Aggregate(0UL, (mask, one) => mask | one.From | Local(one)) : called.IsOurs ? OfOurs(called, given) : OfFramework(called, given);
            if (isNew)
            {
                // 반복기는 만든 뒤에 하나씩 낸다.
                if (called.Targets is [var constructor] && MoveNextOf(constructor.Code, constructor.Code.Reader.GetMethodDefinition((MethodDefinitionHandle)constructor.Handle).GetDeclaringType()) is { } steps) Use([steps], [given[0]]);
                stack.Add(given[0]);
            }
            else if (callee.Gives.Name != "Void")
            {
                var table = called.Targets.Select(one => called.IsOurs ? all.FlowOf(one).Gives : null).FirstOrDefault(static one => one is not null);
                if (table is not null) all.taken.UnionWith(called.Targets);
                stack.Add(new(table ?? callee.Gives, result, null, -1, callee.Name));
                // 하나씩 이어 주기만 하는 것은 여전히 그 차례다.
                if (callee.Parent.Name == "System.Linq.Enumerable" && Passes.Contains(callee.Name) && given[0].Type is { } type && all.ListingOf(type) != Listing.Steady) stack[^1] = stack[^1] with { Type = new(InOrder, [TableIn(type)]) };
                else if (IsView(called, given)) stack[^1] = stack[^1] with { Type = new(InOrder, [TableIn(given[0].Type!)]) };
                else if (called.Callee.Owner == Owner.Tool && callee.Name == "That" && given is [{ Type: { } one }, ..] && all.ListingOf(one) != Listing.Steady) stack[^1] = stack[^1] with { Type = one };
            }
        }

        /// <summary>키나 값의 모음을 얻는가. 그것을 늘어놓는지는 뒤에 본다.</summary>
        bool IsView(Invoked called, Value[] given) => called is { IsInstance: true, IsOurs: false, Callee: { Name: "get_Keys" or "get_Values", Gives.Name: not "System.Collections.Immutable.ImmutableArray`1" } } && given[0].Type is { } type && type.Name is not ("&" or InOrder) && all.ListingOf(type) != Listing.Steady;

        static bool IsDelegate(Callee callee) => callee.Takes is [{ Name: "Object" }, { Name: "IntPtr" }];

        /// <summary>부르는 것 자체가 프로세스마다 하나인 값을 드러내는가.</summary>
        void See(Invoked called, Value[] given)
        {
            var callee = called.Callee;
            var parent = callee.Parent.Name;
            if (callee.Name == "GetHashCode" ? !all.HasSteadyHash(Asked(now, callee)) : parent == "System.HashCode" && callee.Name is not ".ctor") Say($"it uses {Named(now)} in {Place}");
            if (GivesAddress(callee)) Say($"it uses {Named(now)} in {Place}");
            var isTool = callee.Owner == Owner.Tool;
            var first = called.IsInstance ? 1 : 0;
            if (!called.IsOurs && TableOf(callee) is { } table && callee.Takes.Any(static type => type.Name.Contains("EqualityComparer", StringComparison.Ordinal)) && all.ListingOf(table) == Listing.Text) flow.Compares = true;
            if (called.IsInstance && given[0].Type is { } receiver && steps[now].Operation != 0x73)
            {
                var itself = receiver is { Name: "&", Args: [var inside] } ? inside : receiver;
                // 그 컬렉션의 멤버이거나, LINQ를 거쳐 온 것을 늘어놓는 멤버다. Object의 멤버는 차례를 보지 않는다.
                if (all.ListingOf(itself) != Listing.Steady && !(called.IsOurs || parent is "Object" or "System.Object" || (itself.Name == InOrder ? Sizes : Finds).Contains(callee.Name) || IsView(called, given) || (isTool && OrderFree.Contains(callee.Name)))) List(itself);
            }

            for (var at = first; at < given.Length; at++)
            {
                if (given[at].Type is not { } type) continue;
                var to = callee.Takes[at - first];
                if (type.Name == "*") Pass(given[at], to);
                else if (all.ListingOf(type) != Listing.Steady && (isTool ? !IsOrderFree(callee, given) : to.Name != type.Name && !TakesAnyOrder(callee) && !SortsAll(callee, given))) List(type);
            }
        }

        /// <summary>서로 다른 것만 든 모음을 그 자신이나 표의 키로 정렬하는가. 다른 것으로 정렬하면 같은 것끼리는 받은 차례로 남는다.</summary>
        bool SortsAll(Callee callee, Value[] given) => callee is { Parent.Name: "System.Linq.Enumerable", Name: "OrderBy" or "OrderByDescending" } && given is [{ Type.Name: not InOrder }, { Function: { } by }] && new Body(all, by).IsKey();

        /// <summary>받은 것이나 그 Key를 그대로 돌려주는 람다인가.</summary>
        bool IsKey() => steps.Where(static one => one.Operation is not (0x00 or 0x0A or 0x06 or 0x2B)).ToList() is [{ Operation: 0x02 or 0x03 or 0x0F }, .., { Operation: 0x2A }] all && (all.Count == 2 || (all.Count == 3 && Enumerable.Range(0, steps.Count).Any(at => CalleeAt(at) is { Parent.Name: "System.Collections.Generic.KeyValuePair`2", Name: "get_Key" })));

        /// <summary>단언이 차례를 보지 않는가. xUnit의 Equal은 같은 모음 둘이면 차례 없이 견준다.</summary>
        bool IsOrderFree(Callee callee, Value[] given) => OrderFree.Contains(callee.Name)
            || (callee.Name == "That" && (given.Length == 1 || given.Any(static one => one.Maker is { } maker && OrderFree.Contains(maker)) || callee.Parent.Name.StartsWith("TUnit", StringComparison.Ordinal)))
            || (callee.Name is "Equal" or "NotEqual" && given.Length >= 2 && given[0].Type is { } one && given[1].Type is { } two && one.Name == two.Name && all.ListingOf(one) != Listing.Steady);

        /// <summary>늘어놓을 수 있는 형식으로 받아도 답이 차례에 달리지 않는 .NET의 멤버인가.</summary>
        static bool TakesAnyOrder(Callee callee) => callee.Parent.Name switch
        {
            "System.Linq.Enumerable" => Passes.Contains(callee.Name) || (Counts.Contains(callee.Name) && callee.Gives.Name is not ("Single" or "Double")),
            "Object" or "System.Object" or "System.ArgumentNullException" or "System.GC" or "System.Threading.Monitor" or "System.Threading.Interlocked" or "System.Threading.Volatile" => true,
            "System.Collections.Immutable.ImmutableDictionary" or "System.Collections.Immutable.ImmutableHashSet" or "System.Collections.Immutable.ImmutableSortedDictionary" or "System.Collections.Immutable.ImmutableSortedSet" or "System.Collections.Immutable.ImmutableInterlocked" => true,
            "System.Collections.Frozen.FrozenDictionary" or "System.Collections.Frozen.FrozenSet" => true,
            "System.Collections.Generic.SortedSet`1" or "System.Collections.Generic.SortedDictionary`2" => callee.Name == ".ctor",
            _ => callee.Parent.Name.StartsWith("System.Collections.", StringComparison.Ordinal) && Finds.Contains(callee.Name) && callee.Name is "SetEquals" or "IsSubsetOf" or "IsSupersetOf" or "IsProperSubsetOf" or "IsProperSupersetOf" or "Overlaps" or "ExceptWith" or "IntersectWith"
                || (callee.Parent.Name.StartsWith("System.Collections.Immutable.Immutable", StringComparison.Ordinal) && Finds.Contains(callee.Name)),
        };

        /// <summary>이 부름이 만드는 컬렉션.</summary>
        static Shape? TableOf(Callee callee) => callee.Name == ".ctor" || callee.Gives.Name.StartsWith("System.Collections.Frozen.", StringComparison.Ordinal) ? callee.Gives : null;

        /// <summary>제 상태를 바꾸지 않는다고 아는 .NET의 멤버의 이름. 적지 않은 것은 받은 것을 담는다고 본다.</summary>
        static bool IsPure(string name) => name.StartsWith("get_", StringComparison.Ordinal) || name.StartsWith("op_", StringComparison.Ordinal) || name.StartsWith("Contains", StringComparison.Ordinal) || name.StartsWith("TryGet", StringComparison.Ordinal) || name.StartsWith("IndexOf", StringComparison.Ordinal)
            || name.StartsWith("LastIndexOf", StringComparison.Ordinal) || name.StartsWith("Find", StringComparison.Ordinal) || name.StartsWith("To", StringComparison.Ordinal) || name is "Equals" or "CompareTo" or "Compare" or "GetHashCode" or "GetType" or "GetValueOrDefault" or "BinarySearch" or "GetEnumerator" or "MoveNext"
                or "Peek" or "Exists" or "TrueForAll" or "ForEach" or "CopyTo" or "GetValue" or "SetEquals" or "IsSubsetOf" or "IsSupersetOf" or "Overlaps" or "StartsWith" or "EndsWith" or "Substring" or "Split" or "Replace" or "IsMatch" or "Match" or "Matches" or "Slice" or "AsSpan" or "GetBytes" or "GetString" or "GetByteCount"
                or "ComputeHash" or "IsInstanceOfType" or "ConvertAll" or "GetRange";

        ulong OfFramework(Invoked called, Value[] given)
        {
            var (callee, kinds) = (called.Callee, called.Kinds);
            var draws = (kinds & (PropertyReach.Varies | PropertyReach.Timed)) != 0;
            var parent = callee.Parent.Name;
            var isNew = callee.Name == ".ctor";
            var first = called.IsInstance ? 1 : 0;
            var others = 0UL;
            for (var at = first; at < given.Length; at++) others |= given[at].From | (given[at].Local >= 0 ? held[given[at].Local].From : 0);
            // 넘긴 대리자는 거기서 부른다고 본다. 만들어 담기만 하는 것도 Lazy처럼 부른 결과를 담을 수 있다.
            foreach (var one in given)
                if (one.Function is { } function)
                {
                    others |= Called(function, one.From, given.Where(other => other != one).Aggregate(0UL, static (mask, other) => mask | other.From));
                }
                else if (one.Type is { } type && IsDelegate(type)) others |= Ask(one.From);

            if (parent == "System.Random" && !isNew && callee.Name != "get_Shared")
            {
                var drawn = Draw(called.IsInstance ? given[0].From : 0) | (Whole(others) & ~Origins.Static);
                for (var at = first; at < given.Length; at++) if (!callee.Takes[at - first].IsStruct || callee.Takes[at - first].Name.Contains("Span", StringComparison.Ordinal)) Store(given[at], drawn);
                return drawn;
            }

            if (draws)
            {
                // 뽑거나 재는 물건(Random, 시계, 잠금, 빌려 주는 곳)은 값이 아니다. 거기서 얻는 값이 새것이다.
                var isSource = callee.Gives.Name == parent || (kinds.HasFlag(PropertyReach.Timed) && callee.Gives is { IsStruct: false, Name: not ("String" or "Object") });
                others |= isSource && !parent.StartsWith("System.Security.Cryptography.HMAC", StringComparison.Ordinal) && !parent.StartsWith("System.Guid", StringComparison.Ordinal) && !parent.StartsWith("System.Date", StringComparison.Ordinal) ? Origins.Source : Origins.Fresh;
            }

            for (var at = first; at < given.Length; at++)
                if (callee.Takes[at - first] is { Name: "&" } || parent is "System.Array" or "System.Buffer" || (draws && callee.Takes[at - first] is { IsStruct: false } or { Name: "System.Span`1" })) Store(given[at], others | (called.IsInstance ? given[0].From : 0));
            if (called.IsInstance)
            {
                if (isNew || !IsPure(callee.Name)) Store(given[0], others);
                // 비동기 메서드는 상태 기계를 넘겨 시작한다.
                if (callee.Name == "Start" && callee.Given is [{ Home: { } machine }] && MoveNextOf(machine.Code, (TypeDefinitionHandle)machine.Handle) is { } move) Use([move], [given[^1] with { From = given[^1].From | Local(given[^1]) }]);
            }

            var result = others | (called.IsInstance ? given[0].From | Local(given[0]) : 0);
            if (callee.Gives.IsStruct || callee.Gives.Name == "String") return Copied(result);
            // 가진 것을 꺼내 주면 그 물건이고, 아니면 새로 만든 것이다.
            return called.IsInstance && !callee.Name.StartsWith("To", StringComparison.Ordinal) ? result : Make(result);
        }

        /// <summary>그 메서드를 부른 결과. 무엇을 넣을지는 모르므로 모든 인자가 <paramref name="rest"/>에서 왔다고 본다.</summary>
        ulong Called(Node function, ulong target, ulong rest)
        {
            var isStatic = (function.Code.Reader.GetMethodDefinition((MethodDefinitionHandle)function.Handle).Attributes & MethodAttributes.Static) != 0;
            return Use([function], [.. isStatic ? [] : (Value[])[new(null, target)], .. Enumerable.Repeat(new Value(null, rest), Origins.Params)]);
        }

        bool IsDelegate(Shape type) => type.IsDelegate || type.Name is "System.Predicate`1" or "System.Comparison`1" or "System.Converter`2" || (type.Home is { } home && Definition(home).BaseType is { IsNil: false } above && all.IsOfFramework(home.Code, above, "System", "MulticastDelegate"));

        /// <summary>대리자를 부르면 나오는 것. 정적 필드에 둔 것은 무엇을 하는지 모르므로 뽑는다고 본다.</summary>
        ulong Ask(ulong function)
        {
            var whole = Whole(function);
            return ((whole & (Origins.Static | Origins.Source | Origins.Fresh)) != 0 ? Origins.Fresh : 0) | ((whole & Origins.AllParams) << Origins.Params) | (whole & (Origins.AllDrawn | Origins.AllParams));
        }

        ulong Local(Value value) => value.Local >= 0 ? held[value.Local].From : 0;

        /// <summary>Random에서 뽑은 값. 씨앗을 정해 이 본문이 만든 것이면 늘 같다.</summary>
        ulong Draw(ulong random)
        {
            var whole = Whole(random);
            if ((whole & Origins.Static) != 0) flow.DrawsStatic = true;
            return ((whole & (Origins.Static | Origins.Source | Origins.Fresh)) != 0 ? Origins.Fresh : 0) | ((whole & Origins.AllParams) << Origins.Params) | (whole & Origins.AllDrawn);
        }

        ulong OfOurs(Invoked called, Value[] given)
        {
            var callee = called.Callee;
            var targets = called.Targets;
            if (steps[now].Operation == 0x6F && targets.Any(static one => (one.Code.Reader.GetMethodDefinition((MethodDefinitionHandle)one.Handle).Attributes & MethodAttributes.Virtual) != 0)) targets = [.. targets, .. all.Implementations(callee.Name, callee.Takes.Length).Where(one => !called.Targets.Contains(one))];
            var result = Use(targets, given);
            return callee.Gives.IsStruct || callee.Gives.Name == "String" ? Copied(result) : callee.Gives.Name == "Void" ? 0 : (result & (Origins.Static | Origins.AllParams | Origins.AllSites)) | Make(result & ~(Origins.Static | Origins.AllParams | Origins.AllSites));
        }

        /// <summary>그 본문들에 이 인자를 넣으면 무엇을 돌려주고 어디에 담는가.</summary>
        ulong Use(IEnumerable<Node> targets, Value[] given)
        {
            var result = 0UL;
            foreach (var target in targets)
            {
                var one = all.FlowOf(target);
                result |= Put(one.Returns);
                if (one.Throws != 0 && (Whole(Put(one.Throws)) & (Origins.Fresh | Origins.AllDrawn | Origins.AllParams)) is not 0 and var thrown)
                {
                    flow.Throws |= thrown;
                    if ((thrown & (Origins.Fresh | Origins.AllDrawn)) is not 0 and var drawn) MayThrow(drawn);
                }

                for (var at = 0; at < Origins.Params; at++)
                    if (one.Into[at] != 0)
                        foreach (var into in at < Origins.Params - 1 ? given.Skip(at).Take(1) : given.Skip(at)) Store(into, Put(one.Into[at]));
                if (one.IntoStatic != 0 && Whole(Put(one.IntoStatic)) is var kept)
                {
                    if ((kept & Origins.Fresh) != 0) Say($"{PlaceOf(target.Code.Reader, (MethodDefinitionHandle)target.Handle)} keeps a value that {Place} makes anew in each process, such as a random number, a new GUID, or the time, in a static field");
                    flow.IntoStatic |= kept & (Origins.AllParams | Origins.AllDrawn);
                }
            }

            return result;

            ulong Put(ulong mask)
            {
                var put = mask & (Origins.Fresh | Origins.Static | Origins.Source);
                foreach (var param in Origins.ParamsIn(mask)) put |= From(param);
                foreach (var param in Origins.DrawnIn(mask)) put |= Draw(From(param));
                return put;
            }

            ulong From(int param) => param < Origins.Params - 1 ? param < given.Length ? given[param].From | Local(given[param]) : 0 : given.Skip(param).Aggregate(0UL, (mask, one) => mask | one.From | Local(one));
        }

        /// <summary>컴파일러가 만든 상태 기계의 본문.</summary>
        static Node? MoveNextOf(Code code, TypeDefinitionHandle type) =>
            code.Reader.GetString(code.Reader.GetTypeDefinition(type).Name) is ['<', ..] name && name.Contains(">d", StringComparison.Ordinal) ? Methods(new(code, type), "MoveNext").Select(static one => (Node?)one).FirstOrDefault() : null;
    }
}
