using System;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Proofmark.Generators;

/// <summary>
/// NUnit을 참조하는 프로젝트에서 사례마다 NUnit의 기록을 떼어 놓는 생성된 메서드(#130). NUnit의 단언은 예외를 던지기 전에 실패를 지금의 테스트
/// 문맥에 적고, EnterMultipleScope 안에서는 던지지 않고 적기만 한다. 그대로 두면 축소하며 시도한 실패가 테스트 결과에 쌓이고, property를 감싼
/// 범위에서는 엔진이 실패를 보지 못한다.
/// 엔진은 테스트 프레임워크에 의존하지 않으므로(Q456), NUnit을 부르는 코드는 NUnit을 이미 참조하는 사용자 어셈블리에 생성하고 엔진에는 대리자로
/// 등록한다. 사례마다 NUnit 자신의 IsolatedContext를 쓴다. 새 문맥은 테스트와 취소 토큰을 물려받지만 결과는 비어 있고 범위 밖이라 단언이 평소처럼
/// 던진다.
/// </summary>
internal static class NUnitIsolation
{
    /// <summary>생성된 메서드의 이름. 모듈 초기화가 이 메서드를 엔진에 등록한다(PropertyRegistry.IsolateCases).</summary>
    public const string MethodName = "IsolateNUnit";

    const string Assembly = "nunit.framework";

    /// <summary>
    /// 생성된 메서드의 선언, 줄 끝은 LF. 사례 앞에서 부르면 새 문맥을 열고, 돌려받은 대리자가 사례 뒤에 닫는다. 닫을 때 적혔지만 본문 밖으로
    /// 나오지 않은 실패(본문이 잡아 삼킴, 닫지 않은 범위)가 있으면 예외로 돌려준다. NUnit은 그런 실패도 테스트의 실패로 보므로, 문맥과 함께 버리면
    /// 거짓 초록이 된다.
    /// 분석기(PMG011)가 이 글자 그대로인 메서드만 받아들이므로, 사용자 코드의 이름에 뜻이 바뀌지 않게 모든 형식을 global::로 적는다.
    /// </summary>
    public const string Method = """
        static global::System.Func<global::System.Exception?> IsolateNUnit()
                {
                    global::System.IDisposable isolated = new global::NUnit.Framework.Internal.TestExecutionContext.IsolatedContext();
                    global::NUnit.Framework.Internal.TestExecutionContext context = global::NUnit.Framework.Internal.TestExecutionContext.CurrentContext;
                    return () =>
                    {
                        global::System.Exception? unthrown = context.CurrentResult.PendingFailures > 0 ? new global::NUnit.Framework.MultipleAssertException(context.CurrentResult) : null;
                        isolated.Dispose();
                        return unthrown;
                    };
                }
        """;

    /// <summary>
    /// <see cref="Method"/>가 이 컴파일에서 컴파일되는가. 참조한 nunit.framework에서 쓸 멤버를 모두 global:: 이름으로 찾을 수 있어야 한다. 하나라도
    /// 없거나 모양이 다르면(아주 옛 NUnit, extern alias로만 참조함, 소스에 같은 이름을 선언함) 떼어 놓지 않고 NUnit이 없는 프로젝트처럼 생성한다.
    /// </summary>
    public static bool IsUsable(Compilation compilation)
    {
        // GlobalNamespace에는 extern alias로만 참조한 어셈블리가 들지 않는다.
        if (Namespace(Namespace(compilation.GlobalNamespace, "NUnit"), "Framework") is not { } framework) return false;
        if (Type(Namespace(framework, "Internal"), "TestExecutionContext", compilation) is not { } context) return false;
        if (Type(framework, "MultipleAssertException", compilation) is not { } exception) return false;

        var isolated = context.GetTypeMembers("IsolatedContext", 0).FirstOrDefault(t => IsAccessible(t, compilation));
        if (isolated is not { TypeKind: TypeKind.Class, IsAbstract: false } || !isolated.AllInterfaces.Any(i => i.SpecialType == SpecialType.System_IDisposable)
            || !isolated.InstanceConstructors.Any(c => c.Parameters.IsEmpty && IsAccessible(c, compilation))) return false;

        return Getter(context, "CurrentContext", isStatic: true, compilation) is { } current && SymbolEqualityComparer.Default.Equals(current, context)
            && Getter(context, "CurrentResult", isStatic: false, compilation) is { } result
            && Getter(result, "PendingFailures", isStatic: false, compilation) is { SpecialType: SpecialType.System_Int32 }
            && exception.InstanceConstructors.Any(c => c.Parameters.Length == 1 && IsAccessible(c, compilation) && compilation.ClassifyCommonConversion(result, c.Parameters[0].Type) is { IsImplicit: true });
    }

    /// <summary>이름 공간 안의 이름 공간. 같은 이름의 형식이 있으면 global:: 이름이 그것을 가리킬 수 있어 null이다.</summary>
    static INamespaceSymbol? Namespace(INamespaceSymbol? within, string name) =>
        within is not null && within.GetTypeMembers(name).IsEmpty ? within.GetMembers(name).OfType<INamespaceSymbol>().FirstOrDefault() : null;

    /// <summary>nunit.framework의 형식. 같은 이름으로 보이는 형식이 또 있으면(소스나 다른 참조) 어느 것인지 정할 수 없어 null이다.</summary>
    static INamedTypeSymbol? Type(INamespaceSymbol? within, string name, Compilation compilation) =>
        within?.GetTypeMembers(name, 0).Where(t => IsAccessible(t, compilation)).ToList() is { Count: 1 } found && found[0].ContainingAssembly.Name == Assembly ? found[0] : null;

    /// <summary>읽을 수 있는 속성의 형식, 없으면 null.</summary>
    static ITypeSymbol? Getter(ITypeSymbol type, string name, bool isStatic, Compilation compilation) =>
        type.GetMembers(name).OfType<IPropertySymbol>().FirstOrDefault(p => p.Parameters.IsEmpty && p.IsStatic == isStatic && p.GetMethod is { } getter && IsAccessible(getter, compilation))?.Type;

    static bool IsAccessible(ISymbol symbol, Compilation compilation) => compilation.IsSymbolAccessibleWithin(symbol, compilation.Assembly);

    /// <summary>선언이 생성기가 쓴 <see cref="Method"/> 그대로인가. 줄 끝만 맞춰 본다(생성기는 빌드하는 OS의 줄 끝을 쓴다).</summary>
    public static bool IsGenerated(SyntaxNode declaration) => string.Equals(declaration.ToString().Replace("\r\n", "\n"), Method.Replace("\r\n", "\n"), StringComparison.Ordinal);
}
