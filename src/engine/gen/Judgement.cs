using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Proofmark.Generators;

/// <summary>
/// 이 컴파일의 property를 규칙(PMG001~PMG008, PMG010, PMG012)에 비추어 본 결과. 규칙은 하나이고 두 눈으로 본다(#205).
/// 생성기는 사용자 소스만 본다. 모든 소스 생성기가 같은 입력을 받으므로 다른 생성기가 쓸 코드를 모른다. 분석기(<see cref="HiddenEntryAnalyzer"/>)는 그 코드까지 든 완성된 코드를 본다.
/// 등록에 드는 것([Proposition], ID, [Requirement], Prop.Check 호출의 위치)은 사용자 소스에 있으므로 생성기가 등록하고, 규칙에 맞는지는 분석기가 완성된 코드로 다시 본다.
/// 생성기의 눈에 풀리지 않는 이름은 다른 생성기가 쓸 코드이거나 컴파일 오류다. 어느 쪽인지 모르므로 규칙을 어겼다고 하지 않는다. 컴파일 오류면 컴파일러가 이미 설명한다(#84).
/// 그런 이름이 본문에만 있으면 등록하고, 등록에 드는 것 자체에 있으면 <see cref="Unresolved"/>에 두고 등록하지 않는다. 완성된 코드에서 풀리지 않는 이름은 컴파일 오류뿐이다.
/// </summary>
internal sealed class Judgement
{
    readonly Dictionary<string, (PropositionModel Property, CallModel Call)> valid = [with(StringComparer.Ordinal)];
    readonly Dictionary<string, string> unresolved = [with(StringComparer.Ordinal)];

    /// <summary>어긴 규칙. property와 호출을 넘긴 순서가 달라도 순서가 같다.</summary>
    public List<Violation> Violations { get; } = [];

    /// <summary>규칙에 맞는 property와 그 호출, ID의 서수 순.</summary>
    public IReadOnlyList<(PropositionModel Property, CallModel Call)> Valid { get; private set; } = [];

    /// <summary>풀리지 않는 이름 탓에 판정할 수 없는 property의 Key와 그 이름이 있는 부분(<see cref="Parts"/>).</summary>
    public IReadOnlyDictionary<string, string> Unresolved => unresolved;

    /// <param name="baseTypes">이 컴파일의 다른 클래스가 상속하는 형식의 Key.</param>
    /// <param name="complete">다른 생성기가 쓴 코드까지 든 완성된 코드인가. 생성기의 눈이면 false다.</param>
    public static Judgement Of(IEnumerable<PropositionModel> propositions, IEnumerable<CallModel> calls, IEnumerable<string> baseTypes, bool complete)
    {
        var judged = new Judgement();
        HashSet<string> derived = [with(StringComparer.Ordinal), .. baseTypes];
        var properties = propositions.OrderBy(p => p.Where.Path, StringComparer.Ordinal).ThenBy(p => p.Where.Span.Start).ToList();
        var ordered = calls.OrderBy(c => c.Where.Path, StringComparer.Ordinal).ThenBy(c => c.Where.Span.Start).ToList();
        var callsByOwner = ordered.Where(c => c.OwnerKey is not null).ToLookup(c => c.OwnerKey!, StringComparer.Ordinal);

        // 바인딩되지 않은 호출은 어디에 있든 알리지 않는다(#84). 정의가 보이지 않는 부분 메서드는 [Proposition]이 그 정의에 있을 수 있다.
        foreach (var call in ordered.Where(c => c.OwnerKey is null && c.IsBound && (complete || !c.OwnerElsewhere)))
            judged.Violations.Add(new(Rules.CallOutsideProposition, call.Where, call.Entry));

        foreach (var property in properties)
        {
            if (property.NotAMethod is { } kind)
            {
                judged.Violations.Add(new(Rules.NotAMethod, property.Where, property.Display, kind));
                continue;
            }

            var before = judged.Violations.Count;
            var shared = property.SharedBy ?? (derived.Contains(property.TypeKey!) ? "is a base class of another class in this project" : null);
            if (shared is not null) judged.Violations.Add(new(Rules.SharedType, property.Where, property.Id, TypeOf(property.TypeKey!), shared));
            if (property.InvalidId is { } literal) judged.Violations.Add(new(Rules.InvalidId, property.Where, literal, property.Display));
            if (property.AsyncVoid) judged.Violations.Add(new(Rules.AsyncVoidProposition, property.Where, property.Id));
            if (property.DisallowedParameter is { } parameter) judged.Violations.Add(new(Rules.ParameterizedProposition, property.Where, property.Id, parameter));

            var call = judged.CallOf(property, [.. callsByOwner[property.Key]], complete);
            if (judged.Violations.Count > before) continue;
            // 가로챌 수 없는 호출은 생성기가 등록하지 않고, 분석기가 규칙에 맞지만 등록되지 않은 property로 알린다.
            if (property.Unresolved is null && call is not null && (complete || call.Binding != Binding.Late)) judged.valid[property.Key] = (property, call);
            else judged.unresolved[property.Key] = property.Unresolved ?? Parts.Call;
        }

        judged.Distinguish(properties);
        judged.Valid = [.. judged.valid.Values.OrderBy(v => v.Property.Id, StringComparer.Ordinal)];
        return judged;
    }

    /// <summary>
    /// property의 진입점 호출 하나. 없거나, 둘 이상이거나, 자리가 틀리면 어긴 규칙을 적는다. 풀리지 않는 이름 탓에 알 수 없으면 적지 않고 null이다.
    /// 생성기의 눈에는 바인딩되지 않았어도 후보가 공개 진입점인 호출 하나뿐이면 그 호출이다. 본문이 다른 생성기의 코드를 쓰면 그렇게 보인다. 정말 그런지는 분석기가 본다.
    /// </summary>
    CallModel? CallOf(PropositionModel property, List<CallModel> own, bool complete)
    {
        var bound = own.Where(c => c.IsBound).ToList();
        foreach (var extra in bound.Skip(1)) Violations.Add(new(Rules.SecondCall, extra.Where, property.Id));
        foreach (var misplaced in bound.Where(c => c.Misplaced is not null)) Violations.Add(new(Rules.NotTopLevel, misplaced.Where, misplaced.Entry, property.Id, misplaced.Misplaced));

        // 완성된 코드에서 바인딩되지 않은 호출은 컴파일 오류다.
        if (complete && own.Count > bound.Count) return null;
        if (bound.Count > 0) return bound[0];
        if (!complete && own.Count > 0)
        {
            var candidates = own.Where(c => c.Binding == Binding.Candidate).ToList();
            return candidates.Count == 1 && candidates[0].Misplaced is null ? candidates[0] : null;
        }

        if (!complete && property.BodyElsewhere) return null;
        Violations.Add(new(Rules.NoCall, property.Where, property.Id));
        return null;
    }

    /// <summary>
    /// 대소문자만 다른 ID도 같다고 본다. 회귀 기억의 파일 이름이 대소문자를 무시하는 파일 시스템에서 겹치기 때문이다. 풀리지 않는 이름이 있어 알 수 없는 ID는 견주지 않는다.
    /// </summary>
    void Distinguish(List<PropositionModel> properties)
    {
        var withIds = properties.Where(p => p is { Id: not null, InvalidId: null, Unresolved: not (Parts.Id or Parts.Parameter) })
            .OrderBy(p => p.Id, StringComparer.Ordinal).ThenBy(p => p.Where.Path, StringComparer.Ordinal).ThenBy(p => p.Where.Span.Start);
        foreach (var same in withIds.GroupBy(p => p.Id!, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
        {
            var members = same.ToList();
            for (var i = 0; i < members.Count; i++)
            {
                var other = members[i == 0 ? 1 : 0];
                Violations.Add(new(Rules.DuplicateId, members[i].Where, SymbolDisplay.FormatLiteral(members[i].Id!, quote: true), SymbolDisplay.FormatLiteral(other.Id!, quote: true)));
                valid.Remove(members[i].Key);
                unresolved.Remove(members[i].Key);
            }
        }
    }

    /// <summary>문서 주석 ID("T:Shop.Tests.OrderProperties")에서 진단에 보일 형식 이름.</summary>
    static string TypeOf(string key) => key.Substring(key.IndexOf(':') + 1);
}

/// <summary>어긴 규칙 하나와 그 자리.</summary>
internal sealed class Violation(DiagnosticDescriptor rule, ValueLocation where, params object?[] arguments)
{
    public DiagnosticDescriptor Rule { get; } = rule;

    public ValueLocation Where { get; } = where;

    public Diagnostic At(Location location) => Diagnostic.Create(Rule, location, arguments);
}

/// <summary>property를 등록하는 데 드는 부분. 생성기의 눈에 그 안의 이름이 풀리지 않으면 등록하지 못한다. 값은 PMG013의 메시지에 들어가고, 호출은 부른 진입점의 이름을 붙인다.</summary>
internal static class Parts
{
    public const string Id = "Its Id";
    public const string Covers = "A requirement in its [Requirement]";
    public const string Parameter = "The type of its parameter";
    public const string Call = "Its call";
    public const string Attribute = "Its [Proposition] attribute";
}
