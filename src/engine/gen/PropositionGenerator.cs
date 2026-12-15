using Microsoft.CodeAnalysis;

namespace Proofmark.Generators;

/// <summary>[Proposition] 메서드마다 property ID를 만들어 등록하는 코드를 낸다.</summary>
[Generator(LanguageNames.CSharp)]
public sealed class PropositionGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
    }
}
