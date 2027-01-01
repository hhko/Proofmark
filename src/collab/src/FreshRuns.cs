using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Text.Json;

namespace Proofmark.Cli;

/// <summary>
/// 틀린 코드로 다시 부를 앱 하나. Folder는 사용자의 빌드 출력 폴더, App은 앱의 어셈블리 이름(확장자 없음), Products는 틀리게 할 제품 어셈블리의 파일 이름이고, Properties는 부를 property다. 고르는 것은 부르는 쪽의 일이다: 받은 것은
/// 모두 부른다. Took은 첫 <c>dotnet test</c>에서 이 앱이 쓴 전체 시간이다. 원래 코드로 바로 부른 property 하나를 <see cref="FreshRuns.LimitFor"/>(Took)까지 기다린다.
/// </summary>
internal sealed record ClosedApp(string Folder, string App, IReadOnlyList<string> Products, IReadOnlyList<PlannedProperty> Properties, TimeSpan Took)
{
    /// <summary>시험이 잘못 만든 틀린 코드를 넣는 자리(#237). 비어 있으면 <see cref="EngineStubs"/>가 제품에서 만든다.</summary>
    public IReadOnlyList<EngineStub>? WrongCode { get; init; }

    /// <summary>실행마다 새 seed를 고르는 property(Explore)마다, 첫 실행이 고른 seed. 그 사례로 다시 부른다(Q606). 코드에 seed를 적었거나 아무것도 적지 않은 property는 여기 없다: 다시 불러도 같은 사례가 나온다.</summary>
    public IReadOnlyDictionary<string, ulong> Seeds { get; init; } = ReadOnlyDictionary<string, ulong>.Empty;
}

/// <summary>property를 틀린 코드로 물어볼 수 없던 까닭. 이때는 stub마다의 결과가 없다.</summary>
internal enum Unasked
{
    /// <summary>원래 코드인데도 메서드만 바로 부르면 통과하지 않거나, 죽거나, 제한 시간 안에 끝나지 않는다(Q670). 어셈블리의 준비나 이웃이 남긴 것이 있어야 하는 property다.</summary>
    FailsAlone,

    /// <summary>제품에 틀리게 할 본문이 없다.</summary>
    NoWrongCode,

    /// <summary>
    /// 고르기에서 빠졌다. 이 판은 계산만 하는 property만 틀린 코드로 돌린다(Q666, Q670, Q674). <see cref="FreshRuns"/>는 받은 것을 모두 부르므로 이것을 내지 않는다. 고르는 쪽이 만들고, Text에 빠진 까닭을 적는다.
    /// </summary>
    LeftOut,
}

/// <summary>property가 stub 하나를 거부하지 않은 까닭. <see cref="Passed"/>만 약하다는 답이고, 나머지는 답을 얻지 못한 것이다.</summary>
internal enum Unrejected
{
    /// <summary>틀린 코드에서도 통과했다.</summary>
    Passed,

    /// <summary>틀린 코드에서 실패했지만 단언이 떨어진 것이 아니다: 다른 예외, 검사한 사례가 없음, 판정 보류, 다시 실패하지 않은 실패.</summary>
    NotByAssertion,

    /// <summary>틀린 코드에서 단언이 떨어졌지만, 그 앞에서 답을 만들지 못해 null을 주었다(Q717). 답이 있는지만 묻는 약한 property도 그러면 떨어진다.</summary>
    NoAnswer,

    /// <summary>틀린 코드에서 제한 시간(<see cref="FreshRuns.LimitFor"/>) 안에 끝나지 않아 끊었다.</summary>
    Stopped,

    /// <summary>틀린 코드에서 메모리의 한도에 닿았다. 본문이 OutOfMemoryException을 잡아 단언으로 바꿔도 그렇다. 한도는 사용자가 정한 것이 있으면 그것이고, 없을 때만 우리가 둔다.</summary>
    OutOfMemory,

    /// <summary>틀린 코드에서 프로세스가 결과를 남기지 않고 끝났다: Environment.Exit, FailFast, 끝나지 않는 재귀.</summary>
    Ended,
}

/// <summary>property 하나가 stub 하나에서 낸 결과. Why가 null이면 단언으로 거부했다. Text는 사용자에게 보일 까닭이고 거부했으면 비어 있다.</summary>
internal sealed record StubResult(string Stub, Unrejected? Why, string Text)
{
    /// <summary>
    /// 이 실행에서 틀리게 한 제품의 본문이 한 번이라도 돌았는가(#245). 거짓이면 통과도 실패도 틀린 코드에 대한 답이 아니다: 실패는 거부가 아니고, 통과는 약하다는 뜻이 아니다. 생성자나 자동 속성처럼 틀리게 하지 않는 코드만 돌았어도 거짓이다.
    /// 본문 밖(정적 초기화, 다른 스레드)에서 돈 것도 센다. 프로세스가 알리기 전에 끝나 모르면 참이다.
    /// </summary>
    public bool WrongCodeRan { get; init; } = true;

    public bool IsRejected => Why is null && WrongCodeRan;
}

/// <summary>
/// 원래 코드로 부르는 동안 테스트 코드가 직접 부른 제품 메서드 하나. Name은 사용자에게 보일 이름이고, 한 앱에서 메서드마다 다르다. GaveNonBlank는 빈 값이 아닌 답을 한 번이라도 냈는가다. 빈 값은 default stub이 내는 답이다: 0, false, null, "", 빈 목록.
/// Task와 ValueTask는 그 결과로 본다. -1은 빈 값이 아니다. 답이 없는 메서드(void)는 싣지 않는다.
/// </summary>
internal sealed record CalledMethod(string Name, bool GaveNonBlank);

/// <summary>
/// property 하나의 결과. Why가 null이면 원래 코드로 바로 불러 통과했고, Stubs에 엔진 stub(<see cref="EngineStubs"/>)마다 하나씩 그 묶음의 순서로 결과가 있다. 아니면 Stubs는 비고 Text가 까닭을 말한다.
/// 이것은 증명됨의 판정이 아니다. 하나 이상 거부하면 이 property의 증거가 있고, 같은 요구사항의 property를 합쳐 stub을 모두 거부했는지는 부르는 쪽이 본다(Q537).
/// 두 Text는 같은 입력이면 늘 같다: 시각, 걸린 시간, 경로, 프로세스 번호를 싣지 않는다.
/// </summary>
internal sealed record FreshVerdict(string Id, Unasked? Why, string Text, IReadOnlyList<StubResult> Stubs)
{
    /// <summary>거부한 stub의 수. 전체 수는 Stubs의 길이다.</summary>
    public int Rejected => Stubs.Count(static s => s.IsRejected);

    /// <summary>테스트 코드가 직접 부른 제품 메서드마다 하나(#226). 차례에는 뜻이 없다. Why가 있어도 본 것은 있을 수 있다.</summary>
    public IReadOnlyList<CalledMethod> Called { get; init; } = [];

    /// <summary>
    /// 엔진 stub을 하나도 거부하지 못한 property에만 더 돌린 틀린 코드의 결과. 이름은 <see cref="ScrambledAnswers.Name"/>이고, 돌리지 않았으면 비어 있다(#368). 여기의 거부는 "property마다 하나 이상"만 채우고, "같은 요구사항이 합쳐 엔진 stub을 모두"는 채우지 않는다.
    /// </summary>
    public IReadOnlyList<StubResult> More { get; init; } = [];
}

/// <summary>틀린 코드를 돌린 결과를 읽지 못했다. 판정이 아니라 실패다: "증명 안 됨"이나 빈 목록으로 바꾸지 않는다.</summary>
internal sealed class FreshRunException(string message, Exception? cause = null) : Exception(message, cause);

/// <summary>
/// 틀린 코드를 불러온 새 프로세스에서 계산만 하는 property의 메서드만 부른다(Q669). 한 프로세스에서 property를 몇 개 부르는지, 프로세스를 나란히 띄우는지는 결과에 드러나지 않는다. 테스트 프레임워크를 시작하지 않고 앱의 Main도 부르지 않는다.
/// </summary>
internal static class FreshRuns
{
    /// <summary>
    /// 원래 코드에서 <paramref name="took"/>만큼 쓴 property를 틀린 코드에서 기다리는 한도(#246). 둘 다 그 프로세스가 쓴 시간(<see cref="FreshClock"/>)이다: 컴퓨터가 바빠 차례를 기다린 시간은 거의 들어 있지 않다.
    /// 재서 정했다(GitHub의 Windows, Ubuntu x64와 Arm64, macOS Intel, 코어 2~4개, 1초 안에 끝나는 property 68개를 1개부터 16개까지 나란히). 같은 property가 틀린 코드에서 더 쓴 시간은 길어야 1.7초여서 그 세 배인 5초를 준다. 한도에 가장 가까이 간 것은 가장 느린 macOS Intel에서 한도의 0.18배였다.
    /// 오래 도는 property에 주는 다섯 배는 가설이다. 맞는 property가 여기서 끊긴 일이 보이면 다시 잰다.
    /// </summary>
    public static TimeSpan LimitFor(TimeSpan took) => TimeSpan.FromSeconds(5) + took * 5;

    /// <summary>
    /// 프로세스 하나의 메모리 한도. 컴퓨터의 크기에 매기지 않으므로, 같은 코드는 어디서나 같은 답을 받는다. 사용자가 제 한도를 정했으면 그것이 한도다.
    /// 재서 정했다(GitHub의 같은 컴퓨터들, 끝없이 받는 것 여섯 가지): 512MB는 Windows와 Ubuntu에서 늦어도 3.2초, macOS Intel에서 6.4초에 차고, 1GB는 Windows에서 5.5초가 걸렸다. 크게 두면 시간의 한도가 먼저 와서 까닭이 때에 따라 달라진다. 맞는 property가 여기에 닿은 일이 보이면 다시 잰다.
    /// </summary>
    const long MemoryLimit = 512L << 20;

    /// <summary>
    /// property마다 stub 하나하나의 결과를 돌려준다. property마다 하나씩, ID의 서수 순이다. 파일은 <paramref name="temporary"/> 폴더 아래에만 만들고, 돌아가거나 던지기 전에 제가 만든 파일과 띄운 프로세스를 모두 치운다.
    /// </summary>
    /// <exception cref="FreshRunException">결과를 읽지 못했다.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="stop"/>이 취소됐다.</exception>
    public static IReadOnlyList<FreshVerdict> Judge(ClosedApp app, string temporary, CancellationToken stop)
    {
        stop.ThrowIfCancellationRequested();
        if (app.Properties.Count == 0) return [];
        try
        {
            using var folder = new FreshFolder(temporary);
            return Task.Run(() => JudgeAsync(app, folder.Path, stop), CancellationToken.None).GetAwaiter().GetResult();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or BadImageFormatException or JsonException or Win32Exception)
        {
            stop.ThrowIfCancellationRequested();
            throw new FreshRunException($"Proofmark cannot run {app.App} with wrong code: {error.Message}", error);
        }
    }

    /// <summary>property마다 원래 코드로 한 번, stub마다 한 번 부른다. 원래 코드의 것을 모두 먼저 줄 세우고, 그것이 도는 동안 틀린 코드를 만든다.</summary>
    static async Task<IReadOnlyList<FreshVerdict>> JudgeAsync(ClosedApp app, string folder, CancellationToken stop)
    {
        PlannedProperty[] properties = [.. app.Properties.OrderBy(static p => p.Id, StringComparer.Ordinal)];
        // 코어마다 하나씩 나란히 띄운다. 틀린 코드 하나가 여러 property를 함께 끝없이 먹일 수 있으므로, 모두가 .NET의 한도(살아 있는 것의 두 배)까지 써도 이 컴퓨터(나 컨테이너)의 메모리의 절반을 넘지 않게 한다. 나머지는 사용자가 쓰는 다른 프로그램의 것이다.
        var available = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
        var width = (int)Math.Clamp(available / 2 / (MemoryLimit * 2), 1, Environment.ProcessorCount);
        var memory = Math.Min(MemoryLimit, available / 2);
        await using var processes = new FreshProcesses(app, folder, width, memory, stop);
        var longest = Task.FromResult(LimitFor(app.Took));
        byte[][] images = [.. app.Products.Select(product => File.ReadAllBytes(Path.Combine(app.Folder, product)))];
        var definitions = new Definitions([app.Folder, .. Definitions.Shared]);
        var watched = AnswerWatch.Of(images, properties.Select(static p => p.Calls), definitions);
        var original = new ChangedProduct(Write(folder, "original", watched.Assemblies), watched.Methods.Count);
        var plain = new Lazy<ChangedProduct>(() => new(Write(folder, "plain", [.. watched.Assemblies.Zip(images, static (one, image) => one with { Image = image })]), 0));
        Task<Ending>[] originals = [.. properties.Select(p => OriginalOf(processes, p, original, watched.Methods, plain, longest))];
        List<(string Name, ChangedProduct Product)> stubs = await Task.Run(() => (app.WrongCode ?? EngineStubs.Of(images, definitions, tellsRun: true)).Select(stub => (stub.Name, new ChangedProduct(Write(folder, stub.Name, stub.Assemblies), null))).ToList(), CancellationToken.None);
        if (stubs.Count == 0) return [.. properties.Select(static p => new FreshVerdict(p.Id!, Unasked.NoWrongCode, "the product has no method that can be made wrong", []))];
        // 엔진 stub을 하나도 거부하지 못한 property가 있을 때만 만든다. 시험이 틀린 코드를 준 앱에서는 만들지 않는다.
        var scrambled = app.WrongCode is null ? new Lazy<Task<ChangedProduct>>(() => Task.Run(() => Scrambled(folder, images, definitions), CancellationToken.None)) : null;
        return await Task.WhenAll(properties.Zip(originals, (property, original) => VerdictOf(processes, property, original, watched.Methods, stubs, scrambled, app.WrongCode is null)));
    }

    /// <summary>
    /// 원래 코드로 부른다. 답을 보는 코드는 하나씩 내는 열거를 감싸 돌려주므로(<see cref="Answers"/>), 받은 바로 그 열거인지 묻거나 제 형식으로 바꾸는 맞는 property는 그것 때문에 떨어진다. 떨어졌으면 답을 보기만 하고
    /// 받은 그대로 돌려주게 해서 다시 부르고, 통과하면 그것이 원래 코드의 결과다. 떨어진 데서 멈춘 앞의 것이 본 답은 쓰지 않는다. 그래도 떨어지면 답을 보지 않는 원래 코드로 부른다. 그때 불린 메서드의 답은 알 수 없으므로 빈 값이라고 하지 않는다.
    /// </summary>
    static async Task<Ending> OriginalOf(FreshProcesses processes, PlannedProperty property, ChangedProduct watched, IReadOnlyList<WatchedMethod> methods, Lazy<ChangedProduct> plain, Task<TimeSpan> limit)
    {
        var seen = await processes.Call(property, watched, limit);
        // 작업에 담긴 열거는 감싸지 못했으므로 무엇을 냈는지 아직 모른다.
        if (seen.IsChecked) return Enumerable.Range(0, methods.Count).Any(i => seen.Saw[i] == Answers.Unknown && IsCalled(property, methods[i])) ? seen with { Saw = await SawOf(processes, property, watched, methods, "", seen) } : seen;
        if (seen.Why is not (null or Unrejected.NotByAssertion)) return seen;
        var given = await processes.Call(property, watched with { AsGiven = [] }, limit);
        if (given.IsChecked) return given with { Saw = await SawOf(processes, property, watched, methods, seen.Saw, given) };
        var again = await processes.Call(property, plain.Value, limit);
        return again.IsChecked ? again with { Saw = string.Concat(seen.Saw.Select(static one => one == '1' ? '2' : one)) } : seen;
    }

    /// <summary>
    /// 통과한 실행이 본 답에서, 무엇을 냈는지 모르는 열거를 채운다. 떨어진 첫 실행(<paramref name="before"/>)이 있고 거기서 하나라도 냈으면 그것이 답이다. 나머지는 열거를 먼저 펼쳐 보게 해서 다시 부르고, 그 실행의 답만 쓴다. 먼저 펼친 탓에 떨어졌으면 그때까지 본 빈 값은 믿지 않고,
    /// 이미 안 것은 빼고 또 부른다. 새로 안 것이 없으면 그친다. 그래도 모르는 것은 빈 값이라고 하지 않는다.
    /// </summary>
    static async Task<string> SawOf(FreshProcesses processes, PlannedProperty property, ChangedProduct watched, IReadOnlyList<WatchedMethod> methods, string before, Ending given)
    {
        var told = given.Saw.ToCharArray();
        int[] left = [.. Enumerable.Range(0, methods.Count).Where(i => told[i] == Answers.Unknown && IsCalled(property, methods[i]))];
        Learn(before, isWhole: false);
        while (left.Length > 0)
        {
            var (count, one) = (left.Length, await processes.Call(property, watched with { AsGiven = left }, Task.FromResult(LimitFor(given.Took))));
            Learn(one.Saw, one.IsChecked);
            if (left.Length == count) break;
        }

        return new([.. told.Select(static one => one == Answers.Unknown ? '2' : one)]);

        void Learn(string saw, bool isWhole)
        {
            if (saw.Length < methods.Count) return;
            foreach (var i in left) if (saw[i] == '2' || isWhole) told[i] = saw[i];
            left = [.. left.Where(i => told[i] == Answers.Unknown)];
        }
    }

    /// <summary>이 property의 테스트 코드가 직접 부르는 메서드인가.</summary>
    static bool IsCalled(PlannedProperty property, WatchedMethod method) => property.Calls.GetValueOrDefault(method.Assembly)?.Contains(method.Row) == true;

    /// <summary>
    /// 틀린 코드로 부른 것은 원래 코드의 것이 끝나기 전에도 돈다. 그 답이 나오면 한도를 정하고, 통과하지 않았으면 물을 것이 없으므로 끊는다.
    /// </summary>
    static async Task<FreshVerdict> VerdictOf(FreshProcesses processes, PlannedProperty property, Task<Ending> running, IReadOnlyList<WatchedMethod> watched, IReadOnlyList<(string Name, ChangedProduct Product)> stubs, Lazy<Task<ChangedProduct>>? scrambled, bool tellsRun)
    {
        var limit = Limit();
        var asked = Task.WhenAll(stubs.Select(stub => processes.Call(property, stub.Product, limit)));
        // 함께 기다린다. 하나가 실패하면 나머지는 취소되고, 취소된 것부터 기다리면 실패한 까닭을 잃는다.
        await Task.WhenAll(running, asked);
        var original = await running;
        var answers = await asked;
        // 여럿이 부르는 메서드를 한꺼번에 보게 했으므로, 이 property의 테스트 코드가 부르는 것만 가린다.
        IReadOnlyList<CalledMethod> called = [.. watched.Zip(original.Saw).Where(m => m.Second != '0' && IsCalled(property, m.First)).Select(static m => new CalledMethod(m.First.Name, m.Second != '1'))];
        if (!original.IsChecked) return new(property.Id!, Unasked.FailsAlone, $"called on its own with the original code, it {original.How}", []) { Called = called };
        // 원래 코드에서도 스택의 끝에 닿고 통과하는 property다. 거기서 끊은 것은 틀린 코드 때문이 아닐 수 있으므로 끊지 않고 다시 부른다.
        if (original.MetBottom) answers = await Task.WhenAll(stubs.Zip(answers, (stub, answer) => answer.MetBottom ? processes.Call(property, stub.Product with { PassesBottom = true }, limit) : Task.FromResult(answer)));
        IReadOnlyList<StubResult> results = [.. stubs.Zip(answers, (stub, answer) => ResultOf(stub.Name, answer))];
        return new(property.Id!, null, "", results) { Called = called, More = scrambled is null || results.Any(static r => r.IsRejected) ? [] : [ResultOf(ScrambledAnswers.Name, await ScrambledOf(await scrambled.Value))] };

        StubResult ResultOf(string name, Ending answer) => new(name, answer.Why, answer.Why is null ? "" : answer.How) { WrongCodeRan = !tellsRun || answer.Saw != FreshHost.NotRan };

        // 사례마다 다른 코드이므로, 앞 사례의 답을 담아 두고 견주기만 해도 떨어진다. 그 사례 하나를 처음부터 다시 돌려도 떨어질 때만 거부다(#368).
        async Task<Ending> ScrambledOf(ChangedProduct product)
        {
            var answer = await processes.Call(property, product, limit);
            if (original.MetBottom && answer.MetBottom) answer = await processes.Call(property, product = product with { PassesBottom = true }, limit);
            if (answer.Why is not null || !answer.Saw.StartsWith(FreshHost.RanAt, StringComparison.Ordinal)) return answer;
            var again = await processes.Call(property, product with { OnlyCase = int.Parse(answer.Saw.AsSpan(FreshHost.RanAt.Length), CultureInfo.InvariantCulture) }, limit);
            return again.Why == Unrejected.Passed ? answer with { Why = Unrejected.NotByAssertion, How = "failed an assertion only after other cases: the failing case alone did not fail it" } : again;
        }

        async Task<TimeSpan> Limit() => await running is { IsChecked: true } passed ? LimitFor(passed.Took) : TimeSpan.Zero;
    }

    static ChangedProduct Scrambled(string folder, byte[][] images, Definitions definitions)
    {
        var made = EngineStubs.Scrambled(images, definitions);
        var place = Write(folder, ScrambledAnswers.Name, made.Assemblies);
        File.WriteAllText(Path.Combine(place, WrongAnswers.WritesFile), made.Writes);
        return new(place, null);
    }

    /// <summary>고친 제품을 제 폴더에 쓰고 그 폴더를 돌려준다.</summary>
    static string Write(string folder, string name, IReadOnlyList<StubbedAssembly> product)
    {
        var place = Directory.CreateDirectory(Path.Combine(folder, name)).FullName;
        foreach (var assembly in product) File.WriteAllBytes(Path.Combine(place, assembly.Name + ".dll"), assembly.Image);
        return place;
    }
}
