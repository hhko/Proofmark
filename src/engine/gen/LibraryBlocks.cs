using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Proofmark.Generators;

/// <summary>
/// 빌드 하나의 property 목록을 담은 문자열(블록). property가 있는 어셈블리는 제 블록을 AssemblyMetadata로 싣고, 그것을 참조하는 프로젝트의 생성기가
/// 블록을 그대로 옮겨 엔진에 넘긴다. 그래서 엔진은 라이브러리를 불러오지 않고도 무엇이 돌지 않았는지 안다(Q490, Q505).
/// 첫 줄은 어셈블리 이름, 둘째 줄은 빌드 표지(<see cref="VariantOf"/>), 그 뒤는 줄마다 property ID 하나다. 탭으로 시작하는 줄은 바로 앞 ID의 요구사항
/// ID다(property ID는 공백으로 시작할 수 없다). 값 안의 역슬래시, 제어 문자, 줄을 나누는 문자, 서로게이트는 이스케이프한다.
/// 엔진의 ReferencedLibrary가 읽는다. 이미 빌드된 라이브러리 안에 남는 형식이므로, 출시한 뒤에 바꾸려면 <see cref="Key"/>도 바꾼다.
/// 어셈블리 하나에서 키는 겹치지 않는다(Q508). 제 블록은 <see cref="Key"/>이고, 옮겨 실은 블록은 <see cref="Keyed"/>가 정한 저마다 다른 키다.
/// 키를 하나씩만 읽는 도구(키로 사전을 만드는 코드 등)가 깨지지 않게 하려는 것이다.
/// </summary>
internal static class LibraryBlocks
{
    /// <summary>제 블록을 싣는 AssemblyMetadata의 키. 옮겨 실은 블록의 키는 이것과 <see cref="CopySeparator"/>로 시작한다.</summary>
    public const string Key = "Proofmark.Propositions";

    /// <summary>옮겨 실은 블록의 키에서 <see cref="Key"/> 뒤의 조각을 나누는 글자.</summary>
    const char CopySeparator = '/';

    /// <summary>
    /// 옮겨 실은 블록마다 다른 키: <see cref="Key"/>, '/', 블록의 어셈블리 이름, '/', 빌드 표지(블록의 첫 두 줄, 이스케이프한 그대로). 블록은 서수 순이고,
    /// 그래도 겹치는 키(이름과 표지가 같은 두 블록)에는 '/'와 2부터의 번호를 붙인다.
    /// </summary>
    public static IEnumerable<(string Key, string Block)> Keyed(IEnumerable<string> blocks)
    {
        HashSet<string> used = [with(StringComparer.Ordinal), Key];
        foreach (var block in blocks)
        {
            var lines = block.Split('\n');
            var key = Key + CopySeparator + lines[0] + CopySeparator + (lines.Length > 1 ? lines[1] : string.Empty);
            var unique = key;
            for (var number = 2; !used.Add(unique); number++) unique = key + CopySeparator + number.ToString(CultureInfo.InvariantCulture);
            yield return (unique, block);
        }
    }

    /// <summary>블록을 싣는 키인지: 제 블록의 <see cref="Key"/>이거나 옮겨 실은 블록의 키.</summary>
    static bool IsKey(object? key) => key is string text && (text == Key || text.StartsWith(Key + CopySeparator, StringComparison.Ordinal));

    /// <summary>블록을 잇는 글자. 블록 안의 제어 문자는 이스케이프하므로 겹치지 않는다.</summary>
    public const char Separator = '\0';

    /// <summary>이 컴파일의 블록.</summary>
    public static string Of(string assembly, string variant, IEnumerable<string> ids, IReadOnlyDictionary<string, Requirements> covers)
    {
        var block = new StringBuilder(Escape(assembly)).Append('\n').Append(Escape(variant));
        foreach (var id in ids)
        {
            block.Append('\n').Append(Escape(id));
            foreach (var requirement in covers[id].Items) block.Append("\n\t").Append(Escape(requirement));
        }

        return block.ToString();
    }

    /// <summary>
    /// 참조한 라이브러리의 블록, 서수 순. 블록은 제 어셈블리의 것이 먼저다. 라이브러리가 옮겨 실은 남의 블록은 이 컴파일이 그 어셈블리를 직접 보지 못할
    /// 때만 쓴다. 보이는 것과 다른 빌드(다른 대상 프레임워크)로 컴파일한 중간 라이브러리가 있으면, 여기서는 불러올 일이 없는 빌드이기 때문이다.
    /// </summary>
    public static string ReferencedBy(Compilation compilation)
    {
        var references = compilation.SourceModule.ReferencedAssemblySymbols;
        HashSet<string> visible = [with(StringComparer.Ordinal), .. references.Select(r => Escape(r.Identity.Name)), Escape(compilation.AssemblyName ?? string.Empty)];
        SortedSet<string> blocks = [with(StringComparer.Ordinal)];
        foreach (var library in references)
        {
            var own = Escape(library.Identity.Name);
            foreach (var attribute in library.GetAttributes())
            {
                if (attribute is not { AttributeClass.Name: "AssemblyMetadataAttribute", ConstructorArguments: { Length: 2 } arguments }
                    || !IsKey(arguments[0].Value) || arguments[1].Value is not string block) continue;
                var name = block.Split('\n')[0];
                if (name == own || !visible.Contains(name)) blocks.Add(block);
            }
        }

        return string.Join(Separator.ToString(), blocks);
    }

    /// <summary>
    /// 빌드 표지: 이름이 같은 두 빌드를 가른다. 대상 프레임워크와 플랫폼(사람이 읽는 부분), 그리고 전처리 기호, 최적화, 분석기를 껐는지, property마다의
    /// ID와 코드 해시와 요구사항 ID, 이 컴파일이 참조한 어셈블리(<see cref="AddReferences"/>)를 해시한 값이다. 빌드의 MVID는 쓸 수 없다. 참조하는 프로젝트가
    /// 컴파일할 때 보는 참조 어셈블리(obj/ref)는 실제 빌드와 MVID가 다르다. property가 닿지 않는 코드만 다른 두 빌드는 가르지 못한다. 그런 고침은 참조
    /// 어셈블리를 바꾸지 않아, 참조하는 프로젝트도 다시 빌드되지 않는다.
    /// </summary>
    public static string VariantOf(Compilation compilation, IEnumerable<string> ids, IReadOnlyDictionary<string, string?> codeHashes, IReadOnlyDictionary<string, Requirements> covers, string analyzersOff)
    {
        var framework = AssemblyAttribute(compilation, "TargetFrameworkAttribute");
        var platform = AssemblyAttribute(compilation, "TargetPlatformAttribute");
        var symbols = compilation.SyntaxTrees.Select(t => t.Options).OfType<CSharpParseOptions>().FirstOrDefault()?.PreprocessorSymbolNames ?? [];
        var text = new StringBuilder();
        void Add(string kind, string? value) => text.Append(kind).Append(Escape(value ?? "\0")).Append('\n');
        foreach (var symbol in symbols.Distinct(StringComparer.Ordinal).OrderBy(s => s, StringComparer.Ordinal)) Add("symbol ", symbol);
        Add("optimization ", compilation.Options.OptimizationLevel.ToString());
        Add("analyzers off ", analyzersOff);
        AddReferences(compilation, Add);
        foreach (var id in ids)
        {
            Add("id ", id);
            Add("code ", codeHashes[id]);
            foreach (var requirement in covers[id].Items) Add("covers ", requirement);
        }

        using var sha = SHA256.Create();
        var hex = string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(text.ToString())).Take(HashBytes).Select(b => b.ToString("x2", CultureInfo.InvariantCulture)));
        return string.Join(" ", new[] { framework, platform, hex }.Where(part => !string.IsNullOrEmpty(part)));
    }

    /// <summary>
    /// 참조한 어셈블리마다 이름과 버전(정체), 모듈 MVID, 파일 경로를 서수 순으로 더한다(M1). 같은 소스를 링크한, 이름이 같은 두 라이브러리가 서로 다른 제품을
    /// 참조하면 한 빌드로 세지 않으려는 것이다. 공개 API가 같은 두 제품은 참조 어셈블리가 바이트까지 같아(MVID도 같다) 경로만 다르다. 라이브러리를 불러오지
    /// 않고 컴파일러가 이미 읽은 메타데이터만 본다.
    /// 경로는 컴파일의 경로 대응(/pathmap, 결정적 CI 빌드)이 있으면 그것으로 바꾸고, 대응 밖의 경로(NuGet 캐시, SDK 팩)는 싣지 않는다. 그래서 대응을 준 빌드의
    /// 바이트는 폴더를 옮겨도 같다. 대응이 없으면 절대 경로를 싣는다. 그런 빌드는 PDB 경로를 이미 담으므로 잃는 것이 없다. 표지는 해시만 드러낸다.
    /// </summary>
    static void AddReferences(Compilation compilation, Action<string, string?> add)
    {
        IEnumerable<KeyValuePair<string, string>> pathMap = compilation.Options.SourceReferenceResolver is SourceFileResolver { PathMap: { IsDefaultOrEmpty: false } map } ? map : [];
        SortedSet<string> lines = [with(StringComparer.Ordinal)];
        foreach (var reference in compilation.References.OfType<PortableExecutableReference>())
        {
            if (compilation.GetAssemblyOrModuleSymbol(reference) is not IAssemblySymbol assembly) continue;
            var line = new StringBuilder(assembly.Identity.GetDisplayName());
            if (reference.GetMetadata() is AssemblyMetadata { } metadata && metadata.GetModules() is { Length: > 0 } modules)
                line.Append(' ').Append(modules[0].GetModuleVersionId().ToString("D"));
            if (Mapped(reference.FilePath, pathMap) is { } path) line.Append(' ').Append(path);
            lines.Add(line.ToString());
        }

        foreach (var line in lines) add("reference ", line);
    }

    /// <summary>경로 대응을 적용한 경로. 대응이 있는데 어느 것에도 들지 않으면 null이다. 대응이 없으면 그대로다.</summary>
    static string? Mapped(string? path, IEnumerable<KeyValuePair<string, string>> pathMap)
    {
        if (path is null) return null;
        var any = false;
        foreach (var (from, to) in pathMap.Select(p => (p.Key, p.Value)))
        {
            any = true;
            if (path.StartsWith(from, StringComparison.Ordinal)) return to + path.Substring(from.Length).Replace('\\', '/');
        }

        return any ? null : path;
    }

    /// <summary>표지에 싣는 해시의 바이트 수. 이름이 같은 어셈블리의 빌드끼리만 가르면 된다는 가설이다.</summary>
    const int HashBytes = 8;

    /// <summary>SDK가 생성한 소스에 적는 어셈블리 특성의 첫 인자. 없으면 null.</summary>
    static string? AssemblyAttribute(Compilation compilation, string name) =>
        compilation.Assembly.GetAttributes()
            .Where(a => a.AttributeClass is { ContainingType: null } type && type.Name == name && type.ContainingNamespace.ToDisplayString() == "System.Runtime.Versioning")
            .Select(a => a.ConstructorArguments.Length > 0 ? a.ConstructorArguments[0].Value as string : null)
            .FirstOrDefault();

    static string Escape(string value)
    {
        var escaped = new StringBuilder(value.Length);
        foreach (var c in value)
        {
            if (c == '\\') escaped.Append("\\\\");
            else if (char.IsControl(c) || char.IsSurrogate(c) || c is (char)0x2028 or (char)0x2029) escaped.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
            else escaped.Append(c);
        }

        return escaped.ToString();
    }
}
