# Proofmark

[![CI](https://github.com/hhko/Proofmark/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/hhko/Proofmark/actions/workflows/ci.yml)
[![Line coverage](https://hhko.github.io/Proofmark/coverage/badge.svg)](https://hhko.github.io/Proofmark/coverage/)

> 요구사항이 증명되기 전에는 끝난 것이 아니다.

Proofmark는 .NET 11 / C# 15용 property-based testing 패키지입니다. 요구사항마다 결정적(Deterministic)인 property 테스트를 붙이고, 그 요구사항을 증명했는지 LLM 없이 판정합니다. 요구사항에서 출발해 코딩 에이전트와 TDD로 구현하는 팀이 씁니다.

## 왜 필요한가

코딩 에이전트는 코드와 그 코드의 테스트를 함께 씁니다. 에이전트가 코드에서 놓친 경우는 테스트에서도 놓치기 쉽습니다. 그래서 테스트가 다 통과해도 코드가 틀릴 수 있습니다. 우리는 이것을 **거짓 green**이라고 부릅니다. property 자체가 아무것도 증명하지 않고 통과하는 두 번째 층은 아래 "무엇으로 재나"에서 다룹니다.

- 작은 과제에서는 드뭅니다. 우리 실험에서 한 파일 규모 과제 50회는 거짓 green이 0이었습니다(`exp:red-check-value`).
- 실제 저장소에서는 흔합니다. 한 연구는 실제 저장소의 이슈에서 테스트를 통과한 패치의 7.8~29.6%가 틀렸다고 보고했습니다([`docs/research/llm-false-green-research.md`](docs/research/llm-false-green-research.md)). [ephyra](https://github.com/datadog-labs/ephyra)가 오픈소스 27곳에서 찾아 보고한 버그 중 나이를 기록한 478건을 보면, 249건이 코드에 들어온 지 1년이 안 된 변경이었습니다. 478건 모두 CI와 리뷰를 통과한 코드였습니다.

에이전트가 쓴 코드를 당신이 전부 다시 읽으면, 에이전트에게 맡겨서 아낀 시간을 그 자리에서 돌려줍니다. Proofmark는 에이전트가 고르지 않은 입력으로 요구사항을 검사하고, 누가 다시 돌려도 같은 판정이 나오게 합니다.

사람이 코드와 테스트를 함께 써도 같은 일이 생깁니다. 에이전트는 그런 코드를 사람이 다 읽을 수 없을 만큼 빨리 늘렸습니다. 그래서 아래 비전과 미션은 누가 코드를 썼는지 가리지 않습니다.

## 비전

누가 쓴 코드든, 개발자가 다 읽지 않고도 요구사항이 지켜졌다고 믿는 .NET 개발.

## 미션

승인한 요구사항에서 시작해, 결정적(Deterministic) 증거로 검증을 끝낸다.

요구사항마다 property 테스트를 붙이고, 그 테스트가 틀린 코드는 거부하고(red) 구현은 통과한다는(green) 것을 판정할 때마다 다시 보여 증거로 삼습니다. 결정적이라는 것은 누가 어디서 다시 돌려도 같은 판정이 나온다는 뜻입니다. 개발자는 명령 하나로 어떤 요구사항을 어떤 증거로 증명했는지 확인합니다.

## 세 가지 약속

미션을 지키는 방법입니다.

1. **같은 입력, 같은 판정.** 같은 seed로 돌리면 어느 머신에서든 같은 결과가 나옵니다. 한 번 찾은 반례는 저장해 두고 다음 실행마다 다시 확인합니다.
2. **증거 없는 통과는 없다.** 구현이 무엇이든 참이거나 아무것도 검사하지 않는 property는 거부합니다.
3. **틀린 코드를 거부한 것만 증거가 된다.** Proofmark가 만든 틀린 코드(본문을 비운 구현)를 단언으로 거부하지 못하는 property로는 요구사항을 증명했다고 인정하지 않습니다.

## 무엇으로 재나

미션과 약속마다 출시 기준이 하나 이상 있습니다. 비전은 직접 재지 않고 미션을 거쳐 잽니다.

미션은 실제 .NET 오픈소스 사례 연구에서 두 층으로 잽니다.
- 1층: Proofmark property가 버그를 찾는가.
- 2층: 에이전트가 쓴 property가 아무것도 증명하지 않고 통과할 때, Proofmark의 관문이 막는가. 다른 PBT 패키지는 이것을 기본으로 막지 않습니다([`ADR 0018`](docs/decisions.md)).

나머지 두 미션 기준은 추적 리포트가 결정적인지, Proofmark가 자기 요구사항을 추적하고 증명하는지 봅니다. 문턱 근거가 "가설"인 기준은 첫 측정 뒤에 문턱값을 정합니다.

사용성은 LLM 페르소나로 잽니다. 에이전트 고객에게는 직접 신호지만 사람 개발자에게는 대리 신호이므로, 정식 출시 전에 처음 보는 개발자로 한 번 보정합니다.

<!-- generated:goal-measures 원본: ssot/roadmap.json, ssot/release-criteria.json, results/ → dotnet tasks.cs -- matrix render. 직접 편집하지 마세요. -->
| 목표 | 기준 | 질문 | 마일스톤 | 통과 기준 | 문턱 근거 | 지금 판정 |
|---|---|---|---|---|---|---|
| 미션 | `crit:agent.false-green` | Proofmark의 관문이 에이전트가 쓴 property의 거짓 green을 줄이는가? | 0.6.0 | 첫 사례 연구 뒤에 상대 규칙으로 정한다 | 가설 | 측정 안 함 |
| 미션 | `crit:casestudy.bugs` | Proofmark property가 실제 .NET 오픈소스에서 원저자가 인정하는 버그를 찾는가? | 0.2.0 | 첫 사례 연구는 기준선이다. 그 결과를 기록하고, 두 번째 대상부터 적용할 상대 규칙의 숫자를 이 기준의 history에 고정한다 | 가설 | 측정 안 함 |
| 미션 | `crit:trace.report` | 추적 리포트가 결정적인가? | 0.4.0 | 100% 동일 | 근거 있음 | 측정 안 함 |
| 미션 | `crit:dogfood.requirements` | Proofmark가 자기 요구사항을 스스로 추적하고 증명하는가? | 0.4.0 | 추적 100%(0.4.0), 증명 100%(0.9.0) | 근거 있음 | 측정 안 함 |
| 약속 1 | `crit:det.same-seed` | 같은 seed는 어디서든 같은 판정을 내는가? | 0.1.0 | 100% 동일 | 근거 있음 | 측정 안 함 |
| 약속 1 | `crit:det.replay-token` | 실패 리포트의 재현 토큰으로 다른 OS에서 같은 반례를 얻는가? | 0.1.0 | 100% | 근거 있음 | 측정 안 함 |
| 약속 1 | `crit:det.regression-memory` | 저장된 반례를 잊거나 조용히 버리지 않는가? | 0.2.0 | 재현 100%, stale 표면화 100% | 근거 있음 | 측정 안 함 |
| 약속 1 | `crit:det.no-ambient` | 기본 설정에서 시계, 환경, 스레드 순서가 결과를 바꾸는가? | 0.1.0 | 변화 0건 | 근거 있음 | 측정 안 함 |
| 약속 1 | `crit:det.parallel-replay` | 병렬 property의 실패를 seed 하나로 한 번에 재현하는가? | 0.8.0 | 100% 동일 | 근거 있음 | 측정 안 함 |
| 약속 1 | `crit:shrink.vs-cscheck` | shrinking-challenge에서 CsCheck보다 덜 줄이는 과제가 있는가? | 0.2.0 | worse_tasks == 0 | 가설 | 측정 안 함 |
| 약속 1 | `crit:shrink.minimal` | 알려진 최소 반례에 도달하는 과제가 기준 라이브러리 이상인가? | 0.1.0 | minimal_tasks >= baseline | 가설 | 측정 안 함 |
| 약속 1 | `crit:shrink.cost` | 축소 호출 수가 기준 라이브러리에 비해 감당할 만한가? | 0.2.0 | <= 3.0 | 가설 | 측정 안 함 |
| 약속 2 | `crit:gate.vacuity-recall` | 공허한 property를 놓치지 않는가? | 0.5.0 | 100% | 근거 있음 | 측정 안 함 |
| 약속 2 | `crit:gate.vacuity-false-positive` | 정상 property를 잘못 거부하지 않는가? | 0.5.0 | <= 2% | 가설 | 측정 안 함 |
| 약속 2 | `crit:gate.mutation` | 리포트가 property의 결함 검출력(변이 점수)을 보여 주는가? | 0.5.0 | 모든 리포트에 점수 포함 | 근거 있음 | 측정 안 함 |
| 약속 2 | `crit:gate.health` | 잘못 쓴 생성기를 원인과 처방과 함께 알려 주는가? | 0.5.0 | 결함 사례 검출 100%, 정상 사례 경고 0건 | 가설 | 측정 안 함 |
| 약속 3 | `crit:red.proof` | 먼저 실패하지 않은 property를 증거로 인정하지 않는가? | 0.6.0 | 100% | 근거 있음 | 측정 안 함 |
| 약속 3 | `crit:guard.weakening` | 승인된 property의 약화를 잡는가? | 0.6.0 | 말뭉치마다 탐지 수가 기준선 이상이고, 놓친 사례는 리포트와 README 한계에 이름으로 나온다 | 근거 있음 | 측정 안 함 |
<!-- /generated:goal-measures -->

## 하지 않는 것

- LLM 래퍼가 아닙니다. 패키지 안에서 LLM을 호출하지 않습니다.
- property를 구현보다 먼저 썼는지, 요구사항을 옳게 옮겼는지는 증명하지 않습니다. 증거가 말하는 것은 property가 어떤 틀린 코드를 거부하는가입니다. 요구사항과 property의 연결은 승인과 리뷰가, 작성 순서는 테스트와 구현을 다른 에이전트가 쓰는 방식이 맡습니다.
- 테스트를 대신 써 주는 도구가 아닙니다. 개발자나 에이전트가 테스트를 쓰고, Proofmark는 판정합니다.
- 실제 네트워크·프로세스 장애 주입, 일반 property에 붙이는 실패율 상한, git 밖의 증거 DB는 만들지 않습니다. 장애 주입은 같은 명령으로 재현되지 않습니다. 실패율 상한은 아무것도 검사하지 않는 property도 똑같이 받습니다. 증거 DB는 저장소 밖에 두 번째 기록을 만듭니다.
- 협업 기능 없이는 못 쓰는 패키지가 아닙니다. .NET PBT 패키지 셋(CsCheck, FsCheck, Hedgehog) 가운데 둘 이상이 충실하게 제공하는 기능을 정식 출시(`v1.0.0`)에 모두 넣으므로, 독립 PBT 패키지로 씁니다.

## v0.1.0의 한계

v0.1.0의 "증명됨"은 아래 경우를 막지 못합니다. 괄호 안은 막을 마일스톤이고, 순서는 [로드맵](ssot/roadmap.md)에 있습니다.

- 승인한 뒤 property를 느슨하게 고쳐도, 본문을 비운 구현을 거부하면 "증명됨"이 나옵니다(Red 증명과 승인).
- 기존 코드를 고칠 때, property가 바뀐 동작을 잡는지 이전 판으로 확인하지 않습니다(Red 증명과 승인).
- 시계, 환경, 문화권처럼 생성하지 않은 입력에 기대 통과해도 "증명됨"이 나옵니다. 다른 머신에서는 판정이 달라질 수 있습니다(독립 PBT).
- 다른 테스트가 바꾼 공유 상태에 기대 통과해도 "증명됨"이 나옵니다(독립 PBT).
- 허용 오차 같은 합격선을 제품의 바뀌는 상태에서 읽으면, 구현이 그 값을 바꿔 스스로 통과할 수 있습니다(Property 품질 게이트).

## 지금 어디까지 왔나

첫 마일스톤을 마무리하는 중이고, 아직 패키지를 내지 않았습니다. 써 보려면 이 저장소를 받아 튜토리얼 [`requirement-to-green`](tutorials/requirement-to-green/README.md)을 따라 하세요.

**지금 되는 일**

- **입력 만들기와 줄이기:** 정수, 참/거짓, 목록과 그 조합으로 입력을 만들고, 실패하면 작은 반례로 줄입니다. 비동기 property도 됩니다.
- **재현:** 실패가 준 토큰으로 같은 반례를 다시 돌립니다.
- **판정:** `proofmark test`가 property마다 증명됨, 통과(증명 아님), 실패를 갈라 말하고 종료 코드와 JSON 리포트로 냅니다.
- **요구사항 추적:** `[Requirement]`로 property를 요구사항에 잇고, 요구사항마다 판정을 봅니다.

**아직 안 되는 일**

- 형식을 보고 생성기를 자동으로 만들기, 문자열과 실수 생성기
- 실패한 반례를 저장해 다음 실행에서 먼저 돌리기
- 상태 기계 테스트와 동시성 테스트

아래 표의 "Proofmark 지금"은 만들었는지가 아니라 **출시 기준을 재서 통과했는지**를 셉니다. 첫 마일스톤의 기준은 아직 재지 않아, 이미 되는 기능도 `○ 0/n`으로 나옵니다.

<!-- generated:features 원본: ssot/feature-matrix.json, results/ → dotnet tasks.cs -- matrix render. 직접 편집하지 마세요. -->
지금 마일스톤: `0.1.0` 걸어 다니는 골격.

| 기능 | Proofmark 지금 | Proofmark 1.0.0 목표 | CsCheck 5.0.2 | FsCheck 3.6.0 | Hedgehog (F#) 2.0.4 | Hypothesis 6.177.1 | ephyra 0.0.1 |
|---|---|---|---|---|---|---|---|
| 생성기 (F1) | ○ 0/2 | 0.1.0 | ●(LINQ) | ●(Arb+Gen) | ●(CE/LINQ) | ●(strategy+draw) | ●(Gen trait) |
| 자동 도출 (F2) | ○ 0/1 | 0.2.0 | ○ | ●(리플렉션) | ●(TypeShape) | ●(from_type) | ●(derive) |
| 축소 (F3) | ○ 0/3 | 0.1.0 | ●(무작위 재표본, 비결정) | ◐(수동, Gen은 무축소) | ●(rose) | ●(IR) | ◐(값 수준, map시 상실) |
| 재현 토큰 (F4) | ○ 0/2 | 0.1.0 | ●(seed) | ●(seed,gamma) | ●(+path) | ◐(blob, 버전 종속) | ●(seed:iter) |
| 실패 영속화 (F5) | ○ 0/1 | 0.2.0 | ◐(Hash 캐시) | ○ | ◐([Recheck] 수동) | ●(DB) | ●(JSONL) |
| 명시 예제 (F6) | ○ 0/1 | 0.4.0 | ○ | ○ | ◐(MSTest만) | ● | ◐(pool) |
| 상태/모델 (F7) | ○ 0/1 | 0.7.0 | ●(+Spec) | ◐(Experimental) | ○ | ● | ◐(+causality) |
| 병렬·선형화 (F8) | ○ 0/1 | 0.8.0 | ● | ○ | ○ | ○ | ○ |
| 통계 (F9) | ○ 0/1 | 0.5.0 | ●(classify, χ²) | ◐(classify) | ○ | ●(event) | ●(cover 등) |
| 커버리지 단언 (F9') | ○ 0/2 | 0.5.0 | ○ | ○ | ○ | ○ | ◐(health 경고) |
| 유도 생성 (F10) | ○ | 1.0.0 이후 | ○ | ○ | ○ | ●(target, fuzz) | ●(target, coverage, 위치추정) |
| 러너 (F11) | ○ 0/1 | 0.1.0 | ◐(무관, 예외) | ●(xUnit2/3, NUnit) | ●(xUnit3, NUnit, MSTest) | ●(pytest) | ●(#[test]) |
| env 설정 (F12) | ○ 0/1 | 0.1.0 | ●(CsCheck_*) | ○ | ○ | ●(profile, CI 자동) | ●(EPHYRA_*, json) |
| JSON 리포트 (F13) | ○ 0/3 | 0.1.0 | ◐(Tyche JSONL) | ○ | ○ | ◐(observability) | ●(report JSON) |
| explain (F13') | ○ 0/1 | 0.3.0 | ○ | ○ | ○ | ●(무관 인자, 실패 전용 라인) | ◐(signature) |
| 헬스 체크 (F14) | ○ 0/1 | 0.5.0 | ◐(Where 100) | ◐(무한 재시도 위험) | ◐(무한 재시도 위험) | ●(다수) | ●(행동 지침형) |
| async (F15) | ○ 0/1 | 0.2.0 | ● | ◐(동기 대기) | ◐(블로킹 혼재) | ○ | ○ |
| 부가 오라클 (F16) | ○ | 1.0.0 이후 | ●(metamorphic, Faster, Hash, Equality) | ◐ | ◐(tripping 없음) | ●(Ghostwriter 등) | ●(메타검증, 위치추정) |
| 에이전트 지원 (F17) | ○ 0/2 | 0.3.0 | ●(AGENTS.md, llms.txt, 플러그인) | ○ | ◐(Copilot chatmode) | ◐(.claude 명령) | ●(STARTUP, CLI 0/1/2) |
| 메타 검증 (F18) | ○ 0/1 | 0.5.0 | ○ | ○ | ○ | ◐ | ●(check_generator/shrinker) |
| 플랫폼(.NET) (F19) | ○ 0/2 | 0.1.0 | ●(net10/11, AOT) | ◐(ns2.0~net8) | ◐(net8) | – | – |
| 공허한 property 거부 (신규) | ○ 0/4 | 0.1.0 | ◐(Spec: NeverTriggered, 단언해야 막음) | ○ | ○ | ○ | ◐(health 경고) |
| 요구사항 추적 (신규) | ○ 0/4 | 0.1.0 | ◐(Spec: 요구사항 ID와 인용문, 상태 모델만) | ○ | ○ | ○ | ○ |
| red 증명 (신규) | ○ 0/2 | 0.1.0 | ◐(Spec: Faults) | ○ | ○ | ○ | ○ |
| 승인 잠금과 약화 탐지 (신규) | ○ 0/3 | 0.6.0 | ○ | ○ | ○ | ○ | ○ |

기호: ● 충실, ◐ 일부만 또는 제약 있음, ○ 없음, – 해당 없음. Proofmark 칸은 연결된 출시 기준 가운데 `results/`가 통과로 기록한 기준의 수입니다. 다른 패키지 칸은 2026-12-08에 메인테이너가 조사해 판단했습니다([`src/engine/docs/research/pbt-feature-catalog.md`](src/engine/docs/research/pbt-feature-catalog.md)).

측정한 값과 그 출처입니다.

| 측정 | 대상 | Proofmark | 비교 | 출처 |
|---|---|---|---|---|
| shrinking-challenge 13과제에서 최소 반례에 도달한 과제 수(seed 0~99) | 실험 엔진(제품 아님) | 12/13 | CsCheck 5.0.2 (iter 1e5, 하니스 기본값): 2/13 | `exp:choice-sequence-shrink` · e8e5266 · 2026-12-08 |
| 과제별 축소 호출 수 비율(Proofmark ÷ CsCheck)의 중앙값 | 실험 엔진(제품 아님) | 0.30 | CsCheck 5.0.2 (iter 1e5): 1 (기준) | `exp:choice-sequence-shrink` · e8e5266 · 2026-12-08 |
| 같은 seed로 두 번 돌린 결과 파일이 바이트 단위로 같은가 | 실험 엔진(제품 아님) | 같음 | – | `exp:choice-sequence-shrink` · e8e5266 · 2026-12-08 |

패키지 17개 전체와 비교 버전, 고정 커밋, 기준 연결은 [`docs/feature-matrix.md`](docs/feature-matrix.md)에 있습니다.
<!-- /generated:features -->

## 로드맵

마일스톤 목록, 마일스톤마다 늘리는 증거, 새 기능, 튜토리얼, 출시 기준은 [`ssot/roadmap.md`](ssot/roadmap.md)에 있습니다.

- **마일스톤은 출시할 수 있는 수직 증분입니다.** 출시 기준을 통과하면 닫고, 버전 하나에 대응합니다. 기한으로 닫지 않습니다.
- **첫 마일스톤은 걸어 다니는 골격입니다.** 미션과 세 약속을 얇게 한 번 관통하고, 다음 마일스톤마다 한 곳씩 깊게 팝니다.
- **어느 기능이 어느 마일스톤에 드는지는 계산합니다.** 기능마다 기여하는 목표, 먼저 있어야 하는 기능, 함께 설계할 결정, 먼저 결론 낼 실험을 적고([`ssot/feature-matrix.json`](ssot/feature-matrix.json)), 도구가 그 연결에서 배치를 검사하고 표를 생성합니다(`ADR 0017`).
- **지금 마일스톤에 남은 일**은 `dotnet tasks.cs -- release check`가 보여 줍니다.

도구가 로드맵 문서의 표를 원본([`ssot/roadmap.json`](ssot/roadmap.json), [`ssot/release-criteria.json`](ssot/release-criteria.json), [`ssot/feature-matrix.json`](ssot/feature-matrix.json))에서 생성합니다. 이 README에 마일스톤 번호와 배정을 옮겨 적으면 다시 나눌 때 틀리므로 적지 않습니다.

## 이 저장소가 일하는 방식

이 저장소도 코딩 에이전트와 함께 개발하므로, Proofmark가 약속하는 원리로 일합니다. 기준은 아래 질문 셋입니다(`ADR 0019`).

> 같은 저장소 상태에서 누가 일하든 같은 판정과 같은 남은 일이 나오는가? green은 참인가? 해야 할 일이 모두 저장소 안에 있는가?

기억에 기대던 규칙은 검사로 옮기고, 판정과 남은 일은 원본과 git 기록에서 다시 계산합니다. 비전에서 태그까지 원본이 한 사슬로 이어지고, 사슬을 끊는 커밋은 hook이 막습니다.

```mermaid
flowchart LR
    A["비전과 미션"] --> B["약속과<br/>목표 지표"]
    B --> C["기능의 연결"]
    C --> D["마일스톤"]
    D --> E["출시 기준"]
    E --> F["측정 기록"]
    F --> G["release check"]
    G --> H["태그"]
```

변경은 관문 넷을 지나 main에 들어갑니다.
- 빌드: C# 규칙
- 커밋: 스테이징한 내용으로 doctor, 그리고 메시지 규칙
- push: main으로 바로 가는 push 거부
- PR: Windows, Linux(x64, arm64), macOS의 CI(doctor, 모든 프로젝트 빌드, 도구 테스트, 결정성 장비). 통과해야 병합 버튼이 열립니다

```mermaid
flowchart LR
    W["원본 고치기"] --> B["빌드"] --> C["커밋<br/>pre-commit · commit-msg"] --> P["브랜치 push<br/>pre-push"] --> R["PR의 CI"] -->|"병합 커밋"| M["main"]
```

검사, 생성 문서, 출시 판정과 남은 일은 결정적입니다. 무엇을 만들지는 메인테이너가 정하고, 에이전트의 작업은 같은 지시에도 결과가 달라집니다. 사건마다 무엇이 언제 도는지는 [`docs/how-we-work.md`](docs/how-we-work.md)가 큰 그림부터 보여 줍니다.

## 저장소 둘러보기

- 일하는 방식과 사건마다 도는 검사: [`docs/how-we-work.md`](docs/how-we-work.md)
- 마일스톤과 출시 기준: [`ssot/roadmap.md`](ssot/roadmap.md)
- 폴더마다 무엇이 있고 어떻게 다루는지: [`docs/repo-layout.md`](docs/repo-layout.md)(생성 문서, 원본은 [`ssot/layout.json`](ssot/layout.json))
- 원본 파일의 지도: [`ssot/README.md`](ssot/README.md)
- 결정과 그 이유: [`docs/decisions.md`](docs/decisions.md)
- 에이전트와 기여자의 규칙: [`AGENTS.md`](AGENTS.md). 시작은 `dotnet tasks.cs -- hooks install`, 점검은 `dotnet tasks.cs -- doctor`

## 라이선스

MIT. [`LICENSE`](LICENSE)를 보세요.
