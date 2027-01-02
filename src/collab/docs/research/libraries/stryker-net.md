permissive (Apache-2.0, `reference/permissive/stryker-net`, 커밋 66294b6cc0c2e924fa03e974d62c09b9ed82c6da)

# Stryker.NET: 한 번 빌드해 변이를 켜는 법과 점수로 막을 때 생기는 구멍

> 스냅숏(2027-01-02, 커밋 d1ba3cb 기준). 조사 당시의 기록이며 규칙의 원천이 아닙니다. 낡아도 고치지 않고, 다시 조사하면 새로 씁니다. 현재 규칙은 `AGENTS.md`와 `ssot/`에 있습니다.

- 근거: 고정 커밋의 소스와 문서를 읽은 결과. 빌드하거나 실행하지 않았다. 경로는 저장소 기준이고, `Core/`는 `src/Stryker.Core/Stryker.Core/`, `MTP/`는 `src/Stryker.TestRunner.MicrosoftTestPlatform/`을 줄인 것이다.
- 읽은 파일: `docs/configuration.md`의 문턱, 시간 한도, 최적화 항목, `docs/ignore-mutations.md`, `docs/technical-reference/mutant-schemata.md`, `src/Stryker.CLI/Stryker.CLI/StrykerCLI.cs`의 종료 처리, `Core/`의 `StrykerRunResult.cs`, `ProjectComponents/ProjectComponent.cs`, `CoverageAnalysis/CoverageAnalyser.cs`, `Initialisation/`의 `TimeoutValueCalculator.cs`와 `InitialisationProcess.cs`, `InjectedHelpers/MutantControl.cs`(1~175줄), `Mutants/Mutant.cs`, `Mutants/CsharpMutantOrchestrator.cs`, `MutationTest/MutationTestExecutor.cs`, `MutantFilters/IgnoreBlockMutantFilter.cs`, `Mutators/BlockMutator.cs`, `MTP/AssemblyTestServer.cs`(134~235줄), `src/Stryker.DataCollector/CoverageCollector.cs`(140~260줄).

## 읽은 것

### `break` 문턱

- **기본은 막지 않는다.** high 80, low 60, break 0이다(`docs/configuration.md:344`). 0이 아닌 값을 주고 점수가 그보다 낮을 때만 실패로 끝난다(`:368`).
- **점수는 (죽음 + 시간 초과) / (죽음 + 시간 초과 + 살아남음 + 아무 테스트도 닿지 않음)이다**(`Core/ProjectComponents/ProjectComponent.cs:35-53`, `:73`). 컴파일 오류와 실행 오류는 분모에서 빠진다(`:38-39`).
- **점수를 내지 못하면 통과다.** 셀 변이가 하나도 없어 NaN이면 문턱보다 낮지 않다고 답한다(`Core/StrykerRunResult.cs:16-20`). 종료 처리도 기록만 남기고 돌아간다(`StrykerCLI.cs:173-176`). 전체에 하나인 점수라 어느 테스트가 약한지도 가리지 못한다.

### 뜻이 같은 변이 거르기

- **원래와 뜻이 같은지는 보지 않는다.** 거르는 것은 같은 자리에서 같은 글로 바뀐 중복뿐이다(`Core/Mutants/CsharpMutantOrchestrator.cs:186-199`). `equivalent`, `redundan`, `same behavio`, `useless`로 `docs/mutations.md`, `Mutators/`, `MutantFilters/`를 찾아 빈 문장을 건너뛴다는 주석 하나만 나왔다.
- **대신 모양으로 줄인다.** 빈 블록과 `while (true)`의 본문은 지우지 않고(`Core/Mutators/BlockMutator.cs:19-24`, `:35-37`), 블록 안에 다른 변이가 있으면 블록 지우기를 뺀다(`Core/MutantFilters/IgnoreBlockMutantFilter.cs:27-37`).
- **나머지는 사람이 주석으로 끈다.** 까닭을 적을 수 있고(`docs/ignore-mutations.md`의 "Stryker comments"), 늘 시간 초과가 나는 변이와 맞는 테스트로 죽일 수 없는 변이를 예로 든다.

### 시간 초과와 죽음

- **시간 초과는 잡은 것으로 센다**(`Core/ProjectComponents/ProjectComponent.cs:51-53`).
- **한도는 그 변이에 닿는 테스트가 원래 걸린 시간에서 정한다.** (준비 시간 + 테스트 시간) × 1.5 + 3초다(`docs/configuration.md:306-318`, `Core/Initialisation/TimeoutValueCalculator.cs:8`, `:31`). 3초와 1.5의 근거는 읽은 곳에 없다.
- **죽은 프로세스는 시간 초과와 가른다.** 실행 오류로 두고 점수에서 뺀다(`Core/Mutants/Mutant.cs:45-51`). 죽은 호스트는 끝났다는 신호를 보내지 않으므로, 프로세스가 끝났는지 보지 않으면 한도까지 기다렸다가 시간 초과로 잘못 적힌다고 주석이 말한다(`MTP/AssemblyTestServer.cs:184-196`).
- **실패가 먼저다.** 실패한 테스트가 하나라도 있으면 그 뒤에 시간이 넘어도 죽음으로 적는다(`Core/Mutants/Mutant.cs:36-44`).
- **묶어 돌리다 막히면 하나씩 다시 돌려 범인을 찾는다**(`Core/MutationTest/MutationTestExecutor.cs:57-74`, `:90-107`).

### 한 번 빌드해 켜기

- **모든 변이를 한 DLL에 넣고 번호로 고른다.** 컴파일되지 않는 변이는 오류 자리를 보고 되돌린 뒤 다시 컴파일한다. 대개 1~3번이면 된다고 적는다(`docs/technical-reference/mutant-schemata.md:20-28`).
- **상수는 바꾸지 못한다.** 실행할 때 고르는 식은 상수가 아니기 때문이다(`:53-77`).
- **번호 읽기가 느리면 전부 느려진다.** 프로세스를 다시 쓰므로 번호를 부를 때마다 읽는데, 보통의 메모리 맵 읽기는 스레드끼리 막혀 몇 자리 수만큼 느려졌다고 적는다. 그래서 주소를 한 번 얻어 그대로 읽는다(`Core/InjectedHelpers/MutantControl.cs:18-30`, `:155-170`).
- **닿지 않는 테스트는 돌리지 않는다.** 기본이 테스트마다 어떤 변이에 닿았는지 적는 것이다(`docs/configuration.md:456-462`). 아무것도 닿지 않은 변이는 돌리지 않고 `NoCoverage`로 둔다(`Core/CoverageAnalysis/CoverageAnalyser.cs:159-164`).
- **정적 초기화에서 닿은 변이는 모든 테스트로 돌린다.** 초기화가 한 번만 돌아 어느 테스트의 것인지 알 수 없어서다(`docs/configuration.md:472-475`, `CoverageAnalyser.cs:143-150`). 일부는 따로 돌려야 한다고 표시한다(`:136-137`).
- **닿은 기록이 하나도 없으면 기록이 고장난 것으로 보고 최적화를 끈다**(`CoverageAnalyser.cs:44-50`).

### 흔들리는 테스트

- 바꾸지 않은 코드로 한 번 돌려 실패한 테스트는 판정에서 뺀다(`CoverageAnalyser.cs:145-155`). 절반 이상 실패하면 멈추고, 그 아래면 경고만 한다(`Core/Initialisation/InitialisationProcess.cs:167-175`). 한 번만 돌리므로 가끔 떨어지는 테스트는 가려내지 못한다.

## Proofmark에 주는 것

| 배운 것 | 쓸 자리(이슈) | 쓸지 |
|---|---|---|
| 셀 것이 없을 때 통과하는 구멍 | 약한 테스트를 막는 규칙(#418) | 우리 것은 반대로 둔다. 틀린 답을 하나도 못 만들었으면 "모름"이지 통과가 아니다. 사례 테스트를 둔다 |
| 전체 점수 하나로 막기 | #226, #418 | 쓰지 않는다. 어느 property가 약한지 말하지 못하고, 문턱값의 근거도 없다 |
| 시간 초과를 잡은 것으로 세기 | 끝나지 않음(#246) | 쓰지 않는다 |
| 기다리는 동안 프로세스가 죽었는지 함께 본다 | 죽음과 시간 초과 가르기(#246, #303) | 후보. 우리 실행기가 그렇게 하는지 먼저 확인한다 |
| 한 DLL에 모든 틀린 답을 넣고 번호로 고른다 | 속도(v0.1.4) | 후보. 정적 상태가 남는 문제 때문에 프로세스는 나누어 두고 빌드만 한 번으로 줄이는 안을 잰다 |
| 번호를 값싸게 읽는다 | 속도(v0.1.4) | 프로세스마다 번호가 하나면 시작할 때 한 번만 읽으면 된다 |
| 닿지 않은 것은 돌리지 않는다 | 속도(v0.1.4) | 후보. 정적 초기화에서 닿은 것은 예외로 둔다 |
| 기록이 통째로 비면 기록을 의심한다 | 도달 확인(#245에서 쓴 것과 같은 생각) | 후보. 빈 기록을 "닿지 않음"으로 읽지 않는다 |
| 뜻이 같은 변이를 가르는 법 | #418 | 답이 없다. 사람이 끄게 할 뿐이다 |

## 확인하지 못한 것

- `MutantControl.cs`의 176줄 뒤, VsTest 실행기, `CSharpRollbackProcess.cs`, 기준선(baseline) 비교는 읽지 않았다. 되돌리기는 문서의 설명만 보았다.
- 고정 커밋 뒤의 상류는 보지 않았다.
- 객체 안쪽의 빈 값과 도는 구조(#412, #414)는 다루는 주제가 아니어서 찾지 않았다.
