# ssot/: 원본 지도

하나의 사실은 아래 파일 하나만 소유합니다. 다른 곳은 ID로 참조하거나 `dotnet tasks.cs`가 생성합니다. 무엇을 검사하는지는 `dotnet tasks.cs -- rules`가 보여 줍니다.
컴포넌트 전용 원본은 그 컴포넌트 안에 두고 이 표에 등록합니다.

| 파일 | 소유하는 사실 | 여기서 생성되는 것 |
|---|---|---|
| `references.json` | 참조 저장소: 고정 커밋, 라이선스, 분류, 제외 경로 | `reference/SOURCES.md`의 목록 표, `reference/*/*/_LICENSE_POLICY.md` |
| `layout.json` | 폴더 정책: 위치마다 분류와 목적 | `docs/repo-layout.md` |
| `adr/` | 결정의 이유(ADR). 머리말에는 새 쪽의 관계(`supersedes`, `amends`)만 | `docs/decisions.md`, 옛 ADR의 대체·보완 표시 |
| `roadmap.json` | 약속 식별자(문장은 `README.md`), 고객, 마일스톤(늘리는 증거, 튜토리얼), 목표 지표의 연결, 설계 묶음 | `roadmap.md`의 생성 구역 |
| `feature-matrix.json` | 기능마다 다른 PBT 패키지와의 비교, 처음 생기는 마일스톤, 계획 연결(기여하는 목표, 먼저 있어야 하는 기능, 설계 묶음, 먼저 결론 낼 실험), 측정값 | `README.md`의 비교 구역, `docs/feature-matrix.md`, `roadmap.md`의 새 기능·크기·설계 묶음 열 |
| `release-criteria.json` | 출시 기준: 정의와 버전, 측정 장비, 기준선, 문턱값, 근거 수준(status), 변경 이력 | `roadmap.md`의 생성 구역 |
| `roadmap.md` | 원칙 문장(사람이 씀) + 생성 구역 | |
| `item-types.json` | 항목 유형: 부류, 식별자 규칙, 문서 표기, 원본 위치, 동결 시점(`adr.frozenAt`) | |
| `glossary.json` | 용어, 정의, 사용 금지어 | `docs/glossary.md` |
| `schemas/` | 원본 JSON의 스키마 | |

다른 곳에 있는 원본:

| 위치 | 소유하는 사실 |
|---|---|
| `*/experiments/<slug>/experiment.json` | 실험 하나의 가설, 반증 조건, 상태, 판정(`docs/experiments.md` 생성) |
| `results/<milestone>.json` | 출시 기준의 측정 결과(추가만 하는 기록, `release check`가 읽음) |
| `tools/RepoTools/Messages/<언어>.json` | 저장소 도구의 출력 문장 |
| `README.md` | 미션, 비전, 세 가지 약속(`ADR 0005`) |
| `AGENTS.md` | 기계가 검사하지 못하는 규칙과 ADR 없는 결정 |
| `global.json`, `Directory.Build.props`, `LICENSE` | SDK, 대상 프레임워크와 C# 버전, 라이선스 |
