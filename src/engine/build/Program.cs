using System.Globalization;
using System.Text;
using Proofmark.LlmsTxt;

// 사용법:
//   Proofmark.LlmsTxt <check|update> llms.txt <소스 목록 파일> <llms.txt>
//   Proofmark.LlmsTxt <check|update> public-api.txt <어셈블리> <참조 목록 파일> <다시 만드는 명령> <public-api.txt>
// 소스 목록 파일의 첫 줄은 패키지 설명이고, 나머지 줄은 컴파일 항목의 경로다(LlmsTxt.targets가 쓴다).
// 참조 목록 파일은 어셈블리를 컴파일할 때 쓴 참조의 경로를 줄마다 담는다(PublicApi.targets가 쓴다).
// 종료 코드: 0 일치(또는 다시 씀), 1 커밋한 파일이 공개 API와 다름, 2 사용법이나 입력 오류.
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
try
{
    switch (args)
    {
        case [var mode and ("check" or "update"), "llms.txt", var sourcesFile, var llmsTxt]:
            var lines = File.ReadAllLines(sourcesFile);
            if (lines.Length == 0) throw new InvalidDataException($"{sourcesFile} is empty.");
            return Sync(mode, llmsTxt, ApiDocument.Render(lines[0], [.. lines.Skip(1).Where(l => l.Length > 0).Select(l => new SourceFile(l, File.ReadAllText(l)))]));
        case [var mode and ("check" or "update"), "public-api.txt", var assembly, var referencesFile, var command, var publicApi]:
            return Sync(mode, publicApi, PublicApi.Render(assembly, File.ReadAllLines(referencesFile).Where(l => l.Length > 0), command));
        default:
            Console.Error.WriteLine("usage: Proofmark.LlmsTxt <check|update> llms.txt <sources file> <llms.txt>");
            Console.Error.WriteLine("       Proofmark.LlmsTxt <check|update> public-api.txt <assembly> <references file> <regenerate command> <public-api.txt>");
            return 2;
    }
}
catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or BadImageFormatException)
{
    Console.Error.WriteLine(e.Message);
    return 2;
}

static int Sync(string mode, string file, string expected)
{
    var committed = File.Exists(file) ? File.ReadAllText(file).ReplaceLineEndings("\n") : null;
    if (committed == expected) return 0;
    if (mode == "check") return 1;

    File.WriteAllText(file, expected, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    Console.WriteLine($"Wrote {file}");
    return 0;
}
