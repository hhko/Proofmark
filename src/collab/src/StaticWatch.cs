using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Proofmark.Cli;

/// <summary>
/// 시제품: 앱의 정적 생성자가 시작과 끝을 엔진에 알리게 한다. 엔진은 앱의 정적 상태를 새로 할 때 돈 적이 있는 것만, 끝난 차례대로 다시 돌린다. 돈 적 없는 것까지 돌리면 앱이 하지
/// 않던 일(서버에 접속하기)을 하고, 차례를 모르면 아직 새로 하지 않은 형식의 옛 답을 받아 둔다.
/// </summary>
internal static class StaticWatch
{
    public static byte[] Watch(byte[] image)
    {
        using var pe = new PEReader(new MemoryStream(image, writable: false));
        if (!pe.HasMetadata) return image;
        var reader = pe.GetMetadataReader();
        StubImage? changed = null;
        foreach (var handle in reader.TypeDefinitions)
        {
            // 컴파일러의 형식(람다의 캐시)과 생성기의 형식(TUnit의 등록)에는 답이 없다.
            if (EngineStubs.IsGenerated(reader, handle)) continue;
            var type = reader.GetTypeDefinition(handle);
            foreach (var method in type.GetMethods())
            {
                var definition = reader.GetMethodDefinition(method);
                if (definition.RelativeVirtualAddress == 0 || !reader.StringComparer.Equals(definition.Name, ".cctor")) continue;
                changed ??= new StubImage(image, pe);
                var body = pe.GetMethodBody(definition.RelativeVirtualAddress);
                var (locals, count) = StubBody.LocalsOf(reader, body);
                var (own, self) = (MetadataTokens.GetToken(handle), MetadataTokens.GetToken(method));
                if (type.GetGenericParameters().Count is > 0 and var arguments)
                {
                    own = changed.TypeSpec(StubBody.Itself(reader, handle, arguments));
                    self = changed.MemberRef(own, ".cctor", [0x00, 0x00, 0x01]);
                }

                changed.WatchInitializer(method, body, locals, count, own, self);
            }
        }

        return changed?.Build() ?? image;
    }
}
