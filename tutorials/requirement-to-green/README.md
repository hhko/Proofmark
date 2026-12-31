# 요구사항 하나를 끝까지

주문 금액에 관한 요구사항 한 줄을 property로 잇고, 구현하기 전에 그 property가 단언으로 실패하는 것(red)을 보고, 구현해서 통과시키고(green), 리포트에서 그 요구사항이 증명되었다는 판정을 받습니다. Proofmark가 "증명됨"이라고 말하는 데 무엇이 필요한지를 한 번 끝까지 걸어 보는 튜토리얼입니다.

코드는 모두 이 폴더에 있고, 아래 코드 조각은 그 파일에서 그대로 옮겼습니다. CI가 이 폴더를 빌드해 이 문서의 흐름을 그대로 돌립니다. 기능을 함께 쓰는 완성된 모양은 통합 예제 [`examples/order-service`](../../examples/order-service/README.md)에 있습니다.

## 준비

- .NET SDK 11
- 테스트 프로젝트 하나(이 튜토리얼은 MSTest를 씁니다. xUnit, NUnit, TUnit에서도 코드는 같고 테스트 특성만 다릅니다)
- 구현을 둘 다른 프로젝트 하나. 테스트 프로젝트가 이 프로젝트를 참조합니다

테스트 프로젝트에 라이브러리를, 저장소에 CLI를 더합니다.

```sh
dotnet add package Proofmark
dotnet new tool-manifest
dotnet tool install Proofmark.Cli
```

`Proofmark` 패키지에는 엔진과 소스 생성기가 함께 들어 있습니다. CLI는 테스트가 남긴 결과를 모아 판정합니다.

이 저장소의 튜토리얼은 패키지 대신 엔진을 프로젝트로 참조합니다. 그때는 패키지가 해 주는 설정 하나를 테스트 프로젝트에 직접 넣어야 합니다.

```xml
<InterceptorsNamespaces>$(InterceptorsNamespaces);Proofmark.Generated</InterceptorsNamespaces>
```

## 1. 요구사항을 씁니다

요구사항은 `*.req.md` 파일에 하나씩 씁니다. EARS 문장 하나와 입력의 범위(`Domain`), 예(`Examples`), 상태, 필요한 증거(`Needs`)를 적습니다. ID `req~order-total~1`의 마지막 숫자는 리비전입니다. 요구사항의 뜻이 바뀌면 사람이 올립니다.

<!-- snippet: requirements/order-total.req.md -->
```markdown
# Order total

## req~order-total~1

WHEN an order is created from its lines, THE SYSTEM SHALL set the order total to the sum of unit price times quantity over all lines.

Domain: 0 to 20 lines; unit price 0.00 to 10,000.00 in steps of 0.01; quantity 1 to 100.
Examples: no lines gives 0.00; one line of 2.50 × 4 gives 10.00; lines 1.00 × 1 and 3.00 × 2 give 7.00.
Status: approved
Needs: property

<!-- 한국어

# 주문 금액

## req~order-total~1

주문 줄들로 주문을 만들면, 시스템은 주문 금액을 모든 줄의 단가 × 수량을 더한 값으로 정해야 한다.

입력 범위: 줄 0~20개, 단가 0.00~10,000.00(0.01 단위), 수량 1~100.
예: 줄이 없으면 0.00, 2.50 × 4 한 줄이면 10.00, 1.00 × 1과 3.00 × 2 두 줄이면 7.00.
상태: 승인됨
필요한 증거: property

-->
```

EARS 문장과 필드는 영어로 쓰고, 팀의 언어로 옮긴 글은 이 예처럼 끝에 마크다운 주석(`<!-- -->`) 하나로 붙입니다. 제목부터 마지막 필드까지 영어와 같은 구성으로 모두 옮깁니다. ID는 이름표라 그대로 둡니다. 도구는 주석을 읽지 않으므로, 옮긴 글을 고쳐도 요구사항이 바뀐 것으로 보지 않습니다.

요구사항은 PR로 병합되어 main에 들어왔을 때 승인된 것으로 봅니다.

## 2. property를 씁니다

property는 모든 입력에 대해 참이어야 하는 주장입니다. 테스트 메서드에 `[Proposition]`을 붙이고, 안에서 `Prop.Check`를 한 번 부릅니다. `[Requirement]`는 이 property가 어느 요구사항을 증명하는지 적습니다.

<!-- snippet: tests/OrderService.Tests/OrderTotalProperties.cs#total-property -->
```csharp
[TestMethod, Proposition]
[Requirement("req~order-total~1")]
public void Total_is_the_sum_of_price_times_quantity() =>
    Prop.Check(d =>
    {
        var count = d.Draw(Gen.Int(0, 20));
        List<OrderLine> lines = [];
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
- NUnit을 쓰면 본문 안에서 NUnit이 테스트 결과에 적는 것은 사례마다 버립니다. 축소하며 시도한 실패가 결과에 쌓이지 않게 하려는 것입니다. 그래서 본문 안의 `Assert.Warn`은 테스트를 경고로 표시하지 않고, 본문 안에서 더한 첨부 파일은 남지 않으며, NUnit의 단언 횟수(`asserts`)에 본문 안의 단언은 들지 않습니다.
  - property보다 먼저 시작한 스레드(예: `[SetUp]`에서 띄운 작업 스레드)에서 한 단언은 떼어 놓지 못합니다. 축소하며 시도한 실패가 결과에 쌓이고, 그 테스트가 `Assert.EnterMultipleScope()` 안이면 property의 판정에서 그 실패가 빠집니다. 테스트는 실패하고 `proofmark test`도 종료 코드 1로 끝납니다. 본문이 띄운 스레드는 괜찮습니다.
  - 조건에 맞지 않아 버려진 사례에서는, 본문이 `catch`로 삼킨 단언 실패도 함께 버려집니다.

## 3. 구현 전에 red를 봅니다

구현은 아직 없습니다. 자리만 채운 stub을 둡니다. stub은 예외를 던지지 않고 기본값을 돌려줍니다. `NotImplementedException`으로 실패하면 단언이 무엇을 반증한 것이 아니므로 red로 세지 않습니다.

<!-- snippet: src/OrderService/Order.cs#total-stub -->
```csharp
// 구현 전의 stub: 기본값을 돌려준다.
// NotImplementedException은 단언이 반증한 것이 아니므로 red로 세지 않는다.
public decimal Total => 0m;
```

stub과 구현은 테스트 프로젝트(`tests/OrderService.Tests`)가 아닌 다른 프로젝트(`src/OrderService`)에 둡니다. red 기록은 property와 거기서 닿는 테스트 프로젝트의 코드가 바뀌면 무효가 됩니다. 구현을 테스트 프로젝트 안에 두면 stub을 구현으로 바꾸는 순간 기록이 무효가 되어 "증명됨"을 받지 못합니다.

테스트를 돌리고 결과를 판정합니다. 명령은 이 튜토리얼 폴더에서 돌립니다. `dotnet proofmark test`는 새 세션을 열어 `dotnet test`를 돌리고, 그 실행의 결과만 판정합니다. 지난 실행의 통과는 이번 판정에 섞이지 않습니다. `--` 뒤의 인자는 `dotnet test`에 그대로 넘어가고, `--project`는 red 기록을 둘 테스트 프로젝트이기도 합니다. 이 폴더의 코드로 따라 할 때는 구현을 지우는 대신 `-p:RedStub=zero`를 주어 stub으로 빌드합니다.

```sh
dotnet proofmark test --record -- --project tests/OrderService.Tests -p:RedStub=zero
```

property가 실패합니다. 실패 메시지는 property ID와 seed, 반례(그 사례에서 뽑은 값), 예외, 재현 토큰, 그대로 붙여 넣을 재현 명령 순서로 나옵니다. 재현 명령은 `dotnet test -e`로 토큰을 넘기므로 sh, PowerShell, cmd 어디에 붙여 넣어도 돕니다. 모양은 이렇습니다(예외 메시지와 토큰은 줄였습니다).

```text
Property OrderService.Tests.OrderTotalProperties.Total_is_the_sum_of_price_times_quantity failed on case 0 (seed 1003474370873655628).
Counterexample:
  1
  1
  1
Microsoft.VisualStudio.TestTools.UnitTesting.AssertFailedException: Assertion failed. Expected values to be equal. …
Replay token: pm1.…
Replay: dotnet test -e PROOFMARK_REPLAY=pm1.…
```

반례는 `d.Draw`가 뽑은 값을 뽑은 순서대로 보여 줍니다. 첫 값 1은 줄 수이고, 그 뒤로 줄마다 단가(센트)와 수량이 이어집니다. 엔진은 처음 찾은 실패를 그대로 보이지 않고, 여전히 실패하는 가장 작은 입력으로 줄여서 보입니다. 여기서는 단가 1센트, 수량 1인 줄 하나입니다. 재현 토큰도 줄인 반례의 것입니다. 같은 property는 실행할 때마다 같은 seed로 같은 입력을 받고 같은 방식으로 줄이므로, 다시 돌려도 같은 반례가 나옵니다.

테스트의 출력은 표준 오류에, JSON 리포트는 표준 출력에 나옵니다. 이 property의 판정은 `failed`이고 종료 코드는 1입니다.

`--record`를 주면 CLI는 단언으로 반증된 이 실패를 red 기록으로 테스트 프로젝트의 `.proofmark/`에 남깁니다. `--record`가 없으면 기록을 읽기만 하고 쓰지 않습니다. CI는 `--record` 없이 부릅니다. red 기록에는 반증한 재현 토큰과, property 본문과 거기서 닿는 테스트 코드의 해시(`codeHash`)가 들어 있습니다. 요구사항, property, stub, red 기록을 함께 커밋합니다. red 기록이 커밋되어 있어야 나중에 다른 사람과 CI도 "이 property는 구현 전에 실패했다"는 것을 확인할 수 있습니다.

## 4. 구현하고 green을 봅니다

<!-- snippet: src/OrderService/Order.cs#total -->
```csharp
public decimal Total => Lines.Sum(line => line.UnitPrice * line.Quantity);
```

```sh
dotnet proofmark test -- --project tests/OrderService.Tests
```

테스트가 통과하고, CLI가 JSON 리포트를 쓰고 종료 코드 0으로 끝납니다. 리포트에서 이 property의 판정은 "증명됨"이고, 증명한 요구사항이 `req~order-total~1`로 적혀 있습니다. 모양은 이렇습니다.

```json
{
  "session": "5b0e2f1c9d7a4c3e8f6b2a1d0c9e8f7a",
  "properties": [
    {
      "id": "OrderService.Tests.OrderTotalProperties.Total_is_the_sum_of_price_times_quantity",
      "covers": [
        "req~order-total~1"
      ],
      "verdict": "proven",
      "red": "recorded"
    }
  ]
}
```

`session`은 이번 실행의 세션이고 부를 때마다 바뀝니다. 세션을 빼면, 같은 코드와 같은 seed의 리포트는 어느 머신에서나 바이트 단위로 같습니다. 시각이나 머신의 경로를 담지 않기 때문입니다.

## 5. 증명이 되지 않는 경우

판정이 "증명됨"이 되려면 red 다음에 green이어야 합니다. 두 가지 경우를 직접 확인해 보세요.

- **red 없이 통과한 property:** 구현을 먼저 쓰고 property를 나중에 붙이면 테스트는 통과하지만, red 기록이 없으므로 판정은 "증명 아님"이고 CLI는 종료 코드 2(남은 작업)로 끝납니다. 테스트 프레임워크에서는 통과로 보이므로 평소 개발은 막히지 않고, CI는 CLI의 종료 코드로 막습니다.
- **stub에서도 통과한 property:** 기본값 stub이 우연히 property를 만족하면 red를 얻지 못합니다. 그 property를 어기는 stub으로 red를 얻는 방법은 기능 튜토리얼 [red 증명](../red-proof/README.md)에 있습니다.
- **red 뒤에 property를 고친 경우:** red 기록은 property 본문과 거기서 닿는 테스트 코드에 묶여 있습니다. 그 코드를 고치면 기록이 무효가 되고 판정은 "증명 아님"으로 돌아갑니다. 고친 property가 구현 전에 실패하는지 다시 보여야 합니다.
- **다시 실패하지 않은 실패:** 엔진은 실패를 보이기 전에 그 반례를 같은 값으로 한 번 더 돌립니다. 다시 실패하지 않으면 결과가 property가 뽑지 않은 것(시계, 난수, 공유 상태)에 달렸다는 뜻입니다. 테스트는 그대로 실패하고 메시지가 그것을 알려 주지만, `--record`를 주어도 red 기록은 생기지 않습니다. 그 입력을 property에서 뽑거나 넘겨받게 고친 뒤 red를 다시 얻습니다.

검사가 한 번도 돌지 않은 property는 증거가 전혀 없으므로 테스트가 실패합니다.

## 정리

- 요구사항 한 줄을 `*.req.md`에 쓰고 ID로 property와 이었습니다.
- property는 `[Proposition]`과 `Prop.Check` 안의 `d.Draw`로 썼습니다.
- 구현 전에 단언으로 실패한 red를 기록하고 커밋했습니다.
- 구현 뒤 green이 되어 리포트에서 "증명됨"을 받았습니다.
