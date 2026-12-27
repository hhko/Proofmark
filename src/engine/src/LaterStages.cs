using System.Collections.Concurrent;
using System.Reflection;

namespace Proofmark;

/// <summary>
/// 시제품: 준비 코드를 온전히 두는 호스트의 차례(<see cref="Mutant"/>). 틀린 코드는 모두 앞에, 맞는 코드는 모두 뒤에 돈다. 되돌리지 못한 상태가 있어도, 맞는 코드가 남긴 답이
/// 뒤의 틀린 코드에 보여 약한 property가 증명되는 일이 없다. 틀린 코드는 모두 제품의 몇 메서드를 비운 실제 프로그램이므로, 어느 것이든 단언으로 거부하면 증거다.
/// <list type="number">
/// <item>첫 실행: 모두 <see cref="Mutant.First"/>에서.</item>
/// <item>단언에 닿지 못한 것(made): 거기서 물건을 만드는 메서드(서비스 모음, DB 문맥)와 준비가 부른 메서드를 되살려서. 그것이 비면 본문이 단언에 닿기 전에 예외로 끝난다.</item>
/// <item>그래도 닿지 못한 것(each): 그 본문이 부르는 메서드를 하나씩만 비워서. 여럿이 함께 부르는 것부터 한다.</item>
/// <item>통과한 것(cases): 사례 안에서만 돈 메서드까지 비워서. 웹 프레임워크나 MediatR 같은 패키지가 부르는 처리기, 리플렉션으로 부른 것을 시험한다.</item>
/// <item>그래도 통과한 것(all): <see cref="Mutant.All"/>로. 픽스처나 정적 초기화가 받아 둔 답을 시험한다.</item>
/// <item>그래도 아니면(packages): 패키지가 부른 메서드를 비워서. 제품의 준비 코드는 온전하므로 모델 설정 하나를 시험할 수 있다.</item>
/// <item>맞는 코드로 한 번 되돌리고, 새 상태마다 무작위로 다시 본다.</item>
/// </list>
/// 첫 실행에서 바꾸지 않은 제품 메서드가 하나도 돌지 않았으면 뒤의 틀린 코드는 첫 것과 같은 프로그램이므로 모두 건너뛴다.
/// </summary>
internal static partial class Later
{
    static volatile Mutant now = Mutant.First;
    static volatile HashSet<string>? fresh;

    /// <summary>방금 돌린 틀린 코드에서 통과한 property와, 그것을 적는 일. 뒤의 틀린 코드를 거부하면 적지 않는다.</summary>
    static readonly ConcurrentDictionary<string, Action> Passes = [with(StringComparer.Ordinal)];

    /// <summary>메서드를 하나씩 비워 보는 횟수의 한도. 가설이다.</summary>
    const int MostSingles = 8;

    /// <summary>property마다 끝나지 않아 끊은 횟수. 한도는 가설이다: 한 번 끊는 데 <see cref="Endless.First"/>가 든다.</summary>
    static readonly Dictionary<string, int> Cuts = [with(StringComparer.Ordinal)];
    const int MostCuts = 3;

    /// <summary>되풀이가 아니라 처음부터 끝까지 돌릴 차례인가.</summary>
    public static bool IsFresh(string id) => fresh?.Contains(id) == true;

    public static bool Holds => IsWhole && BodySwitch.Faces;

    /// <summary>정적 생성자가 예외로 끝난 세계에서 통과한 것. 까닭으로 쓰지 않고, 끝났다고만 적는다.</summary>
    static readonly ConcurrentDictionary<string, Action> Void = [with(StringComparer.Ordinal)];

    public static void Pass(PropertyRun run, Action record) => (Statics.IsBroken ? Void : Passes).AddOrUpdate(run.PropertyId, record, (_, before) => before + record);

    static void Stages(IReadOnlyDictionary<string, Action> calls, Func<IReadOnlyDictionary<string, Action>>? world, MethodInfo? main)
    {
        Active = true;
        List<Assembly> own = [.. BodySwitch.Products.Concat(Waiting.Values.Select(static r => r.Test).OfType<Assembly>()).Append(Assembly.GetEntryAssembly()).OfType<Assembly>().Distinct()];
        Dictionary<string, PropertyRun> open = [with(StringComparer.Ordinal)];
        // 통과한 것: 적는 일, 통과한 틀린 코드, 그 틀린 코드가 이 property가 부르는 것을 건드렸는가.
        Dictionary<string, (Action Record, Mutant Under, bool Counts)> passed = [with(StringComparer.Ordinal)];
        Dictionary<string, HashSet<Mutant>> tried = [with(StringComparer.Ordinal)];
        var staged = false;
        List<string> ids = [.. Kinds.Value.Keys.Where(static id => StubRun.IsListed(id)).Order(StringComparer.Ordinal)];
        foreach (var id in ids) tried[id] = [Mutant.First];
        Take("first", Mutant.First, null);

        bool IsRefuted(string id) => open.TryGetValue(id, out var run) && run.Holds;
        bool IsOver(string id) => IsRefuted(id) || Twice.ContainsKey(id) || Cuts.GetValueOrDefault(id) >= MostCuts;
        bool Passed(string id) => (passed.TryGetValue(id, out var pass) && pass.Counts) || (open.TryGetValue(id, out var run) && run.Misfit == "PassesOnStub");

        if (StubShadow.TakeShift())
        {
            foreach (var id in ids) tried[id].Remove(Mutant.First);
            Try("sent", ids, static _ => Mutant.First);
        }

        // 끝나지 않은 것에서는 그 반복이 부르던 메서드만 되살린다. 비우며 꺼내는 반복이 끝나야 단언에 닿는다.
        for (var round = 0; round < MostCuts; round++)
        {
            var hot = Cuts.Keys.SelectMany(static id => StubRun.SightOf(id)?.Hot ?? []).ToHashSet();
            if (hot.Count == 0) break;
            var calm = Mutant.First.Without((assembly, row) => hot.Contains((assembly, row)));
            if (Try("calm", Cuts.Keys, _ => calm) == 0) break;
        }

        // 준비가 부르는 메서드는 그 준비가 끝까지 돌아야 다 보인다. 정적 생성자가 도중에 끝났으면 본 것을 더해 다시 한다.
        for (var round = 0; round < MostSingles; round++)
        {
            var hot = Cuts.Keys.SelectMany(static id => StubRun.SightOf(id)?.Hot ?? []).ToHashSet();
            var made = Mutant.First.Without((assembly, row) => Mutant.IsObject(assembly, row) || BodySwitch.InSetup(assembly, row) || hot.Contains((assembly, row)));
            if (Try("made", ids.Where(id => !Passed(id)), _ => made) == 0 || !Statics.IsBroken) break;
        }

        // 반복이 부르던 메서드는 비우지 않는다. 비우면 또 끝나지 않는다.
        var hots = Cuts.Keys.SelectMany(static id => StubRun.SightOf(id)?.Hot ?? []).ToHashSet();
        List<(string Assembly, int Row)> inCases = [.. BodySwitch.InCases.Where(at => !hots.Contains(at))];
        if (inCases.Count > 0) Try("cases", passed.Keys, id => passed[id].Under.With(inCases));
        List<(string Assembly, int Row)> values = [.. inCases.Where(static at => !Mutant.IsObject(at.Assembly, at.Row))];
        if (values.Count > 0) Try("values", passed.Keys, id => passed[id].Under.With(values));
        // 하나씩: 단언에 닿지 못했거나, 빈 메서드를 지나가지 않고 통과한 것. 빈 메서드를 지나가고도 통과한 것은 약한 것이다.
        HashSet<string> weak = [with(StringComparer.Ordinal), .. ids.Where(Passed)];
        HashSet<(string, int)> done = [];
        for (var round = 0; round < MostSingles; round++)
        {
            List<string> left = [.. ids.Where(id => !IsOver(id) && !weak.Contains(id))];
            // 끝나지 않은 것에는 적게 불린 메서드부터 비운다. 반복의 조건을 답하는 메서드는 많이 불리고, 그것이 비면 또 끝나지 않는다.
            if (left.Count > 0 && left.TrueForAll(Cuts.ContainsKey))
            {
                var few = left.SelectMany(static id => Mutant.RowsOf(id).Union(BodySwitch.CoveredBy(id)).Select(row => (row, id))).Where(at => !done.Contains(at.row)).GroupBy(static at => at.row, static at => at.id)
                    .OrderBy(static g => BodySwitch.CallsOf(g.Key.Assembly, g.Key.Row)).ThenByDescending(static g => g.Count()).ThenBy(static g => g.Key.Row).FirstOrDefault();
                if (few is null) break;
                done.Add(few.Key);
                Try("few", few, _ => Mutant.Only(few.Key.Assembly, few.Key.Row));
                continue;
            }

            var next = left.SelectMany(static id => Mutant.RowsOf(id).Union(BodySwitch.CoveredBy(id)).Select(row => (row, id))).Where(at => !done.Contains(at.row)).GroupBy(static at => at.row, static at => at.id)
                .OrderByDescending(static g => g.Count()).ThenBy(static g => g.Key.Assembly, StringComparer.Ordinal).ThenBy(static g => g.Key.Row).FirstOrDefault();
            if (next is null) break;
            done.Add(next.Key);
            Try("each", next, _ => Mutant.Only(next.Key.Assembly, next.Key.Row));
        }

        if (BodySwitch.OthersEntered) Try("all", passed.Keys, static _ => Mutant.All);
        var byPackages = BodySwitch.ByPackages;
        if (byPackages.Count > 0) Try("packages", passed.Keys, id => passed[id].Under.With(byPackages));
        BodySwitch.Settle();
        Say("settle");

        // 뒤의 틀린 코드가 남긴 것(다른 설정으로 만든 DB)은 앞의 틀린 코드에서 실패한 property의 것이 아니다.
        if (staged)
        {
            BodySwitch.Use(null, answers: false);
            Fresh();
        }

        Phase([.. open.Values.Where(static r => r.Holds && !Is(r, 'T'))], off: true, 0, static r => r.Trials - Ons(r), calls, main);
        foreach (var group in open.Values.Where(static r => r.Holds && Is(r, 'T')).GroupBy(static r => r.Under).ToList())
            Phase([.. group], off: true, 2, static r => r.Trials - Ons(r), calls, main);
        foreach (var group in open.Values.Where(static r => r.Holds && (Is(r, 'T') || !Is(r, 'C'))).GroupBy(static r => r.Under).ToList())
        {
            List<PropertyRun> last = [.. group];
            Phase([.. last.Where(static r => Is(r, 'T'))], off: false, 2, OnsAgain, calls, main);
            Phase([.. last.Where(static r => !Is(r, 'T'))], off: false, 0, OnsAgain, calls, main);
            foreach (var run in last)
                if (run.Misfit == "PassesOnStub") run.Misfit = "PassesLater";
        }

        Say($"before worlds {string.Join(' ', open.Values.Select(static r => r.PropertyId + "=" + r.IsRefuted + "/" + r.Misfit))}");
        foreach (var group in open.Values.Where(static r => r is { IsRefuted: true, Broken: false, Misfit: not null and not "PassesOnStub" and not "Endless" }).GroupBy(static r => r.Under).ToList())
        {
            List<PropertyRun> closed = world is null ? [] : [.. group.Where(r => Is(r, 'C') && calls.ContainsKey(r.PropertyId))];
            if (closed.Count > 0) Worlds(closed, world!);
            if (group.Except(closed).ToList() is { Count: > 0 } rest) Renewals(rest, calls, main);
        }

        Say($"end {string.Join(' ', open.Values.Select(static r => r.PropertyId + "=" + r.IsRefuted + "/" + r.Misfit))} passed {string.Join(' ', passed.Select(static p => p.Key + "/" + p.Value.Counts))}");
        foreach (var (id, run) in open)
        {
            // 틀린 코드에서 통과했다는 것이 사용자에게 더 쓸모 있는 까닭이다. 이 property가 부르는 것을 하나도 비우지 않은 것에서 통과한 것은 까닭이 아니다.
            var known = passed.Remove(id, out var pass);
            if (run.Holds) run.Conclude(true);
            else if (known && pass.Counts)
            {
                pass.Record();
                run.Forget();
            }
            else if (run.IsEndless) run.Drop("Endless");
            else if (run.Broken) run.Drop("Statics");
            else if (run.Misfit is { } why && run.IsRefuted) run.Drop(why);
            else run.Conclude(true);
        }

        foreach (var (record, _, _) in passed.Values) record();
        // 끝을 적지 않은 실행이 하나라도 있으면 그 property는 결과가 없는 것이 된다.
        foreach (var record in Void.Values) record();

        // 아직 끝나지 않은 것들을, 정한 틀린 코드마다 묶어 처음부터 돌린다.
        int Try(string name, IEnumerable<string> which, Func<string, Mutant> choose)
        {
            List<string> given = [.. which];
            var count = Once(name, given, choose);
            for (var again = 0; again < MostCuts && StubShadow.TakeShift(); again++)
            {
                foreach (var id in given) tried.GetValueOrDefault(id)?.Remove(choose(id));
                Once(name + " again", given, choose);
            }

            return count;
        }

        int Once(string name, IEnumerable<string> which, Func<string, Mutant> choose)
        {
            var count = 0;
            foreach (var group in which.Where(id => ids.Contains(id) && !IsOver(id)).Select(id => (Id: id, Mutant: choose(id))).ToList().Where(at => tried[at.Id].Add(at.Mutant)).GroupBy(static at => at.Mutant, static at => at.Id).ToList())
            {
                HashSet<string> some = [with(StringComparer.Ordinal), .. group];
                foreach (var id in some)
                    if (StubRun.SightOf(id) is { } sight) sight.Blanked = false;
                count += some.Count;
                Marks.Add("stage " + DateTime.UtcNow.Ticks);
                staged = true;
                BodySwitch.Use(group.Key, answers: false);
                Fresh();
                foreach (var id in some) Waiting.TryRemove(id, out _);
                (now, fresh) = (group.Key, some);
                foreach (var id in some)
                {
                    Say("call " + name + " " + id);
                    if (calls.TryGetValue(id, out var call)) call();
                }

                if (main is not null && some.Any(id => !calls.ContainsKey(id))) Enter(main, []);
                fresh = null;
                Take(name, group.Key, some);
            }

            return count;
        }

        // 방금 돌린 것의 결과를 거둔다.
        void Take(string name, Mutant mutant, HashSet<string>? some)
        {
            var found = Failed(some);
            Again([.. found.Where(static r => !r.Broken)], calls, main);
            Say($"stage {name}{(Statics.IsBroken ? " BROKEN" : "")} ({mutant.Key[..Math.Min(60, mutant.Key.Length)]}) of {some?.Count}: {string.Join(' ', found.Select(static r => r.PropertyId + "=" + r.IsRefuted + "/" + r.Misfit + "/" + r.Seen))} passes {string.Join(' ', Passes.Keys)}");
            foreach (var run in found)
            {
                var id = run.PropertyId;
                if (run.IsEndless) Cuts[id] = Cuts.GetValueOrDefault(id) + 1;
                if (run.Holds || !open.ContainsKey(id))
                {
                    if (open.TryGetValue(id, out var before)) before.Forget();
                    open[id] = run;
                }
                else run.Forget();
            }

            foreach (var id in Passes.Keys.ToList())
            {
                if (!Passes.TryRemove(id, out var record)) continue;
                var counts = StubRun.SightOf(id)?.Blanked != false;
                passed[id] = passed.TryGetValue(id, out var before) ? (before.Record + record, name is "all" ? before.Under : mutant, counts || before.Counts) : (record, mutant, counts);
            }
        }

        void Fresh()
        {
            Say("fresh");
            Statics.Renew(own);
            Say("fresh statics");
            Reruns.Forget();
            StubShadow.Renew();
            Say("fresh done");
        }
    }

    static readonly Lock Saying = new();

    internal static void Say(string what)
    {
        if (Environment.GetEnvironmentVariable("PM_MISLOG") is not { } log) return;
        lock (Saying) File.AppendAllText(log + "." + Environment.ProcessId, Environment.TickCount64 % 10000000 + " " + what + "\n");
    }

    /// <summary>방금 틀린 코드에서 실패한 것. 한 메서드가 두 번 실패했으면 어느 것을 견줄지 모르므로 뺀다.</summary>
    static List<PropertyRun> Failed(HashSet<string>? among)
    {
        List<PropertyRun> found = [];
        foreach (var run in Waiting.Values.Where(r => among?.Contains(r.PropertyId) != false).OrderBy(static r => r.PropertyId, StringComparer.Ordinal))
            if (Twice.ContainsKey(run.PropertyId)) run.Drop("NotCompared");
            else found.Add(run);
        return found;
    }

    /// <summary>켬의 되풀이. 픽스처가 있는 것은 처음 실패한 자리에서 이미 했다(<see cref="RepeatsHere"/>).</summary>
    static void Again(List<PropertyRun> found, IReadOnlyDictionary<string, Action> calls, MethodInfo? main)
    {
        List<PropertyRun> refuted = [.. found.Where(static r => r.IsRefuted)];
        foreach (var run in refuted.Where(r => calls.ContainsKey(r.PropertyId))) run.Misfit = null;
        Phase([.. refuted.Where(r => r.Misfit is null && !Is(r, 'T') && calls.ContainsKey(r.PropertyId))], off: false, 0, Ons, calls, null);
        Phase([.. refuted.Where(static r => r.Misfit is null && Is(r, 'T'))], off: false, 2, Ons, calls, main);
    }
}
