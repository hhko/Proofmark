using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Resources;

namespace Proofmark.Cli;

/// <summary>
/// 자료(.resources)의 머리에 이름만 적힌 형식. ResourceManager는 글 하나를 읽을 때도 그 이름의 reader와 ResourceSet을 만들므로, 사용자의 것이면 그 생성자가 돈다. 부르는 쪽의 IL에는 그 형식이 없다.
/// </summary>
internal sealed partial class ClosedCode
{
    /// <summary>빌드(ResourceWriter, PreserializedResourceWriter)가 머리에 적는 .NET의 형식. 글을 읽을 때 자료에 적힌 다른 형식을 만들지 않는다. Cores는 그 형식이 있는, 어느 앱에나 .NET의 것이 실리는 어셈블리다.</summary>
    static readonly HashSet<string> Readers = ["System.Resources.ResourceReader", "System.Resources.ResourceSet", "System.Resources.RuntimeResourceSet"],
        Cores = ["mscorlib", "netstandard", "System.Private.CoreLib", "System.Runtime", "System.Resources.ResourceManager"],
        Extensions = ["System.Resources.Extensions.DeserializingResourceReader", "System.Resources.Extensions.RuntimeResourceSet"];

    /// <summary>앱의 폴더에 있는, 문화권마다의 자료를 담은 어셈블리의 파일. 열쇠는 본디 어셈블리의 이름이다.</summary>
    ILookup<string, string> satellites = Array.Empty<string>().ToLookup(static f => f);

    /// <summary>어셈블리마다, 그 자료를 .NET의 형식만으로 읽는다고 할 수 없는 까닭. 없으면 null이다.</summary>
    readonly Dictionary<Code, string?> readers = [];

    /// <summary>
    /// 닫힌 코드가 자료를 읽다가 사용자의 형식을 만들 수 있으면 그 까닭. 어느 어셈블리의 자료를 읽는지는 IL로 알 수 없으므로 닿는 어셈블리를 모두 본다. 그런 자료는 드물어, 있을 때만 ResourceManager를 만드는 자리를 찾는다.
    /// </summary>
    string? ReaderIn(Node[] roots)
    {
        List<Node> nodes = [.. Reached(roots, node => seen[node].Next)];
        if (nodes.Select(static node => node.Code).Distinct().Select(NamedIn).FirstOrDefault(static name => name is not null) is not { } what) return null;
        foreach (var node in nodes.Where(static node => node.Handle.Kind == HandleKind.MethodDefinition))
            if (Tokens(node).Any(one => Calls(node.Code, MetadataTokens.EntityHandle(one.Token), static (reader, parent, called, _) => called == ".ctor" && Closed.NameOf(reader, parent) == "System.Resources.ResourceManager")))
                return $"reads resources that {what} in {PlaceOf(node.Code.Reader, (MethodDefinitionHandle)node.Handle)}";
        return null;
    }

    string? NamedIn(Code code)
    {
        if (readers.TryGetValue(code, out var known)) return known;
        string? named;
        try
        {
            named = NamedIn(code.Pe, code.Reader);
            foreach (var file in satellites[code.Name])
            {
                if (named is not null) break;
                using var pe = new PEReader(File.OpenRead(file));
                if (pe.HasMetadata) named = NamedIn(pe, pe.GetMetadataReader());
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or BadImageFormatException or InvalidOperationException or ArgumentException or OverflowException)
        {
            named = "are not in a known form";
        }

        return readers[code] = named;
    }

    static string? NamedIn(PEReader pe, MetadataReader reader)
    {
        foreach (var resource in reader.ManifestResources.Select(reader.GetManifestResource))
        {
            // 다른 파일이나 어셈블리에 있는 자료는 따라가지 않으므로, 무엇이 적혔는지 모른다.
            if (!resource.Implementation.IsNil) return "are outside their assembly";
            var all = pe.GetSectionData(pe.PEHeaders.CorHeader!.ResourcesDirectory.RelativeVirtualAddress);
            var at = checked((int)resource.Offset);
            var one = all.GetReader(at + 4, all.GetReader(at, 4).ReadInt32());
            if (NamedIn(ref one) is { } type) return type;
        }

        return null;
    }

    /// <summary>자료 하나의 머리: 표시, 판, 이름들의 길이, reader의 이름, ResourceSet의 이름. 표시가 없으면 .NET이 제 형식으로 읽는다.</summary>
    static string? NamedIn(ref BlobReader one)
    {
        if (one.RemainingBytes < 12 || one.ReadInt32() != ResourceManager.MagicNumber) return null;
        // 모르는 판이면 무엇을 만들지 모른다.
        if (one.ReadInt32() != ResourceManager.HeaderVersionNumber) return "are not in a known form";
        _ = one.ReadInt32();
        for (var i = 0; i < 2; i++) if (one.ReadUTF8(LengthOf(ref one)) is var name && !IsKnown(name)) return "name the type " + name.Split(',')[0].Trim();
        return null;

        // BinaryWriter가 글 앞에 적는 길이
        static int LengthOf(ref BlobReader from)
        {
            var (length, shift) = (0, 0);
            byte next;
            do
            {
                next = from.ReadByte();
                length |= (next & 0x7F) << shift;
                shift += 7;
            }
            while ((next & 0x80) != 0);
            return length;
        }

        // 어셈블리를 적지 않은 이름은 런타임의 핵심 어셈블리에서 찾는다.
        static bool IsKnown(string name) => name.Split(',', 3, StringSplitOptions.TrimEntries) switch
        {
            [var type] => Readers.Contains(type),
            [var type, var assembly, ..] => (Readers.Contains(type) && Cores.Contains(assembly)) || (Extensions.Contains(type) && assembly == "System.Resources.Extensions"),
            _ => false,
        };
    }
}
