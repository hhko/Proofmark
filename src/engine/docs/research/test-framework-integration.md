# 테스트 프레임워크 통합 조사 (R5)

> 스냅숏(2026-12-10, 커밋 cb3d92b 기준). 조사 당시의 기록이며 규칙의 원천이 아닙니다. 낡아도 고치지 않고, 다시 조사하면 새로 씁니다.

`src/engine/docs/research/pbt-feature-catalog.md`의 R5(xUnit v3, TUnit, MSTest, NUnit 확장 API와 Microsoft.Testing.Platform)를 조사한 기록입니다. 1차 출처(공식 문서, 각 프로젝트의 GitHub 저장소)만 썼습니다. `reference/`는 읽지 않았고, 저장소는 OS 임시 폴더에 얕게 복제해 소스만 검색했습니다(빌드, 실행 없음).

## 0. 조사 대상과 버전

| 대상 | 확인한 버전(NuGet 최신 안정판, 2026-12-10) | 소스 커밋(기본 브랜치) |
|---|---|---|
| xUnit.net (`xunit.v3`) | 4.0.4 (패키지 이름은 계속 `xunit.v3`) | xunit/xunit `223689559ad7` (2026-12-07) |
| NUnit | 5.0.0 (5.1.0-beta.1 있음), NUnit3TestAdapter 6.4.0 | nunit/nunit `c5efff51c633` (2026-12-09) |
| MSTest (`MSTest.TestFramework`) | 4.5.3 | microsoft/testfx `4c03cbf20749` (2026-12-10) |
| TUnit | 1.91.0 | thomhurst/TUnit `caf40c20f799` (2026-12-10) |
| Microsoft.Testing.Platform | 2.5.3 | microsoft/testfx (위와 같음) |
| FsCheck / Hedgehog / CsCheck | 3.6.0 / 2.0.4 / 5.0.2 | `1ef52cfc65d5` / `21f554f68465` / `399c4cd84d6a` |

버전 출처: `https://api.nuget.org/v3-flatcontainer/<id>/index.json`. 과제는 "NUnit 4"라고 했지만 지금 안정판은 NUnit 5.0.0이므로 NUnit 5 소스를 봤습니다.

아래 GitHub 링크의 줄임 표기: `xunit@` = `https://github.com/xunit/xunit/blob/223689559ad749755763f225e229560b05a310fc/`, `nunit@` = `https://github.com/nunit/nunit/blob/c5efff51c633e71400360f027f8f2232c35aa0bd/`, `testfx@` = `https://github.com/microsoft/testfx/blob/4c03cbf2074983f1bb34a5a1355953ec24a83a29/`, `tunit@` = `https://github.com/thomhurst/TUnit/blob/caf40c20f79967552bc3dbd005ea44cc0e8f9778/`, `fscheck@` = `https://github.com/fscheck/FsCheck/blob/1ef52cfc65d5c318f5ee4da467df9087ad03e34c/`, `hedgehog@` = `https://github.com/hedgehogqa/fsharp-hedgehog/blob/21f554f68465c67de8d1cacf3eb66ade3f847b7c/`, `cscheck@` = `https://github.com/AnthonyLloyd/CsCheck/blob/399c4cd84d6a5bc27d2f45f46435fb38a5a5d135/`.

## 1. 특성 이름 충돌

### 1.1 C# 규칙

`[X]`는 `X`와 `XAttribute`를 모두 찾고, 둘 중 정확히 하나만 `System.Attribute` 파생 형식이면 그것으로 정해지고, 아니면 컴파일 오류입니다(C# 명세 §23.3, https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/language-specification/attributes). 따라서 (a) 같은 이름의 특성 클래스가 두 네임스페이스에서 함께 import되면 CS0104 모호성 오류가 나고, (b) 특성이 아닌 같은 이름의 클래스(예: CsCheck의 `Check`)는 특성 해석을 깨지 않지만 사람과 에이전트에게는 헷갈립니다.

### 1.2 `PropertyAttribute`

| 프레임워크 | 형식 | 흔히 import되는가 | 출처 |
|---|---|---|---|
| xUnit v3 | 없음(소스 검색에서 `Property`, `PropertyAttribute` 클래스 없음) | `Xunit`은 템플릿이 전역 using(`<Using Include="Xunit" />`) | `xunit@src/xunit.v3.templates/templates/project/xunit3/cs/TestProject.csproj` |
| NUnit 5 | `NUnit.Framework.PropertyAttribute`(봉인 안 됨, 메서드, 클래스, 어셈블리) | 모든 NUnit 테스트 파일이 `using NUnit.Framework;`를 씀(`[Test]`가 거기 있음). 템플릿의 전역 using 여부는 확인 못 함 | `nunit@src/NUnitFramework/framework/Attributes/PropertyAttribute.cs`, https://docs.nunit.org/articles/nunit/writing-tests/attributes/property.html |
| MSTest | `PropertyAttribute` 없음. 비슷한 것은 `TestPropertyAttribute` | `Microsoft.VisualStudio.TestTools.UnitTesting`은 `ImplicitUsings`가 켜지면 전역 using | `testfx@src/MSTest/TestFramework/Attributes/TestMethod/TestPropertyAttribute.cs`, `testfx@src/MSTest/TestFramework/MSTest.TestFramework.targets` |
| TUnit | `TUnit.Core.PropertyAttribute(string name, string value)` | `TUnitImplicitUsings` 기본값 `true`로 `TUnit.Core`가 전역 using. **모든 TUnit 프로젝트에서 자동 충돌** | `tunit@src/TUnit.Core/Attributes/TestMetadata/PropertyAttribute.cs`, `tunit@src/TUnit.Core/TUnit.Core.props`, `tunit@src/TUnit.Core/TUnit.Core.targets` |
| FsCheck | `FsCheck.Xunit.PropertyAttribute`, `FsCheck.NUnit.PropertyAttribute`, 그리고 `FsCheck.Property` 형식 | 해당 통합 패키지 사용자 | `fscheck@src/FsCheck.Xunit/PropertyAttribute.fs`, `fscheck@src/FsCheck.NUnit/FsCheckPropertyAttribute.fs`, `fscheck@src/FsCheck/Testable.fs` |
| Hedgehog | `Hedgehog.Xunit.PropertyAttribute`, `Hedgehog.NUnit.PropertyAttribute`, `Hedgehog.Linq.Property` | 해당 통합 패키지 사용자 | `hedgehog@src/Hedgehog.Xunit/PropertyTestAttributes.fs`, `hedgehog@src/Hedgehog.NUnit/PropertyAttribute.fs` |
| CsCheck | 없음 | | `cscheck@CsCheck/` 검색 |

결론: `[Property]`라는 이름은 NUnit과 TUnit 사용자에게 CS0104를 일으킵니다. TUnit은 전역 using이 기본이라 사용자가 아무것도 하지 않아도 충돌합니다. 별칭(`using PropertyAttribute = ...`)으로 피할 수는 있지만 "처음 쓰는 사람이 바로 통과"와 맞지 않습니다.

### 1.3 다른 후보 이름

네 프레임워크와 FsCheck, Hedgehog, CsCheck 소스에서 `class|type|record (Proof|Check|Law|Requirement|Spec)(Attribute)?`를 검색했습니다(테스트 폴더 제외).

| 후보 | 충돌 | 출처 |
|---|---|---|
| `Proof` / `ProofAttribute` | 없음 | 일곱 저장소 검색 |
| `Law` / `LawAttribute` | 없음 | 같음 |
| `Check` | 특성은 없음. 특성 아닌 형식이 둘: CsCheck `CsCheck.Check`(public static partial class, 이 라이브러리의 주 진입점), FsCheck `FsCheck.Check`(F# 타입). 특성 해석은 깨지 않지만 같은 파일에 `using CsCheck;`가 있으면 혼동 | `cscheck@CsCheck/Check.cs`, `fscheck@src/FsCheck/Runner.fs` |
| `Spec` | 특성은 없음. CsCheck에 `CsCheck.Spec`(public static class)과 `Spec<S>`(실행 가능한 명세) | `cscheck@CsCheck/Spec.cs` |
| `Requirement` | CsCheck에 `Requirement<S>`가 있으나 internal(`sealed class`, 접근 한정자 없음)이라 사용자에게 안 보임. 개념(문서에서 인용한 요구사항)은 겹침 | `cscheck@CsCheck/Spec.cs` |

NUnit 테스트 데이터에 `SpecAttribute`가 있지만 `src/NUnitFramework/testdata`의 internal 테스트용이라 배포 패키지와 무관합니다(`nunit@src/NUnitFramework/testdata/AttributeInheritanceData.cs`).

## 2. 예외로 결과를 알리는 방식

| 프레임워크 | 실패 | 건너뜀 | 결론 보류(inconclusive) | 출처 |
|---|---|---|---|---|
| xUnit v3 | 그 밖의 모든 예외 | `Assert.Skip`, `SkipUnless`, `SkipWhen`. 그리고 **메시지가 `$XunitDynamicSkip$`로 시작하는 모든 예외**. `[Fact(SkipExceptions = [...])]`로 지정한 예외 형식도 건너뜀 | 개념 없음 | https://xunit.net/docs/getting-started/v3/whats-new (2025-08-14), `xunit@src/xunit.v3.core/DynamicSkipToken.cs`, `xunit@src/xunit.v3.core/Internal/XunitRunnerHelper.cs`, `xunit@src/xunit.v3.core/Abstractions/Attributes/IFactAttribute_reflection.cs` |
| NUnit 5 | `AssertionException`은 Failure. 그 밖의 예외는 **Error**(Failure와 다른 결과 상태) | `IgnoreException`(`Assert.Ignore`) | `InconclusiveException`(`Assert.Inconclusive`). 판정은 `ex is ResultStateException` | `nunit@src/NUnitFramework/framework/Internal/Results/TestResult.cs`(`ExceptionResult`), `nunit@src/NUnitFramework/framework/Exceptions/` |
| MSTest | 그 밖의 예외 | `Assert.Inconclusive` 외의 동적 건너뜀 예외는 확인 못 함 | `AssertInconclusiveException`(판정은 `is AssertInconclusiveException`). `mapInconclusiveToFailed` 기본 `false` | `testfx@src/MSTest/MSTestAdapter.PlatformServices/Execution/TestMethodInfo.Execution.cs`, `testfx@src/MSTest/MSTestAdapter.PlatformServices/MSTestSettings.cs` |
| TUnit | 그 밖의 예외 | `Skip.Test(reason)`가 `SkipTestException`을 던짐 | `InconclusiveTestException` | `tunit@docs/docs/writing-tests/skip.md`, `tunit@src/TUnit.Core/Exceptions/` |

프레임워크를 참조하지 않고 건너뜀/보류를 알릴 수 있는가:
- 실패는 네 곳 모두 "아무 예외나 던지면 실패"라서 참조가 필요 없습니다. 다만 NUnit은 이를 Failure가 아닌 Error로 표시합니다.
- 건너뜀은 xUnit v3만 참조 없이 가능합니다(`$XunitDynamicSkip$` 메시지 접두어, 예외 형식 무관).
- NUnit, MSTest, TUnit은 각자의 예외 형식으로 판정하므로(`is` 검사) 그 어셈블리를 참조해야 합니다. 형식 이름으로 판정하는 코드는 NUnit과 TUnit 엔진에서 찾지 못했습니다(검색 범위: `TestResult.cs`, `TUnit.Engine`).
- 리플렉션 없이 이를 하려면 프레임워크별 얇은 패키지나, 컴파일 참조를 보고 해당 프레임워크 예외를 던지는 코드를 생성하는 소스 생성기가 필요합니다(설계 추론이며 검증 안 함).

## 3. 출력 캡처

| 프레임워크 | 테스트 출력 API | `Console` 캡처 기본값 | 출처 |
|---|---|---|---|
| xUnit v3 | `ITestOutputHelper`(생성자 주입) 또는 `TestContext.Current.TestOutputHelper`. 줄바꿈까지 버퍼링 | **꺼짐**. `[assembly: CaptureConsole]`로 켬. 테스트와 연결되지 않은 출력은 "silently discarded" | https://xunit.net/docs/getting-started/v3/whats-new, https://xunit.net/docs/capturing-output, `xunit@src/xunit.v3.core/ITestContext.cs` |
| NUnit 5 | `TestContext.Out`(결과로), `TestContext.Progress`, `TestContext.Error`(즉시 표시) | **켜짐**. `Console.WriteLine`은 ExecutionContext를 따라 실행 중인 테스트 출력에 들어감 | https://docs.nunit.org/articles/nunit/writing-tests/TestContext.html, `nunit@src/NUnitFramework/framework/TestContext.cs` |
| MSTest | `TestContext.Write/WriteLine`, `DisplayMessage`. `TestContext.Current` 정적 접근 있음 | **켜짐**. `OutputCaptureMode` 기본 `Result`(설정 키 `output:captureTrace`, runsettings `CaptureTraceOutput`) | `testfx@src/MSTest/TestFramework/TestContext.cs`, `testfx@src/MSTest/MSTestAdapter.PlatformServices/MSTestSettings.cs` |
| TUnit | `TestContext.Current.GetDefaultLogger()`, `TestContext.Output` | **켜짐**. `Console.WriteLine`을 가로채 비동기 컨텍스트로 테스트에 연결 | `tunit@docs/docs/extending/logging.md`, `tunit@src/TUnit.Engine/Logging/StandardOutConsoleInterceptor.cs` |

성공한 테스트의 출력이 보이는가:
- MTP 터미널 기본 `--output Normal`은 실패와 건너뜀 결과 블록만 보입니다. `Detailed`라야 통과 결과 블록도 보입니다. `--show-stdout`의 기본은 `All`이지만, MTP 2.3.0부터 LLM이나 AI 도구 환경을 감지하면 기본이 `Failed`로 바뀝니다(https://learn.microsoft.com/en-us/dotnet/core/testing/microsoft-testing-platform-terminal-output, 2026-11-20 갱신).
- 테스트 밖(세션 훅, 확장)에서 직접 쓴 `Console` 출력은 ANSI 진행 표시줄이 다시 그리며 지울 수 있습니다(같은 문서).
- MTP는 `Console`을 스스로 캡처하지 않습니다. 프레임워크가 `StandardOutputProperty`로 붙여야 합니다(https://learn.microsoft.com/en-us/dotnet/core/testing/microsoft-testing-platform-architecture-test-framework, 2026-11-16 갱신).
- VSTest 모드 xUnit v2의 `dotnet test`는 `--logger "console;verbosity=detailed"`가 있어야 출력을 보인다고 문서가 적습니다(https://xunit.net/docs/capturing-output). v3에서의 동작은 확인 못 함.

정리하면 라이브러리가 `Console`에 쓴 내용은 성공 시 기본 터미널에서 대부분 안 보이고, xUnit v3에서는 캡처도 안 됩니다.

## 4. 취소 토큰

| 프레임워크 | 방법 | 출처 |
|---|---|---|
| xUnit v3 | `TestContext.Current.CancellationToken`(시간 초과와 사용자 취소 모두에 신호). `ITestContextAccessor` 주입도 가능. 컨텍스트는 저장하지 말고 즉시 쓰라고 권고 | https://xunit.net/docs/getting-started/v3/whats-new, `xunit@src/xunit.v3.core/ITestContext.cs` |
| NUnit 5 | `TestContext.CurrentContext.CancellationToken`. `CancelAfter` 초과로 생긴 `OperationCanceledException`은 Failure, 전역 취소면 Cancelled | `nunit@src/NUnitFramework/framework/TestContext.cs`, `nunit@src/NUnitFramework/framework/Internal/Results/TestResult.cs` |
| MSTest | 테스트 메서드의 `CancellationToken` 매개변수, `TestContext.CancellationToken`(`CancellationTokenSource.Token`). `[Timeout(..., CooperativeCancellation = true)]`(3.6+) | https://learn.microsoft.com/en-us/dotnet/core/testing/unit-testing-mstest-writing-tests-controlling-execution (2026-10-01), `testfx@src/MSTest/TestFramework/TestContext.cs` |
| TUnit | 테스트 메서드 `CancellationToken` 매개변수 주입, `TestContext.Execution.CancellationToken` | `tunit@docs/docs/execution/cancellation.md` |

공통 경로는 없습니다. 프레임워크 무관 엔진은 토큰을 매개변수로 받는 API를 두고, 사용자가 프레임워크 토큰을 넘기게 해야 합니다.

## 5. 병렬, 순서, 재시도 기본값

| 프레임워크 | 병렬 기본 | 순서 | 재시도 | 출처 |
|---|---|---|---|---|
| xUnit v3 | 켜짐. 컬렉션(기본은 클래스 하나) 사이 병렬, 컬렉션 안은 순차. 기본 알고리즘 `Conservative` | 컬렉션과 테스트 케이스 순서를 어셈블리 고유 ID 기반으로 섞음(같은 위치면 같은 순서, CI에선 다름) | 내장 `Retry` 특성 없음(소스 검색) | https://xunit.net/docs/running-tests-in-parallel, https://xunit.net/docs/getting-started/v3/whats-new |
| NUnit 5 | 꺼짐("By default, tests are not parallel") | `[Order]` 없으면 "indeterminate" | `[Retry(n)]`. 기본은 단언 실패만 재시도, 그 밖의 예외는 Error로 끝나고 재시도 안 함. `RetryExceptions`(4.5.0+) | https://docs.nunit.org/articles/nunit/writing-tests/attributes/parallelizable.html, https://docs.nunit.org/articles/nunit/writing-tests/attributes/order.html, https://docs.nunit.org/articles/nunit/writing-tests/attributes/retry.html |
| MSTest | 꺼짐. `[assembly: Parallelize]` 등으로 켬. MSTEST0001 분석기가 명시를 권함 | 무작위 순서 설정(`RandomizeTestOrder`) 있음, 기본값 확인 못 함 | `[Retry(n)]`(3.8+, 실패나 시간 초과면 재시도). MTP `--retry-failed-tests`와 곱으로 작동 | https://learn.microsoft.com/en-us/dotnet/core/testing/unit-testing-mstest-writing-tests-controlling-execution, `testfx@src/MSTest/TestFramework/Attributes/TestMethod/RetryAttribute.cs` |
| TUnit | 켜짐. 모든 테스트 병렬, 최대 프로세서 수의 2배 | 병렬이라 순서 없음. `[NotInParallel(Order = n)]`, `[DependsOn]` | `[Retry(n)]`. **모든 예외에 재시도**(`ShouldRetry` 재정의 가능) | `tunit@docs/docs/execution/parallelism.md`, `tunit@docs/docs/writing-tests/ordering.md`, `tunit@docs/docs/execution/retrying.md` |
| MTP 공통 | | | `Microsoft.Testing.Extensions.Retry`의 `--retry-failed-tests`(프로세스 단위) | https://learn.microsoft.com/en-us/dotnet/core/testing/microsoft-testing-platform-cli-options |

## 6. Microsoft.Testing.Platform (MTP)

### 6.1 어느 프레임워크가 MTP 위에서 도는가

| 프레임워크 | MTP | VSTest | 출처 |
|---|---|---|---|
| MSTest | MSTest runner(3.2.0+). `MSTest.Sdk`면 기본 켜짐, 아니면 `EnableMSTestRunner` | 지원 | https://learn.microsoft.com/en-us/dotnet/core/testing/unit-testing-mstest-running-tests (2026-11-19) |
| NUnit | NUnit runner(NUnit3TestAdapter 5.0+), `EnableNUnitRunner=true`와 `OutputType=Exe`. 문서는 "feature parity"에 시간이 걸린다고만 적고 빠진 기능 목록은 없음 | 지원 | https://docs.nunit.org/articles/vs-test-adapter/NUnit-And-Microsoft-Test-Platform.html |
| xUnit v3 | 지원(`xunit.v3.mtp-v2` 계열 패키지). 4.0부터 MTP v1 미지원 | 지원 | https://learn.microsoft.com/en-us/dotnet/core/testing/microsoft-testing-platform-intro (2026-11-27), https://xunit.net/docs/getting-started/v3/native-aot |
| TUnit | MTP 위에서만 | **미지원** | 같은 intro 문서, https://learn.microsoft.com/en-us/dotnet/core/testing/test-platforms-overview (2026-11-06) |

`dotnet test`는 기본이 VSTest 모드이고, MTP 전용 모드는 .NET 10 SDK부터 `global.json`으로 고릅니다. .NET 11부터 `DOTNET_TEST_RUNNER` 환경 변수로 프로세스 단위 재정의가 됩니다. 한 솔루션에서 VSTest 프로젝트와 MTP 프로젝트를 섞는 것은 지원하지 않습니다(test-platforms-overview, unit-testing-mstest-running-tests).

### 6.2 확장 지점

출처: https://learn.microsoft.com/en-us/dotnet/core/testing/microsoft-testing-platform-architecture-extensions (2026-10-28 갱신), 위 test-framework 문서.

| 필요 | 확장 지점 | 비고 |
|---|---|---|
| (a) 세션 시작과 끝 관찰 | `ITestSessionLifetimeHandler`(in-process, `OnTestSessionStartingAsync`, `OnTestSessionFinishingAsync`), `ITestHostApplicationLifetime`(`BeforeRunAsync`, `AfterRunAsync`), 프로세스 밖은 `ITestHostProcessLifetimeHandler` | 호출 순서가 문서에 15단계로 정리됨 |
| (b) 결과 소비 | `IDataConsumer`. `DataTypesConsumed`에 `TestNodeUpdateMessage`를 넣고 `ConsumeAsync`에서 형식 분기 | 같은 UID의 생산자 데이터는 받지 않음 |
| (c) 테스트별 속성 추가 | `TestNode.Properties`(`PropertyBag`)에 `TestMetadataProperty`, `StandardOutputProperty`, `FileArtifactProperty`, `AssertionFailureProperty`(2.4+) 등 | **문서상 이 속성을 붙이는 주체는 테스트 프레임워크**. 다른 프레임워크의 노드에 확장이 속성을 덧붙이는 API는 찾지 못함 |
| 세션 단위 파일 | `IDataProducer`로 `SessionFileArtifact` 게시 | 테스트별 파일은 프레임워크가 `FileArtifactProperty`로 |
| 명령줄 옵션 | `ICommandLineOptionsProvider` | 등록 안 된 옵션은 종료 코드 5 |
| 자동 등록 | NuGet에 `TestingPlatformBuilderHook` 클래스와 MSBuild props를 넣으면 생성된 진입점이 호출. `GenerateTestingPlatformEntryPoint=false`면 수동 등록 필요 | MSTest, NUnit, xUnit runner는 `Microsoft.Testing.Platform.MSBuild`를 전이 포함 |

상태 속성은 Passed, Skipped, Failed(단언), Error(그 밖), Timeout, Cancelled, InProgress, Discovered이고 **Inconclusive 상태는 없습니다**(test-framework 문서). 임의의 `IProperty`는 in-process 소비자만 보고 외부 클라이언트로 직렬화되지 않으며, 외부로 나가는 키-값은 `TestMetadataProperty`(traits)뿐입니다(같은 문서, CLI options 문서의 `--list-tests json` 절).

프레임워크가 사용자에게 주는 테스트별 첨부 경로는 있습니다: xUnit `TestContext.Current.AddAttachment`, `KeyValueStorage`(`xunit@src/xunit.v3.core/ITestContext.cs`), NUnit `TestContext.AddTestAttachment`(`nunit@src/NUnitFramework/framework/TestContext.cs`), MSTest `TestContext.AddResultFile`(`testfx@src/MSTest/TestFramework/TestContext.cs`), TUnit `TestContext.Output.AttachArtifact`(`tunit@src/TUnit.Core/TestContext.Output.cs`). 이것들이 MTP의 어떤 속성으로 바뀌는지는 프레임워크마다 다르며 확인 못 함.

### 6.3 VSTest 사용자, AOT

- MTP 확장은 VSTest 모드에서 돌지 않습니다. VSTest는 NUnit, xUnit, MSTest의 기본 경로로 남아 있고 Azure DevOps `VSTest@3` 같은 통합이 VSTest에 묶여 있습니다(test-platforms-overview). 따라서 MTP 확장에만 기대는 기능은 VSTest 사용자를 제외합니다.
- AOT: MTP는 Native AOT와 트리밍을 지원하고 VSTest는 지원하지 않습니다(test-platforms-overview, intro). xUnit은 4.0부터 별도 `*.aot` 패키지로 Native AOT 지원(최소 .NET 9, C#만, 제네릭 테스트 메서드 등 제외; https://xunit.net/docs/getting-started/v3/native-aot, 2026-05-02). MSTest는 소스 생성기로 지원하되 제한이 있다고 문서가 적고(https://learn.microsoft.com/en-us/dotnet/core/testing/unit-testing-mstest-sdk, https://learn.microsoft.com/en-us/dotnet/core/testing/unit-testing-mstest-intro), testfx 이슈 #10994(IL2026/IL3050 경고), #11718(`IsAotCompatible`이 꺼져 있음)이 열려 있습니다(https://github.com/microsoft/testfx/issues/10994, https://github.com/microsoft/testfx/issues/11718, 열림 상태는 검색 결과 기준이며 직접 확인 못 함). TUnit은 소스 생성 모드로 AOT를 지원(`tunit@docs/docs/writing-tests/aot.md`). NUnit의 AOT 지원은 저장소에서 `IsAotCompatible`을 찾지 못했고 공식 언급도 찾지 못해 확인 못 함.

## 7. 권고와 위험

계획("테스트는 통과/실패만 본다, 증명 판정과 집계 JSON은 얇은 dotnet tool CLI, IDE 표시는 0.3의 MTP 확장")을 막는 **차단 요인은 찾지 못했습니다**. 실패를 예외로 알리는 방식은 네 프레임워크 모두에서 참조 없이 작동합니다(2절). 위험은 다음과 같습니다.

1. **이름 `Property` 금지에 가깝습니다.** NUnit과 TUnit에서 CS0104가 나고, TUnit은 기본 전역 using이라 설치 즉시 충돌합니다(1.2절). FsCheck와 Hedgehog 사용자도 이 이름을 다른 의미로 압니다. `Proof`, `Law`는 조사 범위에서 충돌이 없습니다. `Check`, `Spec`은 특성 충돌은 없지만 CsCheck의 주 API 이름과 같아 혼동 위험이 있습니다.
2. **재시도가 반례를 숨길 수 있습니다.** TUnit `[Retry]`는 모든 예외에 재시도하고, MSTest `[Retry]`와 MTP `--retry-failed-tests`도 실패면 다시 돕니다(5절). 재시도마다 시드가 바뀌면 찾은 반례가 다음 시도에서 사라지고 "flaky 통과"로 끝납니다. 시드를 테스트 식별자에서 결정적으로 정하거나 재시도 시 같은 시드를 쓰는 설계가 필요합니다. NUnit `[Retry]`는 기본으로 비단언 예외를 재시도하지 않습니다.
3. **NUnit은 우리 실패를 Error로 표시합니다.** `AssertionException`이 아니면 Failure가 아니라 Error입니다(2절). 통과/실패 판정에는 문제없지만 보고서의 범주는 달라집니다.
4. **건너뜀과 보류(vacuous, 판정 불가)를 테스트에 보이려면 프레임워크별 코드가 필요합니다.** xUnit만 `$XunitDynamicSkip$` 접두어로 참조 없이 가능합니다. MTP에는 Inconclusive 상태가 아예 없습니다. 0.1처럼 통과/실패만 보이면 이 문제는 미뤄지지만, vacuous 속성을 "통과"로 보이게 할지 "실패"로 보이게 할지는 0.1에서 정해야 합니다.
5. **0.3의 MTP 확장은 다른 프레임워크의 테스트 노드에 증명 판정을 덧붙이지 못할 수 있습니다.** 문서상 테스트별 속성(`TestMetadataProperty`, `FileArtifactProperty` 등)은 프레임워크가 붙입니다(6.2절). 확장이 할 수 있는 것은 결과 소비(`IDataConsumer`), 세션 단위 파일(`SessionFileArtifact`), 출력 장치 메시지입니다. IDE의 테스트별 표시가 목표라면 각 프레임워크의 첨부 API(6.2절 끝)를 엔진이 부르는 경로가 필요하고, 이는 프레임워크 참조를 뜻합니다. 확장이 자기 `TestNodeUpdateMessage`를 게시해 기존 노드를 보강할 수 있는지는 확인 못 함.
6. **MTP 확장은 VSTest 사용자를 제외합니다**(6.3절). CLI와 JSON 리포트를 기본 경로로 두는 0.1 계획은 이 위험을 피합니다. CLI가 결과를 모으는 방법(파일로 내보내기 등)은 테스트 러너와 무관해야 합니다.
7. **출력은 성공 시 보이지 않는다고 가정해야 합니다.** xUnit v3는 `Console`을 기본으로 캡처하지 않고, MTP 터미널은 기본으로 통과 결과 블록을 숨기며, AI 도구 환경에선 통과 테스트의 stdout도 숨깁니다(3절). 증명 판정을 `Console`로만 내면 에이전트가 못 봅니다. 파일 리포트가 원본이어야 합니다.
8. **병렬 실행이 기본인 곳이 있습니다**(xUnit, TUnit). 엔진의 전역 상태(시드 공급, 리포트 수집기)는 스레드 안전하고 테스트별로 분리돼야 합니다. AsyncLocal이나 명시적 컨텍스트 전달이 필요합니다.
9. **취소 토큰의 공통 경로가 없습니다**(4절). 긴 속성 실행을 끊으려면 엔진 API가 `CancellationToken`을 받아야 합니다.
10. **AOT**: 엔진이 리플렉션 없이 돌면 MTP, xUnit AOT, TUnit, MSTest 소스 생성 모드와 맞습니다. NUnit은 AOT 지원을 확인 못 했으므로 NUnit 사용자의 AOT 시나리오는 보장 대상에서 빼는 편이 안전합니다.
