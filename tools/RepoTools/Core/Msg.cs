using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RepoTools.Core;

/// <summary>
/// 도구 출력 문장. 문장은 코드가 아니라 tools/RepoTools/Messages/&lt;언어&gt;.json에 있다(키 → 문장 틀).
/// 언어는 환경 변수 REPOTOOLS_LANG(en, ko)로 고르고, 기본은 en이다. 고른 언어에 없는 키는 en 문장을 쓴다.
/// 문장 틀의 자리표시자는 {이름} 또는 {이름,정렬폭}이다.
///
/// 다국어 범위(이 주석과 tools/RepoTools.Tests/LanguageScopeTests.cs가 소유한다. 이유는 `ADR 0010`):
/// - 대상: 콘솔(stdout, stderr)에 쓰는 모든 문장. 검사 결과, 문제 메시지, 오류(ToolException), 도움말, 규칙 설명.
/// - 대상 아님, 저장소 문서 언어(한국어) 고정: 저장소에 파일로 쓰는 생성 문서(*Doc.cs: repo-layout.md, glossary.md,
///   decisions.md와 ADR 표시 구역, experiments.md, roadmap.md 생성 구역)와 문서에서 읽는 문법 표식(DocSyntax.cs).
/// - 대상 아님, 영어 고정: reference/ 아래 문서(SourcesDoc.cs), 도구 버그용 예외(InvalidOperationException),
///   언어 파일을 읽기 전의 메시지(MessagesException, REPOTOOLS_LANG 경고), 명령 반향("> write 경로" 같은 실행 표시).
/// - 대상 아님, 영어 고정: 빌드 진단(Directory.Build.props의 PMB, tools/StyleAnalyzers의 PMS). 컴파일러 진단의 관례를 따른다.
/// - 대상 아님: 코드 주석.
/// 테스트가 강제하는 것: 한글 리터럴은 *Doc.cs와 DocSyntax.cs에만 있고, 콘솔 출력과 ToolException에 쓰는 글자 리터럴은
/// Msg.T를 거치거나 테스트의 허용 목록(이유와 함께)에 있다. 범위를 넓힐 때는 이 주석과 그 테스트를 함께 바꾼다.
/// </summary>
internal static partial class Msg
{
    public const string Dir = "tools/RepoTools/Messages";
    public const string Default = "en";
    public const string EnvVar = "REPOTOOLS_LANG";
    public static readonly string[] Languages = ["en", "ko"];

    public static string Language => field ??= Resolve(Environment.GetEnvironmentVariable(EnvVar));

    static Dictionary<string, string> Fallback => field ??= Load(Default);
    static Dictionary<string, string> Current => field ??= Language == Default ? Fallback : Load(Language);

    static string Resolve(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return Default;
        var v = value.Trim().ToLowerInvariant();
        // 잘못된 값으로 도구가 멈추면 오류 문장도 못 읽으므로, 경고만 하고 기본 언어로 돈다.
        if (Languages.Contains(v)) return v;
        Console.Error.WriteLine($"{EnvVar}='{value}' is not one of {string.Join(", ", Languages)}; using {Default}.");
        return Default;
    }

    public static void Preload() => _ = Current.Count + Fallback.Count;

    public static Dictionary<string, string> Load(string language)
    {
        var path = Repo.P(Dir, language + ".json");
        if (!File.Exists(path)) throw new MessagesException($"{Dir}/{language}.json is missing.");
        try
        {
            return JsonSerializer.Deserialize(File.ReadAllText(path), MsgJson.Default.DictionaryStringString)
                ?? throw new MessagesException($"{Dir}/{language}.json is empty.");
        }
        catch (JsonException e) { throw new MessagesException($"{Dir}/{language}.json format error: {e.Message}"); }
    }

    [GeneratedRegex(@"\{(?<name>\w+)(?<align>,-?\d+)?\}")]
    internal static partial Regex Placeholder();

    /// <summary>키의 문장에 값을 채운다. 키가 en에도 없거나 값이 빠지면 도구 버그라서 예외를 낸다.</summary>
    public static string T(string key, params (string Name, object? Value)[] args)
    {
        var template = Current.GetValueOrDefault(key) ?? Fallback.GetValueOrDefault(key)
            ?? throw new InvalidOperationException($"Message key '{key}' is not in {Dir}/{Default}.json.");
        return Placeholder().Replace(template, m =>
        {
            var name = m.Groups["name"].Value;
            var i = Array.FindIndex(args, a => a.Name == name);
            if (i < 0) throw new InvalidOperationException($"Message '{key}' needs a value for {{{name}}}.");
            var value = Convert.ToString(args[i].Value, CultureInfo.InvariantCulture) ?? "";
            return m.Groups["align"].Success ? string.Format(CultureInfo.InvariantCulture, "{0" + m.Groups["align"].Value + "}", value) : value;
        });
    }

    /// <summary>언어 파일끼리 키와 자리표시자가 같은가(순수 함수). en이 기준이다.</summary>
    internal static List<string> Problems(Dictionary<string, string> reference, string language, Dictionary<string, string> other)
    {
        static string Names(string t) => string.Join(",", Placeholder().Matches(t).Select(m => m.Groups["name"].Value).Distinct().Order(StringComparer.Ordinal));
        List<string> problems = [];
        foreach (var k in reference.Keys.Except(other.Keys).Order(StringComparer.Ordinal)) problems.Add(T("messages.missingKey", ("file", language + ".json"), ("key", k)));
        foreach (var k in other.Keys.Except(reference.Keys).Order(StringComparer.Ordinal)) problems.Add(T("messages.extraKey", ("file", language + ".json"), ("key", k), ("reference", Default + ".json")));
        foreach (var k in reference.Keys.Intersect(other.Keys).Order(StringComparer.Ordinal))
            if (Names(reference[k]) != Names(other[k])) problems.Add(T("messages.placeholders", ("file", language + ".json"), ("key", k), ("names", Names(other[k])), ("reference", Default + ".json"), ("referenceNames", Names(reference[k]))));
        return [.. problems.Select(p => Rules.Tag(Rules.MessagesParity, p))];
    }

    /// <summary>messages check: 모든 언어 파일이 en과 같은 키, 같은 자리표시자를 갖는다.</summary>
    public static int Check(Args a)
    {
        a.Only();
        var reference = Load(Default);
        var problems = Languages.Where(l => l != Default).SelectMany(l => Problems(reference, l, Load(l))).ToList();
        foreach (var p in problems) Console.WriteLine("✗ " + p);
        Console.WriteLine(problems.Count == 0
            ? T("messages.ok", ("languages", string.Join(", ", Languages)), ("keys", reference.Count))
            : T("messages.problems", ("count", problems.Count)));
        return problems.Count == 0 ? 0 : 1;
    }

}

/// <summary>언어 파일을 읽지 못함. 이때는 문장 파일을 쓸 수 없으므로 메시지는 영어 고정이다.</summary>
internal sealed class MessagesException(string message) : Exception(message);

[System.Text.Json.Serialization.JsonSerializable(typeof(Dictionary<string, string>))]
internal sealed partial class MsgJson : System.Text.Json.Serialization.JsonSerializerContext;
