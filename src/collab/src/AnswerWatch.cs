using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Proofmark.Cli;

/// <summary>제품 메서드 하나를 보는 자리. 번호는 <see cref="WatchedProduct.Methods"/>에서의 차례다.</summary>
/// <param name="Assembly">있는 어셈블리의 단순 이름.</param>
/// <param name="Row">MethodDef의 행 번호.</param>
/// <param name="Name">사용자에게 보일 이름. 자리마다 다르다.</param>
internal sealed record WatchedMethod(string Assembly, int Row, string Name);

/// <summary>답을 보게 한 제품. 어셈블리는 받은 제품과 같은 순서이고, 볼 메서드가 없는 것은 받은 그대로다.</summary>
internal sealed record WatchedProduct(IReadOnlyList<StubbedAssembly> Assemblies, IReadOnlyList<WatchedMethod> Methods);

/// <summary>
/// 원래 코드로 부르는 동안 제품 메서드의 답을 보게 한다(#226). 테스트 코드가 직접 부르는 메서드의 본문에서 답을 돌려주는 자리마다 <see cref="Answers.Tell"/>을 끼운다. 부르는 쪽이 아니라 불린 쪽을 고치므로
/// 인터페이스를 거친 부름과 메서드 묶음도 놓치지 않고, 끼운 것이 메서드의 맨 끝에 있어 스택의 깊이와 예외의 차례가 그대로다.
/// 보는 것은 틀리게 할 메서드(<see cref="EngineStubs"/>) 가운데 답이 있는 것뿐이다. 제품이 스스로 부른 것도 같은 자리에서 보이므로, 그때 낸 답도 센다.
/// </summary>
internal static class AnswerWatch
{
    const byte Void = 0x01, ByRef = 0x10, Pointer = 0x0F, FunctionPointer = 0x1B, TypedReference = 0x16, NativeUnsigned = 0x19, MethodVariable = 0x1E;

    /// <param name="calls">볼 메서드: 어셈블리마다 MethodDef의 행 번호(<see cref="PlannedProperty.Calls"/>). 틀리게 하지 않는 것과 답이 없는 것이 있어도 된다.</param>
    public static WatchedProduct Of(IReadOnlyList<byte[]> product, IEnumerable<IReadOnlyDictionary<string, IReadOnlyList<int>>> calls, Definitions? definitions = null)
    {
        var wanted = calls.SelectMany(static c => c).GroupBy(static c => c.Key, static c => c.Value, StringComparer.Ordinal).ToDictionary(static g => g.Key, static g => g.SelectMany(static rows => rows).ToHashSet(), StringComparer.Ordinal);
        List<(MetadataReader Reader, MethodDefinitionHandle Method)> methods = [];
        List<string> owners = [];
        List<StubbedAssembly> assemblies = [];
        List<PEReader> read = [];
        try
        {
            foreach (var (image, written) in product.Zip(EngineStubs.WrittenIn(product, definitions)))
            {
                var pe = new PEReader(new MemoryStream(image, writable: false));
                read.Add(pe);
                var reader = pe.GetMetadataReader();
                var name = reader.GetString(reader.GetAssemblyDefinition().Name);
                var watched = new StubImage(image, pe);
                var before = methods.Count;
                foreach (var method in written.Where(m => wanted.GetValueOrDefault(name)?.Contains(MetadataTokens.GetRowNumber(m)) == true))
                {
                    if (!Watch(reader, pe, watched, method, methods.Count)) continue;
                    methods.Add((reader, method));
                    owners.Add(name);
                }

                assemblies.Add(new(name, methods.Count == before ? image : watched.Build()));
            }

            return new(assemblies, [.. MethodNames.Of(methods).Select((name, i) => new WatchedMethod(owners[i], MetadataTokens.GetRowNumber(methods[i].Method), name))]);
        }
        finally
        {
            read.ForEach(static pe => pe.Dispose());
        }
    }

    /// <summary>메서드 하나를 보게 한다. 답이 없거나 볼 수 없는 답이면 거짓이고 본문은 그대로다.</summary>
    static bool Watch(MetadataReader reader, PEReader pe, StubImage image, MethodDefinitionHandle handle, int place)
    {
        var method = reader.GetMethodDefinition(handle);
        var returned = StubBody.TypesOf(reader, method).Returned;
        if (returned is [Void] or [TypedReference]) return false;
        if (EngineStubs.Unscoped(StubBody.NameOf(reader, returned)) is "System.Threading.Tasks.Task" or "System.Threading.Tasks.ValueTask") return false;
        // 런타임이 async를 맡는 메서드의 본문은 작업이 아니라 그 값을 돌려준다.
        if (((int)method.ImplAttributes & 0x2000) != 0) returned = StubBody.OnlyArgument(returned);

        var answers = image.ToolTypeRef(typeof(Answers));
        byte[] at = [0x20, .. BitConverter.GetBytes(place | StubBody.BlankOf(reader, returned))]; // ldc.i4
        byte[] code = returned switch
        {
            [ByRef, .. var target] => [.. at, 0x28, .. Told(nameof(Answers.TellPlace), target, ByRef)],
            // 포인터는 형식 인자가 되지 못한다. 수로 바꾼 것을 보이고, 원래의 것을 돌려준다.
            [Pointer or FunctionPointer, ..] => [0x25, 0xE0, .. at, 0x28, .. Told(nameof(Answers.Tell), [NativeUnsigned]), 0x26], // dup, conv.u, ..., pop
            _ => [.. at, 0x28, .. Told(nameof(Answers.Tell), returned)],
        };
        image.BeforeReturns(handle, pe.GetMethodBody(method.RelativeVirtualAddress), code, [.. at, 0x28, .. BitConverter.GetBytes(image.MemberRef(answers, nameof(Answers.Unseen), [0x00, 0x01, Void, 0x08]))]);
        return true;

        // static !!0 Tell<T>(!!0, int32)
        byte[] Told(string name, byte[] type, params byte[] by) =>
            BitConverter.GetBytes(image.MethodSpec(image.MemberRef(answers, name, [0x10, 0x01, 0x02, .. by, MethodVariable, 0x00, .. by, MethodVariable, 0x00, 0x08]), [0x0A, 0x01, .. type]));
    }
}
