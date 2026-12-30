using System.Text.Json;

// CLI는 이 파일을 링크해 제 네임스페이스로 컴파일한다(ResultFormat.cs와 같다). 쓰는 쪽은 CLI, 읽는 쪽은 엔진이다.
#if PROOFMARK_CLI
namespace Proofmark.Cli;
#else
namespace Proofmark;
#endif

/// <summary>property의 코드가 닿을 수 있는 것. CLI가 IL에서 가리고, 가리지 못한 것은 닿는다고 본다.</summary>
[Flags]
internal enum PropertyReach
{
    None = 0,

    /// <summary>값과 제품과 제 어셈블리만 쓴다. 앱의 어셈블리를 새로 불러온 곳에서 돌려도 같다.</summary>
    Closed = 1,

    /// <summary>테스트 프레임워크 없이, 새 인스턴스로 그 메서드만 불러도 된다.</summary>
    Direct = 2,

    /// <summary>테스트 코드가 시간을 볼 수 있다. 틀린 답이 아니라 늦어진 것 때문에 실패할 수 있다.</summary>
    Timed = 4,

    /// <summary>돌 때마다 다른 값(난수, 시각, 해시, 주소)을 볼 수 있다. 제품과 상관없이 가끔 실패할 수 있다.</summary>
    Varies = 8,

    /// <summary>바뀔 수 있는 정적 상태에 닿는다. 다른 property와 나란히 돌면 서로를 볼 수 있다.</summary>
    Shares = 16,

    /// <summary>테스트 코드가 기다리는 시간의 한도를 스스로 둘 수 있다: 시계를 읽거나 시간의 길이를 넘긴다. 틀린 코드에서는 그 한도까지 기다린 뒤에야 단언에 닿는다.</summary>
    Limits = 32,
}

/// <summary>제품 어셈블리 하나의 메서드 수와, 값이 아니라 물건(서비스 모음, DB 문맥, 호스트)을 돌려주는 메서드들, 가진 것을 놓는 메서드들(파일을 닫기, 서버를 멈추기). 메서드는 MethodDef의 행 번호다.</summary>
internal sealed record PlannedProduct(int Methods, IReadOnlyList<int> Objects, IReadOnlyList<int> Ends);

/// <summary>
/// property 하나: 있는 어셈블리, 메서드의 토큰, 닿을 수 있는 것, 본문이 곧장 부르는 제품 메서드(어셈블리마다 행 번호). ID가 없으면 하나로 정할 수 없는 메서드(인자를 받거나 제네릭)이고,
/// 부르는 것만 첫 틀린 코드에 든다.
/// </summary>
/// <param name="Tests">프레임워크가 이 메서드를 부르는 이름들. 물려준 메서드는 물려받은 클래스마다 하나다.</param>
internal sealed record PlannedProperty(string? Id, string Assembly, int Token, PropertyReach Reach, IReadOnlyDictionary<string, IReadOnlyList<int>> Calls, IReadOnlyList<TestName> Tests);

/// <summary>
/// stub 호스트 하나가 할 일. CLI가 호스트마다 파일 하나로 주고(<see cref="ResultFormat.StubPlanVariable"/>), 엔진은 이것이 있을 때만 property를 틀린 코드와 원래 코드에서 번갈아 돌려 견준다.
/// </summary>
/// <param name="Single">property를 하나씩만 돌리는가. 여럿이 함께 돌다 호스트가 죽어, 어느 것 때문인지 모를 때다.</param>
/// <param name="Only">돌릴 property. 구현의 결과를 아직 모르면 null이고 모두 돌린다.</param>
/// <param name="Without">돌리지 않을 property. 앞의 호스트를 죽인 것이다.</param>
/// <param name="Products">제품 어셈블리의 이름마다 그 메서드들.</param>
/// <param name="Properties">앱이 불러올 수 있는 어셈블리들의 property.</param>
internal sealed record StubPlan(
    bool Single, IReadOnlyCollection<string>? Only, IReadOnlyCollection<string> Without, IReadOnlyDictionary<string, PlannedProduct> Products, IReadOnlyList<PlannedProperty> Properties)
{
    /// <summary>앱을 다시 돌 때 필요한 테스트만 부르는 방법. null이면 그때마다 처음과 똑같이 부른다.</summary>
    public TestFilter? Filter { get; init; }

#if !PROOFMARK_CLI
    /// <summary>이 호스트의 계획. 구현 실행과, 엔진만 stub의 이름을 받은 실행에는 없다.</summary>
    public static StubPlan? Current { get; } = RunVariables.Get(ResultFormat.StubPlanVariable) is { Length: > 0 } file ? Read(File.ReadAllBytes(file)) : null;

    readonly Dictionary<string, PropertyReach> reaches = Properties.Where(static p => p.Id is not null).GroupBy(static p => p.Id!, StringComparer.Ordinal).Where(static g => g.Count() == 1)
        .ToDictionary(static g => g.Key, static g => g.First().Reach, StringComparer.Ordinal);

    /// <summary>
    /// 그 property의 코드가 닿을 수 있는 것. CLI가 알아보지 못한 것은 시간을 볼 수 있고, 제 한도까지 기다리고, 실행마다 달라지고, 남과 함께 쓰는 것으로 본다. 그 반대로 보면 시간만 보는 약한 property가 증명된다.
    /// </summary>
    public PropertyReach ReachOf(string id) => reaches.GetValueOrDefault(id, PropertyReach.Timed | PropertyReach.Limits | PropertyReach.Varies | PropertyReach.Shares);
#endif

    public static StubPlan Read(ReadOnlyMemory<byte> json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        return new(root.GetProperty("single").GetBoolean(), root.TryGetProperty("only", out var only) ? Texts(only) : null, Texts(root.GetProperty("without")),
            root.GetProperty("products").EnumerateObject().ToDictionary(static p => p.Name, static p => new PlannedProduct(p.Value.GetProperty("methods").GetInt32(), Rows(p.Value.GetProperty("objects")), Rows(p.Value.GetProperty("ends"))), StringComparer.Ordinal),
            [.. root.GetProperty("properties").EnumerateArray().Select(static p => new PlannedProperty(
                p.TryGetProperty("id", out var id) ? id.GetString() : null, p.GetProperty("assembly").GetString()!, p.GetProperty("token").GetInt32(), (PropertyReach)p.GetProperty("reach").GetInt32(),
                p.GetProperty("calls").EnumerateObject().ToDictionary(static c => c.Name, static c => Rows(c.Value), StringComparer.Ordinal),
                [.. p.GetProperty("tests").EnumerateArray().Select(static t => new TestName(t[0].GetString()!, t[1].GetString()!, t[2].GetString()!))]))])
        {
            Filter = root.TryGetProperty("filter", out var filter) ? new((FilterStyle)filter.GetProperty("style").GetInt32(), List(filter.GetProperty("rest")), List(filter.GetProperty("given"))) : null,
        };

        static IReadOnlyList<string> List(JsonElement array) => [.. array.EnumerateArray().Select(static e => e.GetString()!)];

        static HashSet<string> Texts(JsonElement array) => [with(StringComparer.Ordinal), .. array.EnumerateArray().Select(static e => e.GetString()!)];

        static IReadOnlyList<int> Rows(JsonElement array) => [.. array.EnumerateArray().Select(static e => e.GetInt32())];
    }

    public void Write(Stream to)
    {
        using var writer = new Utf8JsonWriter(to);
        writer.WriteStartObject();
        writer.WriteBoolean("single", Single);
        if (Only is not null) Texts("only", Only);
        Texts("without", Without);
        writer.WriteStartObject("products");
        foreach (var (name, product) in Products)
        {
            writer.WriteStartObject(name);
            writer.WriteNumber("methods", product.Methods);
            Rows("objects", product.Objects);
            Rows("ends", product.Ends);
            writer.WriteEndObject();
        }

        writer.WriteEndObject();
        writer.WriteStartArray("properties");
        foreach (var property in Properties)
        {
            writer.WriteStartObject();
            if (property.Id is { } id) writer.WriteString("id", id);
            writer.WriteString("assembly", property.Assembly);
            writer.WriteNumber("token", property.Token);
            writer.WriteNumber("reach", (int)property.Reach);
            writer.WriteStartObject("calls");
            foreach (var (product, rows) in property.Calls) Rows(product, rows);
            writer.WriteEndObject();
            writer.WriteStartArray("tests");
            foreach (var test in property.Tests)
            {
                writer.WriteStartArray();
                writer.WriteStringValue(test.Namespace);
                writer.WriteStringValue(test.Class);
                writer.WriteStringValue(test.Method);
                writer.WriteEndArray();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        if (Filter is not null)
        {
            writer.WriteStartObject("filter");
            writer.WriteNumber("style", (int)Filter.Style);
            Texts("rest", Filter.Rest);
            Texts("given", Filter.Given);
            writer.WriteEndObject();
        }

        writer.WriteEndObject();

        void Texts(string name, IEnumerable<string> values)
        {
            writer.WriteStartArray(name);
            foreach (var value in values) writer.WriteStringValue(value);
            writer.WriteEndArray();
        }

        void Rows(string name, IReadOnlyList<int> rows)
        {
            writer.WriteStartArray(name);
            foreach (var row in rows) writer.WriteNumberValue(row);
            writer.WriteEndArray();
        }
    }
}
