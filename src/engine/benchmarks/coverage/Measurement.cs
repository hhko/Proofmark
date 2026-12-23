using System.Globalization;
using System.Xml.Linq;

namespace Proofmark.Benchmarks.Coverage;

/// <summary>소스 한 줄. Branches가 0이면 갈림이 없는 줄이다.</summary>
internal sealed record Line(int Number, bool Hit, int BranchesHit, int Branches)
{
    /// <summary>
    /// 한 줄이 여러 테스트 프로젝트와 여러 클래스(람다, 제네릭)에 나온다. 어느 하나라도 지나갔으면 지나간 줄이다. 갈림은 어느 쪽으로 갔는지가
    /// 파일에 없으므로 합치지 않고 가장 많이 센 것을 쓴다. 그래서 분기 값은 실제보다 낮을 수 있고 높지는 않다.
    /// </summary>
    public Line With(Line other) =>
        (other.Branches, other.BranchesHit).CompareTo((Branches, BranchesHit)) > 0 ? other with { Hit = Hit || other.Hit } : this with { Hit = Hit || other.Hit };
}

/// <summary>파일 하나의 줄, 번호 순. Path는 저장소 루트에서 본 경로다.</summary>
internal sealed record SourceFile(string Path, IReadOnlyList<Line> Lines);

internal sealed record Count(int Hit, int Total)
{
    public int Missed => Total - Hit;

    /// <summary>내림한 백분율. 100%는 모두 지나갔을 때만 나온다.</summary>
    public string Percent => Total == 0 ? "-" : (Math.Floor(1000.0 * Hit / Total) / 10).ToString("0.0", CultureInfo.InvariantCulture) + "%";

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Percent} ({Hit}/{Total})");
}

/// <summary>어셈블리 하나 또는 전체의 파일과 세어 본 값.</summary>
internal sealed record Measured(string Name, IReadOnlyList<SourceFile> Files)
{
    public Count Lines => new(Files.Sum(f => f.Lines.Count(l => l.Hit)), Files.Sum(f => f.Lines.Count));

    public Count Branches => new(Files.Sum(f => f.Lines.Sum(l => l.BranchesHit)), Files.Sum(f => f.Lines.Sum(l => l.Branches)));
}

/// <summary>테스트 프로젝트마다 나온 cobertura 파일을 읽어 합친 것. 어셈블리 셋 중 하나라도 줄이나 분기가 빠졌거나 자식 프로세스를 세지 못했으면 읽지 않는다.</summary>
internal sealed record Measurement(IReadOnlyList<Measured> Parts, Measured All)
{
    public static readonly IReadOnlyList<(string Name, string Shown)> Assemblies =
        [("Proofmark", "Engine"), ("Proofmark.Generators", "Source generator"), ("Proofmark.Cli", "CLI")];

    public static Measurement Read(IEnumerable<string> cobertura, string root)
    {
        var packages = cobertura.SelectMany(file => XDocument.Load(file).Descendants("package")).ToLookup(p => (string?)p.Attribute("name"), StringComparer.Ordinal);
        List<Measured> parts = [];
        foreach (var (name, shown) in Assemblies)
        {
            var files = Files(packages[name].Descendants("class"), root);
            if (!files.Any(f => f.Lines.Any(l => l.Hit))) throw new NotMeasuredException($"no line of {name}.dll ran under coverage.");
            Measured part = new(shown, files);
            if (part.Branches.Total == 0) throw new NotMeasuredException($"no branch of {name}.dll was counted.");
            parts.Add(part);
        }

        // CLI의 Main은 테스트가 띄운 자식 프로세스에서만 돈다. 테스트 프로세스 안에서는 Program.Run을 부른다.
        var main = packages["Proofmark.Cli"].Descendants("class").Where(c => (string?)c.Attribute("name") == "Proofmark.Cli.Program")
            .Descendants("method").Where(m => (string?)m.Attribute("name") == "Main").Descendants("line");
        if (!main.Any(Hit)) throw new NotMeasuredException("code that runs in child processes was not counted (Proofmark.Cli.Program.Main has no hit).");

        // 엔진과 CLI가 함께 컴파일하는 파일은 전체에서 한 번만 센다.
        var all = parts.SelectMany(p => p.Files).GroupBy(f => f.Path, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new SourceFile(g.Key, Merge(g.SelectMany(f => f.Lines))));
        return new(parts, new("All product code", [.. all]));
    }

    static List<SourceFile> Files(IEnumerable<XElement> classes, string root) =>
        [.. classes.GroupBy(c => Relative((string)c.Attribute("filename")!, root), StringComparer.Ordinal)
            .Where(g => !g.Key.Contains("/obj/", StringComparison.Ordinal)) // 빌드가 만든 코드(정규식 생성기 등)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new SourceFile(g.Key, Merge(g.Descendants("line").Select(Parse))))];

    static List<Line> Merge(IEnumerable<Line> lines) => [.. lines.GroupBy(l => l.Number).OrderBy(g => g.Key).Select(g => g.Aggregate((a, b) => a.With(b)))];

    static string Relative(string file, string root)
    {
        var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
        return relative.StartsWith("src/", StringComparison.Ordinal) ? relative : throw new NotMeasuredException($"{file} is not a source file of this checkout.");
    }

    static bool Hit(XElement line) => (long)line.Attribute("hits")! > 0;

    static Line Parse(XElement line)
    {
        var number = (int)line.Attribute("number")!;
        // "50% (1/2)"
        if ((string?)line.Attribute("condition-coverage") is not { } condition) return new(number, Hit(line), 0, 0);
        var counts = condition[(condition.IndexOf('(', StringComparison.Ordinal) + 1)..^1].Split('/');
        return new(number, Hit(line), int.Parse(counts[0], CultureInfo.InvariantCulture), int.Parse(counts[1], CultureInfo.InvariantCulture));
    }
}
