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
/// </summary>
internal static class LibraryBlocks
{
    /// <summary>블록을 싣는 AssemblyMetadata의 키.</summary>
    public const string Key = "Proofmark.Propositions";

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
                    || arguments[0].Value is not Key || arguments[1].Value is not string block) continue;
                var name = block.Split('\n')[0];
                if (name == own || !visible.Contains(name)) blocks.Add(block);
            }
        }

        return string.Join(Separator.ToString(), blocks);
    }

    /// <summary>
    /// 빌드 표지: 이름이 같은 두 빌드를 가른다. 대상 프레임워크와 플랫폼(사람이 읽는 부분), 그리고 전처리 기호, 최적화, 분석기를 껐는지, property마다의
    /// ID와 코드 해시와 요구사항 ID를 해시한 값이다. 빌드의 MVID는 쓸 수 없다. 참조하는 프로젝트가 컴파일할 때 보는 참조 어셈블리(obj/ref)는 실제 빌드와 MVID가
    /// 다르다. property가 닿지 않는 코드만 다른 두 빌드는 가르지 못한다. 그런 고침은 참조 어셈블리를 바꾸지 않아, 참조하는 프로젝트도 다시 빌드되지 않는다.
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
