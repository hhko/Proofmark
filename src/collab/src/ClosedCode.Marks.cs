using System.Reflection.Metadata;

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
        // 열거형을 글로 바꾸면 .NET이 [Flags]를 찾으며 붙은 특성의 형식을 모두 싣는다. 떨어진 단언도 값을 글로 적으므로, 틀린 코드에서만 싣는 일도 있다.
        if (IsOfFramework(code, type.BaseType, "System", "Enum"))
            foreach (var attribute in type.GetCustomAttributes())
                if (NodeOf(code, MarkOf(code.Reader, code.Reader.GetCustomAttribute(attribute).Constructor)) is { } mark && AddLoadedWith(mark) is { } wrong) return wrong;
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

    /// <summary>StateMachineAttribute를 물려받은 특성인가. .NET에서 그것을 물려받은 것들은 다시 물려받을 수 없다.</summary>
    bool IsOfStates(Node mark)
    {
        var above = Definition(mark).BaseType;
        return NodeOf(mark.Code, above) is { } found ? IsOfStates(found) : IsOfFramework(mark.Code, above, "System.Runtime.CompilerServices", "StateMachineAttribute");
    }

    static TypeDefinition Definition(Node type) => type.Code.Reader.GetTypeDefinition((TypeDefinitionHandle)type.Handle);
}
