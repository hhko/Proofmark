using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

namespace Proofmark;

/// <summary>
/// 폴더의 .resources 파일을 읽는 <see cref="ResourceManager"/>를 대신한다(#317). 만들 때는 이름의 앞부분만 받고, 문화권마다의 파일은 나중에 .NET이 스스로 찾아 연다. 찾을 때마다 본 것으로 적고, 보낸 것이면 그 자리의 것을 준다
/// (<see cref="StubShadow.Opening"/>).
/// </summary>
internal sealed class StubResources : ResourceManager
{
    readonly string folder;

    StubResources(ResourceManager made, string folder)
    {
        this.folder = StubShadow.Full(folder);
        Start(this, made.BaseName, this.folder, SetOf(made));
    }

    /// <summary>폴더에서 읽는 것이 아니면 받은 그대로다.</summary>
    public static ResourceManager Of(ResourceManager made) => made.GetType() == typeof(ResourceManager) && FolderOf(made) is { } folder ? new StubResources(made, folder) : made;

    /// <summary>.NET은 폴더 안을 먼저 보고, 없으면 현재 폴더에서 본다. 보낸 것인데 거기에 없으면 그 자리를 준다: 이름만 주면 .NET이 원본을 찾는다.</summary>
    protected override string GetResourceFileName(CultureInfo culture)
    {
        var name = base.GetResourceFileName(culture);
        string? missing = null;
        foreach (var path in (string[])[Path.Combine(folder, name), name])
        {
            var place = StubShadow.Opening(path);
            if (File.Exists(place)) return Path.GetFullPath(place);
            if (place != path) missing ??= place;
        }

        return missing ?? name;
    }

    protected override ResourceSet? InternalGetResourceSet(CultureInfo culture, bool createIfNotExists, bool tryParents)
    {
        try
        {
            return base.InternalGetResourceSet(culture, createIfNotExists, tryParents);
        }
        catch (Exception error) when (StubShadow.Show(error))
        {
            throw;
        }
    }

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = ".ctor")]
    static extern void Start(ResourceManager made, string baseName, string resourceDir, Type? usingResourceSet);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_moduleDir")]
    static extern ref string? FolderOf(ResourceManager manager);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_userResourceSet")]
    static extern ref Type? SetOf(ResourceManager manager);
}
