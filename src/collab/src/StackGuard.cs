using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Proofmark.Cli;

/// <summary>
/// 시제품(#273): 다른 메서드를 부르는 메서드마다, 시작할 때 스택이 남았는지 보게 한다. 틀린 답을 받은 테스트의 재귀는 끝나지 않을 수 있고, .NET에서 스택이 넘치면 프로세스가 바로 끝나 이웃까지 결과를
/// 잃는다. 먼저 보면 보통 예외(InsufficientExecutionStackException)가 되어 그 사례만 끝난다. 부르지 않는 메서드는 재귀할 수 없으므로 그대로 둔다.
/// </summary>
internal static class StackGuard
{
    public static byte[] Watch(byte[] image)
    {
        using var pe = new PEReader(new MemoryStream(image, writable: false));
        var reader = pe.GetMetadataReader();
        var changed = new StubImage(image, pe);
        int? check = null;
        foreach (var handle in reader.MethodDefinitions)
        {
            var method = reader.GetMethodDefinition(handle);
            if (method.RelativeVirtualAddress == 0 || (method.ImplAttributes & MethodImplAttributes.CodeTypeMask) != MethodImplAttributes.IL || reader.StringComparer.Equals(method.Name, ".cctor")) continue;
            var body = pe.GetMethodBody(method.RelativeVirtualAddress);
            if (!DiskProbe.HasCall(body.GetILBytes()!)) continue;
            check ??= changed.MemberRef(changed.CoreTypeRef("System.Runtime.CompilerServices", "RuntimeHelpers"), "EnsureSufficientExecutionStack", [0, 0, 1]);
            changed.Before(handle, body, [0x28, .. BitConverter.GetBytes(check.Value)]);
        }

        return check is null ? image : changed.Build();
    }
}
