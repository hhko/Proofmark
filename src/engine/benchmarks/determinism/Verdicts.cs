using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace Proofmark.Benchmarks.Determinism;

/// <summary>
/// 기준마다 results 스키마 형식의 한 줄. 판정은 장비가 release-criteria.json의 문턱과 비교해 정한다. 문턱 글자는 장비가 아는 규칙과 짝이므로,
/// 원본의 문턱이 바뀌었으면 판정을 내지 않고 멈춘다(장비를 함께 고쳐야 한다).
/// </summary>
public static class Verdicts
{
    public const string SameSeed = "det.same-seed";
    public const string ReplayToken = "det.replay-token";
    public const string NoAmbient = "det.no-ambient";

    const string Instrument = "src/engine/benchmarks/determinism";

    /// <summary>기준마다 이 장비가 판정하는 문턱: 같은 출력 100%, 같은 반례 100%, 변화 0건.</summary>
    static readonly (string Id, string Threshold)[] Thresholds = [(SameSeed, "100% 동일"), (ReplayToken, "100%"), (NoAmbient, "변화 0건")];

    /// <summary>원본의 세 기준이 이 장비를 가리키고 이 장비가 아는 문턱을 쓰는지 본다. 아니면 문제를 돌려준다.</summary>
    public static string? ThresholdProblem(string root)
    {
        var path = Path.Combine(root, "ssot", "release-criteria.json");
        if (!File.Exists(path)) return $"{path} is missing, so the thresholds cannot be checked";
        using var document = JsonDocument.Parse(File.ReadAllBytes(path));
        foreach (var (id, threshold) in Thresholds)
        {
            var criterion = document.RootElement.GetProperty("criteria").EnumerateArray().FirstOrDefault(c => c.GetProperty("id").GetString() == id);
            if (criterion.ValueKind != JsonValueKind.Object) return $"criterion {id} is not in release-criteria.json";
            if (criterion.GetProperty("instrument").GetString() != Instrument) return $"criterion {id} no longer names {Instrument} as its instrument";
            if (criterion.GetProperty("threshold").GetString() != threshold)
                return $"the threshold of {id} is no longer \"{threshold}\"; change the instrument together with the criterion";
        }

        return null;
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
