using System.Globalization;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Proofmark.Cli;

/// <summary>
/// 구현 실행이 출력 폴더 밖에서 경로로 불러온 어셈블리(플러그인과 그 옆의 것). 감싸지 않은 코드가 stub과 함께 돌지 않게, 감싸서 사본 안에 두고 엔진이 불러올 경로를 그것으로 바꾼다
/// (<see cref="ResultFormat.StubLoadsVariable"/>). 같은 폴더의 것은 같은 폴더에 둔다: 불러온 어셈블리는 제 옆에서 다른 것을 찾는다.
/// <list type="bullet">
/// <item>제품의 사본이면 stub의 것을 둔다. 이름만 같고 다른 빌드(MVID)여도 사용자의 제품이므로, 그것도 stub으로 만든다(<see cref="Builds"/>). 원래 제품이 섞여 돌면 약한 property와 강한 property를
/// 가를 수 없다.</item>
/// <item>테스트 도구와 엔진, 감쌀 수 없거나 읽을 수 없는 것도 두지 않는다.</item>
/// </list>
/// </summary>
internal sealed class OutsideAssemblies
{
    const string Place = "proofmark-stub-assemblies";

    /// <summary>감싼 것: 사본에서 본 경로, 원래 자리, 내용.</summary>
    public List<(string Name, string From, byte[] Image)> Files { get; } = [];

    /// <summary>출력 폴더의 제품과 이름은 같고 빌드가 다른 것의 내용. stub을 만들 제품의 목록에서 출력 폴더의 것들 뒤에 온다.</summary>
    public List<byte[]> Builds { get; } = [];

    /// <summary>제품의 다른 사본: 사본에서 본 경로, 원래 자리, 그 목록의 몇째인가.</summary>
    public List<(string Name, string From, int Product)> Products { get; } = [];

    /// <summary>엔진에 넘길 (원래 경로, 사본에서 본 경로)들.</summary>
    public List<(string From, string Name)> Sent { get; } = [];

    public static OutsideAssemblies Of(TestHost host, IReadOnlyList<(string File, byte[] Image)> product, AppHooks hooks, IReadOnlySet<string> tools, Func<byte[], byte[]> wrap)
    {
        OutsideAssemblies outside = new();
        // 훅과 그 옆의 것은 이미 사본에 있다.
        foreach (var (name, from) in hooks.Files) outside.Sent.Add((FolderCopy.Real(from), name));
        List<string> folders = [];
        foreach (var file in host.Loaded)
        {
            try
            {
                var from = FolderCopy.Real(file);
                var (folder, name) = (Path.GetDirectoryName(from)!, Path.GetFileName(from));
                if (!Path.IsPathRooted(Path.GetRelativePath(host.Folder, from)) && Path.GetRelativePath(host.Folder, from).Split(Path.DirectorySeparatorChar)[0] != "..") continue;
                if (tools.Contains(name) || outside.Sent.Exists(s => string.Equals(s.From, from, StringComparison.Ordinal))) continue;
                var image = File.ReadAllBytes(from);
                var same = product.Index().Where(p => string.Equals(p.Item.File, name, StringComparison.OrdinalIgnoreCase)).Select(p => (int?)p.Index).FirstOrDefault();
                if (same is { } index && BuildOf(product[index].Image) != BuildOf(image))
                {
                    var known = outside.Builds.FindIndex(other => BuildOf(other) == BuildOf(image));
                    if (known < 0)
                    {
                        known = outside.Builds.Count;
                        outside.Builds.Add(image);
                    }

                    same = product.Count + known;
                }

                if (!folders.Contains(folder)) folders.Add(folder);
                var to = Path.Combine(Place, folders.IndexOf(folder).ToString(CultureInfo.InvariantCulture), name);
                if (same is { } number) outside.Products.Add((to, from, number));
                else outside.Files.Add((to, from, wrap(image)));
                outside.Sent.Add((from, to));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or BadImageFormatException or InvalidOperationException or ArgumentException or OverflowException or IndexOutOfRangeException)
            {
                // 두지 못한 것은 엔진이 불러오기 전에 막고 까닭을 알린다.
            }
        }

        return outside;
    }

    static Guid BuildOf(byte[] image)
    {
        using var pe = new PEReader(new MemoryStream(image, writable: false));
        var reader = pe.GetMetadataReader();
        return reader.GetGuid(reader.GetModuleDefinition().Mvid);
    }
}
