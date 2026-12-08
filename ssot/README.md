# ssot/: 단일 진실 원천 지도

하나의 사실은 아래 파일 하나만 소유합니다. 다른 곳은 ID로 참조하거나 `dotnet tasks.cs`가 생성합니다. 사람이 편집하는 원본만 둡니다. 예외로 `roadmap.md`는 사람이 쓰는 원칙과 생성 구역이 한 파일에 있습니다.
컴포넌트 전용 SSOT는 `<컴포넌트>/ssot/`에 두고 이 표에 등록합니다.

| 파일 | 소유하는 사실 | 생성·소비처 | 검증 |
|---|---|---|---|
| `references.json` | 참조 저장소: 고정 커밋, 라이선스, 라이선스 분류(폴더), 제외 경로 | `reference fetch/status/index`, `reference/*/_LICENSE_POLICY.md`(생성). `reference/SOURCES.md`는 손으로 맞춤 | `reference status` |
| `layout.json` | 폴더 정책: 위치마다 분류(원본, 생성물, 실험, 기록, 재생성 가능, 머신 로컬)와 목적 | `docs/repo-layout.md`(생성), `.gitignore`와 대조 | `layout check`, `doctor` |
| `adr/` | 저장소 전체 결정(ADR). 번호는 저장소 전체에서 하나의 순번이고 병합 직전에 받음. 머리말에 상태, 주제, 관계 | `docs/decisions.md`(생성) | 리뷰, `refs check` |
| `roadmap.json` | 약속 식별자(문장은 README), 고객, 마일스톤(순서가 곧 진행 순서), 마일스톤별 튜토리얼 | `roadmap.md`의 생성 구역 | `roadmap check`, `criteria lint` |
| `release-criteria.json` | 출시 기준: 질문, 정의와 버전, 측정 장비, 기준선, 문턱값, 상태, 출처, 재검토 조건, 주기, 비용, 변경 이력 | `roadmap.md`, `release check`, (0.3부터) `*.req.md` | `criteria lint`, `release check` |
| `roadmap.md` | 원칙 문장(사람) + 생성된 표 | 사람 | `roadmap check` |
| `*/experiments/<slug>/experiment.json` | 실험 하나의 가설, 반증 조건, 상태, 기한, 판정, 옛 이름 | `docs/experiments.md`(생성), `roadmap.json`의 실험 ID | `experiments check` |
| `item-types.json` | 항목 유형: 부류, 식별자 규칙, 문서 표기, 원본 위치(`layout.json` 항목), 용어 | 문서 속 참조, `refs check` | `refs check`, `doctor` |
| `glossary.json` | 용어, 정의, 사용 금지어 | `docs/glossary.md`(생성), 추적 파일 전체 | `glossary check`, `doctor` |
| `src/engine/ssot/adr/` | 엔진 전용 결정(ADR) | 엔진 코드와 문서, `docs/decisions.md` | 리뷰, `refs check` |
| `schemas/` | SSOT 파일의 JSON Schema | 편집기 검증, `ssot validate` | `ssot validate`, `doctor` |

SSOT 밖의 원천(도구가 위치를 요구해 루트에 둠): `README.md`(미션과 비전, `ADR 0005`), `LICENSE`(MIT), `global.json`(SDK), `Directory.Build.props`(TFM, C# 버전), 에이전트 규칙(`AGENTS.md`, `CLAUDE.md`는 가져오기만).
