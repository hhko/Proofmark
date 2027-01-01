using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;

namespace Proofmark.Cli;

/// <summary>
/// 새 프로세스에서 원래 코드로 property 하나를 부르는 동안, 제품 메서드마다 빈 값이 아닌 답을 낸 적이 있는지 본다(#226). 제품의 본문에 끼운 코드가 부르므로(<see cref="AnswerWatch"/>) 공개 형식이다. 사용자가 부르는 것이 아니다.
/// <para>
/// 빈 값은 default stub의 답과 가릴 수 없는 것이다: 0, false, null, "", 빈 컬렉션, 필드가 모두 기본값인 제품의 객체와 구조체, .NET의 클래스가 답이면 default stub이 만드는 것과 같은 물건(<see cref="BlankObjects.IsBlank"/>). -1은 아니다. 작업은 그 결과로 본다.
/// </para>
/// <para>
/// 원래 코드가 하는 일을 바꾸지 않는다: 제품의 코드를 부르지 않고, 예외를 내지 않는다. 하나씩 내는 열거는 앞당겨 펼치지 않고, 부르는 쪽이 펼칠 때 보도록 감싼다(<see cref="WatchedMany{T}"/>). 감싼 것을 알아보는 테스트에는 받은 그대로 돌려준다. 그때 그런 열거가 무엇을 내는지는 모른다고 적고, 다시 부를 때 먼저 펼쳐 본다(<see cref="LookAhead"/>).
/// 알 수 없으면 빈 값이 아니라고 적는다. "늘 빈 값이었다"는 본 것만 말한다.
/// </para>
/// </summary>
public static class Answers
{
    internal const string NotTrimmed = "The CLI is a dotnet tool: it is neither trimmed nor compiled ahead of time.";

    /// <summary>자리마다: 빈 값을 냈다, 빈 값이 아닌 것을 냈다. 둘 다 한 번 1이 되면 그대로이므로 여러 스레드가 함께 적어도 된다.</summary>
    static byte[] blank = [], filled = [];

    /// <summary>자리마다: 하나씩 내는 열거를 감싸지 않고 돌려주어, 무엇을 냈는지 모른다.</summary>
    static byte[] unknown = [];

    /// <summary>제품을 놓은 폴더. 여기 있는 어셈블리의 형식만 제품의 것이다.</summary>
    static string home = "";

    /// <summary>먼저 펼쳐 볼 자리들. null이면 하나씩 내는 열거를 감싼다.</summary>
    static HashSet<int>? ahead;

    /// <summary>앱을 읽기 전에 부른다. <paramref name="places"/>는 보는 메서드의 수다. <paramref name="ahead"/>가 null이 아니면 언제나 받은 답을 그대로 돌려주고, 거기 적힌 자리의 열거는 먼저 펼쳐 본다.</summary>
    internal static void Begin(int places, string product, IEnumerable<int>? ahead) => (blank, filled, unknown, home, Answers.ahead) = (new byte[places], new byte[places], new byte[places], product, ahead?.ToHashSet());

    /// <summary><see cref="Told"/>에서, 무엇을 냈는지 모르는 자리.</summary>
    internal const char Unknown = '?';

    /// <summary>자리마다 한 글자: 답한 적이 없으면 0, 빈 값만 냈으면 1, 아닌 것을 낸 적이 있으면 2, 그런 적은 없지만 무엇을 냈는지 모르는 것이 있으면 <see cref="Unknown"/>. 아직 보지 못한 작업과 열거를 마저 본 뒤에 적는다.</summary>
    internal static string Told()
    {
        foreach (var work in Pending.Keys) work.Settle();
        foreach (var (many, place) in Unsettled) Settle(many, place);
        return string.Create(blank.Length, 0, static (told, _) => { for (var i = 0; i < told.Length; i++) told[i] = filled[i] != 0 ? '2' : unknown[i] != 0 ? Unknown : blank[i] != 0 ? '1' : '0'; });
    }

    /// <summary>제품 메서드가 답을 돌려주기 바로 앞에 그 답을 넘긴다. 받은 답을 그대로 돌려준다. 하나씩 내는 열거만 감싼 것이다.</summary>
    public static T Tell<T>(T value, int place) where T : allows ref struct
    {
        if (IsOver(place)) return value;
        try
        {
            return Look(value, place);
        }
        catch (Exception)
        {
            // 무엇인지 알 수 없다. 여기서 던지면 원래 코드가 던진 것이 된다.
            Note(place, isBlank: false);
            return value;
        }
    }

    /// <summary>ref를 돌려주는 메서드의 답. 가리키는 자리의 값을 보고 그 자리를 그대로 돌려준다.</summary>
    public static ref T TellPlace<T>(ref T value, int place) where T : allows ref struct
    {
        if (IsOver(place)) return ref value;
        try
        {
            Note(place, Unsafe.IsNullRef(ref value) || (IsBlankValue(ref value, out var one) ?? IsBlank(one, typeof(T)) ?? false));
        }
        catch (Exception)
        {
            Note(place, isBlank: false);
        }

        return ref value;
    }

    /// <summary>답을 여기서 볼 수 없는 자리(꼬리 부름)가 돌았다.</summary>
    public static void Unseen(int place)
    {
        if (!isAhead) Note(place, isBlank: false);
    }

    static void Note(int place, bool isBlank) => (isBlank ? blank : filled)[place] = 1;

    /// <summary>더 볼 것이 없는가. 먼저 펼쳐 보는 동안 도는 것은 property가 부른 것이 아니므로 보지 않는다.</summary>
    static bool IsOver(int place) => isAhead || filled[place] != 0;

    static T Look<T>(T value, int place) where T : allows ref struct
    {
        if (IsBlankValue(ref value, out var one) is { } known)
        {
            Note(place, known);
            return value;
        }

        if (WorkOf(one) is { } work)
        {
            var pending = new Work(work, one!, place);
            if (!pending.Settle()) pending.Wait();
            return value;
        }

        if (IsBlank(one, typeof(T)) is { } seen)
        {
            Note(place, seen);
            return value;
        }

        if (ahead is not null)
        {
            LookAhead(one!, place);
            return value;
        }

        if (typeof(T).IsInterface)
        {
            var watched = Many.Of(one!.GetType())!.Watch(one, place);
            if (typeof(T).IsInstanceOfType(watched)) return Unsafe.As<object, T>(ref watched);
        }

        Note(place, isBlank: false);
        return value;
    }

    /// <summary>
    /// 값 자체로 알 수 있으면 답한다. 구조체는 바이트가 모두 0이면 기본값이다. 아니면 <paramref name="one"/>에 담아 더 보게 한다. 필드가 없는 구조체(Unit)는 다른 답을 낼 수 없으므로 빈 값이라고 하지 않는다.
    /// </summary>
    static bool? IsBlankValue<T>(ref T value, out object? one) where T : allows ref struct
    {
        one = null;
        if (!typeof(T).IsValueType)
        {
            one = Unsafe.As<T, object?>(ref value);
            return one is null ? true : null;
        }

        if (!HasState(typeof(T))) return false;
        ref var first = ref Unsafe.As<T, byte>(ref value);
        if (IsZero(ref first, Unsafe.SizeOf<T>())) return true;
        if (typeof(T).IsByRefLike)
        {
            // Span과 ReadOnlySpan은 원소의 형식과 상관없이 같은 모양이다.
            return typeof(T).IsGenericType && typeof(T).GetGenericTypeDefinition() is var open && (open == typeof(ReadOnlySpan<>) || open == typeof(Span<>)) && Unsafe.As<T, ReadOnlySpan<byte>>(ref value).IsEmpty;
        }

        one = RuntimeHelpers.Box(ref first, typeof(T).TypeHandle);
        return null;
    }

    static bool IsZero(ref byte first, int size)
    {
        for (var at = 0; at < size; at++) if (Unsafe.Add(ref first, at) != 0) return false;
        return true;
    }

    /// <summary>객체나 담은 값이 빈 값인가. 하나씩 내는 열거라 아직 알 수 없으면 null이다. <paramref name="declared"/>는 답의 형식이다.</summary>
    static bool? IsBlank(object? value, Type declared)
    {
        if (value is null) return true;
        switch (value)
        {
            case string text: return text.Length == 0;
            case Array array: return array.Length == 0;
            case StringBuilder text: return text.Length == 0;
            case double number: return number == 0;
            case float number: return number == 0;
            case Half number: return number == Half.Zero;
            case decimal number: return number == 0;
        }

        var type = value.GetType();
        if (IsProduct(type) && !IsGenerated(type)) return IsUnset(value);
        if (Many.Of(type) is { } many) return many.Count(value) is { } count ? count == 0 : null;
        return type.IsValueType ? LengthOf(type)?.GetValue(value) is 0 or 0L || IsUnset(value) : BlankObjects.IsOfFramework(type) ? BlankObjects.IsBlank(value, declared) : IsUnset(value);
    }

    /// <summary>제품의 이미지에 있는 형식인가. 테스트가 만든 형식이나 패키지의 형식에는 stub이 빈 객체를 만들어 주지 않는다.</summary>
    [UnconditionalSuppressMessage("SingleFile", "IL3000", Justification = NotTrimmed)]
    static bool IsProduct(Type type) => products.GetOrAdd(type.Assembly, static a => !a.IsDynamic && home.Length > 0 && string.Equals(Path.GetDirectoryName(a.Location), home, StringComparison.OrdinalIgnoreCase));

    static readonly ConcurrentDictionary<Assembly, bool> products = [];

    /// <summary>컴파일러가 만든 형식(이터레이터 등)인가.</summary>
    static bool IsGenerated(Type type) => type.Name.StartsWith('<');

    static readonly ConcurrentDictionary<Type, PropertyInfo?> lengths = [];

    /// <summary>다른 곳의 일부를 가리키는 구조체(ReadOnlyMemory 등)의 길이.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = NotTrimmed)]
    static PropertyInfo? LengthOf(Type type) => lengths.GetOrAdd(type, static type => type.GetProperty("Length", BindingFlags.Instance | BindingFlags.Public));

    // ---- 필드 ----

    static readonly ConcurrentDictionary<Type, FieldInfo[]> fields = [];

    /// <summary>물려받은 것까지, 객체마다 갖는 필드.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = NotTrimmed), UnconditionalSuppressMessage("Trimming", "IL2075", Justification = NotTrimmed)]
    internal static FieldInfo[] FieldsOf(Type type) => fields.GetOrAdd(type, static type =>
    {
        List<FieldInfo> all = [];
        for (var at = type; at is not null; at = at.BaseType) all.AddRange(at.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly));
        return [.. all];
    });

    /// <summary>필드가 있는가. 없으면 하나뿐인 값이라, 그것이 답인 메서드는 늘 같은 답을 낸다.</summary>
    static bool HasState(Type type) => type.IsPrimitive || FieldsOf(type).Length > 0;

    /// <summary>필드가 모두 빈 값인가. null도 빈 값으로 본다. 필드가 없으면 아니다. 사용자의 코드는 부르지 않는다.</summary>
    static bool IsUnset(object value, int depth = 0) => FieldsOf(value.GetType()) is { Length: > 0 } all && Array.TrueForAll(all, field => field.GetValue(value) switch
    {
        null => true,
        string text => text.Length == 0,
        Array array => array.Length == 0,
        _ when Nullable.GetUnderlyingType(field.FieldType) is not null => false,
        double number => number == 0,
        float number => number == 0,
        decimal number => number == 0,
        var held when held.GetType() is { IsValueType: true } type => type.IsPrimitive || type.IsEnum ? IsZero(held, type) : IsZero(held, type) || IsUnset(held),
        var held when BlankObjects.IsOfFramework(held.GetType()) => Many.Of(held.GetType()) is { } many ? many.Count(held) == 0 : BlankObjects.IsBlank(held, field.FieldType),
        // 사용자의 컬렉션은 그 코드를 불러야 안다. 서로를 담은 물건은 끝이 없을 수 있다.
        var held => depth < 8 && Many.Of(held.GetType()) is null && IsUnset(held, depth + 1),
    });

    sealed class Raw { public byte First; }

    /// <summary>담은 값의 바이트가 모두 0인가.</summary>
    static bool IsZero(object boxed, Type type) => IsZero(ref Unsafe.As<Raw>(boxed).First, RuntimeHelpers.SizeOf(type.TypeHandle));

    // ---- 작업 ----

    /// <summary>끝나지 않은 작업. 끝날 때 보고, 프로세스가 끝나기 전에 한 번 더 본다.</summary>
    static readonly ConcurrentDictionary<Work, byte> Pending = [];

    /// <summary>작업의 결과를 읽는 것. 형식마다 하나다.</summary>
    static readonly ConcurrentDictionary<Type, Result?> results = [];

    /// <summary>값을 주는 작업(Task, ValueTask)이면 그 결과를 읽는 것. 아니면 null이다.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2055", Justification = NotTrimmed), UnconditionalSuppressMessage("AOT", "IL3050", Justification = NotTrimmed)]
    static Result? WorkOf(object? value) => value is not Task && value?.GetType() is not { IsGenericType: true, IsValueType: true } ? null : results.GetOrAdd(value!.GetType(), static type =>
    {
        if (type.IsValueType) return type.GetGenericTypeDefinition() == typeof(ValueTask<>) ? (Result)Activator.CreateInstance(typeof(ValueResult<>).MakeGenericType(type.GenericTypeArguments))! : null;
        for (var at = type; at is not null; at = at.BaseType)
            if (at.IsGenericType && at.GetGenericTypeDefinition() == typeof(Task<>)) return (Result)Activator.CreateInstance(typeof(TaskResult<>).MakeGenericType(at.GenericTypeArguments))!;
        return null;
    });

    abstract class Result
    {
        /// <summary>기다릴 작업. 이미 값을 담은 ValueTask나, 한 번만 꺼낼 수 있어 보지 않는 것이면 null이다.</summary>
        public abstract Task? TaskOf(object work);

        /// <summary>작업이 낸 값을 보고 적는다. 하나씩 내는 열거는 감싸 돌려줄 수 없다: 부르는 쪽은 이미 그 작업을 받았다. 그래서 무엇을 내는지 모른다고 적고, 다시 부를 때 먼저 펼쳐 본다.</summary>
        public abstract void Look(object work, int place);
    }

    sealed class TaskResult<T> : Result
    {
        public override Task TaskOf(object work) => (Task)work;

        public override void Look(object work, int place) => Look(((Task<T>)work).Result, place);

        public static void Look(T result, int place)
        {
            if ((IsBlankValue(ref result, out var one) ?? IsBlank(one, typeof(T))) is { } known) Note(place, known);
            else if (ahead is null) unknown[place] = 1;
            else LookAhead(one!, place);
        }
    }

    sealed class ValueResult<T> : Result
    {
        public override Task? TaskOf(object work) => InsideOf((ValueTask<T>)work) as Task;

        // 다른 원천(IValueTaskSource)의 값은 한 번만 꺼낼 수 있다. 여기서 꺼내면 기다리는 쪽이 받지 못한다.
        public override void Look(object work, int place)
        {
            var inside = InsideOf((ValueTask<T>)work);
            if (inside is null) TaskResult<T>.Look(((ValueTask<T>)work).Result, place);
            else if (inside is Task<T> task) TaskResult<T>.Look(task.Result, place);
            else Note(place, isBlank: false);
        }

        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_obj")]
        static extern ref object? Inside(ref ValueTask<T> work);

        static object? InsideOf(ValueTask<T> work) => Inside(ref work);
    }

    sealed class Work(Result result, object work, int place)
    {
        readonly Task? task = result.TaskOf(work);
        int isTold;

        /// <summary>끝났으면 한 번만 적는다. 실패했거나 취소된 작업은 답이 없는 것이다.</summary>
        public bool Settle()
        {
            if (task is { IsCompleted: false }) return false;
            Pending.TryRemove(this, out _);
            if (Interlocked.Exchange(ref isTold, 1) != 0 || task is { IsCompletedSuccessfully: false }) return true;
            try
            {
                result.Look(work, place);
            }
            catch (Exception)
            {
                Note(place, isBlank: false);
            }

            return true;
        }

        /// <summary>기다리는 쪽보다 먼저 이어 붙이므로, 받은 목록을 바꾸기 전에 본다.</summary>
        public void Wait()
        {
            Pending[this] = 0;
            task!.ContinueWith(static (_, one) => ((Work)one!).Settle(), this, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
    }

    // ---- 여럿을 내는 것 ----

    /// <summary>열거하는 형식 하나를 다루는 법.</summary>
    abstract class Many
    {
        static readonly ConcurrentDictionary<Type, Many?> kinds = [];

        /// <summary>이 형식이 열거하는 것이면 다루는 법. 무엇을 내는지 하나로 정할 수 없으면 null이다.</summary>
        [UnconditionalSuppressMessage("Trimming", "IL2055", Justification = NotTrimmed), UnconditionalSuppressMessage("Trimming", "IL2070", Justification = NotTrimmed)]
        [UnconditionalSuppressMessage("Trimming", "IL2077", Justification = NotTrimmed), UnconditionalSuppressMessage("AOT", "IL3050", Justification = NotTrimmed)]
        public static Many? Of(Type type) => kinds.GetOrAdd(type, static type =>
        {
            Type[] all = type.GetInterfaces();
            foreach (var (open, kind) in ((Type, Type)[])[(typeof(IEnumerable<>), typeof(ManyOf<>)), (typeof(IAsyncEnumerable<>), typeof(StreamOf<>)), (typeof(IEnumerator<>), typeof(StepsOf<>)), (typeof(IAsyncEnumerator<>), typeof(StreamStepsOf<>))])
                if (all.Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == open).ToArray() is [var one]) return (Many)Activator.CreateInstance(kind.MakeGenericType(one.GenericTypeArguments))!;
            return typeof(ICollection).IsAssignableFrom(type) ? new Untyped() : null;
        });

        /// <summary>펼치지 않고 아는 수. 모르면 null이다.</summary>
        public virtual int? Count(object many) => null;

        /// <summary>부르는 쪽이 펼칠 때 무엇을 냈는지 보도록 감싼 것.</summary>
        public abstract object Watch(object many, int place);

        /// <summary>돌려주는 자리에서 한 걸음을 먼저 펼쳐, 하나라도 내는지 본다. 기다려야 알 수 있으면 null이다.</summary>
        public virtual bool? First(object many) => null;

        /// <summary>property가 끝난 뒤에 다시 펼쳐 본다. 한 번만 펼칠 수 있는 것이면 null이다.</summary>
        public virtual bool? Last(object many) => null;
    }

    sealed class Untyped : Many
    {
        public override int? Count(object many) => ((ICollection)many).Count;

        public override object Watch(object many, int place) => many;
    }

    sealed class ManyOf<T> : Many
    {
        public override int? Count(object many) => ((IEnumerable<T>)many).TryGetNonEnumeratedCount(out var count) ? count : (many as IReadOnlyCollection<T>)?.Count;

        public override object Watch(object many, int place) => Places.Of(many, static many => many is IOrderedEnumerable<T> ordered ? new WatchedOrder<T>(ordered) : new WatchedMany<T>((IEnumerable<T>)many), place);

        public override bool? First(object many)
        {
            using var steps = ((IEnumerable<T>)many).GetEnumerator();
            return steps.MoveNext();
        }

        public override bool? Last(object many) => First(many);
    }

    sealed class StreamOf<T> : Many
    {
        public override object Watch(object many, int place) => Places.Of(many, static many => new WatchedStream<T>((IAsyncEnumerable<T>)many), place);

        public override bool? First(object many) => AnyIn((IAsyncEnumerable<T>)many) is { IsCompletedSuccessfully: true } known ? known.Result : null;

        public override bool? Last(object many) => AnyIn((IAsyncEnumerable<T>)many).GetAwaiter().GetResult();

        static async Task<bool> AnyIn(IAsyncEnumerable<T> many)
        {
            await using var steps = many.ConfigureAwait(false).GetAsyncEnumerator();
            return await steps.MoveNextAsync();
        }
    }

    sealed class StepsOf<T> : Many
    {
        public override object Watch(object many, int place) => Places.Of(many, static many => new WatchedSteps<T>((IEnumerator<T>)many, new()), place);

        public override bool? First(object many) => ((IEnumerator<T>)many).MoveNext();
    }

    sealed class StreamStepsOf<T> : Many
    {
        public override object Watch(object many, int place) => Places.Of(many, static many => new WatchedStreamSteps<T>((IAsyncEnumerator<T>)many, new()), place);

        // 한 번만 펼칠 수 있으므로 여기서 기다린다. 끝나지 않으면 이 프로세스의 한도가 끊는다.
        public override bool? First(object many) => ((IAsyncEnumerator<T>)many).MoveNextAsync().AsTask().GetAwaiter().GetResult();
    }

    /// <summary>먼저 펼쳐 보았지만 아직 하나도 내지 않은 것.</summary>
    static readonly ConcurrentQueue<(object Many, int Place)> Unsettled = [];

    /// <summary>이 스레드가 지금 먼저 펼쳐 보고 있는가.</summary>
    [ThreadStatic] static bool isAhead;

    /// <summary>
    /// 감싸지 않고 돌려줄 열거. 먼저 펼쳐 볼 자리가 아니면 모른다고 적는다. 먼저 펼치면 원래 코드가 하는 일이 바뀔 수 있으므로, 이렇게 부른 실행에서는 답만 쓰고 property의 결과는 쓰지 않는다(<see cref="FreshRuns"/>).
    /// 돌려주는 자리와 끝난 뒤에 두 번 본다: 한 번만 펼칠 수 있는 것은 앞에서만 알 수 있고, 돌려준 뒤에 채워지는 것은 뒤에서만 알 수 있다. 펼치다 난 예외는 답이 아니다.
    /// </summary>
    static void LookAhead(object many, int place)
    {
        if (!ahead!.Contains(place))
        {
            unknown[place] = 1;
            return;
        }

        if (Ahead(many, static (kind, many) => kind.First(many), out var isAny) && isAny == true) Note(place, isBlank: false);
        else Unsettled.Enqueue((many, place));
    }

    static void Settle(object many, int place)
    {
        if (filled[place] == 0 && Ahead(many, static (kind, many) => kind.Last(many), out var isAny)) Note(place, isAny != true);
    }

    /// <summary>예외로 끝나면 거짓이다.</summary>
    static bool Ahead(object many, Func<Many, object, bool?> look, out bool? isAny)
    {
        isAny = null;
        isAhead = true;
        try
        {
            isAny = look(Many.Of(many.GetType())!, many);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
        finally
        {
            isAhead = false;
        }
    }

    /// <summary>감싼 것 하나가 답인 메서드들의 자리.</summary>
    sealed class Places
    {
        /// <summary>같은 것을 두 번 돌려주면 감싼 것도 같다: 제품이 담아 둔 것을 돌려주는지 보는 테스트가 있다.</summary>
        static readonly ConditionalWeakTable<object, IWatched> known = [];

        int[] all = [];

        public static object Of(object many, ConditionalWeakTable<object, IWatched>.CreateValueCallback watch, int place)
        {
            var watched = many as IWatched ?? known.GetValue(many, watch);
            lock (watched.Places) if (!watched.Places.all.Contains(place)) watched.Places.all = [.. watched.Places.all, place];
            return watched;
        }

        public void Told(bool isBlank)
        {
            foreach (var place in Volatile.Read(ref all)) Note(place, isBlank);
        }
    }

    interface IWatched
    {
        Places Places { get; }
    }

    /// <summary>제품이 준 열거를 그대로 전한다. 부르는 쪽이 부른 만큼만 부르고, 첫 원소를 냈는지 하나도 없이 끝났는지만 적는다.</summary>
    class WatchedMany<T>(IEnumerable<T> many) : IEnumerable<T>, IWatched
    {
        public Places Places { get; } = new();

        public IEnumerator<T> GetEnumerator() => new WatchedSteps<T>(many.GetEnumerator(), Places);

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public override string? ToString() => many.ToString();
    }

    sealed class WatchedOrder<T>(IOrderedEnumerable<T> many) : WatchedMany<T>(many), IOrderedEnumerable<T>
    {
        public IOrderedEnumerable<T> CreateOrderedEnumerable<TKey>(Func<T, TKey> keySelector, IComparer<TKey>? comparer, bool descending) => many.CreateOrderedEnumerable(keySelector, comparer, descending);
    }

    sealed class WatchedSteps<T>(IEnumerator<T> steps, Places places) : IEnumerator<T>, IWatched
    {
        bool isTold;

        public Places Places => places;

        public T Current => steps.Current;

        object? IEnumerator.Current => steps.Current;

        public bool MoveNext()
        {
            var isMore = steps.MoveNext();
            if (!isTold) places.Told(!isMore);
            isTold = true;
            return isMore;
        }

        public void Reset() => steps.Reset();

        public void Dispose() => steps.Dispose();
    }

    sealed class WatchedStream<T>(IAsyncEnumerable<T> many) : IAsyncEnumerable<T>, IWatched
    {
        public Places Places { get; } = new();

        public IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken) => new WatchedStreamSteps<T>(many.GetAsyncEnumerator(cancellationToken), Places);

        public override string? ToString() => many.ToString();
    }

    sealed class WatchedStreamSteps<T>(IAsyncEnumerator<T> steps, Places places) : IAsyncEnumerator<T>, IWatched
    {
        bool isTold;

        public Places Places => places;

        public T Current => steps.Current;

        public ValueTask<bool> MoveNextAsync()
        {
            var next = steps.MoveNextAsync();
            return isTold ? next : next.IsCompletedSuccessfully ? new(Told(next.Result)) : Later(next);

            async ValueTask<bool> Later(ValueTask<bool> next) => Told(await next.ConfigureAwait(false));
        }

        bool Told(bool isMore)
        {
            places.Told(!isMore);
            isTold = true;
            return isMore;
        }

        public ValueTask DisposeAsync() => steps.DisposeAsync();
    }
}
