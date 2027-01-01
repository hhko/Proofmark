using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;

namespace Proofmark.Cli;

/// <summary>
/// 스택 추적이 만드는 사용자의 특성(#362). 비동기 메서드나 반복기에서 난 예외의 자리를 적을 때 .NET은 그 상태 기계의 바깥 클래스에서 메서드마다 <c>StateMachineAttribute</c>를 찾고, 그것을 물려받은 특성도 만든다
/// (.NET 11.0.1의 StackTrace.TryResolveStateMachineMethod). 단언이 떨어지면 엔진과 테스트 프레임워크도 스택 추적을 읽으므로, 코드가 그것을 읽는지는 따지지 않는다.
/// </summary>
internal sealed partial class ClosedCode
{
    /// <summary>특성의 생성자마다, 스택 추적이 만드는 것이면 그 특성의 형식.</summary>
    readonly Dictionary<(Code, EntityHandle), Node?> marks = [];

    /// <summary>이 형식의 메서드에 그런 특성이 있으면 특성의 메서드를 모두 더한다. 생성자와, 이름 있는 인자가 채우는 속성이 불린다. 어셈블리를 찾을 수 없는 특성은 .NET도 만들지 못한다.</summary>
    string? AddMarks(Code code, TypeDefinition type, List<Node> next)
    {
        foreach (var method in type.GetMethods())
            foreach (var attribute in code.Reader.GetMethodDefinition(method).GetCustomAttributes())
            {
                var constructor = code.Reader.GetCustomAttribute(attribute).Constructor;
                if (!marks.TryGetValue((code, constructor), out var mark)) marks[(code, constructor)] = mark = NodeOf(code, MarkOf(code.Reader, constructor)) is { } found && IsOfStates(found) ? found : null;
                if (mark is { } used && AddLoadedWith(used) is { } wrong) return wrong;
                for (var at = mark; at is { } made; at = NodeOf(made.Code, Definition(made).BaseType)) next.AddRange(Definition(made).GetMethods().Select(one => new Node(made.Code, one)));
            }

        return null;

        string? AddLoadedWith(Node mark)
        {
            var (reason, starts) = LoadedWith(mark);
            next.AddRange(starts);
            return reason;
        }
    }

    /// <summary>
    /// 형식과 그 속성과 필드에 붙은 특성이 싣는 것. 특성 하나를 찾으면 .NET은 그 자리에 붙은 특성의 형식을 모두 싣는다. 누가 찾는지는 따지지 않는다: 열거형을 글로 바꿀 때와 추적을 적을 때는 .NET이,
    /// 값을 견줄 때는 테스트 도구가 찾고(xUnit의 Equivalent는 속성에서, NUnit의 UsingPropertiesComparer는 형식에서), 도구의 새 판은 다른 자리에서 찾을 수 있다.
    /// </summary>
    string? AddMarked(Code code, TypeDefinition type, List<Node> next)
    {
        var reader = code.Reader;
        if (AddMarked(code, type.GetCustomAttributes(), next) is { } wrong) return wrong;
        foreach (var property in type.GetProperties())
            if (AddMarked(code, reader.GetPropertyDefinition(property).GetCustomAttributes(), next) is { } other) return other;
        foreach (var field in type.GetFields())
            if (AddMarked(code, reader.GetFieldDefinition(field).GetCustomAttributes(), next) is { } other) return other;
        return null;
    }

    string? AddMarked(Code code, CustomAttributeHandleCollection attributes, List<Node> next)
    {
        var reader = code.Reader;
        foreach (var constructor in attributes.Select(one => reader.GetCustomAttribute(one).Constructor))
        {
            // 형식을 찾을 수 없는 특성은 .NET도 싣지 못하고 넘어간다.
            var mark = MarkOf(reader, constructor);
            if (mark.Kind == HandleKind.TypeReference && NodeOf(code, mark) is null && IsLost(code, (TypeReferenceHandle)mark)) continue;
            if (AddLoaded(code, MetadataTokens.GetToken(constructor), next) is { } reason) return reason;
        }

        return null;
    }

    /// <summary>
    /// 돌 수 있는 메서드는 모두 예외의 추적에 나올 수 있고, 추적을 글로 적으면 .NET이 그 메서드와 그것을 적은 클래스에 붙은 특성의 형식을 모두 싣는다(StackTraceHidden을 찾는다).
    /// 물려받은 특성은 찾지 않으므로 기반 클래스, 바깥 클래스, 재정의된 메서드의 것은 싣지 않는다. 상태 기계만은 바깥 클래스의 메서드를 차례로 보며 제 메서드를 찾고,
    /// 그때 이웃의 상태 기계까지 싣는다(특성의 인자이다). 찾으면 멈추지만 순서는 따지지 않는다. .NET 11.0.0에서 돌려 확인했다.
    /// </summary>
    string? AddTraced(Code code, MethodDefinition method, List<Node> next)
    {
        var reader = code.Reader;
        var owner = reader.GetTypeDefinition(method.GetDeclaringType());
        // 클래스의 것은 그 형식을 볼 때 센다.
        if (AddMarked(code, method.GetCustomAttributes(), next) is { } wrong) return wrong;
        if (owner.GetDeclaringType() is not { IsNil: false } outer || !IsOfSteps(owner)) return null;
        foreach (var beside in reader.GetTypeDefinition(outer).GetMethods())
            if (AddMarked(code, reader.GetMethodDefinition(beside).GetCustomAttributes(), next) is { } other) return other;
        foreach (var beside in reader.GetTypeDefinition(outer).GetNestedTypes())
            if (IsOfSteps(reader.GetTypeDefinition(beside)) && AddLoaded(code, MetadataTokens.GetToken(beside), next) is { } other) return other;
        return null;

        bool IsOfSteps(TypeDefinition type) => type.GetInterfaceImplementations().Select(i => reader.GetInterfaceImplementation(i).Interface).Any(IsStep);

        bool IsStep(EntityHandle type) => IsOfFramework(code, type, "System.Runtime.CompilerServices", "IAsyncStateMachine") || IsOfFramework(code, type, "System.Collections", "IEnumerator");
    }

    /// <summary>StateMachineAttribute를 물려받은 특성인가. .NET에서 그것을 물려받은 것들은 다시 물려받을 수 없다.</summary>
    bool IsOfStates(Node mark)
    {
        var above = Definition(mark).BaseType;
        return NodeOf(mark.Code, above) is { } found ? IsOfStates(found) : IsOfFramework(mark.Code, above, "System.Runtime.CompilerServices", "StateMachineAttribute");
    }

    static TypeDefinition Definition(Node type) => type.Code.Reader.GetTypeDefinition((TypeDefinitionHandle)type.Handle);
}
