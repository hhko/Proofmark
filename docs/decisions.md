<!-- 생성됨: ADR 머리말 → dotnet tasks.cs -- refs render. 직접 편집하지 마세요. -->
# 결정 색인

ADR(결정 기록)의 목록입니다. 원본은 각 ADR 파일의 머리말이고, 규칙은 `ADR 0008`에 있습니다. 지금 유효한 결정은 주제별 표에서 찾습니다.

## 주제별 현재 결정

| 주제 | ADR |
|---|---|
| architecture | `ADR 0001` 자체 PBT 엔진 + 엔진과 분리된 협업 레이어, `ADR 0002` 패키지는 LLM을 호출하지 않는다: 결정성은 안에, 비결정적 LLM은 밖에 |
| collaboration | `ADR 0001` 자체 PBT 엔진 + 엔진과 분리된 협업 레이어 |
| criteria | `ADR 0006` 정량 기준 체계: 기준 하나의 단일 원천, 결정적 지표는 재계산, 재현 불가능한 것만 출시 단위로 기록 |
| determinism | `ADR 0002` 패키지는 LLM을 호출하지 않는다: 결정성은 안에, 비결정적 LLM은 밖에 |
| engine | `ADR 0003` 엔진 축소는 choice-sequence IR 방식(독립 구현) |
| experiments | `ADR 0007` 폴더는 "함께 바뀌는 것"으로 배치하고, 종류는 경로 규칙으로 강제하며, 실험은 컴포넌트 안에 둔다, `ADR 0008` 항목 식별자는 설명이 아닌 이름표다: 유형 등록부, 백틱 정식 표기, 원본 하나와 검사 |
| identifiers | `ADR 0004` 요구사항 형식: Markdown + EARS 한 문장 + 이름 기반 ID와 revision + hash 잠금, `ADR 0008` 항목 식별자는 설명이 아닌 이름표다: 유형 등록부, 백틱 정식 표기, 원본 하나와 검사 |
| layout | `ADR 0007` 폴더는 "함께 바뀌는 것"으로 배치하고, 종류는 경로 규칙으로 강제하며, 실험은 컴포넌트 안에 둔다, `ADR 0008` 항목 식별자는 설명이 아닌 이름표다: 유형 등록부, 백틱 정식 표기, 원본 하나와 검사 |
| licensing | `ADR 0003` 엔진 축소는 choice-sequence IR 방식(독립 구현) |
| mission | `ADR 0005` 미션과 비전: 기능이 아니라 "에이전트 코드를 믿을 근거"에서 출발한다 |
| requirements | `ADR 0004` 요구사항 형식: Markdown + EARS 한 문장 + 이름 기반 ID와 revision + hash 잠금 |
| roadmap | `ADR 0006` 정량 기준 체계: 기준 하나의 단일 원천, 결정적 지표는 재계산, 재현 불가능한 것만 출시 단위로 기록 |
| shrinking | `ADR 0003` 엔진 축소는 choice-sequence IR 방식(독립 구현) |

## 전체

| ADR | 제목 | 상태 | 주제 | 관계 | 위치 |
|---|---|---|---|---|---|
| `ADR 0001` | 자체 PBT 엔진 + 엔진과 분리된 협업 레이어 | accepted | architecture, collaboration |  | ssot/adr/0001-own-engine-with-collaboration-layer.md |
| `ADR 0002` | 패키지는 LLM을 호출하지 않는다: 결정성은 안에, 비결정적 LLM은 밖에 | accepted | architecture, determinism |  | ssot/adr/0002-package-never-calls-llm.md |
| `ADR 0003` | 엔진 축소는 choice-sequence IR 방식(독립 구현) | accepted | engine, shrinking, licensing |  | src/engine/ssot/adr/0003-choice-sequence-shrinking.md |
| `ADR 0004` | 요구사항 형식: Markdown + EARS 한 문장 + 이름 기반 ID와 revision + hash 잠금 | accepted | requirements, identifiers |  | ssot/adr/0004-requirement-format.md |
| `ADR 0005` | 미션과 비전: 기능이 아니라 "에이전트 코드를 믿을 근거"에서 출발한다 | accepted | mission |  | ssot/adr/0005-mission-and-vision.md |
| `ADR 0006` | 정량 기준 체계: 기준 하나의 단일 원천, 결정적 지표는 재계산, 재현 불가능한 것만 출시 단위로 기록 | accepted | criteria, roadmap |  | ssot/adr/0006-quantitative-criteria-system.md |
| `ADR 0007` | 폴더는 "함께 바뀌는 것"으로 배치하고, 종류는 경로 규칙으로 강제하며, 실험은 컴포넌트 안에 둔다 | accepted | layout, experiments | `ADR 0008`이 보완 | ssot/adr/0007-locality-and-experiments.md |
| `ADR 0008` | 항목 식별자는 설명이 아닌 이름표다: 유형 등록부, 백틱 정식 표기, 원본 하나와 검사 | accepted | identifiers, experiments, layout | `ADR 0007`을 보완 | ssot/adr/0008-item-identifiers.md |
