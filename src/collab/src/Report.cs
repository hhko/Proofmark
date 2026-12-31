using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Proofmark.Cli;

/// <summary>
/// 엔진이 쓴 ID 목록 파일 하나: 한 프로세스가 불러온 어셈블리 하나의 빌드, 실행, 그 빌드의 모든 property ID, [Requirement]가 있는 property마다 요구사항 ID(Q425).
/// 리포트 항목의 covers는 이것을 따른다. 돌지 않은 항목도 가진 하나뿐인 원본이기 때문이다. 이 기능 전의 엔진이 쓴 목록에는 covers가 없다.
/// Session은 엔진이 적은 세션(Q439)이고 없으면 null이다. AnalyzersOff는 생성기가 분석기를 끈 빌드라고 표시한 속성 이름이다(Q442).
/// Number는 파일 이름의 번호이고 같은 이름의 어셈블리를 불러온 순서다. Variant는 이름이 같은 두 빌드를 가르는 표지다(대상 프레임워크 등).
/// Libraries는 참조했거나 빌드가 배포한, property가 있는 라이브러리다(Q490, Q516). DeploymentUnknown은 엔진이 그 어셈블리의 배포 집합을 확인하지 못한
/// 까닭이고(엔진의 DeployedLibraries), 확인했으면 null이다. 그러면 Libraries가 모자랄 수 있다.
/// Generated는 본문이 다른 소스 생성기의 코드에 닿는 property마다 그 이름이다(#205).
/// </summary>
internal sealed record IdList(int Number, string Assembly, Guid Build, Guid Run, IReadOnlyList<string> Ids, IReadOnlyDictionary<string, List<string>> Covers, string? Session,
    IReadOnlyList<string> AnalyzersOff, string? Variant, IReadOnlyList<LibraryUse> Libraries, IReadOnlyDictionary<string, List<string>> Generated, string? DeploymentUnknown = null);

/// <summary>참조한 라이브러리의 빌드 하나와 그 property. Run은 그 프로세스에서 그것을 불러온 실행이고, 불러오지 않았으면 null이다.</summary>
internal sealed record LibraryUse(string Assembly, string Variant, Guid? Run, IReadOnlyList<string> Ids, IReadOnlyDictionary<string, List<string>> Covers);

/// <summary>
/// 엔진이 쓴 결과 파일 하나. Outcome은 그 프로세스에서 일어난 일(started, passed, failed, rejected, cancelled)이고, 리포트의 verdict는 이것과 red 기록으로
/// 내린 증거의 판단이다(Q409). CodeHash는 property의 코드 해시, Assertion은 실패가 단언으로 반증된 것인지다. NotReproduced는 엔진이 같은 값으로
/// 한 번 더 돌렸을 때 다시 실패하지 않은 실패다(결과 파일의 "reproduced": false, Q484). Covers는 [Requirement]가 표시한
/// 요구사항 ID이고(#89), 이 기능 전의 엔진이 쓴 파일에는 없다. Session은 엔진이 적은 세션(Q439)이고 없으면 null이다.
/// </summary>
internal sealed record PropertyOutcome(
    string Id, Guid Build, Guid Run, string Outcome, IReadOnlyList<string>? Counterexample, string? Exception, string? Replay, string? Signature, bool Stale, string? Seed,
    string? CodeHash, bool Assertion, bool NotReproduced, IReadOnlyList<string>? Covers, string? Session);

/// <summary>
/// report 한 번의 설정. Project가 없으면 red 기록을 읽지도 쓰지도 않는다. Session의 파일만 증거로 센다(Q439). 세션 없는 판정은 없다(Q444).
/// Proves는 증명됨과 0을 낼 수 있는지다(Q507). proofmark test가 제 세션을 판정할 때만 참이고, 봉인한 세션을 다시 판정하는 report --session은 거짓이다. 돌린
/// 어셈블리를 지금의 소스에 잇지 못한 proofmark test도 거짓이다(#188). 그 까닭은 proofmark test가 알리므로, Rejudged가 거짓이면 다시 판정한다고 알리지 않는다.
/// Judged가 있으면 red 기록 대신 틀린 코드를 거부했는지로 증명됨을 정한다(#226, Q537). 비어 있어도 그렇다: 물어본 것이 없으므로 아무것도 증명되지 않는다. 그때는 red 기록을 읽지도 쓰지도 않으므로 Project와 Record를 보지 않는다.
/// </summary>
internal sealed record ReportOptions(string Results, string? Project, bool Record, bool Retrofit, bool Gates, string Session, bool Proves, bool Rejudged = true, IReadOnlyList<JudgedBuild>? Judged = null);

/// <summary>
/// 빌드 하나의 property를 틀린 코드로 물어본 결과(#226). Build는 property를 적은 어셈블리의 빌드다(ID 목록의 build). Verdicts에는 물어본 property와 고르기에서 빠진 property(<see cref="Unasked.LeftOut"/>)가 하나씩 있고, 차례에는 뜻이 없다.
/// 같은 빌드의 것이 여럿일 수 있다: 두 앱이 property가 있는 라이브러리 하나를 함께 쓴다. 그때도 하나씩 따로 판정한다.
/// </summary>
internal sealed record JudgedBuild(Guid Build, IReadOnlyList<FreshVerdict> Verdicts);

/// <summary>리포트 항목 하나: 판정과, 통과한 property의 red 기록 상태(관문을 켰을 때만)나 틀린 코드에서 낸 답(<see cref="ReportOptions"/>의 Judged가 있을 때만).</summary>
internal sealed record Entry(string Id, PropertyOutcome? Outcome, string Verdict, string? Red, Rejection? Answer = null);

/// <summary>
/// 결과 폴더를 리포트 하나로 모은다(Q384). 이번 세션이 불러온 어셈블리와 그것이 참조한 라이브러리의 property마다 항목 하나를 ID의 서수 순으로 싣는다.
/// 무엇이 증거인지는 <see cref="Evidence"/>가 정하고, 여럿이면 가장 나쁜 것을 싣는다: 실패, 거부, 취소, 돌지 않음(not-run, 끝나지 않음도), 증명 아님, 증명됨 순.
/// 통과는 지금의 본문에 묶인 유효한 red 기록이 있을 때만 증명됨이다(`ADR 0023`). 기록이 없거나(missing) 본문이 바뀌었으면(outdated)
/// 증명 아님이다(Q383). 검사한 사례가 없는 property는 거부다.
/// 종료 코드는 실패와 거부(1)가 남은 작업(2: 증명 아님, 돌지 않음, 취소, 낡은 토큰, 결과 없음)보다 앞서고, 0은 모두 증명됨일 때만이다.
/// 관문을 끄면 증명됨을 내지 않으므로 실패가 없어도 2다. 증명할 수 없는 판정(봉인한 세션을 다시 판정, Q507)도 그렇다. 통과는 red 기록의 상태를 그대로
/// 보이되 증명 아님이다.
/// 주어진 세션(Q439)이 서수로 같은 ID 목록과 결과만 센다. 다른 세션의 것, 세션이 없는 것, 분석기를 끈 빌드의 것(Q442)은 증거가 아니다.
/// 파일 이름에 다른 세션이 드러난 파일은 열지 않는다. 두고 쓰는 폴더에 쌓였거나 망가졌어도 이번 세션을 막거나 늦추지 않는다(#187). 다만 이번 세션이
/// 불러오지도 참조하지도 않은 어셈블리는 마지막 목록을 읽어, 그 property가 돌지 않았다고 알린다(Q448).
/// 폴더 하나만 판정하고 조각을 합치지 않는다(Q441).
/// </summary>
internal static class Report
{
    const string NotRun = "not-run";
    const string Proven = "proven";
    const string NotProven = "not-proven";
    const string Rejected = "rejected";
    const string Missing = "missing";
    const string Outdated = "outdated";

    /// <summary>red 기록으로 판정하거나, 틀린 코드로 물어본 결과를 이미 받았을 때(<see cref="ReportOptions.Judged"/>).</summary>
    public static int Run(ReportOptions options, TextWriter stdout, TextWriter stderr) => Run(options, options.Judged is { } judged ? _ => judged : null, stdout, stderr);

    /// <param name="ask">틀린 코드로 물어보는 일. 있으면 이것의 답으로 판정한다. 결과를 믿을 수 있는지 본 뒤, 리포트를 쓰기 전에 한 번 부른다.</param>
    public static int Run(ReportOptions options, Func<Evidence, IReadOnlyList<JudgedBuild>>? ask, TextWriter stdout, TextWriter stderr)
    {
        var path = Path.GetFullPath(options.Results);
        RedRecords? records = null;
        if (ask is null && options.Project is { } project)
        {
            var projectPath = Path.GetFullPath(project);
            if (!Directory.Exists(projectPath))
            {
                stderr.Write($"proofmark: the test project folder {projectPath} does not exist. Give the folder of the test project whose .proofmark/red/ holds the red records.\n");
                return ExitCodes.NoProject;
            }

            records = new(Path.Combine([projectPath, .. ResultFormat.RedFolder]));
        }

        var session = options.Session;
        var tag = ResultFormat.SessionTag(session);
        List<IdList> lists = [];
        List<PropertyOutcome> outcomes = [];
        List<string> problems = [];
        List<(string File, string Assembly, string? Session, int Number)> otherLists = [];
        if (Directory.Exists(path))
        {
            foreach (var file in Directory.EnumerateFiles(path).Order(StringComparer.Ordinal))
            {
                var name = Path.GetFileName(file);
                // 엔진이 쓰는 두 종류만 읽는다. OS가 만드는 파일(.DS_Store, desktop.ini, Thumbs.db)과 쓰는 중인 임시 파일은 건너뛴다.
                var isList = name.EndsWith(ResultFormat.ListSuffix, StringComparison.Ordinal);
                if (!isList && !name.EndsWith(ResultFormat.ResultSuffix, StringComparison.Ordinal)) continue;
                var (stem, written, number) = ResultFormat.PartsOf(name, isList ? ResultFormat.ListSuffix : ResultFormat.ResultSuffix);
                if (written != tag)
                {
                    if (isList) otherLists.Add((file, stem, written, number));
                    continue;
                }

                if (Problem(file, root =>
                    {
                        if (isList) lists.Add(ReadList(number, root));
                        else outcomes.Add(ReadOutcome(root));
                    }) is { } problem) problems.Add(problem);
            }
        }

        // 이번 세션이 불러오지도 참조하지도 않은 어셈블리의 목록. 어셈블리마다 마지막으로 불러온 세션의 것만 연다.
        HashSet<string> present = [with(StringComparer.Ordinal), .. lists.SelectMany(l => l.Libraries.Select(library => library.Assembly).Prepend(l.Assembly)).Select(ResultFormat.Stem)];
        List<IdList> elsewhere = [];
        List<string> unknown = [];
        foreach (var assembly in otherLists.Where(l => !present.Contains(l.Assembly)).GroupBy(l => l.Assembly, StringComparer.Ordinal))
        {
            var last = assembly.MaxBy(l => l.Number).Session;
            foreach (var (file, _, _, number) in assembly.Where(l => l.Session == last))
                if (Problem(file, root => elsewhere.Add(ReadList(number, root))) is { } problem) unknown.Add(problem);
        }

        // Q448: 같은 ID를 이름이 다른 두 어셈블리가 적었는지는 이번 세션의 목록끼리만 본다. 다른 세션의 목록(이름을 바꾸기 전의 어셈블리 등)은 증거가
        // 아니므로 이번 세션의 판정을 막지 않는다(Q439, Q441). 이름이 같은 두 빌드는 함께 판정한다(Q491).
        var evidence = new Evidence(lists, outcomes, elsewhere, session);
        foreach (var (id, owners) in evidence.Lists.SelectMany(l => l.Ids.Select(id => (Id: id, l.Assembly)))
                     .Concat(evidence.UnloadedLibraries.SelectMany(u => u.Library.Ids.Select(id => (Id: id, u.Library.Assembly)))).Distinct()
                     .GroupBy(x => x.Id, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => (g.Key, g.Select(x => x.Assembly).Order(StringComparer.Ordinal))))
            problems.Add($"property ID {id} is listed by more than one assembly ({string.Join(", ", owners)}), so the report cannot tell whose evidence it is. Give one of them another ID with [Proposition(Id = ...)]");

        if (problems.Count > 0)
        {
            foreach (var problem in problems) stderr.Write($"proofmark: {problem}.\n");
            stderr.Write($"proofmark: no report, because the results in {path} cannot be trusted.\n");
            return ExitCodes.BadResults;
        }

        foreach (var (assembly, off) in evidence.Lists.Where(l => l.AnalyzersOff.Count > 0)
                     .Select(l => (l.Assembly, Off: string.Join(" and ", l.AnalyzersOff.Select(p => p + "=false")))).Distinct().OrderBy(l => l.Assembly, StringComparer.Ordinal))
            stderr.Write($"proofmark: {assembly} was built with {off}, so the Proofmark analyzer did not run and its results are not evidence. Build it with the analyzers on.\n");

        foreach (var (library, user) in evidence.UnloadedLibraries)
            stderr.Write($"proofmark: {user} references {library.Assembly} ({library.Variant}), but no test used that build in this session, so its properties are not run.\n");
        foreach (var problem in unknown)
            stderr.Write($"proofmark: {problem}. It lists the properties of an assembly that did not run in this session, so the report may miss some. Run that assembly's tests, or delete the file if the assembly is gone.\n");
        // Q516: 배포 집합을 확인하지 못한 어셈블리는 불러올 수 있던 라이브러리의 property가 돌지 않았어도 리포트에 없을 수 있다. 그래서 0으로 끝내지 않는다.
        List<(string Assembly, string Problem)> undeployed = [.. evidence.Lists.Where(l => l.DeploymentUnknown is not null).Select(l => (l.Assembly, Problem: l.DeploymentUnknown!))
            .Distinct().OrderBy(u => u.Assembly, StringComparer.Ordinal).ThenBy(u => u.Problem, StringComparer.Ordinal)];
        foreach (var (assembly, problem) in undeployed)
            stderr.Write($"proofmark: {assembly} {Undeployed(problem)}, so the report cannot see which libraries the build deployed for it and may miss properties that did not run. The run does not end with 0.\n");

        List<(string Id, IReadOnlyList<PropertyOutcome?> Outcomes)> found = [.. evidence.Ids.Select(id => (id, evidence.Of(id)))];

        if (ask is null && options.Record && Record(records!, found, options.Retrofit, stderr) is { } unwritten)
        {
            stderr.Write($"proofmark: no report, because a red record cannot be written to {records!.Folder}: {unwritten}\n");
            return ExitCodes.CannotRecord;
        }

        var answers = ask is null ? null : new Rejections(evidence, ask(evidence));
        List<Entry> entries = [.. found.Select(e => Judge(e.Id, e.Outcomes, options.Gates, options.Proves, records, answers, stderr))];
        stdout.Write(Json(entries, options.Gates, evidence, session));

        var count = (string verdict) => entries.Count(e => e.Verdict == verdict);
        var (proven, notProven, failed, rejected, cancelled, notRun) = (count(Proven), count(NotProven), count("failed"), count(Rejected), count("cancelled"), count(NotRun));
        var stale = entries.Count(e => e.Outcome?.Stale == true);
        if (!options.Gates) stderr.Write("proofmark: gates are off, so no property is proven.\n");
        if (!options.Proves && options.Rejudged)
            stderr.Write($"proofmark: this judges sealed session {session} again, so no property is proven: only proofmark test proves, in the session it opens and judges. Run proofmark test -- <dotnet test arguments> to prove.\n");
        if (entries.Count == 0) stderr.Write($"proofmark: no results in {path}. Run the tests first; without results there is no evidence.\n");
        else
            stderr.Write(string.Create(CultureInfo.InvariantCulture,
                $"proofmark: {entries.Count} properties: {proven} proven, {notProven} not proven, {failed} failed, {rejected} rejected (no case checked), {cancelled} cancelled, {notRun} not run in session {session}, {stale} with a stale replay token.\n"));
        // 증명할 수 없는 판정이면 그 까닭은 위에서, 또는 부른 쪽이 알렸다.
        if (options.Proves)
            foreach (var meaning in Rejections.Explain(entries.Where(e => e.Verdict == NotProven).Select(e => e.Answer).OfType<Rejection>())) stderr.Write($"proofmark: {meaning}\n");
        // Q472: 무효인 기록만 있으면 red는 이미 기록했으므로, 구현 전에 기록하라고 되풀이하지 않는다. 섞이면 둘 다 알린다.
        // Q475: 통과한 property에만 나오므로 구현이 이미 있고, 다시 얻는 red는 retrofit이다. 빌드 설정만 달라도 무효라서 고쳤다고 단정하지 않는다.
        if (entries.Any(e => e.Red == Outdated))
            stderr.Write("""
                proofmark: a red record is outdated: the property, or code it reaches in the test project, differs from the code the red was recorded on. The report marks each such property with "red": "outdated".
                  If only the build configuration differs (code under #if DEBUG, for example), run the tests in the configuration the red was recorded in. Otherwise, prove the property again:
                  1. If the implementation is in the test project, move it to another project. There, editing it does not outdate the record.
                  2. Put a stub in place of the implementation: one that runs but does the wrong thing (a wrong value, or no change), so that an assertion refutes the property. A stub that throws gives no red.
                  3. Run proofmark test --record --retrofit with the same arguments after --. The mark says that the implementation already existed before this red.
                  4. Replace the stub with the implementation and run proofmark test again.

                """);
        // Q410: 기록이 없는 통과는 stub이 그 property를 어기지 않았을 수 있다(예: 기본값 0이 맞는 답).
        if (entries.Any(e => e.Red == Missing))
        {
            stderr.Write("proofmark: a pass is proven only after a red: run the tests before the implementation, let an assertion refute the property, and record it with proofmark test --record.\n");
            stderr.Write("proofmark: if a property passed on the stub, write a stub that violates it (another wrong value), run the tests again and record the red with --record.\n");
        }

        return failed + rejected > 0 ? ExitCodes.Failed
            : !options.Gates || !options.Proves || entries.Count == 0 || entries.Count != proven || stale > 0 || unknown.Count > 0 || undeployed.Count > 0 ? ExitCodes.Remaining
            : ExitCodes.Passed;
    }

    /// <summary>
    /// 이번 실행에서 단언으로 반증된 실패마다 red 기록을 쓴다(Q401). 같은 본문의 유효한 기록이 이미 있으면 고치지 않는다(커밋에 잡음이 생기지 않게).
    /// 기록이 없거나, 망가졌거나, 다른 본문의 것이면 바꾼다. 쓰지 못하면 그 까닭을 돌려준다.
    /// 빌드 여럿이 실패했으면 리포트에 싣는 것 하나만 쓴다. 기록은 그 본문에 묶이므로 다른 본문을 증명하지 않는다.
    /// 다시 실패하지 않은 실패는 red가 아니므로 쓰지 않고, 기록이 없는 까닭을 property마다 알린다(Q484).
    /// </summary>
    static string? Record(RedRecords records, List<(string Id, IReadOnlyList<PropertyOutcome?> Outcomes)> found, bool retrofit, TextWriter stderr)
    {
        var written = 0;
        foreach (var (id, outcomes) in found)
        {
            var outcome = outcomes[0];
            if (outcome is { NotReproduced: true })
                stderr.Write($"proofmark: {id} was not recorded as red, because the same values did not fail again: the result depends on something the property did not draw, for example the clock, a random source or shared state. Draw that input in the property or pass it in, then record the red again.\n");
            if (outcome is not { Outcome: "failed", Assertion: true, CodeHash: { } codeHash, Replay: { } replay }) continue;
            if (records.Read(id) is { Valid: true } existing && existing.CodeHash == codeHash) continue;
            try
            {
                records.Write(id, codeHash, replay, retrofit);
                written++;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return error.Message;
            }
        }

        if (written > 0) stderr.Write(string.Create(CultureInfo.InvariantCulture, $"proofmark: wrote {written} red record(s) to {records.Folder}. Commit them with the tests.\n"));
        return null;
    }

    /// <summary>
    /// 항목 하나의 판정: 일어난 일마다 판정하고 가장 나쁜 것. 통과는 관문을 켰을 때 red 기록으로 증명됨과 증명 아님을 가른다. 망가진 기록은 표준 오류에 알린다.
    /// 증명할 수 없는 판정(<paramref name="proves"/>가 거짓)이면 증명됨이었을 통과도 증명 아님이고, red 기록의 상태는 그대로 보인다.
    /// <paramref name="answers"/>가 있으면 red 기록 대신 틀린 코드에서 낸 답이 가른다(#226).
    /// </summary>
    static Entry Judge(string id, IReadOnlyList<PropertyOutcome?> outcomes, bool gates, bool proves, RedRecords? records, Rejections? answers, TextWriter stderr)
    {
        // 나쁜 것이 앞이므로, 통과가 앞에 있으면 모두 통과다.
        if (outcomes[0] is not { } worst) return new(id, null, NotRun, null);
        if (worst.Outcome != "passed") return new(id, worst, worst.Outcome, null);
        if (answers?.Of(id) is { } answer) return new(id, worst, answer.IsProven && gates && proves ? Proven : NotProven, null, answer);
        if (!gates) return new(id, worst, NotProven, null);

        var record = records?.Read(id) ?? RedRecord.None;
        if (record.Problem is { } problem)
            stderr.Write($"proofmark: the red record {Path.GetFileName(records!.FileOf(id))} of {id} cannot be trusted, so it proves nothing: {problem}. Record the red again with proofmark test --record.\n");
        // 빌드마다 본문이 다를 수 있다(#if). 기록이 맞지 않는 본문이 하나라도 있으면 증명 아님이다.
        if (record.Valid && outcomes.FirstOrDefault(o => o!.CodeHash is null || o.CodeHash != record.CodeHash) is { } other) return new(id, other, NotProven, Outdated);
        return record.Valid ? new(id, worst, proves ? Proven : NotProven, record.Retrofit ? "retrofit" : "recorded") : new(id, worst, NotProven, Missing);
    }

    /// <summary>엔진이 배포 집합을 확인하지 못한 까닭(엔진의 DeployedLibraries)을 사람이 읽을 말로. 모르는 까닭은 그대로 보인다.</summary>
    static string Undeployed(string problem) => problem switch
    {
        "no-deps" => "ran without a deps.json on disk (NativeAOT, a single-file app, or a build that makes no deps.json)",
        "missing-file" => "ran where a file its deps.json deploys is not on disk (a single-file bundle, or a deps.json left from another build)",
        "unreadable-file" => "ran where Proofmark could not open a file the build deployed (another process may hold it open, or access is denied)",
        "outside" => "ran in a process whose deps.json is not its own and does not deploy it (loaded by path, or a runner that hosts several test assemblies in one process)",
        _ => $"ran where Proofmark could not see the libraries the build deployed ({problem})",
    };

    /// <summary>파일 하나를 JSON으로 읽어 넘긴다. 읽지 못하거나 모양이 다르면 파일 이름을 대는 까닭을 돌려준다.</summary>
    static string? Problem(string file, Action<JsonElement> read)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(file));
            read(document.RootElement);
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            return $"cannot read {Path.GetFileName(file)}: {error.Message}";
        }
    }

    static IdList ReadList(int number, JsonElement root)
    {
        CheckFormat(root);
        var (ids, covers) = Properties(root);
        List<string> analyzersOff = root.TryGetProperty("analyzersOff", out _) ? OptionalStrings(root, "analyzersOff")! : [];
        List<LibraryUse> libraries = root.TryGetProperty("libraries", out _) ? [.. Member(root, "libraries", JsonValueKind.Array).EnumerateArray().Select(Library)] : [];
        return new(number, String(root, "assembly"), Build(root), RunId(root), ids, covers, OptionalString(root, "session"), analyzersOff, OptionalString(root, "variant"), libraries,
            Names(root, "generated", ids), OptionalString(root, "deploymentUnknown"));
    }

    static LibraryUse Library(JsonElement library)
    {
        if (library.ValueKind != JsonValueKind.Object) throw new InvalidDataException("libraries has a value that is not an object");
        var (ids, covers) = Properties(library);
        return new(String(library, "assembly"), String(library, "variant"), library.TryGetProperty("run", out _) ? RunId(library) : null, ids, covers);
    }

    /// <summary>어셈블리 하나의 property ID와, [Requirement]가 있는 property마다 요구사항 ID.</summary>
    static (List<string> Ids, Dictionary<string, List<string>> Covers) Properties(JsonElement root)
    {
        var ids = Member(root, "ids", JsonValueKind.Array).EnumerateArray().Select(NonEmptyString).ToList();
        return (ids, Names(root, "covers", ids));
    }

    /// <summary>property ID마다 이름 목록을 담은 멤버(covers, generated). 멤버가 없으면 비었다.</summary>
    static Dictionary<string, List<string>> Names(JsonElement root, string name, List<string> ids)
    {
        Dictionary<string, List<string>> names = [with(StringComparer.Ordinal)];
        if (!root.TryGetProperty(name, out _)) return names;
        HashSet<string> listed = [with(StringComparer.Ordinal), .. ids];
        foreach (var member in Member(root, name, JsonValueKind.Object).EnumerateObject())
        {
            if (!listed.Contains(member.Name)) throw new InvalidDataException($"{name} names property ID {member.Name}, which is not in ids");
            names[member.Name] = member.Value.ValueKind == JsonValueKind.Array
                ? [.. member.Value.EnumerateArray().Select(StringValue)]
                : throw new InvalidDataException($"{name} of {member.Name} is not an array");
        }

        return names;
    }

    static PropertyOutcome ReadOutcome(JsonElement root)
    {
        CheckFormat(root);
        var happened = String(root, "outcome");
        if (happened is not ("started" or "passed" or "failed" or "rejected" or "cancelled")) throw new InvalidDataException($"unknown outcome '{happened}'");
        var seed = OptionalString(root, "seed");
        if (seed is not null && !ulong.TryParse(seed, NumberStyles.None, CultureInfo.InvariantCulture, out _)) throw new InvalidDataException($"seed '{seed}' is not a 64-bit number");
        var counterexample = OptionalStrings(root, "counterexample");
        return new(NonEmptyString(Member(root, "id", JsonValueKind.String)), Build(root), RunId(root), happened, counterexample,
            OptionalString(root, "exception"), OptionalString(root, "replay"), OptionalString(root, "signature"), Flag(root, "stale"), seed,
            OptionalString(root, "codeHash"), Flag(root, "assertion"), root.TryGetProperty("reproduced", out _) && !Flag(root, "reproduced"), OptionalStrings(root, "covers"), OptionalString(root, "session"));
    }

    /// <summary>있으면 문자열 배열이어야 하는 멤버. 없으면 null.</summary>
    static List<string>? OptionalStrings(JsonElement root, string name) =>
        root.TryGetProperty(name, out _) ? [.. Member(root, name, JsonValueKind.Array).EnumerateArray().Select(StringValue)] : null;

    static bool Flag(JsonElement root, string name) => root.TryGetProperty(name, out var flag) && (flag.ValueKind is JsonValueKind.True or JsonValueKind.False
        ? flag.GetBoolean()
        : throw new InvalidDataException($"{name} is not true or false"));

    static void CheckFormat(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("the file is not a JSON object");
        if (!Member(root, "format", JsonValueKind.Number).TryGetInt32(out var format) || format != ResultFormat.Format)
            throw new InvalidDataException($"it has an unknown format; this Proofmark reads format {ResultFormat.Format}");
    }

    static Guid Build(JsonElement root) => GuidOf(root, "build");

    static Guid RunId(JsonElement root) => GuidOf(root, "run");

    static Guid GuidOf(JsonElement root, string name) =>
        Guid.TryParseExact(String(root, name), "D", out var value) ? value : throw new InvalidDataException($"{name} is not a GUID");

    static JsonElement Member(JsonElement root, string name, JsonValueKind kind) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == kind ? value : throw new InvalidDataException($"{name} is missing or not a {kind.ToString().ToLowerInvariant()}");

    static string String(JsonElement root, string name) => StringValue(Member(root, name, JsonValueKind.String));

    static string? OptionalString(JsonElement root, string name) => root.TryGetProperty(name, out _) ? String(root, name) : null;

    static string StringValue(JsonElement value) =>
        value.ValueKind == JsonValueKind.String ? value.GetString()! : throw new InvalidDataException("a value is not a string");

    static string NonEmptyString(JsonElement value) =>
        StringValue(value) is { Length: > 0 } text ? text : throw new InvalidDataException("a property ID is empty");

    /// <summary>
    /// 리포트의 바이트: 두 칸 들여쓰기, LF만, 줄바꿈 하나로 끝. 맨 앞 멤버는 "session"(판정한 세션)이고, 관문을 끄면 그 뒤에
    /// "gates": "off"를 둔다.
    /// 항목의 필드 순서는 id, covers, verdict, red, reproduced, counterexample, exception, replay, signature, stale, seed. covers는 ID 목록의 것을 그대로 옮기고
    /// 판정과 관계없이 싣는다(Q425). 결과 파일의 covers는 모양만 검사하고 쓰지 않는다.
    /// covers 바로 뒤의 generated는 본문이 닿는, 다른 소스 생성기가 쓴 코드의 이름이다. 그 코드가 바뀌면 사용자 소스가 그대로여도 본문의 뜻이 달라질 수 있음을 알리고, 판정은 바꾸지
    /// 않는다. 닿는 것이 없으면 필드도 없다(#205).
    /// 틀린 코드에서 낸 답은 verdict 바로 뒤에 stubs, notRejected, notTried, alwaysBlank 순으로 싣고, stubs 말고는 없으면 필드도 없다(#226).
    /// 문자열은 따옴표, 역슬래시, 제어 문자, 짝 없는 서로게이트만 이스케이프한다. ID의 '+'나 한글은 그대로 둔다.
    /// </summary>
    static string Json(List<Entry> entries, bool gates, Evidence evidence, string session)
    {
        var json = new StringBuilder("{\n  \"session\": ").Append(Quote(session)).Append(",\n");
        if (!gates) json.Append("  \"gates\": \"off\",\n");
        json.Append("  \"properties\": [");
        for (var i = 0; i < entries.Count; i++)
        {
            var (id, outcome, verdict, red, answer) = entries[i];
            json.Append(i == 0 ? "\n" : ",\n").Append("    {\n");
            List<string> fields = [Field("id", Quote(id))];
            if (evidence.CoversOf(id) is { } requirements) fields.Add(Field("covers", Strings(requirements)));
            if (evidence.GeneratedOf(id) is { } generated) fields.Add(Field("generated", Strings(generated)));
            fields.Add(Field("verdict", Quote(verdict)));
            if (answer is not null) fields.AddRange(Answer(answer));
            if (red is not null) fields.Add(Field("red", Quote(red)));
            if (outcome is not null)
            {
                if (outcome.NotReproduced) fields.Add(Field("reproduced", "false"));
                if (outcome.Counterexample is { } values)
                    fields.Add(Field("counterexample", Strings(values)));
                if (outcome.Exception is { } exception) fields.Add(Field("exception", Quote(exception)));
                if (outcome.Replay is { } replay) fields.Add(Field("replay", Quote(replay)));
                if (outcome.Signature is { } signature) fields.Add(Field("signature", Quote(signature)));
                if (outcome.Stale) fields.Add(Field("stale", "true"));
                if (outcome.Seed is { } seed) fields.Add(Field("seed", Quote(seed)));
            }

            json.Append(string.Join(",\n", fields)).Append("\n    }");
        }

        return json.Append(entries.Count == 0 ? "]\n}\n" : "\n  ]\n}\n").ToString();
    }

    static IEnumerable<string> Answer(Rejection answer)
    {
        yield return Field("stubs", Object(6, [("rejected", Number(answer.Rejected)), ("total", Number(answer.Total))]));
        if (answer.NotRejected.Count > 0)
            yield return Field("notRejected", "[\n" + string.Join(",\n", answer.NotRejected.Select(s => "        " + Object(8, [("stub", Quote(s.Stub)), ("reason", Quote(s.Reason)), ("detail", Quote(s.Detail))]))) + "\n      ]");
        if (answer.NotTried is { } untried) yield return Field("notTried", Object(6, [("reason", Quote(untried.Reason)), ("detail", Quote(untried.Detail))]));
        if (answer.AlwaysBlank.Count > 0) yield return Field(Rejections.AlwaysBlank, Strings(answer.AlwaysBlank));
    }

    static string Field(string name, string value) => "      " + Quote(name) + ": " + value;

    /// <summary>멤버마다 한 줄인 객체. <paramref name="indent"/>는 닫는 괄호의 들여쓰기다.</summary>
    static string Object(int indent, (string Name, string Value)[] members)
    {
        var margin = new string(' ', indent);
        return "{\n" + string.Join(",\n", members.Select(m => $"{margin}  {Quote(m.Name)}: {m.Value}")) + $"\n{margin}}}";
    }

    static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>항목 안의 문자열 배열: 원소마다 한 줄.</summary>
    static string Strings(IReadOnlyList<string> values) =>
        values.Count == 0 ? "[]" : "[\n" + string.Join(",\n", values.Select(v => "        " + Quote(v))) + "\n      ]";

    static string Quote(string text)
    {
        var quoted = new StringBuilder(text.Length + 2).Append('"');
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            var lone = (char.IsHighSurrogate(c) && !(i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])))
                || (char.IsLowSurrogate(c) && !(i > 0 && char.IsHighSurrogate(text[i - 1])));
            quoted.Append(c switch
            {
                '"' => "\\\"",
                '\\' => "\\\\",
                '\n' => "\\n",
                '\r' => "\\r",
                '\t' => "\\t",
                '\b' => "\\b",
                '\f' => "\\f",
                _ when c < ' ' || lone => string.Create(CultureInfo.InvariantCulture, $"\\u{(int)c:x4}"),
                _ => c.ToString(),
            });
        }

        return quoted.Append('"').ToString();
    }
}
