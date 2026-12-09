<!-- 생성됨: ssot/adr/*.md → dotnet tasks.cs -- refs render. 직접 편집하지 마세요. -->
# 결정 색인

ADR(결정 기록)의 목록입니다. ADR은 결정의 이유만 담습니다. 지금 지킬 규칙은 `AGENTS.md`와 `ssot/`에 있습니다. 상태는 파일 이름과 관계에서 계산하고, 날짜는 git 기록을 봅니다.

| ADR | 제목 | 상태 | 관계 | 위치 |
|---|---|---|---|---|
| `ADR 0001` | 자체 PBT 엔진 + 엔진과 분리된 협업 레이어 | 유효 |  | ssot/adr/0001-own-engine-with-collaboration-layer.md |
| `ADR 0002` | 패키지는 LLM을 호출하지 않는다: 결정성은 안에, 비결정적 LLM은 밖에 | 유효 |  | ssot/adr/0002-package-never-calls-llm.md |
| `ADR 0003` | 엔진 축소는 choice-sequence IR 방식(독립 구현) | 유효 |  | ssot/adr/0003-choice-sequence-shrinking.md |
| `ADR 0004` | 요구사항 형식: Markdown + EARS 한 문장 + 이름 기반 ID와 revision + hash 잠금 | 유효 |  | ssot/adr/0004-requirement-format.md |
| `ADR 0005` | 미션과 비전: 기능이 아니라 "에이전트 코드를 믿을 근거"에서 출발한다 | 유효 |  | ssot/adr/0005-mission-and-vision.md |
| `ADR 0006` | 정량 기준 체계: 기준 하나의 단일 원천, 결정적 지표는 재계산, 재현 불가능한 것만 출시 단위로 기록 | 유효 |  | ssot/adr/0006-quantitative-criteria-system.md |
| `ADR 0007` | 폴더는 "함께 바뀌는 것"으로 배치하고, 종류는 경로 규칙으로 강제하며, 실험은 컴포넌트 안에 둔다 | 유효 | `ADR 0008`이 보완, `ADR 0009`이 보완 | ssot/adr/0007-locality-and-experiments.md |
| `ADR 0008` | 항목 식별자는 설명이 아닌 이름표다: 유형 등록부, 백틱 정식 표기, 원본 하나와 검사 | 유효 | `ADR 0007`을 보완, `ADR 0009`이 보완 | ssot/adr/0008-item-identifiers.md |
| `ADR 0009` | 규칙은 강제하는 곳이 소유하고, ADR은 이유만 담는다 | 유효 | `ADR 0007`을 보완, `ADR 0008`을 보완, `ADR 0010`이 보완 | ssot/adr/0009-rules-owned-by-enforcers.md |
| `ADR 0010` | 검사한다고 적은 규칙은 먼저 실패하는 것을 보인다 | 유효 | `ADR 0009`을 보완 | ssot/adr/0010-rules-proven-red-first.md |
| `ADR draft-commit-messages` | 커밋 메시지 형식을 도구로 검사한다 | 초안 |  | ssot/adr/draft-commit-messages.md |
| `ADR draft-csharp15-enforcement` | C# 15를 빌드가 강제하고, 컴파일러가 불러오는 구성 요소만 netstandard2.0 | 초안 | `ADR 0010`을 보완 | ssot/adr/draft-csharp15-enforcement.md |
| `ADR draft-engine-entry` | 0.1 엔진의 진입점, 기본 seed, 실행 예산, 실패 메시지, 패키지 구성 | 초안 |  | ssot/adr/draft-engine-entry.md |
| `ADR draft-false-green-scope` | 거짓 green 측정은 외부 연구가 그것을 보고한 규모에서 한다 | 초안 |  | ssot/adr/draft-false-green-scope.md |
| `ADR draft-feature-matrix` | 기능 비교표를 원본에서 생성하고, 마일스톤 단위로 닫는다 | 초안 | `ADR 0010`을 보완 | ssot/adr/draft-feature-matrix.md |
| `ADR draft-generator-api` | 생성기 API: Gen 값 하나에 명령형 draw와 LINQ, 구간은 자동 | 초안 |  | ssot/adr/draft-generator-api.md |
| `ADR draft-goal-measures` | 미션과 비전에 측정 지표를 붙이고, 1.0 범위를 비교표로 정한다 | 초안 | `ADR 0001`을 보완 | ssot/adr/draft-goal-measures.md |
| `ADR draft-product-identifiers` | 제품 식별자: property ID, 재현 토큰, 회귀 기억, 리포트, 요구사항 연결 | 초안 | `ADR 0004`을 보완, `ADR 0008`을 보완 | ssot/adr/draft-product-identifiers.md |
