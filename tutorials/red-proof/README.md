# red 증명: 틀린 코드에서도 통과하는 property

기능 튜토리얼입니다. "증명됨"은 property가 구현에서 통과하고, 틀린 코드는 단언으로 거부해야 나옵니다. 틀린 코드는 Proofmark가 만듭니다. 이 튜토리얼에서는 구현에서 통과하지만 틀린 코드도 통과시키는 property를 리포트에서 알아보고 고칩니다. 흐름 전체는 마일스톤 튜토리얼 [요구사항 하나를 끝까지](../requirement-to-green/README.md)에 있습니다.

코드는 모두 이 폴더에 있고, 명령은 이 폴더에서 돌립니다.

`dotnet proofmark test`를 부를 때마다 하는 일은 셋입니다.

1. 새 세션을 열어 `dotnet test`를 돌립니다. `--` 뒤의 인자는 `dotnet test`에 그대로 넘어갑니다.
2. 테스트 프로젝트가 참조하는 프로젝트의 메서드 본문을 비운 stub을 만들고, 통과한 property를 그 위에서 다시 돌립니다.
3. 그 세션의 결과만 판정해 JSON 리포트 하나를 냅니다.

stub은 둘입니다.

| 이름 | 모든 메서드가 하는 일 |
|---|---|
| `default` | 아무 일도 하지 않고 빈 값(`0`, `false`, `""`, 빈 목록, 필드가 기본값인 객체)을 돌려줍니다 |
| `negative` | 같지만 부호 있는 수는 `-1`을 돌려줍니다 |

사용자의 소스와 빌드 출력은 바뀌지 않습니다.

## 1. 구현과 property

주문 금액은 줄마다 단가와 수량을 곱해 더한 값입니다.

<!-- snippet: src/OrderService/Order.cs#total -->
```csharp
public decimal Total => Lines.Sum(line => line.UnitPrice * line.Quantity);
```

금액은 음수가 아니라는 property를 씁니다.

<!-- snippet: tests/OrderService.Tests/OrderTotalProperties.cs#weak-property -->
```csharp
[TestMethod, Proposition]
public void Total_fits_the_lines() =>
    Prop.Check(d => Assert.IsGreaterThanOrEqualTo(0m, new Order(DrawLines(d)).Total));
```

주문 줄은 이렇게 뽑습니다.

<!-- snippet: tests/OrderService.Tests/OrderTotalProperties.cs#draw-lines -->
```csharp
static List<OrderLine> DrawLines(Drawer d)
{
    var count = d.Draw(Gen.Int(0, 20));
    List<OrderLine> lines = [];
    for (var i = 0; i < count; i++)
    {
        lines.Add(new OrderLine(d.Draw(Gen.Int(0, 1_000_000)) / 100m, d.Draw(Gen.Int(1, 100))));
    }

    return lines;
}
```

## 2. 통과하지만 증명되지 않습니다

이 폴더의 코드는 `-p:Weak=true`로 빌드하면 위의 property가 됩니다.

```sh
dotnet proofmark test -- --project tests/OrderService.Tests -p:Weak=true
```

테스트는 통과하지만 판정은 "증명 아님"이고 종료 코드는 2입니다.

```json
{
  "session": "5b0e2f1c9d7a4c3e8f6b2a1d0c9e8f7a",
  "properties": [
    {
      "id": "OrderService.Tests.OrderTotalProperties.Total_fits_the_lines",
      "verdict": "not-proven",
      "stubs": {
        "rejected": 1,
        "total": 2
      },
      "notRejected": [
        {
          "stub": "default",
          "variant": ".NETCoreApp,Version=v11.0 1f53f19320cf6aeb",
          "reason": "passed"
        }
      ]
    }
  ]
}
```

`stubs`는 stub 2개 가운데 1개를 거부했다는 뜻이고, `notRejected`가 거부하지 못한 stub의 이름입니다. `variant`는 어느 빌드인지 알려 줍니다. 대상 프레임워크가 둘이면 빌드마다 따로 판정합니다. `reason`은 거부하지 못한 까닭이고, `passed`는 stub에서도 통과했다는 뜻입니다.

금액이 늘 `0`이어도 음수는 아닙니다. 이 property는 아무것도 더하지 않는 코드와 올바른 구현을 가려내지 못합니다. 그래서 "증명 아님"은 정직한 판정입니다. 표준 오류의 한 줄이 까닭을 알려 줍니다.

```text
proofmark: OrderService.Tests.OrderTotalProperties.Total_fits_the_lines did not reject stub "default" (…): it passed there. …
```

## 3. property를 강하게 고칩니다

금액은 어느 한 줄의 금액보다 작을 수 없다고 말합니다. 금액이 있는 줄이 하나라도 있으면 `0`과 `-1`이 모두 이 주장을 어깁니다.

<!-- snippet: tests/OrderService.Tests/OrderTotalProperties.cs#strong-property -->
```csharp
[TestMethod, Proposition]
public void Total_fits_the_lines() =>
    Prop.Check(d =>
    {
        var lines = DrawLines(d);
        var total = new Order(lines).Total;
        foreach (var line in lines) Assert.IsGreaterThanOrEqualTo(line.UnitPrice * line.Quantity, total);
    });
```

```sh
dotnet proofmark test -- --project tests/OrderService.Tests
```

```json
{
  "session": "0c9e8f7a5b0e2f1c9d7a4c3e8f6b2a1d",
  "properties": [
    {
      "id": "OrderService.Tests.OrderTotalProperties.Total_fits_the_lines",
      "verdict": "proven",
      "stubs": {
        "rejected": 2,
        "total": 2
      }
    }
  ]
}
```

종료 코드는 0입니다. `session`은 부를 때마다 바뀝니다. 따로 저장하거나 커밋할 기록은 없습니다. property나 구현을 고치면 다음 `proofmark test`가 다시 확인합니다.

stub을 모두 거부했다고 property가 충분하다는 뜻은 아닙니다. 가장 큰 줄의 금액만 돌려주는 구현도 이 property를 지킵니다. 요구사항을 그대로 옮긴 property는 [요구사항 하나를 끝까지](../requirement-to-green/README.md)에 있습니다.

## 4. 예외는 거부가 아닙니다

거부는 단언이 실패하고, 같은 값으로 다시 돌려도 실패한 것뿐입니다. stub은 인터페이스나 추상 클래스처럼 만들 수 없는 형식에 `null`을 돌려줍니다. 그 `null`을 property가 바로 쓰다가 `NullReferenceException`이 나면 거부로 세지 않습니다. 빈 목록에서 첫 원소를 꺼내다 난 예외도 같습니다. 제품과 상관없는 준비 코드의 예외와 구별할 수 없기 때문입니다. 이때 리포트의 `reason`은 `threw`이고 `exception`이 예외의 형식입니다. 표준 오류의 줄도 예외의 형식을 보입니다.

```text
proofmark: … did not reject stub "default" (…): it ended with System.NullReferenceException before an assertion refuted it, and an exception is not a rejection. …
```

받은 값을 쓰기 전에 단언하면 됩니다. 예를 들어 목록이면 원소의 수를, 인터페이스면 `Assert.IsNotNull(rate)`를 앞에 둡니다.
