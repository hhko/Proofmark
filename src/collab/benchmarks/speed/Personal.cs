using System.Text.RegularExpressions;

namespace Proofmark.Benchmarks.Speed;

/// <summary>기록은 공개 저장소에 둔다. 그래서 이 컴퓨터와 사용자를 알아볼 수 있는 글자를 기록에 적지 않는다.</summary>
/// <param name="Places">이름으로 바꿔 적을 폴더와 그 이름. 겹치면 더 깊은 것이 먼저다.</param>
/// <param name="Names">컴퓨터의 이름과 사용자의 이름.</param>
internal sealed record Personal(IReadOnlyList<(string Folder, string Name)> Places, IReadOnlyList<(string Text, string Name)> Names)
{
    /// <summary>
    /// 이 컴퓨터의 것. <paramref name="work"/>는 장비가 만든 작업 폴더다. GitHub이 빌려주는 러너의 이름(runner)은 누구의 것도 아니고 기록의 까닭에 쓸 만한 낱말이라 찾지 않는다.
    /// </summary>
    public static Personal Here(string? work = null) => new(
        [.. work is null ? ((string, string)[])[] : [(work, "<work>")], (Path.TrimEndingDirectorySeparator(Path.GetTempPath()), "<temp>"), (Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "<home>")],
        Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") == "github-hosted" ? [] : [(Environment.MachineName, "<computer>"), (Environment.UserName, "<user>")]);

    /// <summary>폴더와 이름을 &lt;home&gt;, &lt;temp&gt;, &lt;user&gt; 같은 글자로 바꾼 것.</summary>
    public string Hide(string text)
    {
        foreach (var (folder, name) in Places.Where(p => p.Folder.Length > 1).OrderByDescending(p => p.Folder.Length)) text = InPath(folder).Replace(text, name);
        foreach (var (word, name) in Names) text = Word(word).Replace(text, name);
        return text;
    }

    /// <summary><paramref name="text"/>에 남아 있는 것의 종류. 기록을 쓰기 전에 전체를 한 번 더 본다. JSON은 \를 두 번 적는다.</summary>
    public IReadOnlyList<string> Found(string text)
    {
        var plain = text.Replace(@"\\", @"\", StringComparison.Ordinal);
        return [.. Places.Where(p => p.Folder.Length > 1 && InPath(p.Folder).IsMatch(plain)).Select(p => p.Name), .. Names.Where(n => Word(n.Text).IsMatch(plain)).Select(n => n.Name)];
    }

    /// <summary>폴더의 경로. 두 가지 빗금을 모두 알아본다. 앞이나 뒤에 다른 글자가 이어지면 다른 폴더다(/tmp와 &lt;place&gt;/tmp, /home/a와 /home/ab).</summary>
    static Regex InPath(string folder) => new("(?<![A-Za-z0-9_.>-])" + string.Join(@"[\\/]", folder.Split('\\', '/').Select(Regex.Escape)) + "(?![A-Za-z0-9_.-])", Ignored);

    /// <summary>한 낱말로 나온 이름. 한글 토씨가 붙은 것도 그 이름이다. 빈 이름은 아무것도 찾지 않는다.</summary>
    static Regex Word(string name) => new(name.Length == 0 ? "(?!)" : $"(?<![A-Za-z0-9_]){Regex.Escape(name)}(?![A-Za-z0-9_])", Ignored);

    const RegexOptions Ignored = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
}
