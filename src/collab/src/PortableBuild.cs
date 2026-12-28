using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;

namespace Proofmark.Cli;

/// <summary>PDB가 적은 소스 하나: 경로를 뺀 파일 이름, 체크섬의 알고리즘(HashAlgorithmName의 이름)과 16진수 값, 내용째 실렸는지(소스 생성기의 출력), 적힌 경로.</summary>
internal sealed record CompiledSource(string Name, string Algorithm, string Checksum, bool Embedded, string Path);

/// <summary>
/// 어셈블리 파일 하나의 MVID와, 그것과 짝이 맞는 이동식 PDB가 적은 소스(#188). 어셈블리를 불러오지 않고 메타데이터만 읽는다. 어셈블리를 읽지 못하면 Mvid가,
/// 짝이 맞는 이동식 PDB가 없으면 Sources가 null이다. 체크섬이 없는 이름(#line)은 싣지 않는다.
/// </summary>
internal sealed record PortableBuild(Guid? Mvid, IReadOnlyList<CompiledSource>? Sources)
{
    /// <summary>PDB 형식이 정한, 소스를 내용째 싣는 정보의 종류.</summary>
    static readonly Guid EmbeddedSource = new("0E8A571B-6926-466E-B4AD-8AB04611F5FE");

    /// <summary>PDB 형식이 정한 체크섬 알고리즘.</summary>
    static readonly Dictionary<Guid, string> Algorithms = new()
    {
        [new("ff1816ec-aa5e-4d10-87f7-6f4963833460")] = nameof(SHA1),
        [new("8829d00f-11b8-4213-878b-770e8597ac16")] = nameof(SHA256),
        [new("d99cfeb1-8c43-444a-8a6c-b61269d2a0bf")] = nameof(SHA384),
        [new("ef2d1afc-6550-46d6-b14b-d70afe9a5566")] = nameof(SHA512),
    };

    public static Guid? MvidOf(string assembly)
    {
        try
        {
            using var pe = new PEReader(File.OpenRead(assembly));
            return ReadMvid(pe);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or BadImageFormatException)
        {
            return null;
        }
    }

    /// <summary>
    /// PDB는 어셈블리 안, 옆, <paramref name="symbols"/>(중간 산출물)의 순서로 찾는다. 옆에 앞선 빌드의 PDB가 남아 있을 수 있으므로 어셈블리가 적은 식별자와 맞는 것만 쓴다.
    /// </summary>
    public static PortableBuild Read(string assembly, string? symbols)
    {
        try
        {
            using var pe = new PEReader(File.OpenRead(assembly));
            var mvid = ReadMvid(pe);
            foreach (var place in (string?[])[null, symbols])
            {
                try
                {
                    if (!pe.TryOpenAssociatedPortablePdb(assembly, beside => Open(place ?? beside), out var provider, out _) || provider is null) continue;
                    using (provider) return new(mvid, ReadSources(provider.GetMetadataReader()));
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or BadImageFormatException)
                {
                }
            }

            return new(mvid, null);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or BadImageFormatException)
        {
            return new(null, null);
        }
    }

    static Guid? ReadMvid(PEReader pe)
    {
        if (!pe.HasMetadata) return null;
        var reader = pe.GetMetadataReader();
        return reader.GetGuid(reader.GetModuleDefinition().Mvid);
    }

    static FileStream? Open(string path) => File.Exists(path) ? File.OpenRead(path) : null;

    static List<CompiledSource> ReadSources(MetadataReader reader)
    {
        List<CompiledSource> sources = [];
        foreach (var handle in reader.Documents)
        {
            var document = reader.GetDocument(handle);
            if (document.Hash.IsNil || document.HashAlgorithm.IsNil || !Algorithms.TryGetValue(reader.GetGuid(document.HashAlgorithm), out var algorithm)) continue;
            var path = reader.GetString(document.Name);
            var embedded = reader.GetCustomDebugInformation(handle).Any(h => reader.GetGuid(reader.GetCustomDebugInformation(h).Kind) == EmbeddedSource);
            // 다른 OS에서 빌드한 경로일 수도 있어 두 구분자를 모두 본다.
            sources.Add(new(path[(path.LastIndexOfAny(['/', '\\']) + 1)..], algorithm, Convert.ToHexString(reader.GetBlobBytes(document.Hash)), embedded, path));
        }

        return sources;
    }
}
