using System.Text;
using Proofmark.LlmsTxt;

// 사용법: Proofmark.LlmsTxt <check|update> <소스 목록 파일> <llms.txt>
// 소스 목록 파일의 첫 줄은 패키지 설명이고, 나머지 줄은 컴파일 항목의 경로다(LlmsTxt.targets가 쓴다).
// 종료 코드: 0 일치(또는 다시 씀), 1 커밋한 llms.txt가 공개 API와 다름, 2 사용법이나 입력 오류.
if (args is not [var mode and ("check" or "update"), var sourcesFile, var llmsTxt])
{
    Console.Error.WriteLine("usage: Proofmark.LlmsTxt <check|update> <sources file> <llms.txt>");
    return 2;
}

try
{
    var lines = File.ReadAllLines(sourcesFile);
    if (lines.Length == 0) throw new InvalidDataException($"{sourcesFile} is empty.");
    var expected = ApiDocument.Render(lines[0], [.. lines.Skip(1).Where(l => l.Length > 0).Select(l => new SourceFile(l, File.ReadAllText(l)))]);
    var committed = File.Exists(llmsTxt) ? File.ReadAllText(llmsTxt).ReplaceLineEndings("\n") : null;
    if (committed == expected) return 0;
    if (mode == "check") return 1;

    File.WriteAllText(llmsTxt, expected, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    Console.WriteLine($"Wrote {llmsTxt}");
    return 0;
}
catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
{
    Console.Error.WriteLine(e.Message);
    return 2;
}
