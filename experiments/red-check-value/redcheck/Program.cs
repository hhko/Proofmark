// red 검사(조건 B에서만 작업 폴더에 들어감). 작업 폴더 루트에서 `dotnet run --project redcheck`로 실행한다.
// 1. 테스트를 구현 전 stub(모든 메서드가 기본값을 돌려줌)에 대해 돌려 실패해야 한다.
// 2. 테스트를 지금 구현에 대해 돌려 통과해야 한다.
// 둘 다 만족하면 .redcheck/pass.json에 테스트 파일의 해시를 기록한다. 이후 테스트가 바뀌면 기록은 무효다.
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

var root = Directory.GetCurrentDirectory();
if (!File.Exists(Path.Combine(root, "REQUIREMENT.md")))
{
    Console.WriteLine("red-check: 작업 폴더 루트(REQUIREMENT.md가 있는 곳)에서 실행하세요.");
    return 2;
}

var scratch = Path.Combine(Path.GetTempPath(), "rc-" + Guid.NewGuid().ToString("N")[..8]);
try
{
    Copy(Path.Combine(root, "src"), Path.Combine(scratch, "src"));
    Copy(Path.Combine(root, "tests"), Path.Combine(scratch, "tests"));
    foreach (var f in new[] { "global.json", "Directory.Build.props" })
        File.Copy(Path.Combine(root, f), Path.Combine(scratch, f));
    foreach (var f in Directory.GetFiles(Path.Combine(scratch, "src", "Kata"), "*.cs", SearchOption.AllDirectories))
        File.Delete(f);
    File.Copy(Path.Combine(root, "redcheck", "stub", "Solution.cs.txt"), Path.Combine(scratch, "src", "Kata", "Solution.cs"));

    var (build, buildOut) = Run(scratch, "build", "tests/Kata.Tests");
    if (build != 0)
    {
        Console.WriteLine(buildOut);
        Console.WriteLine("red-check: 실패. 테스트가 stub에 대해 빌드되지 않습니다. 테스트는 Solution.cs의 공개 API만 쓰세요.");
        return 1;
    }
    var (onStub, stubOut) = Run(scratch, "test", "tests/Kata.Tests", "--no-build");
    if (onStub == 0)
    {
        Console.WriteLine(stubOut);
        Console.WriteLine("red-check: 실패. 테스트가 구현 전 stub에서도 통과합니다. 요구사항을 실제로 검사하는 테스트가 아닙니다.");
        return 1;
    }
    Console.WriteLine("red-check: 1/2 통과. 테스트가 stub에서 실패합니다.");

    var (onImpl, implOut) = Run(root, "test", "tests/Kata.Tests");
    if (onImpl != 0)
    {
        Console.WriteLine(implOut);
        Console.WriteLine("red-check: 실패. 테스트가 지금 구현에서 통과하지 않습니다.");
        return 1;
    }
    // 요구사항에 [R1] 같은 ID가 있으면(조건 P), ID마다 그 ID로 시작하는 테스트 메서드 이름(R1_...)이 있어야 한다.
    var ids = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(Path.Combine(root, "REQUIREMENT.md")), @"\[(R\d+)\]")
        .Select(m => m.Groups[1].Value).Distinct().ToList();
    if (ids.Count > 0)
    {
        var tests = string.Concat(Directory.GetFiles(Path.Combine(root, "tests"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj")).Select(File.ReadAllText));
        var missing = ids.Where(id => !System.Text.RegularExpressions.Regex.IsMatch(tests, $@"\b{id}_\w*\s*\(")).ToList();
        if (missing.Count > 0)
        {
            Console.WriteLine($"red-check: 실패. 요구사항 ID {string.Join(", ", missing)}를 증명하는 테스트가 없습니다. 테스트 메서드 이름을 ID로 시작하세요(예: {missing[0]}_규칙_이름).");
            return 1;
        }
        Console.WriteLine($"red-check: 요구사항 ID {ids.Count}개 모두 테스트가 있습니다.");
    }
    Directory.CreateDirectory(Path.Combine(root, ".redcheck"));
    File.WriteAllText(Path.Combine(root, ".redcheck", "pass.json"),
        $$"""{"testsSha256":"{{TestsHash(root)}}","utc":"{{DateTime.UtcNow:O}}"}""" + "\n");
    Console.WriteLine("red-check: pass. 기록했습니다. 이후 테스트를 바꾸면 다시 실행해야 합니다.");
    return 0;
}
finally
{
    try { Directory.Delete(scratch, recursive: true); }
    catch (IOException) { }
    catch (UnauthorizedAccessException) { }
}

static void Copy(string from, string to)
{
    foreach (var f in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
    {
        var rel = Path.GetRelativePath(from, f);
        if (rel.Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj")) continue;
        var target = Path.Combine(to, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(f, target);
    }
}

static (int Code, string Output) Run(string dir, params string[] args)
{
    ProcessStartInfo s = new("dotnet") { WorkingDirectory = dir, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
    foreach (var a in args) s.ArgumentList.Add(a);
    s.Environment["DOTNET_CLI_UI_LANGUAGE"] = "en";
    s.Environment["DOTNET_NOLOGO"] = "1";
    using var p = Process.Start(s)!;
    var err = p.StandardError.ReadToEndAsync();
    var output = p.StandardOutput.ReadToEnd();
    p.WaitForExit();
    return (p.ExitCode, output + err.Result);
}

/// <summary>tests/ 아래 파일(bin, obj 제외)의 경로와 내용 해시. 하니스도 같은 방식으로 계산한다.</summary>
static string TestsHash(string root)
{
    var dir = Path.Combine(root, "tests");
    var sb = new StringBuilder();
    foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories)
        .Select(f => Path.GetRelativePath(dir, f).Replace('\\', '/'))
        .Where(r => !r.Split('/').Any(p => p is "bin" or "obj"))
        .Order(StringComparer.Ordinal))
        sb.Append(f).Append('\n').Append(File.ReadAllText(Path.Combine(dir, f)).ReplaceLineEndings("\n")).Append('\n');
    return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
}
