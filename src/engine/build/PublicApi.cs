using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Proofmark.LlmsTxt;

/// <summary>
/// 컴파일한 어셈블리의 공개 API 전체를 public-api.txt로 옮긴다(Q467). 공개·보호 형식과 멤버를 숨긴 진입점과 컴파일러가 만든 것까지 C# 선언
/// 모양으로 한 줄에 하나씩 싣는다. 최상위 형식은 들여쓰지 않는다. git diff가 바뀐 멤버 위에 그 형식의 줄을 보이기 때문이다.
/// 출력은 OS, 빌드 구성, 소스의 순서와 관계없이 같은 바이트다. 순서는 이름으로 정하고, 선언한 순서는 쓰지 않는다.
/// Roslyn이 모르는 종류로 읽은 형식과 멤버를 만나면 멈춘다. 한계: 이 프로그램의 Roslyn보다 새로운 언어 기능은 멈추지 않고 컴파일러가 낮춘 모양으로
/// 실릴 수 있다. record struct는 메타데이터에 표시가 없어 struct로 싣는다.
/// </summary>
static class PublicApi
{
    const string Indent = "    ";

    const SymbolDisplayMiscellaneousOptions TypeOptions =
        SymbolDisplayMiscellaneousOptions.UseSpecialTypes
        | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier
        | SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers;

    /// <summary>형식은 네임스페이스까지 쓴다. 이름이 같은 다른 형식으로 바뀐 것도 보여야 한다.</summary>
    static readonly SymbolDisplayFormat TypeFormat = new(
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
        miscellaneousOptions: TypeOptions);

    /// <summary>선언하는 형식의 이름. 중첩 형식은 바깥 형식 안에 있으므로 자기 이름만 쓴다.</summary>
    static readonly SymbolDisplayFormat NestedTypeFormat = new(
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameOnly,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters | SymbolDisplayGenericsOptions.IncludeVariance,
        miscellaneousOptions: TypeOptions);

    static readonly SymbolDisplayFormat TopTypeFormat = new(
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters | SymbolDisplayGenericsOptions.IncludeVariance,
        miscellaneousOptions: TypeOptions);

    /// <summary>멤버에서 매개변수와 접근자 앞까지. 그 뒤는 특성과 접근 범위를 가려야 하므로 직접 쓴다.</summary>
    static readonly SymbolDisplayFormat MemberFormat = new(
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
        memberOptions: SymbolDisplayMemberOptions.IncludeAccessibility | SymbolDisplayMemberOptions.IncludeModifiers | SymbolDisplayMemberOptions.IncludeType
            | SymbolDisplayMemberOptions.IncludeRef | SymbolDisplayMemberOptions.IncludeConstantValue,
        kindOptions: SymbolDisplayKindOptions.IncludeMemberKeyword,
        miscellaneousOptions: TypeOptions);

    static readonly SymbolDisplayFormat ParameterFormat = new(
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
        parameterOptions: SymbolDisplayParameterOptions.IncludeExtensionThis | SymbolDisplayParameterOptions.IncludeModifiers | SymbolDisplayParameterOptions.IncludeType
            | SymbolDisplayParameterOptions.IncludeName | SymbolDisplayParameterOptions.IncludeDefaultValue,
        miscellaneousOptions: TypeOptions);

    /// <summary>
    /// 컴파일러와 디버거의 특성이 모인 네임스페이스. 구현의 세부이고 Debug와 Release에서 다르기도 하므로 빼고, 호출하는 쪽의 컴파일을 바꾸는
    /// <see cref="CallerAttributes"/>만 싣는다. 그 밖의 네임스페이스의 특성은 <see cref="ImplementationAttributes"/>가 아니면 모두 싣는다.
    /// </summary>
    static readonly string[] ImplementationNamespaces = ["System.Diagnostics", "System.Runtime.CompilerServices"];

    static readonly string[] CallerAttributes =
    [
        "System.Diagnostics.ConditionalAttribute",
        "System.Runtime.CompilerServices.CallerArgumentExpressionAttribute",
        "System.Runtime.CompilerServices.CallerFilePathAttribute",
        "System.Runtime.CompilerServices.CallerLineNumberAttribute",
        "System.Runtime.CompilerServices.CallerMemberNameAttribute",
        "System.Runtime.CompilerServices.CollectionBuilderAttribute",
        "System.Runtime.CompilerServices.InlineArrayAttribute",
        "System.Runtime.CompilerServices.InterpolatedStringHandlerArgumentAttribute",
        "System.Runtime.CompilerServices.InterpolatedStringHandlerAttribute",
        "System.Runtime.CompilerServices.OverloadResolutionPriorityAttribute",
        "System.Runtime.CompilerServices.UnionAttribute",
    ];

    static readonly string[] ImplementationAttributes =
    [
        "System.CodeDom.Compiler.GeneratedCodeAttribute",
        "System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverageAttribute",
        "System.Diagnostics.CodeAnalysis.SuppressMessageAttribute",
        "System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessageAttribute",
        "System.Reflection.DefaultMemberAttribute",
    ];

    /// <summary>
    /// 어셈블리와 모듈에는 버전, 커밋, 빌드 구성처럼 빌드마다 바뀌는 특성이 붙고 SDK가 더하기도 하므로, 뺄 것이 아니라 실을 것을 적는다.
    /// 기준은 참조한 프로젝트의 컴파일이나 게시(트리밍, AOT)의 경고와 결과를 바꾸는 것이다.
    /// </summary>
    static readonly string[] CallerAssemblyAttributes =
    [
        "System.CLSCompliantAttribute",
        "System.Diagnostics.CodeAnalysis.ExperimentalAttribute",
        "System.Runtime.Versioning.RequiresPreviewFeaturesAttribute",
        "System.Runtime.Versioning.SupportedOSPlatformAttribute",
        "System.Runtime.Versioning.UnsupportedOSPlatformAttribute",
    ];

    /// <summary>AssemblyMetadata 가운데 사용자의 게시가 읽는 키. 나머지 키는 저장소 주소나 커밋이다.</summary>
    static readonly string[] CallerMetadataKeys = ["IsAotCompatible", "IsTrimmable"];

    public static string Render(string assemblyPath, IEnumerable<string> referencePaths, string command)
    {
        var target = MetadataReference.CreateFromFile(assemblyPath);
        var compilation = CSharpCompilation.Create("PublicApi", references: [target, .. referencePaths.Select(p => MetadataReference.CreateFromFile(p))]);
        if (compilation.GetAssemblyOrModuleSymbol(target) is not IAssemblySymbol assembly) throw new InvalidDataException($"{assemblyPath} is not an assembly.");

        List<INamedTypeSymbol> types = [];
        AddTypes(types, assembly.GlobalNamespace);

        var text = new StringBuilder();
        text.Append("// Full public API of ").Append(assembly.Name).Append(".dll, including entry points hidden from IntelliSense.\n");
        text.Append("// Generated from the compiled assembly. Do not edit. Regenerate from the repository root:\n");
        text.Append("// ").Append(command).Append('\n');
        var lines = AssemblyLines(assembly).ToList();
        if (lines.Count > 0) text.Append('\n').AppendJoin('\n', lines).Append('\n');
        foreach (var type in types.Select(t => (Symbol: t, Name: NameOf(t, TopTypeFormat, t.TypeParameters))).OrderBy(t => t.Name, StringComparer.Ordinal))
        {
            text.Append('\n');
            WriteType(text, type.Symbol, type.Name, indent: "");
        }

        return text.ToString();
    }

    /// <summary>어셈블리와 모듈의 특성, 그리고 이 어셈블리의 이름으로 계속 쓸 수 있는 다른 어셈블리로 옮긴 형식.</summary>
    static IEnumerable<string> AssemblyLines(IAssemblySymbol assembly) =>
    [
        .. assembly.GetAttributes().Where(MattersToReferencingProjects).Select(a => $"[assembly: {Attribute(a)}]").Order(StringComparer.Ordinal),
        .. assembly.Modules.SelectMany(m => m.GetAttributes()).Where(MattersToReferencingProjects).Select(a => $"[module: {Attribute(a)}]").Order(StringComparer.Ordinal),
        .. assembly.GetForwardedTypes().Select(t => $"[assembly: System.Runtime.CompilerServices.TypeForwardedTo(typeof({(t.IsGenericType ? t.ConstructUnboundGenericType() : t).ToDisplayString(TypeFormat)}))]").Order(StringComparer.Ordinal),
    ];

    static bool MattersToReferencingProjects(AttributeData attribute) =>
        attribute.AttributeClass?.ToDisplayString(TypeFormat) is { } name
        && (CallerAssemblyAttributes.Contains(name)
            || (name == "System.Reflection.AssemblyMetadataAttribute" && attribute.ConstructorArguments is [{ Value: string key }, ..] && CallerMetadataKeys.Contains(key)));

    static void AddTypes(List<INamedTypeSymbol> types, INamespaceSymbol container)
    {
        types.AddRange(container.GetTypeMembers().Where(IsVisible));
        foreach (var child in container.GetNamespaceMembers()) AddTypes(types, child);
    }

    /// <summary>다른 어셈블리가 쓸 수 있는 선언. 보호 멤버는 상속하는 쪽에 공개된 API다.</summary>
    static bool IsVisible(ISymbol symbol) =>
        symbol.DeclaredAccessibility is Accessibility.Public or Accessibility.Protected or Accessibility.ProtectedOrInternal;

    static void WriteType(StringBuilder text, INamedTypeSymbol type, string name, string indent)
    {
        WriteAttributes(text, type, indent);
        text.Append(indent).Append(TypeLine(type, name)).Append('\n');
        if (type.TypeKind == TypeKind.Delegate) return;

        var inner = indent + Indent;
        if (type.TypeKind == TypeKind.Enum)
        {
            foreach (var member in type.GetMembers().OfType<IFieldSymbol>().Where(f => f.HasConstantValue)
                .OrderBy(f => Convert.ToDecimal(f.ConstantValue, CultureInfo.InvariantCulture)).ThenBy(f => f.Name, StringComparer.Ordinal))
            {
                WriteAttributes(text, member, inner);
                text.Append(inner).Append(CultureInfo.InvariantCulture, $"{member.ToDisplayString(NestedTypeFormat)} = {member.ConstantValue}\n");
            }

            return;
        }

        var members = type.GetMembers().Where(m => m is not INamedTypeSymbol && IsListed(m)).Select(m => (Symbol: m, Line: MemberLine(m)));
        foreach (var (symbol, line) in members.OrderBy(m => Group(m.Symbol)).ThenBy(m => m.Symbol.Name, StringComparer.Ordinal).ThenBy(m => m.Line, StringComparer.Ordinal))
        {
            WriteAttributes(text, symbol, inner);
            text.Append(inner).Append(line).Append('\n');
        }

        // extension 블록은 이름이 없고 받는 쪽으로 구별되므로 선언으로 순서를 정한다.
        var types = type.GetTypeMembers().Where(IsVisible).Select(t => (Symbol: t, Name: t.IsExtension ? ExtensionLine(t) : NameOf(t, NestedTypeFormat, t.TypeParameters)));
        foreach (var nested in types.OrderBy(t => t.Name, StringComparer.Ordinal))
            WriteType(text, nested.Symbol, nested.Name, inner);
    }

    /// <summary>
    /// 선언으로 싣는 멤버. 접근자는 속성과 이벤트의 줄에 있다. 이름에 &lt;가 있는 것(record의 복제 메서드)은 C#으로 부를 수 없고, 메타데이터에 없는
    /// struct의 기본 생성자는 Roslyn이 채운 것이다.
    /// </summary>
    static bool IsListed(ISymbol member) =>
        IsVisible(member)
        && !member.IsImplicitlyDeclared
        && !member.Name.Contains('<', StringComparison.Ordinal)
        && member is not IMethodSymbol { AssociatedSymbol: not null }
        && !IsExtensionIndexerAccessor(member);

    /// <summary>extension 블록의 인덱서는 C# 15의 것이라 Roslyn 5.0이 매개변수가 있는 속성과 보통 메서드 둘로 읽는다.</summary>
    static bool IsExtensionIndexerAccessor(ISymbol member) =>
        member.ContainingType.IsExtension
        && member.ContainingType.GetMembers().OfType<IPropertySymbol>().Any(p => new[] { p.GetMethod, p.SetMethod }.Contains(member, SymbolEqualityComparer.Default));

    static int Group(ISymbol member) => member switch
    {
        IFieldSymbol => 0,
        IMethodSymbol { MethodKind: MethodKind.Constructor } => 1,
        IPropertySymbol => 2,
        IEventSymbol => 3,
        IMethodSymbol { MethodKind: MethodKind.UserDefinedOperator or MethodKind.Conversion } => 5,
        _ => 4,
    };

    /// <summary>extension 블록은 접근 한정자가 없다. 블록의 메서드는 부르는 두 모양대로 여기와 바깥 static 형식에 모두 실린다.</summary>
    static string ExtensionLine(INamedTypeSymbol type)
    {
        return $"extension{(type.TypeParameters.IsEmpty ? "" : TypeParameters(type.TypeParameters))}({(type.ExtensionParameter is { } receiver ? Parameters([receiver]) : "")}){Constraints(type)}";
    }

    /// <summary>
    /// 이름과 형식 매개변수까지의 표시. Roslyn의 표시는 형식 매개변수의 특성을 싣지 않으므로, 선언하는 이름 바로 뒤의 목록을 특성이 있는 것으로 바꾼다.
    /// </summary>
    static string NameOf(ISymbol symbol, SymbolDisplayFormat format, ImmutableArray<ITypeParameterSymbol> typeParameters)
    {
        var parts = symbol.ToDisplayParts(format);
        if (!typeParameters.Any(p => Attributes(p.GetAttributes()).Any())) return parts.ToDisplayString();
        var name = parts.Select((p, i) => (p.Symbol, Index: i)).Last(p => SymbolEqualityComparer.Default.Equals(p.Symbol, symbol)).Index;
        var end = parts.Select(p => p.ToString()).ToList().IndexOf(">", name);
        return parts[..(name + 1)].ToDisplayString() + TypeParameters(typeParameters) + parts[(end + 1)..].ToDisplayString();
    }

    static string TypeParameters(IEnumerable<ITypeParameterSymbol> typeParameters) =>
        $"<{string.Join(", ", typeParameters.Select(p => InlineAttributes(p.GetAttributes()) + p.Variance switch
        {
            VarianceKind.In => "in ",
            VarianceKind.Out => "out ",
            _ => "",
        } + p.ToDisplayString(TypeFormat)))}>";

    static string TypeLine(INamedTypeSymbol type, string name)
    {
        if (type.IsExtension) return name;
        var access = AccessOf(type);
        if (type is { TypeKind: TypeKind.Delegate, DelegateInvokeMethod: { } invoke })
        {
            var result = invoke.ReturnsVoid ? "void" : RefKindOf(invoke) + invoke.ReturnType.ToDisplayString(TypeFormat);
            return $"{access} delegate {result} {name}({Parameters(invoke.Parameters)}){Constraints(type)}";
        }

        var kind = type.TypeKind switch
        {
            // closed는 Roslyn 5.0이 abstract로만 읽는다. 컴파일러가 남긴 특성으로 가린다.
            TypeKind.Class => (type.GetAttributes().Any(a => a.AttributeClass?.Name == "IsClosedTypeAttribute") ? "closed " : type.IsStatic ? "static " : type.IsAbstract ? "abstract " : type.IsSealed ? "sealed " : "") + (type.IsRecord ? "record" : "class"),
            TypeKind.Struct => (type.IsReadOnly ? "readonly " : "") + (type.IsRefLikeType ? "ref " : "") + (type.IsRecord ? "record struct" : "struct"),
            TypeKind.Interface => "interface",
            TypeKind.Enum => "enum",
            _ => throw new InvalidDataException($"public-api.txt does not know how to list {type}, a type of kind {type.TypeKind}."),
        };

        // 메타데이터에는 이어받은 인터페이스까지 모두 있으므로 그대로 싣는다. 쓴 순서는 API가 아니다. 내부 인터페이스는 밖에서 보이지 않는다.
        List<string> bases = [];
        if (type.TypeKind == TypeKind.Enum && type.EnumUnderlyingType is { SpecialType: not SpecialType.System_Int32 } underlying) bases.Add(underlying.ToDisplayString(TypeFormat));
        if (type is { TypeKind: TypeKind.Class, BaseType: { SpecialType: not SpecialType.System_Object } parent }) bases.Add(parent.ToDisplayString(TypeFormat));
        if (type.TypeKind != TypeKind.Enum) bases.AddRange(type.Interfaces.Where(IsVisibleOutside).Select(i => i.ToDisplayString(TypeFormat)).Order(StringComparer.Ordinal));
        return $"{access} {kind} {name}{(bases.Count > 0 ? " : " + string.Join(", ", bases) : "")}{Constraints(type)}";
    }

    /// <summary>형식과 그 형식 인수가 모두 밖에서 보이는지. 내부 형식을 인수로 받은 인터페이스도 밖에서 쓸 수 없다.</summary>
    static bool IsVisibleOutside(ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol array => IsVisibleOutside(array.ElementType),
        INamedTypeSymbol named => IsVisible(named) && (named.ContainingType is null || IsVisibleOutside(named.ContainingType)) && named.TypeArguments.All(IsVisibleOutside),
        _ => true,
    };

    static string MemberLine(ISymbol member)
    {
        var head = InterfaceModifiers(member) + NameOf(member, MemberFormat, member is IMethodSymbol { TypeParameters: var typeParameters } ? typeParameters : []);
        // decimal 상수는 메타데이터에 readonly 필드로 있어 Roslyn이 두 한정자를 함께 쓴다.
        if (member is IFieldSymbol { HasConstantValue: true, ConstantValue: decimal }) head = head.Replace(" const readonly ", " const ", StringComparison.Ordinal);
        if (member is IPropertySymbol { IsIndexer: false, Parameters.IsEmpty: false }) head = head[..^member.Name.Length] + "this";
        return member switch
        {
            IMethodSymbol method => $"{head}({Parameters(method.Parameters)}){Constraints(method)}",
            IPropertySymbol property => $"{head}{(property.Parameters.IsEmpty ? "" : $"[{Parameters(property.Parameters)}]")} {Accessors(property)}",
            // 이벤트의 접근자는 늘 둘이므로 특성이 있을 때만 쓴다.
            IEventSymbol { AddMethod: { } add, RemoveMethod: { } remove } when AccessorAttributes(add) + AccessorAttributes(remove) is { Length: > 0 } =>
                $"{head} {{ {AccessorAttributes(add)}add; {AccessorAttributes(remove)}remove; }}",
            IFieldSymbol or IEventSymbol => head,
            _ => throw new InvalidDataException($"public-api.txt does not know how to list {member}, a member of kind {member.Kind}."),
        };
    }

    /// <summary>
    /// Roslyn의 표시는 인터페이스 멤버의 한정자를 뺀다. 구현할 의무(abstract)가 생기거나 없어지는 것은 API의 변화이므로 C#의 기본(public, 인스턴스의
    /// abstract)과 다른 것을 직접 쓴다.
    /// </summary>
    static string InterfaceModifiers(ISymbol member)
    {
        if (member.ContainingType.TypeKind != TypeKind.Interface || member is IFieldSymbol) return "";
        var access = member.DeclaredAccessibility == Accessibility.Public ? "" : AccessOf(member) + " ";
        return access + member switch
        {
            { IsStatic: true, IsAbstract: true } => "static abstract ",
            { IsStatic: true, IsVirtual: true } => "static virtual ",
            { IsStatic: true } => "static ",
            { IsAbstract: true } => "",
            { IsVirtual: true } => "virtual ",
            _ => "sealed ",
        };
    }

    static string AccessOf(ISymbol symbol) => symbol.DeclaredAccessibility switch
    {
        Accessibility.Public => "public",
        Accessibility.Protected => "protected",
        _ => "protected internal",
    };

    /// <summary>밖에서 보이는 접근자만. Roslyn의 표시는 internal과 private 접근자도 싣는다.</summary>
    static string Accessors(IPropertySymbol property)
    {
        var accessors = new StringBuilder("{ ");
        foreach (var accessor in (IMethodSymbol?[])[property.GetMethod, property.SetMethod])
        {
            if (accessor is null || !IsVisible(accessor)) continue;
            accessors.Append(AccessorAttributes(accessor));
            if (accessor.DeclaredAccessibility != property.DeclaredAccessibility)
                accessors.Append(AccessOf(accessor)).Append(' ');
            accessors.Append(ReferenceEquals(accessor, property.GetMethod) ? "get; " : accessor.IsInitOnly ? "init; " : "set; ");
        }

        return accessors.Append('}').ToString();
    }

    /// <summary>접근자의 특성. 속성에 쓴 MaybeNull과 AllowNull 같은 null 특성은 컴파일러가 getter의 반환과 setter의 매개변수로 옮긴다.</summary>
    static string AccessorAttributes(IMethodSymbol accessor) =>
        InlineAttributes(accessor.GetAttributes())
        + InlineAttributes(accessor.GetReturnTypeAttributes(), "return: ")
        + (accessor.ReturnsVoid ? InlineAttributes(accessor.Parameters[^1].GetAttributes(), "param: ") : "");

    static string RefKindOf(IMethodSymbol method) => method.ReturnsByRefReadonly ? "ref readonly " : method.ReturnsByRef ? "ref " : "";

    static string Parameters(IEnumerable<IParameterSymbol> parameters) =>
        string.Join(", ", parameters.Select(p => InlineAttributes(p.GetAttributes()) + p.ToDisplayString(ParameterFormat)));

    /// <summary>" where T : ..." 부분. Roslyn은 제약만 따로 주지 않으므로, 제약을 켠 표시에서 끈 표시를 뗀다.</summary>
    static string Constraints(ISymbol symbol)
    {
        var without = symbol.ToDisplayString(TypeFormat);
        var with = symbol.ToDisplayString(TypeFormat.AddGenericsOptions(SymbolDisplayGenericsOptions.IncludeTypeConstraints));
        return with.StartsWith(without, StringComparison.Ordinal) ? with[without.Length..] : throw new InvalidDataException($"public-api.txt cannot read the constraints of {symbol}.");
    }

    /// <summary>특성마다 선언 앞에 한 줄. 순서는 소스와 관계없이 글의 순서다.</summary>
    static void WriteAttributes(StringBuilder text, ISymbol symbol, string indent)
    {
        foreach (var attribute in Attributes(symbol.GetAttributes())) text.Append(indent).Append('[').Append(attribute).Append("]\n");
        // 인덱서의 이름은 다른 언어와 이미 컴파일한 호출에 보인다. 컴파일러는 IndexerName을 남기지 않고 이름만 바꾼다.
        if (symbol is IPropertySymbol { Parameters.IsEmpty: false, MetadataName: not "Item" and var name })
            text.Append(indent).Append(CultureInfo.InvariantCulture, $"[System.Runtime.CompilerServices.IndexerName(\"{name}\")]\n");
        if ((symbol as IMethodSymbol ?? (symbol as INamedTypeSymbol)?.DelegateInvokeMethod) is not { } method) return;
        foreach (var attribute in Attributes(method.GetReturnTypeAttributes())) text.Append(indent).Append("[return: ").Append(attribute).Append("]\n");
    }

    static string InlineAttributes(IEnumerable<AttributeData> attributes, string target = "") =>
        string.Concat(Attributes(attributes).Select(a => $"[{target}{a}] "));

    static IEnumerable<string> Attributes(IEnumerable<AttributeData> attributes) =>
        attributes.Where(MattersToCallers).Select(Attribute).Order(StringComparer.Ordinal);

    static bool MattersToCallers(AttributeData attribute)
    {
        if (attribute.AttributeClass is not { } type || !IsVisibleOutside(type)) return false;
        var name = type.ToDisplayString(TypeFormat);
        return CallerAttributes.Contains(name)
            || (!ImplementationAttributes.Contains(name) && !ImplementationNamespaces.Contains(type.ContainingNamespace.ToDisplayString()));
    }

    static string Attribute(AttributeData attribute)
    {
        const string suffix = "Attribute";
        var name = attribute.AttributeClass!.ToDisplayString(TypeFormat);
        if (name.EndsWith(suffix, StringComparison.Ordinal)) name = name[..^suffix.Length];
        List<string> arguments =
        [
            .. attribute.ConstructorArguments.Select(a => a.ToCSharpString()),
            .. attribute.NamedArguments.OrderBy(a => a.Key, StringComparer.Ordinal).Select(a => $"{a.Key} = {a.Value.ToCSharpString()}"),
        ];
        return arguments.Count == 0 ? name : $"{name}({string.Join(", ", arguments)})";
    }
}
