using Microsoft.CodeAnalysis;

namespace Proofmark.Tests;

/// <summary>
/// 사용자가 쓴 다른 소스 생성기(#205). 정한 파일들을 평범한 소스 출력(RegisterSourceOutput)으로 더한다. [GeneratedRegex]나 JsonSerializerContext의
/// 생성기처럼 Proofmark 생성기와 같은 입력 컴파일을 받으므로, Proofmark 생성기는 이 출력을 보지 못한다. 초기화 출력(RegisterPostInitializationOutput)은
/// 다른 생성기에도 보이므로 쓰지 않는다. 출력이 바뀌는 경우는 같은 힌트 이름에 다른 글을 준 생성기로 흉내 낸다.
/// </summary>
internal static class OtherGenerators
{
    /// <summary>파일마다 (힌트 이름, 소스)를 더하는 생성기 하나.</summary>
    public static ISourceGenerator Adding(params (string HintName, string Source)[] files) => new Adder(files).AsSourceGenerator();

    /// <summary>파일 하나를 더하는 생성기. 힌트 이름은 "Other.g.cs"다.</summary>
    public static ISourceGenerator Adding(string source) => Adding(("Other.g.cs", source));

    sealed class Adder((string HintName, string Source)[] files) : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context) =>
            context.RegisterSourceOutput(context.CompilationProvider, (output, _) =>
            {
                foreach (var (hintName, source) in files) output.AddSource(hintName, source);
            });
    }
}
