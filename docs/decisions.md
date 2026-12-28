<!-- 생성됨: ssot/adr/*.md → dotnet tasks.cs -- refs render. 직접 편집하지 마세요. -->
# 결정 색인

ADR(결정 기록)의 목록입니다. ADR은 결정의 이유만 담습니다. 지금 지킬 규칙은 `AGENTS.md`와 `ssot/`에 있습니다. 상태는 파일 이름과 관계에서 계산하고, 날짜는 git 기록을 봅니다.

## 건수

범주는 ADR 머리말의 `scope`이고, 목록과 뜻은 `ssot/item-types.json`의 `adr.scopes`에 있습니다. 범주가 수락 시점을 정합니다.

| 범주 | 유효 | 초안 | 대체됨 | 합계 |
|---|---|---|---|---|
| 제품(`product`) | 13 | 4 | 0 | 17 |
| 저장소(`repo`) | 12 | 0 | 0 | 12 |
| 합계 | 25 | 4 | 0 | 29 |

## 제품(`product`)

Proofmark를 쓰는 사람과 엔진에 영향을 주는 결정입니다. 초안은 증거 항목 하나를 갖고, 그 항목의 마일스톤을 닫을 때 수락합니다. 증거 항목은 `ssot/roadmap.json`의 설계 묶음(묶음의 첫 마일스톤)이거나, 머리말 `evidence`가 가리키는 기준(`crit:<id>`) 또는 기능(`feature:<id>`)입니다.

| ADR | 제목 | 상태 | 관계 | 위치 |
|---|---|---|---|---|
| `ADR 0001` | 자체 PBT 엔진 + 엔진과 분리된 협업 레이어 | 유효 | `ADR 0014`이 보완 | ssot/adr/0001-own-engine-with-collaboration-layer.md |
| `ADR 0002` | 패키지는 LLM을 호출하지 않는다: 결정성은 안에, 비결정적 LLM은 밖에 | 유효 |  | ssot/adr/0002-package-never-calls-llm.md |
| `ADR 0003` | 엔진 축소는 choice-sequence IR 방식(독립 구현) | 유효 |  | ssot/adr/0003-choice-sequence-shrinking.md |
| `ADR 0004` | 요구사항 형식: Markdown + EARS 한 문장 + 이름 기반 ID와 revision + hash 잠금 | 유효 | `ADR 0022`이 보완 | ssot/adr/0004-requirement-format.md |
| `ADR 0005` | 미션과 비전: 기능이 아니라 "에이전트 코드를 믿을 근거"에서 출발한다 | 유효 |  | ssot/adr/0005-mission-and-vision.md |
| `ADR 0014` | 미션과 비전에 측정 지표를 붙이고, 1.0 범위를 비교표로 정한다 | 유효 | `ADR 0001`을 보완, `ADR 0017`이 보완 | ssot/adr/0014-goal-measures.md |
| `ADR 0015` | 미션의 증거는 실제 .NET 오픈소스 사례 연구로 낸다 | 유효 | `ADR 0018`이 보완 | ssot/adr/0015-false-green-scope.md |
| `ADR 0018` | 미션은 두 층으로 잰다: 버그를 찾는가, 그리고 PBT 자체의 거짓 green을 줄이는가 | 유효 | `ADR 0015`을 보완 | ssot/adr/0018-mission-two-layers.md |
| `ADR 0021` | 마일스톤마다 NuGet과 GitHub 릴리스로 내기 | 유효 |  | ssot/adr/0021-release-publishing.md |
| `ADR 0022` | 제품 식별자: property ID, 재현 토큰, 회귀 기억, 리포트, 요구사항 연결 | 유효 | `ADR 0004`을 보완, `ADR 0008`을 보완 | ssot/adr/0022-product-identifiers.md |
| `ADR 0023` | 증거 기록: red 기록, 골격의 승인, 관문 끄기 | 유효 |  | ssot/adr/0023-evidence-record.md |
| `ADR 0024` | 생성기 API: Gen 값 하나에 명령형 draw와 LINQ, 구간은 자동 | 유효 |  | ssot/adr/0024-generator-api.md |
| `ADR 0025` | 첫 엔진의 진입점, 기본 seed, 실행 예산, 실패 메시지, 판정 전달, 패키지 구성 | 유효 |  | ssot/adr/0025-engine-entry.md |
| `ADR draft-case-study-policy` | 사례 연구 대상 코드의 위치와 신뢰 정책 | 초안 |  | ssot/adr/draft-case-study-policy.md |
| `ADR draft-evidence-by-rejection` | 증거는 property가 지금 거부하는 틀린 코드다 | 초안 | `ADR 0023`을 보완 | ssot/adr/draft-evidence-by-rejection.md |
| `ADR draft-parallel-determinism` | 병렬 테스트는 상태 테스트와 함께 설계하고, 결정적 스케줄러 없이는 내지 않는다 | 초안 | `ADR 0001`을 보완 | ssot/adr/draft-parallel-determinism.md |
| `ADR draft-vision-above-mission` | 비전을 맨 위에 두고, 미션은 그 아래에서 요구사항과 결정적 증거로 쓴다 | 초안 | `ADR 0005`을 보완, `ADR 0014`을 보완, `ADR 0015`을 보완 | ssot/adr/draft-vision-above-mission.md |

## 저장소(`repo`)

이 저장소가 일하는 방식에 대한 결정입니다. 그 결정을 처음 강제하는 커밋에서 수락합니다. 마일스톤을 닫을 때 남은 초안은 `release check`가 남은 일로 보입니다.

| ADR | 제목 | 상태 | 관계 | 위치 |
|---|---|---|---|---|
| `ADR 0006` | 정량 기준 체계: 기준 하나의 단일 원천, 결정적 지표는 재계산, 재현 불가능한 것만 출시 단위로 기록 | 유효 | `ADR 0017`이 보완 | ssot/adr/0006-quantitative-criteria-system.md |
| `ADR 0007` | 폴더는 "함께 바뀌는 것"으로 배치하고, 종류는 경로 규칙으로 강제하며, 실험은 컴포넌트 안에 둔다 | 유효 | `ADR 0008`이 보완, `ADR 0009`이 보완 | ssot/adr/0007-locality-and-experiments.md |
| `ADR 0008` | 항목 식별자는 설명이 아닌 이름표다: 유형 등록부, 백틱 정식 표기, 원본 하나와 검사 | 유효 | `ADR 0007`을 보완, `ADR 0009`이 보완, `ADR 0022`이 보완 | ssot/adr/0008-item-identifiers.md |
| `ADR 0009` | 규칙은 강제하는 곳이 소유하고, ADR은 이유만 담는다 | 유효 | `ADR 0007`을 보완, `ADR 0008`을 보완, `ADR 0010`이 보완, `ADR 0019`이 보완 | ssot/adr/0009-rules-owned-by-enforcers.md |
| `ADR 0010` | 검사한다고 적은 규칙은 먼저 실패하는 것을 보인다 | 유효 | `ADR 0009`을 보완, `ADR 0012`이 보완, `ADR 0013`이 보완, `ADR 0019`이 보완 | ssot/adr/0010-rules-proven-red-first.md |
| `ADR 0011` | 커밋 메시지 형식을 도구로 검사한다 | 유효 |  | ssot/adr/0011-commit-messages.md |
| `ADR 0012` | C# 15를 빌드가 강제하고, 컴파일러가 불러오는 구성 요소만 netstandard2.0 | 유효 | `ADR 0010`을 보완 | ssot/adr/0012-csharp15-enforcement.md |
| `ADR 0013` | 기능 비교표를 원본에서 생성하고, 마일스톤 단위로 닫는다 | 유효 | `ADR 0010`을 보완, `ADR 0017`이 보완, `ADR 0019`이 보완 | ssot/adr/0013-feature-matrix.md |
| `ADR 0016` | 안내 문서의 저장소 경로는 실재할 때 링크로 걸고, 도구가 판단한다 | 유효 |  | ssot/adr/0016-path-links.md |
| `ADR 0017` | 마일스톤은 미션에서 기능까지의 연결에서 계산하고, 나누는 기준을 도구가 검사한다 | 유효 | `ADR 0006`을 보완, `ADR 0013`을 보완, `ADR 0014`을 보완, `ADR 0020`이 보완 | ssot/adr/0017-milestone-slicing.md |
| `ADR 0019` | 결정적 업무 체계: 같은 상태에서 같은 판정과 같은 남은 의무, 참인 green, 저장소 안의 모든 의무 | 유효 | `ADR 0009`을 보완, `ADR 0010`을 보완, `ADR 0013`을 보완, `ADR 0020`이 보완 | ssot/adr/0019-deterministic-workflow.md |
| `ADR 0020` | 수락은 결정이 현실에서 처음 확인되는 사건이다 | 유효 | `ADR 0017`을 보완, `ADR 0019`을 보완 | ssot/adr/0020-acceptance-evidence.md |
