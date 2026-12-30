using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Proofmark.Generators;

/// <summary>
/// 완성된 코드(사용자 소스와 모든 소스 생성기의 출력)에서 본 property와 진입점 호출(#205). 생성기가 사용자 소스를 보는 함수로 같은 것을 다시 본다.
/// 다른 생성기가 쓴 코드가 없으면 생성기의 판정과 같다. 있으면 생성기가 몰랐던 이름이 풀리므로, 생성기가 등록한 property가 정말 규칙에 맞는지, 맞는 property가 모두 등록되었는지 여기서
/// 정해진다.
/// </summary>
internal sealed class CompleteCode
{
    readonly Compilation compilation;
    readonly List<PropositionModel> propositions = [];
    readonly List<CallModel> calls = [];
    readonly HashSet<string> baseTypes = [with(StringComparer.Ordinal)];

    /// <summary>이 컴파일의 [Proposition] 메서드의 ID.</summary>
    public HashSet<string> Ids { get; }

    /// <summary>
    /// [Proposition] 메서드 안의 진입점 호출마다 컴파일러가 정한 가로챌 위치와, 그 property의 ID. 컴파일 오류로 바인딩되지 않은 호출도 든다. 생성기는 그것이 오류인지 모르고 가로챈다.
    /// </summary>
    public Dictionary<(int Version, string Data), (string Entry, string Id)> Interceptable { get; } = [];

    public CompleteCode(Compilation compilation, CancellationToken cancellationToken)
    {
        this.compilation = compilation;
        HashSet<string> seen = [with(StringComparer.Ordinal)];
        foreach (var tree in compilation.SyntaxTrees)
        {
            SemanticModel? model = null;
            foreach (var node in tree.GetRoot(cancellationToken).DescendantNodes())
            {
                if (node is MethodDeclarationSyntax { AttributeLists.Count: > 0 })
                {
                    model ??= compilation.GetSemanticModel(tree);
                    // 부분 메서드는 두 선언이 property 하나다.
                    if (model.GetDeclaredSymbol(node, cancellationToken) is IMethodSymbol method && PropositionGenerator.PropositionAttributeOf(method) is { } attribute
                        && PropositionGenerator.Describe(method, attribute, node) is var property && seen.Add(property.Key)) propositions.Add(property);
                }
                else if (PropositionGenerator.IsEntryCall(node))
                {
                    model ??= compilation.GetSemanticModel(tree);
                    if (PropositionGenerator.DescribeCall((InvocationExpressionSyntax)node, model, cancellationToken) is { } call) calls.Add(call);
                }
                else if (PropositionGenerator.IsDerivedClass(node))
                {
                    model ??= compilation.GetSemanticModel(tree);
                    if (PropositionGenerator.DerivedFrom(node, model, cancellationToken) is { } baseType) baseTypes.Add(baseType);
                }
            }
        }

        var ids = propositions.Where(p => p.Id is not null).ToDictionary(p => p.Key, p => p.Id!, StringComparer.Ordinal);
        Ids = [with(StringComparer.Ordinal), .. ids.Values];
        foreach (var call in calls)
            if (call is { Data: { } data, OwnerKey: { } owner } && ids.TryGetValue(owner, out var id)) Interceptable[(call.Version, data)] = (call.Entry, id);
    }

    /// <summary>
    /// 완성된 코드가 어긴 규칙과, 규칙에 맞지만 등록되지 않은 property(PMG013). 풀리지 않는 이름이 남은 property는 컴파일러가 그 오류를 이미 알리므로 말하지 않는다.
    /// 생성기가 이미 오류를 냈으면 아무것도 내지 않는다. 같은 오류를 두 번 알리지 않고, 컴파일러가 생성기의 오류에서 멈추는 것과 편집기가 같아진다.
    /// </summary>
    public IEnumerable<Diagnostic> Check(GeneratorOutput output)
    {
        if (output.Reported) yield break;
        var judged = Judgement.Of(propositions, calls, baseTypes, complete: true);
        foreach (var violation in judged.Violations) yield return violation.At(PropositionGenerator.InSource(violation.Where, compilation));
        foreach (var (property, call) in judged.Valid)
        {
            if (WhyNotRegistered(property, call, output) is not { } reason) continue;
            // 생성기가 [Proposition] 메서드를 보았으면 그 이름을, 못 보았으면 호출을 가리킨다. 부분 메서드의 다른 쪽을 생성기가 썼어도 사용자가 쓴 쪽을 가리키게 된다.
            var where = output.UnresolvedPart(property.Key) is null ? call.Where : property.Where;
            yield return Diagnostic.Create(Rules.NotRegistered, PropositionGenerator.InSource(where, compilation), property.Id, reason);
        }
    }

    static string? WhyNotRegistered(PropositionModel property, CallModel call, GeneratorOutput output)
    {
        if (!output.Exists) return "The Proofmark source generator did not finish: look for warning CS8785";
        var entry = Parts.Call + " to Prop." + call.Entry;
        if (call.Binding == Binding.Late) return entry + " has a dynamic argument, so the call is bound only when it runs. Give the argument a static type";
        return output.MissingPart(property, call) is { } part
            ? (part == Parts.Call ? entry : part) + " depends on code that another source generator writes, and source generators cannot see each other's output. Write that part in your own source"
            : null;
    }
}
