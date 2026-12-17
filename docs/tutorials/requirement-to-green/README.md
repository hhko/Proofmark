# 요구사항 하나를 끝까지

주문 금액에 관한 요구사항 한 줄을 property로 잇고, 구현하기 전에 그 property가 단언으로 실패하는 것(red)을 보고, 구현해서 통과시키고(green), 리포트에서 그 요구사항이 증명되었다는 판정을 받습니다. Proofmark가 "증명됨"이라고 말하는 데 무엇이 필요한지를 한 번 끝까지 걸어 보는 튜토리얼입니다.

> 이 튜토리얼은 초안입니다. 엔진을 만들기 전에 써서 공개 API를 미리 검토하는 데 씁니다. 명령과 출력의 모양은 엔진이 완성되며 바뀔 수 있고, 그때 이 문서도 함께 고칩니다.

코드는 모두 [`examples/order-service`](../../../examples/order-service/README.md)에 있습니다.

## 준비

- .NET SDK 11
- 테스트 프로젝트 하나(이 튜토리얼은 MSTest를 씁니다. xUnit, NUnit, TUnit에서도 코드는 같고 테스트 특성만 다릅니다)

테스트 프로젝트에 라이브러리를, 저장소에 CLI를 더합니다.

```sh
dotnet add package Proofmark
dotnet new tool-manifest
dotnet tool install Proofmark.Cli
```

`Proofmark` 패키지에는 엔진과 소스 생성기가 함께 들어 있습니다. CLI는 테스트가 남긴 결과를 모아 판정합니다.

## 1. 요구사항을 씁니다

요구사항은 `*.req.md` 파일에 하나씩 씁니다. EARS 문장 하나와 입력의 범위(`Domain`), 예(`Examples`), 상태, 필요한 증거(`Needs`)를 적습니다. ID `req~order-total~1`의 마지막 숫자는 리비전입니다. 요구사항의 뜻이 바뀌면 사람이 올립니다.

<!-- snippet: examples/order-service/requirements/order-total.req.md -->
```markdown
# Order total

## req~order-total~1

WHEN an order is created from its lines, THE SYSTEM SHALL set the order total to the sum of unit price times quantity over all lines.

<!-- 한국어: 주문을 주문 줄로 만들면, 시스템은 주문 금액을 모든 줄의 단가 × 수량의 합으로 정해야 한다. -->

Domain: 0 to 20 lines; unit price 0.00 to 10,000.00 in steps of 0.01; quantity 1 to 100.
Examples: no lines gives 0.00; one line of 2.50 × 4 gives 10.00; lines 1.00 × 1 and 3.00 × 2 give 7.00.
Status: approved
Needs: property

<!-- 한국어: 줄 0~20개, 단가 0.00~10,000.00(0.01 단위), 수량 1~100. 예: 줄이 없으면 0.00, 2.50 × 4 한 줄이면 10.00, 1.00 × 1과 3.00 × 2 두 줄이면 7.00 -->
```

EARS 문장과 필드는 영어로 쓰고, 팀의 언어로 옮긴 글은 이 예처럼 마크다운 주석(`<!-- -->`)으로 붙입니다. 도구는 주석을 읽지 않으므로, 옮긴 글을 고쳐도 요구사항이 바뀐 것으로 보지 않습니다.

요구사항은 PR로 병합되어 main에 들어왔을 때 승인된 것으로 봅니다.

## 2. property를 씁니다

property는 모든 입력에 대해 참이어야 하는 주장입니다. 테스트 메서드에 `[Proposition]`을 붙이고, 안에서 `Prop.Check`를 한 번 부릅니다. `[Covers]`는 이 property가 어느 요구사항을 증명하는지 적습니다.

<!-- snippet: examples/order-service/tests/OrderService.Tests/OrderTotalProperties.cs#total-property -->
```csharp
[TestMethod, Proposition]
[Covers("req~order-total~1")]
public void Total_is_the_sum_of_price_times_quantity() =>
    Prop.Check(d =>
    {
        var count = d.Draw(Gen.Int(0, 20));
        var lines = new List<OrderLine>();
        for (var i = 0; i < count; i++)
        {
            var unitPrice = d.Draw(Gen.Int(0, 1_000_000)) / 100m;
            var quantity = d.Draw(Gen.Int(1, 100));
            lines.Add(new OrderLine(unitPrice, quantity));
        }

        var order = new Order(lines);

        Assert.AreEqual(lines.Sum(line => line.UnitPrice * line.Quantity), order.Total);
    });
```

- `d.Draw(생성기)`는 이번 사례에 쓸 값 하나를 뽑습니다. 생성기는 `Gen.Int(최소, 최대)`처럼 값의 범위를 말합니다. 요구사항의 `Domain`을 그대로 옮겼습니다. 가격은 0.01 단위라서 정수 센트를 뽑아 100으로 나눕니다.
- 줄 수만큼 반복하는 것처럼, 뽑은 값에 따라 다음에 뽑을 것을 정할 때는 평범한 C# 조건문과 반복문을 씁니다.
- 단언이 실패하면 그 사례가 반례입니다. 단언은 테스트 프레임워크의 것을 그대로 씁니다.

## 3. 구현 전에 red를 봅니다

구현은 아직 없습니다. 자리만 채운 stub을 둡니다. stub은 예외를 던지지 않고 기본값을 돌려줍니다. `NotImplementedException`으로 실패하면 단언이 무엇을 반증한 것이 아니므로 red로 세지 않습니다.

<!-- snippet: examples/order-service/src/OrderService/Order.cs#total-stub -->
```csharp
// 구현 전의 stub: 기본값을 돌려준다.
// NotImplementedException은 단언이 반증한 것이 아니므로 red로 세지 않는다.
public decimal Total => 0m;
```

테스트를 돌립니다.

```sh
dotnet test
```

property가 실패하고, 실패 메시지는 property ID, 가장 작게 줄인 반례, 예외, 재현 토큰, 그대로 붙여 넣을 재현 방법 순서로 나옵니다. 재현 방법은 `dotnet test -e`로 토큰을 넘기므로 sh, PowerShell, cmd 어디에 붙여 넣어도 돕니다. 모양은 대략 이렇습니다.

```text
Property OrderService.Tests.OrderTotalProperties.Total_is_the_sum_of_price_times_quantity() failed.
Minimal counterexample: count = 1, unitPrice = 0.01, quantity = 1
Assert.AreEqual failed. Expected:<0.01>. Actual:<0>.
Replay token: pm1.…
Replay: dotnet test -e PROOFMARK_REPLAY=pm1.… --filter Total_is_the_sum_of_price_times_quantity
```

반례가 "줄 하나, 가격 0.01, 수량 1"로 줄어든 것을 보세요. 처음 실패한 입력은 줄이 여럿이고 값도 컸을 수 있지만, 엔진이 같은 실패를 내는 가장 작은 입력을 찾아 보여 줍니다. 같은 property는 실행할 때마다 같은 입력을 받으므로, 다시 돌려도 같은 반례가 나옵니다.

CLI로 결과를 모읍니다. 명령은 `examples/order-service` 폴더에서 돌립니다. `--results`는 테스트가 결과 파일을 쓴 폴더(테스트 어셈블리 옆의 `proofmark/`), `--project`는 red 기록을 둘 테스트 프로젝트입니다.

```sh
dotnet proofmark report --results tests/OrderService.Tests/bin/Debug/net11.0/proofmark --project tests/OrderService.Tests --record
```

`--record`를 주면 CLI는 단언으로 반증된 이 실패를 red 기록으로 테스트 프로젝트의 `.proofmark/`에 남깁니다. `--record`가 없으면 기록을 읽기만 하고 쓰지 않습니다. CI는 `--record` 없이 부릅니다. red 기록에는 반증한 재현 토큰과 지금의 property 본문 해시가 들어 있습니다. 요구사항, property, stub, red 기록을 함께 커밋합니다. red 기록이 커밋되어 있어야 나중에 다른 사람과 CI도 "이 property는 구현 전에 실패했다"는 것을 확인할 수 있습니다.

## 4. 구현하고 green을 봅니다

<!-- snippet: examples/order-service/src/OrderService/Order.cs#total -->
```csharp
public decimal Total => Lines.Sum(line => line.UnitPrice * line.Quantity);
```

```sh
dotnet test
dotnet proofmark report --results tests/OrderService.Tests/bin/Debug/net11.0/proofmark --project tests/OrderService.Tests
```

테스트가 통과하고, CLI가 JSON 리포트를 쓰고 종료 코드 0으로 끝납니다. 리포트에서 이 property의 판정은 "증명됨"이고, 증명한 요구사항이 `req~order-total~1`로 적혀 있습니다. 모양은 대략 이렇습니다.

```json
{
  "properties": [
    {
      "id": "OrderService.Tests.OrderTotalProperties.Total_is_the_sum_of_price_times_quantity()",
      "covers": ["req~order-total~1"],
      "verdict": "proven"
    }
  ]
}
```

같은 코드와 같은 seed라면 리포트는 어느 머신에서나 바이트 단위로 같습니다. 시각이나 머신의 경로를 담지 않기 때문입니다.

## 5. 증명이 되지 않는 경우

판정이 "증명됨"이 되려면 red 다음에 green이어야 합니다. 두 가지 경우를 직접 확인해 보세요.

- **red 없이 통과한 property:** 구현을 먼저 쓰고 property를 나중에 붙이면 테스트는 통과하지만, red 기록이 없으므로 판정은 "증명 아님"이고 CLI는 종료 코드 2(남은 작업)로 끝납니다. 테스트 프레임워크에서는 통과로 보이므로 평소 개발은 막히지 않고, CI는 CLI의 종료 코드로 막습니다.
- **red 뒤에 property를 고친 경우:** red 기록은 property 본문에 묶여 있습니다. 본문을 고치면 기록이 무효가 되고 판정은 "증명 아님"으로 돌아갑니다. 고친 property가 구현 전에 실패하는지 다시 보여야 합니다.

검사가 한 번도 돌지 않은 property는 증거가 전혀 없으므로 테스트가 실패합니다.

## 정리

- 요구사항 한 줄을 `*.req.md`에 쓰고 ID로 property와 이었습니다.
- property는 `[Proposition]`과 `Prop.Check` 안의 `d.Draw`로 썼습니다.
- 구현 전에 단언으로 실패한 red를 기록하고 커밋했습니다.
- 구현 뒤 green이 되어 리포트에서 "증명됨"을 받았습니다.
