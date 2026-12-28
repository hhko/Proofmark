namespace Proofmark.Cli;

/// <summary>
/// proofmark test가 거부하는 dotnet test 인자(#188): 지금 빌드하지 않거나 실패를 숨기는 것. 까닭과 대신할 명령을 일찍 알리는 안내일 뿐이다. 다른 길(MSBuild 속성,
/// 환경 변수, 설정 파일)로 같은 일을 해도 <see cref="ThisBuild"/>와 <see cref="ExitCodeGuard"/>가 막는다.
/// 표기는 dotnet과 Microsoft.Testing.Platform이 받는 대로 넓게 본다: 붙임표 하나나 둘, 대소문자, 값을 잇는 '='와 ':', 안쪽 <c>--</c>의 앞과 뒤, 응답 파일(<c>@파일</c>).
/// 값에 이름이 들어 있기만 한 인자(<c>-p:Note=--no-build</c>)는 거부하지 않는다.
/// </summary>
internal static class RefusedArguments
{
    const string NoBuild = "no-build";
    const string IgnoreExitCode = "ignore-exit-code";

    /// <summary>거부할 인자가 있으면 까닭과 대신할 명령을 표준 오류에 쓰고 참이다.</summary>
    public static bool Refuse(TestOptions options, TextWriter stderr)
    {
        List<string> kept = [];
        List<(string Name, string? File)> refused = [];
        var arguments = options.TestArgs;
        for (var i = 0; i < arguments.Count; i++)
        {
            var next = i + 1 < arguments.Count ? arguments[i + 1] : null;
            if (Refused(arguments[i], next, out var takesNext) is { } name)
            {
                refused.Add((name, null));
                if (takesNext) i++;
            }
            else if (InResponseFile(arguments[i], []) is { } inside) refused.Add((inside, Path.GetFileName(arguments[i][1..])));
            else kept.Add(arguments[i]);
        }

        if (refused.Count == 0) return false;
        foreach (var (name, file) in refused.Distinct())
            stderr.Write($"proofmark: {(file is null ? "" : $"the response file {file} gives ")}--{name}{(file is null ? " is refused" : ", which is refused")}: {Reason(name)}.\n");
        while (kept.Count > 0 && kept[^1] == "--") kept.RemoveAt(kept.Count - 1);
        List<string> own = [.. options.Results is { } results ? (string[])["--results", results] : [], .. options.Record ? (string[])["--record"] : [], .. options.Retrofit ? (string[])["--retrofit"] : []];
        var command = string.Join(' ', ["proofmark test", .. own.Select(Quoted), .. kept.Count > 0 ? (string[])["--"] : [], .. kept.Select(Quoted)]);
        stderr.Write($"proofmark: {(refused.Any(r => r.File is not null) ? "Take it out of the file, or run" : "Run")} this instead: {command}\n");
        return true;
    }

    static string Reason(string name) => name switch
    {
        NoBuild => "without a build, the tests run an assembly from before your last edit, and its pass says nothing about the current source",
        _ => "it turns a failed test into exit code 0, so the run would hide the failure",
    };

    /// <summary>거부하는 인자면 그 이름(붙임표 없이), 아니면 null. <paramref name="takesNext"/>는 다음 인자가 이것의 값인지다.</summary>
    static string? Refused(string argument, string? next, out bool takesNext)
    {
        takesNext = false;
        if (!argument.StartsWith('-')) return null;
        var text = argument.TrimStart('-');
        var end = text.IndexOfAny(['=', ':']);
        var given = end < 0 ? text : text[..end];
        if (((string[])[NoBuild, IgnoreExitCode]).FirstOrDefault(n => n.Equals(given, StringComparison.OrdinalIgnoreCase)) is not { } name) return null;
        if (name != NoBuild)
        {
            takesNext = end < 0 && next is not null && !next.StartsWith('-');
            return name;
        }

        // --no-build는 값을 받을 수도 있다. false면 빌드한다.
        takesNext = end < 0 && bool.TryParse(next, out _);
        var value = end >= 0 ? text[(end + 1)..] : takesNext ? next : null;
        return bool.TryParse(value, out var off) && !off ? null : name;
    }

    /// <summary>응답 파일 안(그 안의 응답 파일도)에 거부하는 인자가 있으면 그 이름. 파일이 아니거나 읽지 못하면 null이고, 그때는 dotnet도 읽지 못한다.</summary>
    static string? InResponseFile(string argument, HashSet<string> seen)
    {
        if (argument.Length < 2 || argument[0] != '@') return null;
        var path = Path.GetFullPath(argument[1..]);
        if (!File.Exists(path) || !seen.Add(path)) return null;
        try
        {
            // dotnet은 줄마다 인자 하나로, Microsoft.Testing.Platform은 공백으로 나눠 읽는다. 둘 다 본다.
            List<string> tokens = [.. File.ReadLines(path).Select(line => line.Trim()).Where(line => line.Length > 0 && line[0] != '#')
                .SelectMany(line => line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Select(token => token.Trim('"', '\''))];
            for (var i = 0; i < tokens.Count; i++)
                if ((Refused(tokens[i], i + 1 < tokens.Count ? tokens[i + 1] : null, out _) ?? InResponseFile(tokens[i], seen)) is { } name) return name;
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    static string Quoted(string argument) => argument.Length == 0 || argument.Any(char.IsWhiteSpace) ? "\"" + argument + "\"" : argument;
}
