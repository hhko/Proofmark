using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;

namespace Proofmark.Generators;

/// <summary>
/// property ID의 문법(`ADR 0022`). 기본 ID는 네임스페이스를 포함한 형식 이름, 메서드 이름, 제네릭 인자 수,
/// 매개변수가 있으면 그 형식들이다. 형식은 리플렉션의 Type.ToString 표기를 따른다: 중첩은 +, 제네릭 형식은 `N과 [인자],
/// 참조 매개변수는 &amp;. 메서드의 형식 매개변수는 이름이 아니라 위치로 !!0처럼 쓴다. nullable 주석, 튜플 요소 이름, dynamic,
/// 매개변수 이름, 기본값, params는 ID를 바꾸지 않는다. 파일 경로, 줄, 언어 설정은 쓰지 않는다.
/// </summary>
internal static class PropertyIds
{
    public static string Generated(IMethodSymbol method)
    {
        var id = new StringBuilder();
        AppendDefinition(id, method.ContainingType);
        id.Append('.').Append(method.Name);
        if (method.Arity > 0) id.Append('`').Append(method.Arity);
        if (method.Parameters.Length > 0)
        {
            id.Append('(');
            for (var i = 0; i < method.Parameters.Length; i++)
            {
                if (i > 0) id.Append(',');
                var parameter = method.Parameters[i];
                AppendType(id, parameter.Type);
                if (parameter.RefKind != RefKind.None) id.Append('&');
            }

            id.Append(')');
        }

        return id.ToString();
    }

    /// <summary>형식의 전체 이름. ID에 쓰는 표기 그대로다.</summary>
    public static string NameOf(INamedTypeSymbol type)
    {
        var name = new StringBuilder();
        AppendDefinition(name, type.OriginalDefinition);
        return name.ToString();
    }

    /// <summary>명시적 ID를 쓸 수 없으면 true: 비었거나, 앞뒤가 공백이거나, 줄바꿈을 담았다.</summary>
    public static bool IsUnusable(string id) =>
        id.Length == 0 || char.IsWhiteSpace(id[0]) || char.IsWhiteSpace(id[id.Length - 1]) || id.Any(IsLineBreak);

    /// <summary>LF, CR, NEL, 줄 구분자, 문단 구분자.</summary>
    static bool IsLineBreak(char c) => c is (char)0x0A or (char)0x0D or (char)0x85 or (char)0x2028 or (char)0x2029;

    /// <summary>
    /// 형식의 정의 이름: 네임스페이스, 바깥 형식(+로 이음), 소스의 이름, 제네릭이면 `N. 파일 전용 형식도 소스의 이름을 쓴다.
    /// 메타데이터 이름에는 파일에서 나온 값이 섞이기 때문이다.
    /// </summary>
    static void AppendDefinition(StringBuilder id, INamedTypeSymbol type)
    {
        if (type.ContainingType is { } outer)
        {
            AppendDefinition(id, outer);
            id.Append('+');
        }
        else
        {
            AppendNamespace(id, type.ContainingNamespace);
        }

        id.Append(type.Name);
        if (type.Arity > 0) id.Append('`').Append(type.Arity);
    }

    static void AppendNamespace(StringBuilder id, INamespaceSymbol? ns)
    {
        if (ns is null || ns.IsGlobalNamespace) return;
        AppendNamespace(id, ns.ContainingNamespace);
        id.Append(ns.Name).Append('.');
    }

    static void AppendType(StringBuilder id, ITypeSymbol type)
    {
        switch (type)
        {
            case ITypeParameterSymbol parameter:
                id.Append(parameter.TypeParameterKind == TypeParameterKind.Method ? "!!" : "!").Append(parameter.Ordinal);
                break;
            case IArrayTypeSymbol array:
                AppendType(id, array.ElementType);
                id.Append(array.IsSZArray ? "[]" : array.Rank == 1 ? "[*]" : "[" + new string(',', array.Rank - 1) + "]");
                break;
            case IPointerTypeSymbol pointer:
                AppendType(id, pointer.PointedAtType);
                id.Append('*');
                break;
            case IDynamicTypeSymbol:
                id.Append("System.Object");
                break;
            case INamedTypeSymbol named:
                var definition = named.TupleUnderlyingType ?? named;
                AppendDefinition(id, definition.OriginalDefinition);
                var arguments = AllTypeArguments(definition);
                if (arguments.Length > 0)
                {
                    id.Append('[');
                    for (var i = 0; i < arguments.Length; i++)
                    {
                        if (i > 0) id.Append(',');
                        AppendType(id, arguments[i]);
                    }

                    id.Append(']');
                }

                break;
            default:
                id.Append(type.ToDisplayString());
                break;
        }
    }

    /// <summary>리플렉션처럼 바깥 형식의 인자부터 차례로 모은다: Outer`1+Inner`1[A,B].</summary>
    static ITypeSymbol[] AllTypeArguments(INamedTypeSymbol type) =>
        type.ContainingType is { } outer ? [.. AllTypeArguments(outer), .. type.TypeArguments] : [.. type.TypeArguments];
}
