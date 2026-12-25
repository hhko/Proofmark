# ssot/: 원본 지도

하나의 사실은 아래 파일 하나만 소유합니다. 다른 곳은 ID로 참조하거나 `dotnet tasks.cs`가 생성합니다. 무엇을 검사하는지는 `dotnet tasks.cs -- rules`가 보여 줍니다.
아래 표는 `ssot/layout.json`에서 생성합니다. `ssot/`에 파일을 더하면 `layout.json`에 항목을 더해야 `layout check`가 통과합니다. 컴포넌트 전용 원본은 그 컴포넌트 안에 두고 `layout.json`에 등록합니다.

<!-- generated:ssot-map 원본: ssot/layout.json → dotnet tasks.cs -- layout render. 직접 편집하지 마세요. -->
| 파일 | 소유하는 사실 | 여기서 생성되는 것 |
|---|---|---|
| `README.md` | 원본 지도. ssot/ 바로 아래 항목마다 소유하는 사실과 생성물. 문장은 사람이 쓰고 지도 표만 생성(부분 생성) |  |
| `adr` | 모든 결정(ADR, 결정의 이유만). 한 폴더, 번호는 저장소 전체에서 하나의 순번. 초안은 draft-<slug>.md | `docs/decisions.md` |
| `feature-matrix.json` | 기능마다 다른 PBT 패키지와의 비교, 처음 생기는 마일스톤, 계획 연결(목표, 먼저 있어야 하는 기능, 설계 묶음, 위험 실험), 측정값, 버전을 다시 확인한 마일스톤(checkedFor, reference outdated가 기록). README.md의 비교 구역도 여기서 생성 | `docs/feature-matrix.md` |
| `github.json` | GitHub 저장소 설정의 원본(필수 검사, 병합 방식, 관리자 적용, 브랜치 자동 삭제). github check가 실제 설정과 비교하고 일치를 확인한 마일스톤(checkedFor)을 기록. CI 워크플로가 돌 OS도 여기서 온다 |  |
| `glossary.json` | 용어집 원본. glossary check가 사용 금지어를 검사 | `docs/glossary.md` |
| `interview` | 인터뷰에서 정한 것(질문, 결정, 정한 사람, 이유). 번호 100개마다 폴더 하나, 결정마다 Q<번호>.json 하나, 새 번호는 interview add | `docs/interview` |
| `item-types.json` | 항목 유형 등록부: 부류, 식별자 규칙, 산문 표기, 원본 위치(이 파일의 항목을 가리킴), 용어(`ADR 0008`). ADR 동결 시점은 git에서 계산하므로 여기 적지 않음 |  |
| `layout.json` | 폴더 정책: 위치마다 분류와 목적. ssot/ 바로 아래 항목은 저마다 여기 항목이 있어야 함(layout check) | `ssot/README.md`, `docs/repo-layout.md` |
| `reference-ideas.json` | 참조 저장소에서 얻은 아이디어의 지금 상태: 출처, 결정(채택, 보류, 미정, 기각), 까닭이나 이슈 번호, 근거 노트. 저장소마다 읽은 커밋과 노트도 여기에 있음. 이슈의 진행은 적지 않음 |  |
| `references.json` | 참조 저장소: 고정 커밋, 라이선스, 분류, 제외 경로, 고정한 날짜(snapshot) | `docs/feature-matrix.md`, `reference` |
| `release-criteria.json` | 출시 기준의 단일 원천: 무엇을 왜 재고 어디까지를 통과로 보나. criteria lint가 변경 규칙을 검사 | `ssot/roadmap.md` |
| `roadmap.json` | 약속 식별자(문장은 README.md), 고객, 마일스톤(늘리는 증거, 튜토리얼, 순서가 곧 진행 순서), 목표 지표의 연결, 설계 묶음 | `ssot/roadmap.md`, `docs/feature-matrix.md` |
| `roadmap.md` | 로드맵 문서. 원칙 문장은 사람이 쓰고(마일스톤 번호 없이) 표시된 구역의 표만 생성(부분 생성) |  |
| `schemas` | 원본 JSON의 스키마(ssot validate) |  |
<!-- /generated:ssot-map -->

다른 곳에 있는 원본:

| 위치 | 소유하는 사실 |
|---|---|
| `*/experiments/<slug>/experiment.json` | 실험 하나의 가설, 반증 조건, 상태, 판정(`docs/experiments.md` 생성) |
| `results/<milestone>.json` | 출시 기준의 측정 결과(추가만 하는 기록, `release check`가 읽음) |
| `tools/RepoTools/Messages/<언어>.json` | 저장소 도구의 출력 문장 |
| `README.md` | 비전, 미션, 세 가지 약속(`ADR 0005`, `ADR draft-vision-above-mission`) |
| `AGENTS.md` | 기계가 검사하지 못하는 규칙과 ADR 없는 결정 |
| `global.json`, `Directory.Build.props`, `LICENSE` | SDK, 대상 프레임워크와 C# 버전, 라이선스 |
