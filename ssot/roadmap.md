# 로드맵과 출시 기준

미션과 세 가지 약속은 `README.md`가 소유합니다. 마일스톤과 고객은 `ssot/roadmap.json`, 기준은 `ssot/release-criteria.json`이 소유합니다. 이 문서의 문장은 사람이 쓰고, 표시된 구역의 표는 `dotnet tasks.cs -- roadmap render`가 두 JSON에서 채웁니다(직접 고치지 마세요).

## 원칙

- **마일스톤은 미션의 증거를 늘리는 수직 증분입니다.** 기간이 아니라 출시 기준으로 닫고, 버전 하나에 대응합니다. 첫 마일스톤은 미션과 세 약속을 얇게 관통하는 골격이고, 이후 마일스톤이 하나씩 깊게 만듭니다.
- **마일스톤은 고르지 않고 계산합니다.** 기능마다 기여하는 목표, 먼저 있어야 하는 기능, 함께 설계하는 묶음, 먼저 반증할 실험을 적고(`ssot/feature-matrix.json`), 마일스톤은 그 연결을 지키는 자리에 둡니다. 나누는 기준 일곱(한 곳에서 정한다, 의존 순서, 설계는 함께, 위험 먼저, 증거로 닫는다, 크기 예산, 첫 마일스톤은 골격)은 `matrix check#plan`이 검사합니다. 이유는 `ADR 0017`에 있습니다.
- **가설부터 반증합니다.** 첫 마일스톤 전에 버리는 실험 두 개로 엔진 가설과 가치 가설을 먼저 확인합니다. 실험의 생애주기는 `experiments check`가 강제하고(`dotnet tasks.cs -- rules`), 이유는 `ADR 0007`에, 목록은 `docs/experiments.md`(생성)에 있습니다.
- **기능이 아니라 고객의 성공으로 닫습니다.** 마일스톤은 고객이 적용 사례를 튜토리얼대로 해 보고 성공했을 때 닫습니다. 기술 기준과 사용성 기준을 둘 다 통과해야 합니다. 골격은 튜토리얼이 빌드되고 돌아가는지(`crit:ux.tutorial-runs`)로 닫고, 페르소나가 튜토리얼을 걷는 측정은 그다음 마일스톤부터 그때까지의 모든 튜토리얼을 대상으로 합니다.
- **튜토리얼을 먼저 씁니다.** 구현 전에 그 마일스톤의 튜토리얼 초안을 쓰고, 그 코드로 API를 검토합니다. 튜토리얼의 글과 코드는 `tutorials/<ID>/`에 함께 둡니다.
- **엔진은 혼자서도 쓸 만해야 합니다.** 독립 PBT 마일스톤까지만 써도 협업 기능 없이 PBT 패키지로 제값을 해야 합니다.
- **기준은 측정 전에 정합니다.** 수치를 지어내지 않습니다. 비교 가능한 기준선이 있으면 상대 기준(예: 같은 측정 장비에서 CsCheck보다 나쁜 과제 0개)을 쓰고, 근거 없는 절대값은 `hypothesis`로 표시하고 재검토 조건을 붙입니다. 목표치는 측정 전에, 이유를 history에 남기며 바꿉니다. `criteria lint`가 검사합니다.
- **결정적인 것은 다시 계산하고, 재현할 수 없는 것만 기록합니다.** 출시 때 모든 지표의 값을 `releases/<version>/metrics.json`에 스냅샷으로 남깁니다. 결정적 지표는 태그에서 다시 계산해 검증하고, LLM 실행과 사람 관찰과 성능 수치는 기록이 유일한 원천입니다.
- **비교는 같은 조건끼리만 합니다.** 지표 정의(definitionVersion), 측정 장비 해시, 기준선, LLM 모델과 effort, 파일 형식 버전이 모두 같은 값끼리만 비교합니다.
- **자기 적용.** 추적 마일스톤부터 Proofmark 자신의 요구사항과 이 기준들을 `*.req.md`로 옮겨, 출시 판정도 Proofmark가 합니다. 판정 형태 `{id, verdict, evidence[]}`는 처음부터 JSON 리포트와 같게 둡니다.
- **정식 출시 전에는 API가 바뀔 수 있습니다.** `v1.0.0`부터 SemVer로 공개 API를 지킵니다.

## 고객

<!-- generated:customers -->
| ID | 고객 | 무엇으로 성공을 판단하나 |
|---|---|---|
| `cust:dev` | LLM 없이 PBT만 쓰는 .NET 개발자 | 첫 property를 몇 분 안에 쓰고, 실패를 재현하고 고칠 수 있다 |
| `cust:pair` | 요구사항에서 출발해 코딩 에이전트와 함께 TDD로 개발하는 개발자 | 요구사항마다 증명 여부를 한 명령으로 확인한다 |
| `cust:agent` | 코딩 에이전트(Claude Code 등). 공개 문서와 JSON 리포트만 읽음 | 사람 도움 없이 과제를 끝내고, 공허한 property로 속이지 못한다 |
| `cust:reviewer` | 에이전트의 결과를 병합할지 판단하는 리뷰어, 리드 | 코드를 다 읽지 않고 증거만으로 병합 여부를 판단한다 |
<!-- /generated:customers -->

## 적용 사례

- **연속 예제 "주문 서비스"(공개 학습용).** 튜토리얼 시리즈 전체가 하나의 예제를 키워 갑니다. 엔진 지표에서는 보조 데이터로만 씁니다.
- **에이전트 평가는 공개 문서와 분리합니다.** 평가용 버그는 실행할 때 변이로 만들고, seed는 실행 전에 해시만 공개하고 실행 후 원문을 공개합니다(commit–reveal). 평가 파일에는 canary 문자열을 넣습니다.
- **주 지표는 외부 자료로 잽니다.** 축소는 외부 shrinking-challenge, 도입 가능성은 brownfield 사례(이미 xUnit 테스트가 있는 공개 MIT .NET 라이브러리에 세 번 적용, 시점은 `crit:ux.brownfield`)로 잽니다.

## 사용성 검증

- **LLM 페르소나**는 두 축으로 정의합니다. 지식 축은 오개념 시나리오(예: 생성기를 테스트 데이터 목록으로 오해, seed를 고정하지 않음, 예외를 삼키는 property)로, 능력 축은 모델 크기와 effort로 조절합니다. 두 업체 모델을 쓰고 스냅샷 ID와 effort를 기록합니다.
- **변별력 검사:** 초급·중급·고급 페르소나의 결과가 다르지 않으면 그 페르소나 축은 사용자를 구분하지 못한 것으로 보고 결과를 쓰지 않습니다.
- LLM 실행이 타당하게 재는 것은 에이전트 고객(`cust:agent`)과 문서 결함입니다. 사람 고객(`cust:dev`)에 대해서는 대리 신호이므로, 정식 출시 전에 처음 보는 외부 .NET 개발자 5명으로 한 번 보정합니다. README에 이 한계를 공개합니다.

## 마일스톤

<!-- generated:milestones -->
| 버전 | 이름 | 늘리는 증거 | 새 기능 | 튜토리얼 | 약속 | 고객 | 새 기준 | 크기 |
|---|---|---|---|---|---|---|---|---|
| pre-0.1.0 | 0.1.0 이전 실험 | 엔진 가설(choice-sequence 축소를 만들 수 있는가)과 가치 가설(red 검사가 에이전트의 거짓 green을 줄이는가)을 반증해 본다. 가치 가설 실험은 0.1.0 제품 코드를 쓰기 전에 끝낸다 | `exp:choice-sequence-shrink`, `exp:red-check-value` |  |  |  |  |  |
| 0.1.0 | 걸어 다니는 골격 | 요구사항 하나가 property, red, green, 리포트를 거쳐 증명되는 길이 처음부터 끝까지 열리고, 그 판정을 켜도 명령이 켜기 전보다 느려지지 않는다. 미션과 세 약속에 걸친 설계 결정이 모두 여기서 드러난다 | 생성기(F1), 축소(F3), 재현 토큰(F4), 러너(F11), env 설정(F12), JSON 리포트(F13), 플랫폼(.NET)(F19), 공허한 property 거부, 요구사항 추적, red 증명 | T1 `tut:requirement-to-green` 요구사항 하나를 끝까지: 주문 금액 요구사항 한 줄을 property로 잇고, 구현 전에 red를 확인하고, 구현해 green을 받고, JSON 리포트에서 그 요구사항이 증명되었음을 본다 |  | `cust:pair` | `det.same-seed`, `det.replay-token`, `det.no-ambient`, `shrink.minimal`, `ux.tutorial-runs`, `repo.doctor`, `flow.thin-verdict`, `flow.verdict-time`, `pkg.aot-analyzers`, `pkg.llms-txt` | 기능 10 · 기준 10 · 새 설계 0 · 수락할 결정 1 |
| 0.1.1 | 흔한 테스트의 증명 | 준비 코드, 가짜 객체, 단언 패키지처럼 흔히 쓰는 모양의 테스트도 증명된다. 준비가 깨져 난 실패는 거부로 세지 않는다 |  | T2 `tut:proof-with-setup` 준비 코드가 있는 요구사항: 준비 코드와 가짜 객체를 쓰는 주문 테스트를 property로 잇고, 준비가 깨져 난 실패는 거부로 세지 않는 것을 리포트에서 본다 | `promise:red-first` | `cust:pair` | `flow.setup-verdict` | 기능 0 · 기준 1 · 새 설계 0 · 수락할 결정 0 |
| 0.1.2 | 파일과 DB의 증명 | 파일과 DB를 쓰는 property도 증명된다. 틀린 코드는 사용자의 파일과 DB를 바꾸지 않는다 |  | T3 `tut:proof-with-files` 파일과 DB를 쓰는 요구사항: SQLite에 주문을 저장하는 요구사항을 property로 잇고, 틀린 코드가 진짜 파일을 건드리지 않은 채 거부되는 것을 리포트에서 본다 | `promise:red-first` | `cust:pair` | `flow.file-verdict` | 기능 0 · 기준 1 · 새 설계 0 · 수락할 결정 0 |
| 0.1.3 | 서버와 웹의 증명 | 서버와 웹 앱을 쓰는 property도 증명된다. 틀린 코드는 바깥 서버에 닿지 않는다 |  | T4 `tut:proof-with-server` 웹 앱의 요구사항: 주문 API의 요구사항을 테스트 안에서 띄운 서버로 확인하고, 틀린 코드가 다른 서버에 닿지 않은 채 거부되는 것을 리포트에서 본다 | `promise:red-first` | `cust:pair` | `flow.server-verdict` | 기능 0 · 기준 1 · 새 설계 0 · 수락할 결정 0 |
| 0.1.4 | 빠르고 가벼운 판정 | 판정을 부르면 생각이 끊기지 않는 시간 안에 답이 나오고, 여러 프로젝트를 함께 켜도 지금 명령보다 메모리를 더 쓰지 않는다 |  | T5 `tut:fast-feedback` 고치고 바로 답 받기: 메서드를 고치고 다시 불러 바로 답을 받고, 켜 둔 프로그램을 보고 끄는 법을 익힌다 |  | `cust:pair` | `flow.verdict-speed`, `flow.verdict-memory` | 기능 0 · 기준 2 · 새 설계 0 · 수락할 결정 0 |
| 0.2.0 | 독립 PBT | 협업 기능 없이도 .NET 개발자가 PBT 패키지로 쓸 만하다. 실제 오픈소스에서 버그를 찾는지 처음 잰다 | 자동 도출(F2), 실패 영속화(F5), async(F15) | T6 `tut:first-property` 첫 property: JSON round-trip의 숨은 버그를 찾아 최소 반례로 줄이고, 재현 토큰으로 다시 돌리고, 회귀 기억으로 지킨다 | `promise:determinism` | `cust:dev` | `det.regression-memory`, `shrink.vs-cscheck`, `shrink.cost`, `ux.persona-walkthrough`, `casestudy.bugs`, `repo.longevity-review`, `runner.frameworks`, `runner.async`, `gen.derivation`, `vision.measure-review` | 기능 3 · 기준 10 · 새 설계 0 · 수락할 결정 2 |
| 0.3.0 | 에이전트 계약 | 에이전트가 사람 도움 없이 리포트만 보고 실패를 고친다 | explain(F13'), 에이전트 지원(F17) | T7 `tut:agent-handoff` 에이전트에게 맡기기: `tut:first-property`의 버그를 에이전트가 JSON 리포트만 보고 고친다. brownfield 사례 첫 적용 |  | `cust:agent` | `ux.persona-discrimination`, `contract.schema`, `contract.tokens`, `agent.name-hint` | 기능 2 · 기준 4 · 새 설계 0 · 수락할 결정 0 |
| 0.4.0 | 추적 가능한 요구사항 | 요구사항마다 증명 여부를 한 명령으로 확인하고, 바뀐 요구사항은 다시 검토하게 한다. Proofmark가 자기 요구사항에 적용되기 시작한다 | 명시 예제(F6) | T8 `tut:requirements-first` 요구사항에서 시작하기: 주문 요구사항을 *.req.md로 쓰고 property를 연결하고, 요구사항을 고쳐 outdated를 겪어 본다 |  | `cust:pair`, `cust:reviewer` | `trace.analyzer`, `trace.report`, `dogfood.requirements`, `repo.file-split`, `trace.examples` | 기능 1 · 기준 5 · 새 설계 0 · 수락할 결정 0 |
| 0.5.0 | Property 품질 게이트 | 아무것도 검사하지 않는 property가 증거로 인정되지 않는다 | 통계(F9), 커버리지 단언(F9'), 헬스 체크(F14), 메타 검증(F18) | T9 `tut:no-vacuous-property` 속지 않는 property: 흔한 공허한 property 다섯 가지가 거부되는 것을 보고 고친다. brownfield 두 번째 적용 | `promise:no-vacuous-pass` | `cust:agent`, `cust:reviewer` | `gate.vacuity-recall`, `gate.vacuity-false-positive`, `gate.mutation`, `gate.health`, `gen.statistics`, `gen.meta-checks`, `design.spec-baseline` | 기능 4 · 기준 7 · 새 설계 1 · 수락할 결정 0 |
| 0.6.0 | Red 증명과 승인 | 틀린 코드를 거부한 property만 증거가 되는 판정을 넓은 변이 묶음과 승인 흐름으로 깊게 하고, 관문을 켜고 끈 거짓 green의 차이를 잰다 | 승인 잠금과 약화 탐지 | T10 `tut:tdd-feature` 새 기능을 TDD로: 쿠폰 기능을 요구사항 → 승인 → red → 구현 → green 순서로 만들고, property 약화 시도를 잡는다 | `promise:red-first` | `cust:pair`, `cust:agent` | `red.proof`, `guard.weakening`, `agent.false-green`, `flow.two-stage` | 기능 1 · 기준 4 · 새 설계 1 · 수락할 결정 0 |
| 0.7.0 | 상태 테스트 | 상태가 있는 요구사항을 fake 모델로 증명한다. 모델 API는 병렬 시제품이 같은 모델로 돈 뒤에 고정한다 | 상태/모델(F7) | T11 `tut:stateful-requirement` 상태가 있는 요구사항: 재고 예약(When … shall …)을 모델 기반 property로 증명한다 |  | `cust:pair` | `stateful.model` | 기능 1 · 기준 1 · 새 설계 1 · 수락할 결정 1 |
| 0.8.0 | 병렬 테스트 | 동시에 일어나는 요구사항의 경합을 찾고, 그 실패를 seed 하나로 한 번에 재현한다 | 병렬·선형화(F8) | T12 `tut:concurrent-requirement` 동시에 일어나는 요구사항: 같은 재고를 두 요청이 동시에 예약하는 경합을 같은 모델로 찾고, 재현 토큰 하나로 다시 돌린다 |  | `cust:pair` | `det.parallel-replay` | 기능 1 · 기준 1 · 새 설계 0 · 수락할 결정 0 |
| 0.9.0 | 출시 후보 | 처음 보는 사람이 모든 튜토리얼을 끝까지 해내고, 공개 API를 동결한다 |  |  | `promise:determinism`, `promise:no-vacuous-pass`, `promise:red-first` | `cust:dev`, `cust:pair`, `cust:agent`, `cust:reviewer` | `ux.human-calibration`, `ux.ttfhw`, `ux.brownfield`, `ux.errors`, `pkg.aot`, `api.freeze`, `license.audit`, `pkg.contents` | 기능 0 · 기준 8 · 새 설계 0 · 수락할 결정 0 |
| 1.0.0 | 정식 출시 | NuGet 공개, SemVer 시작. 모든 기준 통과 |  |  | `promise:determinism`, `promise:no-vacuous-pass`, `promise:red-first` | `cust:dev`, `cust:pair`, `cust:agent`, `cust:reviewer` |  |  |

1.0.0 이후 후보: MCP 서버(CLI 계약을 감싼 것), Microsoft.Testing.Platform 확장, Kiro/Spec Kit/OpenSpec 요구사항 가져오기, 유도 생성(targeted, coverage-guided, 퍼저 연동), 부가 오라클(metamorphic, 차분, 성능 비교), Proofmark로 저장소 도구 검증(같은 저장소 상태면 같은 판정을 property로), 결정적 장애 도우미(장애를 선택 기록에 넣어 seed로 재현하고 축소, 그 전에는 상태 테스트의 fake로 장애 처리 요구사항을 검사), 확률 요구사항(실패율 상한을 요구하는 요구사항이 실제로 나오면), 장애·변이 차원까지 한 선택 기록으로 축소(장애 도우미와 자체 변이 도구가 생긴 뒤).
<!-- /generated:milestones -->

## 설계 묶음

기능과 함께 정해야 하는 결정의 묶음입니다. 묶음의 결정(ADR)은 묶음의 첫 마일스톤을 닫기 전에 수락하고, 나중 마일스톤의 기능은 그 설계를 따르기만 합니다. `release check`가 수락되지 않은 묶음을 남은 작업으로 알립니다. 기능과 함께 설계하지 않는 제품 결정은 묶음에 넣지 않고, ADR 머리말 `evidence`로 자기를 처음 확인할 기준이나 기능을 가리킵니다(`ADR 0020`). 마일스톤 표의 "수락할 결정"은 두 경우를 합한 수입니다.

<!-- generated:designs -->
| ID | 설계 묶음 | 결정 | 기능 | 첫 마일스톤 |
|---|---|---|---|---|
| `engine-core` | 선택 기록과 축소 | `ADR 0003` | 축소(F3) 0.1.0 | 0.1.0 |
| `core-contract` | 실행과 증거의 계약: 진입점, 생성기, 식별자, 재현 토큰, 리포트 | `ADR 0025`, `ADR 0024`, `ADR 0022`, `ADR 0023` | 생성기(F1) 0.1.0, 재현 토큰(F4) 0.1.0, 러너(F11) 0.1.0, env 설정(F12) 0.1.0, JSON 리포트(F13) 0.1.0, 공허한 property 거부 0.1.0, red 증명 0.1.0, 자동 도출(F2) 0.2.0, 실패 영속화(F5) 0.2.0, async(F15) 0.2.0, explain(F13') 0.3.0 | 0.1.0 |
| `requirements` | 요구사항 형식과 연결 | `ADR 0004` | 요구사항 추적 0.1.0, 명시 예제(F6) 0.4.0 | 0.1.0 |
| `vacuity-measures` | 공허성 측정: 통계, 커버리지 단언, health, 메타 검증 | 아직 없음 | 통계(F9) 0.5.0, 커버리지 단언(F9') 0.5.0, 헬스 체크(F14) 0.5.0, 메타 검증(F18) 0.5.0 | 0.5.0 |
| `approval` | 승인, 잠금, 약화 탐지 | 아직 없음 | 승인 잠금과 약화 탐지 0.6.0 | 0.6.0 |
| `command-model` | 명령 모델: 상태 테스트와 병렬 테스트가 함께 쓰는 모델 API와 스케줄 기록 | `ADR draft-parallel-determinism` | 상태/모델(F7) 0.7.0, 병렬·선형화(F8) 0.8.0 | 0.7.0 |
<!-- /generated:designs -->

## 출시 기준

기준은 자기 마일스톤에서 처음 통과해야 하고, 그 뒤 모든 마일스톤에서 계속 통과해야 합니다. 정식 출시는 폐기되지 않은 모든 기준의 통과입니다. 지금 마일스톤의 판정과 남은 일은 `dotnet tasks.cs -- release check`로 봅니다.

<!-- generated:criteria -->
### determinism

| ID | 마일스톤 | 질문 | 통과 기준 | 상태 | 측정 장비 · 주기 |
|---|---|---|---|---|---|
| `det.no-ambient` | 0.1.0 | 기본 설정에서 시계, 환경, 스레드 순서가 결과를 바꾸는가? | 변화 0건 | 근거 있음 | `src/engine/benchmarks/determinism` · on_commit |
| `det.replay-token` | 0.1.0 | 실패 리포트의 재현 토큰으로 다른 OS에서 같은 반례를 얻는가? | 100% | 근거 있음 | `src/engine/benchmarks/determinism` · on_commit |
| `det.same-seed` | 0.1.0 | 같은 seed는 어디서든 같은 판정을 내는가? | 100% 동일 | 근거 있음 | `src/engine/benchmarks/determinism` · on_commit |
| `det.regression-memory` | 0.2.0 | 저장된 반례를 잊거나 조용히 버리지 않는가? | 재현 100%, stale 표면화 100% | 근거 있음 | `src/engine/benchmarks/regression-memory` · on_commit |
| `det.parallel-replay` | 0.8.0 | 병렬 property의 실패를 seed 하나로 한 번에 재현하는가? | 100% 동일 | 근거 있음 | `src/engine/benchmarks/parallel-replay` · on_milestone |

### shrinking

| ID | 마일스톤 | 질문 | 통과 기준 | 상태 | 측정 장비 · 주기 |
|---|---|---|---|---|---|
| `shrink.minimal` | 0.1.0 | 알려진 최소 반례에 도달하는 과제가 기준 라이브러리 이상인가? | minimal_tasks >= baseline (대비 CsCheck 5.0.2 @ e520928 (ssot/references.json 고정 커밋), iter 1e5) | 가설 · 재검토: 과제별 최소 반례 정의 확정 후 | `src/engine/benchmarks/shrink-challenge` · on_commit |
| `shrink.cost` | 0.2.0 | 축소 호출 수가 기준 라이브러리에 비해 감당할 만한가? | <= 3.0 (대비 CsCheck 5.0.2 @ e520928 (ssot/references.json 고정 커밋), iter 1e5) | 가설 · 재검토: `exp:choice-sequence-shrink` 결론 후 | `src/engine/benchmarks/shrink-challenge` · on_commit |
| `shrink.vs-cscheck` | 0.2.0 | shrinking-challenge에서 CsCheck보다 덜 줄이는 과제가 있는가? | worse_tasks == 0 (대비 CsCheck 5.0.2 @ e520928 (ssot/references.json 고정 커밋), iter 1e5) | 가설 · 재검토: `exp:choice-sequence-shrink` 결론 후, 기준 라이브러리 버전 고정 시 | `src/engine/benchmarks/shrink-challenge` · on_commit |

### usability

| ID | 마일스톤 | 질문 | 통과 기준 | 상태 | 측정 장비 · 주기 |
|---|---|---|---|---|---|
| `ux.tutorial-runs` | 0.1.0 | 튜토리얼의 코드가 지금도 동작하는가? | 100% | 근거 있음 | `.github/workflows/ci.yml` · on_commit |
| `ux.persona-walkthrough` | 0.2.0 | 문서만 읽은 LLM 페르소나가 그 마일스톤까지의 튜토리얼 과제를 끝내는가? | 페르소나마다 3회 중 2회 이상 성공, 문서 결함으로 막힌 지점 0건 | 가설 · 재검토: 첫 실행 후 | `tutorials` · on_milestone · LLM |
| `ux.persona-discrimination` | 0.3.0 | 페르소나 축이 실제로 사용자를 구분하는가? | 초급과 고급의 성공률 차이 >= 20%p 또는 막힌 지점 분포가 다름. 아니면 그 실행의 페르소나 결과를 쓰지 않음 | 가설 · 재검토: 첫 실행 후 | `tutorials` · on_milestone · LLM |
| `ux.brownfield` | 0.9.0 | 기존 코드베이스에도 도입할 수 있는가? | 3회 + how-to | 근거 있음 | `docs/how-to` · on_milestone |
| `ux.errors` | 0.9.0 | 오류 메시지가 다음에 할 일을 알려 주는가? | 100% | 근거 있음 | `tutorials` · on_milestone |
| `ux.human-calibration` | 0.9.0 | 실제 사람도 페르소나가 본 것과 같은 곳에서 막히는가? | 성공률 >= 80%, 치명적 장애 0건 | 가설 · 재검토: 0.9.0 착수 전 (5명을 못 구하면 0.9.0 공개 프리뷰 외부 이슈로 대체) | `tutorials` · on_release |
| `ux.ttfhw` | 0.9.0 | 처음 쓰는 사람이 첫 property를 통과시키기까지 걸리는 시간이 짧은가? | <= 15분 | 가설 · 재검토: ux.human-calibration 실행 후 | `tutorials` · on_release |

### release

| ID | 마일스톤 | 질문 | 통과 기준 | 상태 | 측정 장비 · 주기 |
|---|---|---|---|---|---|
| `pkg.aot-analyzers` | 0.1.0 | AOT와 트리밍 호환이 커밋마다 지켜지는가? | 경고 0건 | 근거 있음 | `Directory.Build.props` · on_commit |
| `pkg.llms-txt` | 0.1.0 | 패키지와 함께 내는 API 요약(llms.txt)이 공개 API와 같은가? | 어긋남 0건, 패키지에 포함 | 근거 있음 | `src/engine` · on_commit |
| `repo.doctor` | 0.1.0 | 저장소 규칙과 테스트가 지켜지는가? | 통과 | 근거 있음 | `tools` · on_commit |
| `repo.longevity-review` | 0.2.0 | 알려진 종류의 운영 실수가 다시 일어나면 규칙과 도구가 막는가? | 검사하는 종류의 누락 = 0 | 가설 · 재검토: 0.1.0을 닫은 뒤 보류 검증. 누락이 나오면 그 규칙의 어기는 사례를 더하고 문턱을 다시 본다. 결말이 '열림'인 항목만큼만 0.2.0의 거버넌스 작업을 연다 | `docs/governance-holdout.md` · on_milestone |
| `runner.async` | 0.2.0 | 비동기 property가 동기와 같은 판정을 내고 취소에 응하는가? | 판정 일치, 취소 사례 모두 멈춤 | 근거 있음 | `src/engine/tests/async` · on_commit |
| `runner.frameworks` | 0.2.0 | 어느 테스트 프레임워크에서도 같은 판정이 나오는가? | 4/4 프레임워크에서 property별 판정 일치 | 근거 있음 | `src/engine/tests/framework-matrix` · on_commit |
| `dogfood.requirements` | 0.4.0 | Proofmark가 자기 요구사항을 스스로 추적하고 증명하는가? | 추적 100%(0.4.0), 증명 100%(0.9.0) | 근거 있음 | `tests` · on_commit |
| `repo.file-split` | 0.4.0 | 한 파일에 항목을 모아 두는 원본이 아직 다루기 쉬운가? | 원본마다 항목 50개 이하, 같은 파일 병합 충돌 2회 미만 | 가설 · 재검토: 어느 원본이든 항목이 50개를 넘거나 같은 파일에서 병합 충돌이 두 번째로 날 때, 늦어도 0.4.0 착수 전 | `tools` · on_milestone |
| `api.freeze` | 0.9.0 | 공개 API가 고정되고 문서화됐는가? | 100% | 근거 있음 | on_commit |
| `license.audit` | 0.9.0 | 라이선스 의무를 지켰는가? | 누락 0건 | 근거 있음 | on_commit |
| `pkg.aot` | 0.9.0 | AOT와 trim에서 동작하는가? | 경고 0건, 실행 성공 | 근거 있음 | `tests` · on_commit |
| `pkg.contents` | 0.9.0 | 공개 프리뷰 패키지에 필요한 것이 모두 들어 있는가? | 미정 | 제안 · 재검토: 그 마일스톤을 시작하기 전에 정의와 문턱을 정한다 | `src/engine` · on_release |

### contract

| ID | 마일스톤 | 질문 | 통과 기준 | 상태 | 측정 장비 · 주기 |
|---|---|---|---|---|---|
| `contract.schema` | 0.3.0 | 에이전트가 의존할 리포트 계약이 고정되어 있는가? | 스키마 검증 테스트 통과 | 근거 있음 | `src/collab/benchmarks/contract` · on_commit |
| `contract.tokens` | 0.3.0 | 실패 리포트가 에이전트에게 짧고 충분한가? | p95 <= 1000 토큰, 수정 성공률 차이 <= 5%p | 가설 · 재검토: agent.false-green 첫 측정 후 | `src/collab/benchmarks/contract` · on_milestone · LLM |

### trace

| ID | 마일스톤 | 질문 | 통과 기준 | 상태 | 측정 장비 · 주기 |
|---|---|---|---|---|---|
| `trace.analyzer` | 0.4.0 | 추적 진단이 빠짐없이 동작하는가? | 100% | 근거 있음 | `src/collab/benchmarks/trace` · on_commit |
| `trace.examples` | 0.4.0 | 요구사항의 예제가 실행마다 도는가? | 미정 | 제안 · 재검토: 그 마일스톤을 시작하기 전에 정의와 문턱을 정한다 | `src/engine/tests/examples` · on_commit |
| `trace.report` | 0.4.0 | 추적 리포트가 결정적인가? | 100% 동일 | 근거 있음 | `src/collab/benchmarks/trace` · on_commit |

### gate

| ID | 마일스톤 | 질문 | 통과 기준 | 상태 | 측정 장비 · 주기 |
|---|---|---|---|---|---|
| `gate.health` | 0.5.0 | 잘못 쓴 생성기를 원인과 처방과 함께 알려 주는가? | 결함 사례 검출 100%, 정상 사례 경고 0건 | 가설 · 재검토: 말뭉치 첫 측정 후 | `src/collab/benchmarks/health-corpus` · on_commit |
| `gate.mutation` | 0.5.0 | 리포트가 property의 결함 검출력(변이 점수)을 보여 주는가? | 모든 리포트에 점수 포함 | 근거 있음 | `src/collab/benchmarks/vacuity-corpus` · on_commit |
| `gate.vacuity-false-positive` | 0.5.0 | 정상 property를 잘못 거부하지 않는가? | <= 2% | 가설 · 재검토: 말뭉치 첫 측정 후 | `src/collab/benchmarks/vacuity-corpus` · on_commit |
| `gate.vacuity-recall` | 0.5.0 | 공허한 property를 놓치지 않는가? | 100% | 근거 있음 | `src/collab/benchmarks/vacuity-corpus` · on_commit |

### red

| ID | 마일스톤 | 질문 | 통과 기준 | 상태 | 측정 장비 · 주기 |
|---|---|---|---|---|---|
| `guard.weakening` | 0.6.0 | 승인된 property의 약화를 잡는가? | 말뭉치마다 탐지 수가 기준선 이상이고, 놓친 사례는 리포트와 README 한계에 이름으로 나온다 (대비 해시 시제품(#189 브랜치 1b47556): 26건 중 25건, 공격 11건 중 0건) | 근거 있음 | `src/engine/tests/verdict` · on_commit |
| `red.proof` | 0.6.0 | 먼저 실패하지 않은 property를 증거로 인정하지 않는가? | 100% | 근거 있음 | `src/collab/benchmarks/red-corpus` · on_commit |

### casestudy

| ID | 마일스톤 | 질문 | 통과 기준 | 상태 | 측정 장비 · 주기 |
|---|---|---|---|---|---|
| `casestudy.bugs` | 0.2.0 | Proofmark property가 실제 .NET 오픈소스에서 원저자가 인정하는 버그를 찾는가? | 첫 사례 연구는 기준선이다. 그 결과를 기록하고, 두 번째 대상부터 적용할 상대 규칙의 숫자를 이 기준의 history에 고정한다 (대비 대상 프로젝트의 기존 테스트와 CI) | 가설 · 재검토: 첫 사례 연구 뒤. 측정은 사례 연구 정책(`ADR draft-case-study-policy`)을 수락한 뒤 시작한다 | `src/collab/case-studies` · on_release · LLM |

### agent

| ID | 마일스톤 | 질문 | 통과 기준 | 상태 | 측정 장비 · 주기 |
|---|---|---|---|---|---|
| `agent.name-hint` | 0.3.0 | 없는 API 이름을 쓰면 실제 이름으로 안내하는가? | 미정 | 제안 · 재검토: 그 마일스톤을 시작하기 전에 정의와 문턱을 정한다 | `src/engine/analyzers` · on_commit |
| `agent.false-green` | 0.6.0 | Proofmark의 관문이 에이전트가 쓴 property의 거짓 green을 줄이는가? | 첫 사례 연구 뒤에 상대 규칙으로 정한다 (대비 Proofmark 관문을 끈 실행(다른 PBT 패키지와 같은 조건)) | 가설 · 재검토: 첫 사례 연구 뒤 | `src/collab/case-studies` · on_release · LLM |

### stateful

| ID | 마일스톤 | 질문 | 통과 기준 | 상태 | 측정 장비 · 주기 |
|---|---|---|---|---|---|
| `stateful.model` | 0.7.0 | 이벤트 요구사항을 모델 기반 property로 증명할 수 있는가? | `tut:stateful-requirement` 과제 통과 | 제안 · 재검토: 0.7.0 착수 전 | `src/engine/benchmarks/stateful` · on_commit |

### flow

| ID | 마일스톤 | 질문 | 통과 기준 | 상태 | 측정 장비 · 주기 |
|---|---|---|---|---|---|
| `flow.thin-verdict` | 0.1.0 | 요구사항 하나가 red, green을 거쳐 '증명됨'으로 판정되는 길이 열려 있는가? | 4/4 사례에서 판정이 정의와 같다 | 근거 있음 | `src/engine/tests/verdict` · on_commit |
| `flow.verdict-time` | 0.1.0 | 새 판정을 켜도 명령이 느려지지 않는가? | 모든 크기와 상황에서 time <= baseline (대비 새 판정을 켜기 전의 main(c63243a)) | 근거 있음 | `src/collab/benchmarks/speed` · on_commit |
| `flow.setup-verdict` | 0.1.1 | 준비 코드와 흔한 테스트 도구를 쓰는 요구사항도 증명되는가? | 모든 사례에서 판정이 정의와 같다 | 근거 있음 | `src/engine/tests/verdict` · on_commit |
| `flow.file-verdict` | 0.1.2 | 파일과 DB를 쓰는 요구사항도 사용자의 것을 바꾸지 않고 증명되는가? | 모든 사례에서 판정이 정의와 같고, 바뀐 것이 0개다 | 근거 있음 | `src/engine/tests/verdict` · on_commit |
| `flow.server-verdict` | 0.1.3 | 서버와 웹 앱을 쓰는 요구사항도 바깥에 닿지 않고 증명되는가? | 모든 사례에서 판정이 정의와 같고, 바뀐 것이 0개다 | 근거 있음 | `src/engine/tests/verdict` · on_commit |
| `flow.verdict-memory` | 0.1.4 | 여러 프로젝트를 함께 켜도 메모리를 지금 명령보다 더 쓰지 않는가? | 모든 묶음과 앱에서, 돌 때와 쉰 뒤 모두 memory <= baseline (대비 같은 앱을 같은 때에 돌린, 새 판정을 켜기 전의 main(c63243a)) | 근거 있음 | `src/collab/benchmarks/speed` · on_commit |
| `flow.verdict-speed` | 0.1.4 | 판정을 부른 사람의 생각이 끊기지 않을 만큼 빠른가? | 다시: 100개와 500개는 0.1초, 1,000개와 2,000개는 1초. 메서드 하나를 고친 뒤: 100개는 0.1초, 나머지는 1초. 첫 답 바로 뒤에 고쳤을 때: 모두 1초. 처음 실행: baseline 이하 | 근거 있음 | `src/collab/benchmarks/speed` · on_commit |
| `flow.two-stage` | 0.6.0 | property 목록 승인 → 테스트 → red → 구현 흐름이 강제되는가? | 건너뛰기 거부 100% | 제안 · 재검토: 0.6.0 착수 전 | `src/collab/benchmarks/flow` · on_commit |

### generation

| ID | 마일스톤 | 질문 | 통과 기준 | 상태 | 측정 장비 · 주기 |
|---|---|---|---|---|---|
| `gen.derivation` | 0.2.0 | 소스 생성기로 도출한 생성기가 손으로 쓴 것만큼 쓸 만한가? | 미정 | 제안 · 재검토: 그 마일스톤을 시작하기 전에 정의와 문턱을 정한다 | `src/engine/tests/derivation` · on_commit |
| `gen.meta-checks` | 0.5.0 | 에이전트가 쓴 생성기의 계약 위반을 잡는가? | 미정 | 제안 · 재검토: 그 마일스톤을 시작하기 전에 정의와 문턱을 정한다 | `src/engine/tests/meta-checks` · on_commit |
| `gen.statistics` | 0.5.0 | 분포 통계가 결정적으로 보고되는가? | 미정 | 제안 · 재검토: 그 마일스톤을 시작하기 전에 정의와 문턱을 정한다 | `src/engine/tests/statistics` · on_commit |

### design

| ID | 마일스톤 | 질문 | 통과 기준 | 상태 | 측정 장비 · 주기 |
|---|---|---|---|---|---|
| `design.spec-baseline` | 0.5.0 | 공허성 측정 설계가 CsCheck Spec을 새로 조사한 문서 위에서 시작하는가? | 조사 문서가 있고 공허성 측정 설계 ADR이 인용한다 | 제안 · 재검토: 공허성 측정 설계 묶음의 첫 ADR을 쓰기 전 | on_milestone |

### vision

| ID | 마일스톤 | 질문 | 통과 기준 | 상태 | 측정 장비 · 주기 |
|---|---|---|---|---|---|
| `vision.measure-review` | 0.2.0 | 첫 사례 연구 결과를 보고 비전을 잴 방법을 다시 정했는가? | 결정이 ADR 또는 결과 메모로 남아 있다 | 제안 · 재검토: `crit:casestudy.bugs` 첫 결과 뒤 | on_milestone |
<!-- /generated:criteria -->
