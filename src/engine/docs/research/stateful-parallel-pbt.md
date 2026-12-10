# 상태 테스트와 병렬 테스트: 결정성을 지키며 할 수 있는가

> 스냅숏(2026-12-10, 커밋 f85c874 기준). 조사 당시의 기록이며 규칙의 원천이 아닙니다. 낡아도 고치지 않고, 다시 조사하면 이 줄을 새로 씁니다. 현재 규칙은 `AGENTS.md`와 `ssot/`에 있습니다.

- 근거: 글 두 편(아래 출처), `reference/permissive/coyote`(v1.7.11, MIT)와 `reference/permissive/CsCheck`(Apache-2.0)의 소스를 읽은 결과. 빌드하거나 실행하지 않았다.
- 근거 표기: `경로:줄`은 `reference/permissive/` 기준. CO=`coyote`, CS=`CsCheck/CsCheck`.
- 질문: Proofmark가 상태 테스트(F7)와 병렬 테스트(F8)를 약속 1(같은 입력, 같은 판정)과 AOT 원칙을 지키며 낼 수 있는가. 언제 설계해야 하는가.

## 1. stevana, "The sad state of property-based testing libraries" (2024-07-02)

출처: https://stevana.github.io/the_sad_state_of_property-based_testing_libraries.html

- 주장: 상태 테스트(명령 순서를 모델과 비교)와 병렬 테스트(같은 모델을 재사용하고 선형화 가능성을 검사)가 PBT의 최첨단이다. Erlang QuickCheck(Quviq)가 2006~2009년에 보였지만 대부분의 라이브러리에 둘 중 하나가 없다.
- 관찰: 저자가 아는 한, 처음 설계에 없던 병렬 테스트를 나중에 더한 라이브러리는 없다. FsCheck의 병렬 지원 이슈는 2016년부터 열려 있다.
- 처방: 상태 머신 명세 대신 fake(메모리 안의 참조 구현)를 모델로 쓴다. fake는 mock에 익숙한 개발자가 쓰기 쉽고, 같은 property로 계약 검사한 뒤 통합 테스트의 대역으로 재사용할 수 있다. 구현은 약 400줄의 Haskell로 보였다(https://github.com/stevana/stateful-pbt-with-fakes).
- 경합: 축소하는 도중에 경합이 사라질 수 있다. 결정적 스레드 스케줄러가 제대로 된 해법이고, 시간 지연을 넣는 것은 임시방편이다.
- 그 밖: 명령 분포 통계로 생성기가 명령 하나를 빠뜨린 것을 잡은 예가 있다. fake로 장애 주입이 쉬워진다는 각주가 있다.
- 한계: 2024년의 Haskell 중심 조사다. 통합 축소나 choice-sequence 축소는 다루지 않고, LLM은 언급하지 않는다. .NET은 CsCheck(상태와 병렬 모두)와 FsCheck(상태만 실험적)만 나온다.

## 2. Anthony Lloyd, "CsCheck happy state" (2024-07-07)

출처: https://anthonylloyd.github.io/blog/2024/07/07/cscheck-happy-state

- 위 글에 대한 CsCheck 저자의 응답. 무작위 표본의 크기로 축소하므로 QuickCheck처럼 병렬 실패를 여러 번 반복해 재현할 필요가 없다고 주장한다. 상태 테스트와 병렬 테스트의 한계는 적지 않았다.

## 3. CsCheck가 하는 방식 (소스)

- 상태 테스트: `SampleModelBased<Actual, Model>`(CS/Check.cs:1236-1239). 초기 (실제, 모델) 쌍과 연산 목록을 받아, 연산마다 양쪽에 적용하고 끝에서 한 번 같은지 본다(:1265-1283).
- 병렬 테스트: `SampleParallel`(CS/Check.cs:1729-1730), 모델 판(:1905-1990). 한 PCG seed에서 순차 접두 연산 0~10개, 병렬 연산 2~5개, 스레드 수 2개 이상을 뽑는다(:1758-1764).
- 실행: 실제 OS 스레드를 띄우고, 공유 카운터로 연산을 나눠 가지며, 어느 스레드가 어느 연산을 했는지 기록한다(CS/Utils.cs:463-499).
- 선형화 검사: 스레드별 순서를 지키는 모든 끼워 넣기를 다시 돌려 **최종 상태**가 같은 것이 있는지 본다(CS/Utils.cs:556-601). 연산별 반환값이나 호출과 응답의 이력은 보지 않는다.
- 축소: 일반 크기 기반 무작위 축소. 구조적 축소는 없다(CS/Check.cs:75,107-129).
- 재현은 부분적이다. seed는 초기 상태, 연산, 스레드 수를 고정하지만 실제 끼워 넣기 순서는 고정하지 못한다. 그래서 seed를 주면 실패가 다시 날 때까지 최대 100번 다시 돌린다(`replay`, CS/Check.cs:32,56,1769-1787). seed 문자열에 관찰된 스레드 배정을 담아 연산을 같은 스레드에 묶을 수 있지만(:1740-1746, CS/Utils.cs:509-547), 스레드 사이의 시간은 여전히 비결정적이다.
- AOT: `IsAotCompatible=true`(CS/CsCheck.csproj:30,32). 기본 `Equal`은 실행 중 타입 검사를 쓴다(CS/Utils.cs:438-458).

## 4. Coyote가 하는 방식 (소스)

- 스케줄 통제: 빌드 뒤 Mono.Cecil로 IL을 다시 쓴다(CO/Source/Test/Rewriting/RewritingEngine.cs). Task와 async 기계, Thread, lock(Monitor), SemaphoreSlim, Interlocked, 대기 핸들, 동시 컬렉션 등을 통제되는 대역으로 바꾸고(CO/Source/Test/Rewriting/Passes/Rewriting/Types/TypeRewritingPass.cs:30-111), 필드 읽기와 쓰기 앞에 스케줄 지점을 넣는다.
- 실행: 연산마다 실제 스레드를 주되 한 번에 하나만 돌게 직렬화한다. 스케줄 지점마다 전략이 다음 연산을 고른다(CO/Source/Core/Runtime/CoyoteRuntime.cs:764-935).
- 전략: Random, Probabilistic, Prioritization(PCT), DelayBounding, QLearning, DFS 등과 이들을 섞어 돌리는 portfolio(CO/Source/Core/Runtime/Scheduling/OperationScheduler.cs:126-179).
- 재현: seed만이 아니라 **결정 목록**을 기록한다. 실행 기록은 단계 문자열 목록을 담은 JSON이고(CO/Source/Core/Runtime/ExecutionTrace.cs, CO/Source/Test/SystematicTesting/Reports/TraceReport.cs), 다시 돌릴 때 그 목록을 그대로 따른다(CO/Source/Core/Testing/Interleaving/InterleavingStrategy.cs:44-80).
- IL을 다시 쓰지 않는 길: actor 런타임과 공개 `SchedulingPoint` API(CO/Source/Core/Runtime/Scheduling/SchedulingPoint.cs:22-209)는 API 호출로 통제된다. 일반 `Task.Run`, lock, Interlocked는 통제되지 않아 결정성이 깨진다(CO/Source/Test/SystematicTesting/TestingEngine.cs:217-222).
- AOT: 관련 표시가 없다. 대상은 net8.0과 netstandard2.0이다(CO/Common/build.props:51-57). 테스트 발견, actor, 실행 기록 읽기에 리플렉션을 쓰고, Mono.Cecil과 원격 측정 패키지에 의존한다.

## 5. Proofmark에 주는 의미

- 병렬 테스트는 상태 테스트의 모델 API를 처음 정할 때 함께 설계해야 한다(1절의 관찰). 내놓는 시점은 나눌 수 있지만 설계는 나눌 수 없다.
- CsCheck의 병렬 실패는 seed로 한 번에 재현되지 않는다(3절). 약속 1을 지키려면 Coyote처럼 스케줄을 직렬화하고 결정 목록을 기록해야 한다(4절). choice-sequence 엔진에서는 그 결정 목록을 선택 기록의 일부로 담을 수 있고, 그러면 축소도 같은 기록 위에서 한다. 이것이 검증할 가설이다.
- Coyote를 의존성으로 쓰기는 어렵다. IL 재작성과 리플렉션은 AOT·트리밍 원칙과 맞지 않는다. 빌릴 것은 설계(직렬화된 연산, 전략 묶음, 결정 기록과 재생)다. 통제 범위는 Coyote의 IL 없는 길처럼 Proofmark가 주는 API(연산 경계, 명시적 스케줄 지점) 안으로 한정하는 안이 후보다.
- CsCheck의 선형화 검사는 최종 상태만 본다. 연산별 반환값까지 모델과 비교하면 더 많은 경합을 잡는다(stevana의 방식).
- fake를 모델로 쓰는 안은 요구사항 추적과 맞물린다. 요구사항에서 쓴 fake는 실행되는 업무 규칙이고, 에이전트는 fake를 잘 쓴다. 0.6 상태 테스트의 첫 설계 후보로 둔다.
