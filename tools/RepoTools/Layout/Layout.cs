using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using RepoTools.Core;

namespace RepoTools.Layout;

/// <summary>ssot/layout.json: 폴더 정책의 단일 원천. 위치마다 분류(kind)와 목적, 재생성 방법을 담는다.</summary>
internal sealed record LayoutFile(List<LayoutEntry> Entries);

/// <param name="Kind">source(원본) · generated(생성물) · experiment(버리는 실험, 제품이 참조 금지) · record(추가만 가능한 기록) · regenerable(git 무시, 지워도 됨) · machine-local(git 무시 또는 저장소 밖)</param>
internal sealed record LayoutEntry(
    string Path,
    string Kind,
    string Purpose,
    bool External = false,
    string? Default = null,
    string? Origin = null,
    string? Regenerate = null)
{
    /// <summary>git이 추적해야 하는 분류인가. regenerable, machine-local은 무시되어야 한다.</summary>
    public bool Tracked => Kind is "source" or "generated" or "experiment" or "record";
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, ReadCommentHandling = JsonCommentHandling.Skip)]
[JsonSerializable(typeof(LayoutFile))]
internal sealed partial class LayoutJson : JsonSerializerContext;

internal static partial class Layout
{
    public static readonly string[] Kinds = ["source", "generated", "experiment", "record", "regenerable", "machine-local"];
    public const string RenderedPath = "docs/repo-layout.md";

    public static LayoutFile Load()
    {
        var path = Repo.P("ssot", "layout.json");
        if (!File.Exists(path)) throw new ToolException(Msg.T("layout.missing"));
        LayoutFile? parsed;
        try { parsed = JsonSerializer.Deserialize(File.ReadAllText(path), LayoutJson.Default.LayoutFile); }
        catch (JsonException e) { throw new ToolException(Msg.T("layout.badFormat") + e.Message); }
        var file = parsed ?? throw new ToolException(Msg.T("layout.cannotRead"));
        foreach (var e in file.Entries)
        {
            if (!Kinds.Contains(e.Kind)) throw new ToolException(Msg.T("layout.unknownKind", ("ePath", e.Path), ("kind", e.Kind), ("p", string.Join(", ", Kinds))));
            if (e.External != e.Path.StartsWith('$')) throw new ToolException(Msg.T("layout.externalPath", ("ePath", e.Path)));
            if (e.Kind == "generated" && (e.Origin is null || e.Regenerate is null)) throw new ToolException(Msg.T("layout.generatedFields", ("ePath", e.Path)));
        }
        var dup = file.Entries.GroupBy(e => e.Path, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        return dup is null ? file : throw new ToolException(Msg.T("layout.duplicatePath", ("dupKey", dup.Key)));
    }

    /// <summary>한 단계 와일드카드(*)를 실제 폴더로 펼친다. 없는 경로는 펼치지 않는다.</summary>
    public static IEnumerable<string> Expand(string pattern)
    {
        IEnumerable<string> current = [""];
        foreach (var seg in pattern.Split('/'))
            current = seg == "*"
                ? current.SelectMany(c => Directory.Exists(Repo.P(c)) ? Directory.GetDirectories(Repo.P(c)).Select(d => Join(c, System.IO.Path.GetFileName(d))) : [])
                : current.Select(c => Join(c, seg));
        return current.Where(p => File.Exists(Repo.P(p)) || Directory.Exists(Repo.P(p)));

        static string Join(string a, string b) => a.Length == 0 ? b : a + "/" + b;
    }

}
