# red 증명: stub에서도 통과하는 property

기능 튜토리얼입니다. "증명됨"은 property가 구현 전에 단언으로 실패한 기록(red 기록)이 있어야 나옵니다. 그런데 기본값을 돌려주는 stub이 property를 우연히 만족하면 테스트가 통과해 red를 얻지 못합니다. 이럴 때 그 property를 어기는 stub으로 red를 얻는 법을 익힙니다. 흐름 전체는 마일스톤 튜토리얼 [요구사항 하나를 끝까지](../requirement-to-green/README.md)에 있습니다.

코드는 모두 이 폴더에 있고, 명령은 이 폴더에서 돌립니다. 이 폴더의 코드는 `-p:RedStub=<이름>`으로 빌드하면 구현 대신 그 이름의 stub이 됩니다.

`dotnet proofmark test`는 테스트를 돌리고 그 실행의 결과만 판정합니다. 부를 때마다 새 세션을 열므로, 지난 실행의 통과가 이번 판정에 섞이지 않습니다. `--` 뒤의 인자는 `dotnet test`에 그대로 넘어가고, `--record`는 `--project`가 가리키는 테스트 프로젝트에 red 기록을 씁니다.

## 1. property

주문 금액은 음수가 아니라는 property입니다.

<!-- snippet: tests/OrderService.Tests/OrderTotalProperties.cs#non-negative-property -->
```csharp
[TestMethod, Proposition]
public void Total_is_never_negative() =>
    Prop.Check(d =>
    {
        var count = d.Draw(Gen.Int(0, 20));
        List<OrderLine> lines = [];
        for (var i = 0; i < count; i++)
        {
            lines.Add(new OrderLine(d.Draw(Gen.Int(0, 1_000_000)) / 100m, d.Draw(Gen.Int(1, 100))));
        }

        Assert.IsGreaterThanOrEqualTo(0m, new Order(lines).Total);
    });
```

## 2. 기본값 stub에서는 통과합니다

<!-- snippet: src/OrderService/Order.cs#zero-stub -->
```csharp
// 기본값 stub. 금액이 음수가 아니라는 property는 0에서도 참이라 이 stub으로는 실패하지 않는다.
public decimal Total => 0m;
```

```sh
dotnet proofmark test --record -- --project tests/OrderService.Tests -p:RedStub=zero
```

테스트는 통과하고, 반증된 실패가 없으므로 red 기록은 생기지 않습니다. 리포트의 판정은 "증명 아님", red는 `missing`이고 종료 코드는 2입니다. CLI가 다음에 할 일을 알려 줍니다.

```text
proofmark: if a property passed on the stub, write a stub that violates it (another wrong value), run the tests again and record the red with --record.
```

이 property는 0을 돌려주는 stub과 올바른 구현을 가려내지 못했습니다. 그래서 "증명 아님"은 정직한 판정입니다.

## 3. property를 어기는 stub으로 red를 얻습니다

음수를 돌려주는, 그럴듯하게 틀린 stub을 씁니다.

<!-- snippet: src/OrderService/Order.cs#negative-stub -->
```csharp
// property를 어기는 stub. 그럴듯하게 틀린 구현으로 property가 반증되는지 본다.
public decimal Total => -1m;
```

```sh
dotnet proofmark test --record -- --project tests/OrderService.Tests -p:RedStub=negative
```

이번에는 property가 단언으로 실패하고, CLI가 red 기록을 `tests/OrderService.Tests/.proofmark/red/`에 씁니다. 이 기록을 property와 함께 커밋합니다.

어떤 그럴듯한 틀린 구현으로도 실패하지 않는 property라면, property가 약한 것입니다. 그때는 stub이 아니라 property를 고칩니다.

## 4. 구현하면 증명됩니다

<!-- snippet: src/OrderService/Order.cs#total -->
```csharp
public decimal Total => Lines.Sum(line => line.UnitPrice * line.Quantity);
```

```sh
dotnet proofmark test -- --project tests/OrderService.Tests
```

```json
{
  "session": "5b0e2f1c9d7a4c3e8f6b2a1d0c9e8f7a",
  "properties": [
    {
      "id": "OrderService.Tests.OrderTotalProperties.Total_is_never_negative",
      "verdict": "proven",
      "red": "recorded"
    }
  ]
}
```

종료 코드는 0입니다. `session`은 이번 실행의 세션이고 부를 때마다 바뀝니다. red 기록은 property마다 따로 쌓이므로, property마다 그것을 어기는 stub으로 한 번씩 red를 얻으면 됩니다.
