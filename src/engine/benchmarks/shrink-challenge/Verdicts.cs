using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace Proofmark.Benchmarks.ShrinkChallenge;

/// <summary>
/// 기준마다 results 스키마 형식의 한 줄. 판정은 장비가 release-criteria.json의 문턱과 비교해 정한다. 문턱과 기준선 글자는 장비가 아는 규칙과 짝이므로,
/// 원본이 바뀌었으면 판정을 내지 않고 멈춘다(장비를 함께 고쳐야 한다). 결정성 장비(src/engine/benchmarks/determinism/Verdicts.cs)와 같은 방식이다.
/// </summary>
public static class Verdicts
{
    public const string Minimal = "shrink.minimal";

    const string Instrument = "src/engine/benchmarks/shrink-challenge";

    /// <summary>shrink.minimal의 문턱: 우리 과제 수가 기준선(CsCheck)의 과제 수 이상.</summary>
    const string MinimalThreshold = "minimal_tasks >= baseline";

    /// <summary>기준선 글자에 있어야 하는 것: 장비가 돌리는 CsCheck 버전과 iter.</summary>
    static readonly string[] BaselineParts = ["CsCheck 5.0.2", "iter 1e5"];

    /// <summary>원본의 shrink.minimal이 이 장비를 가리키고 이 장비가 아는 문턱과 기준선을 쓰는지 본다. 아니면 문제를 돌려준다.</summary>
    public static string? ThresholdProblem(string root)
    {
        var path = Path.Combine(root, "ssot", "release-criteria.json");
        if (!File.Exists(path)) return $"{path} is missing, so the threshold cannot be checked";
        using var document = JsonDocument.Parse(File.ReadAllBytes(path));
        var criterion = document.RootElement.GetProperty("criteria").EnumerateArray().FirstOrDefault(c => c.GetProperty("id").GetString() == Minimal);
        if (criterion.ValueKind != JsonValueKind.Object) return $"criterion {Minimal} is not in release-criteria.json";
        if (criterion.GetProperty("instrument").GetString() != Instrument) return $"criterion {Minimal} no longer names {Instrument} as its instrument";
        if (criterion.GetProperty("threshold").GetString() != MinimalThreshold)
            return $"the threshold of {Minimal} is no longer \"{MinimalThreshold}\"; change the instrument together with the criterion";
        var baseline = criterion.GetProperty("baseline").GetString() ?? "";
        return BaselineParts.FirstOrDefault(part => !baseline.Contains(part, StringComparison.Ordinal)) is { } missing
            ? $"the baseline of {Minimal} no longer says \"{missing}\"; change the instrument together with the criterion"
            : null;
    }

    /// <summary>결과 한 줄(JSON). 날짜는 UTC 날짜다.</summary>
    public static string Line(string criterion, bool pass, string commit) =>
        $$"""{"criterion":"{{criterion}}","verdict":"{{(pass ? "pass" : "fail")}}","commit":"{{commit}}","date":"{{DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}}"}""";

    /// <summary>저장소 루트: 장비의 빌드 출력에서 위로 올라가 Proofmark.slnx가 있는 폴더.</summary>
    public static string Root()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "Proofmark.slnx"))) return folder.FullName;
        }

        throw new InvalidOperationException("The repository root (the folder of Proofmark.slnx) is not above " + AppContext.BaseDirectory);
    }

    /// <summary>측정한 커밋: 주어진 값, 없으면 저장소의 HEAD, 그것도 없으면 GITHUB_SHA.</summary>
    public static string Commit(string? given, string root)
    {
        if (given is not null) return Checked(given);
        var info = new ProcessStartInfo("git") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var arg in (string[])["-C", root, "rev-parse", "HEAD"]) info.ArgumentList.Add(arg);
        try
        {
            using var git = Process.Start(info)!;
            var head = git.StandardOutput.ReadToEnd().Trim();
            git.WaitForExit();
            if (git.ExitCode == 0) return Checked(head);
        }
        catch (System.ComponentModel.Win32Exception)
        {
        }

        return Environment.GetEnvironmentVariable("GITHUB_SHA") is { Length: > 0 } sha
            ? Checked(sha)
            : throw new InvalidOperationException("Cannot tell the measured commit: git rev-parse HEAD failed and GITHUB_SHA is not set. Pass --commit <sha>.");
    }

    static string Checked(string sha) => sha.Length is >= 7 and <= 40 && sha.All(char.IsAsciiHexDigitLower)
        ? sha
        : throw new InvalidOperationException($"'{sha}' is not a commit SHA (7 to 40 lowercase hex digits).");
}
