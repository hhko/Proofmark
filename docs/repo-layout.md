<!-- 생성됨: ssot/layout.json → dotnet tasks.cs -- layout render. 직접 편집하지 마세요. -->
# 저장소 폴더 정책

원칙은 지역성입니다. 관련된 것은 함께 두고, 두 컴포넌트 이상에 걸치는 것만 루트로 올립니다.
원본(결정, 사실 데이터)은 `ssot/`에, 설명은 `docs/`에 두며, 같은 규칙을 컴포넌트 안(`src/<컴포넌트>/ssot`, `docs`)에도 적용합니다.
`dotnet tasks.cs -- layout check`가 실제 폴더, `.gitignore`, 이 문서가 정책과 일치하는지 검사합니다.

## 원본 (`source`)

git으로 추적합니다. 사람이 편집하고 리뷰합니다.

| 경로 | 목적 | 원천 · 재생성 |
|---|---|---|
| `AGENTS.md` | 저장소 전체 에이전트 규칙의 원본(모든 코딩 에이전트 공용) |  |
| `CLAUDE.md` | Claude Code 진입점: @AGENTS.md 가져오기 + Claude 전용 설정만 |  |
| `README.md` | 저장소 소개. 목표 지표와 기능 비교 구역을 생성(matrix render) |  |
| `LICENSE` | MIT 라이선스 전문 |  |
| `THIRD-PARTY-NOTICES.md` | 포팅한 서드파티 코드의 저작권과 라이선스 |  |
| `.gitignore` | git 무시 규칙. 이 파일의 분류와 일치해야 함(layout check) |  |
| `.mailmap` | 같은 사람의 여러 작성자 이름을 하나로 묶음(git log, shortlog, blame이 읽음) |  |
| `.github` | GitHub Actions 워크플로. 참조 소스를 고정 커밋으로 받은 뒤 doctor 전체, 솔루션 빌드, 도구 테스트, 결정성 장비를 Windows, Linux(x64, arm64), macOS에서 돌리고 결정성 출력을 OS끼리 비교함. coverage.yml은 제품 코드의 커버리지를 재어 GitHub Pages에 올림. release.yml은 v<버전> 태그에서 NuGet과 GitHub 릴리스로 냄(단계는 모두 tasks.cs 명령) |  |
| `.gitattributes` | 줄 끝 정책: 모든 텍스트 파일을 저장소와 작업 트리에서 LF로(OS와 무관하게 같은 바이트) |  |
| `global.json` | .NET SDK 고정. 도구가 루트 위치를 요구함 |  |
| `.editorconfig` | 편집기 저장 형식과 C# 15 최신 문법 규칙. 빌드가 오류로 강제(EnforceCodeStyleInBuild) |  |
| `Directory.Build.props` | TFM, C# 버전 등 공통 빌드 설정. 도구가 루트 위치를 요구함 |  |
| `Proofmark.slnx` | 추적되는 모든 프로젝트를 담은 솔루션. CI가 빌드하고, layout check가 빠진 프로젝트를 막는다 |  |
| `tasks.cs` | 저장소 작업의 단일 진입점 |  |
| `ssot` | 저장소 전체의 원본: 결정, 참조 목록, 폴더 정책, 스키마 |  |
| `ssot/adr` | 모든 결정(ADR, 결정의 이유만). 한 폴더, 번호는 저장소 전체에서 하나의 순번. 초안은 draft-<slug>.md |  |
| `ssot/interview` | 인터뷰에서 정한 것(질문, 결정, 정한 사람, 이유). 번호 100개마다 폴더 하나, 결정마다 Q<번호>.json 하나, 새 번호는 interview add |  |
| `ssot/glossary.json` | 용어집 원본. glossary check가 사용 금지어를 검사 |  |
| `ssot/roadmap.json` | 약속 식별자(문장은 README.md), 고객, 마일스톤(늘리는 증거, 튜토리얼, 순서가 곧 진행 순서), 목표 지표의 연결, 설계 묶음 |  |
| `ssot/release-criteria.json` | 출시 기준의 단일 원천: 무엇을 왜 재고 어디까지를 통과로 보나. criteria lint가 변경 규칙을 검사 |  |
| `ssot/item-types.json` | 항목 유형 등록부: 부류, 식별자 규칙, 산문 표기, 원본 위치(이 파일의 항목을 가리킴), 용어(`ADR 0008`). ADR 동결 시점은 git에서 계산하므로 여기 적지 않음 |  |
| `ssot/references.json` | 참조 저장소: 고정 커밋, 라이선스, 분류, 제외 경로, 고정한 날짜(snapshot) |  |
| `ssot/reference-ideas.json` | 참조 저장소에서 얻은 아이디어의 지금 상태: 출처, 결정(채택, 보류, 미정, 기각), 까닭이나 이슈 번호, 근거 노트. 저장소마다 읽은 커밋과 노트도 여기에 있음. 이슈의 진행은 적지 않음 |  |
| `ssot/layout.json` | 폴더 정책: 위치마다 분류와 목적. ssot/ 바로 아래 항목은 저마다 여기 항목이 있어야 함(layout check) |  |
| `ssot/feature-matrix.json` | 기능마다 다른 PBT 패키지와의 비교, 처음 생기는 마일스톤, 계획 연결(목표, 먼저 있어야 하는 기능, 설계 묶음, 위험 실험), 측정값, 버전을 다시 확인한 마일스톤(checkedFor, reference outdated가 기록). README.md의 비교 구역도 여기서 생성 |  |
| `ssot/github.json` | GitHub 저장소 설정의 원본(필수 검사, 병합 방식, 관리자 적용, 브랜치 자동 삭제). github check가 실제 설정과 비교하고 일치를 확인한 마일스톤(checkedFor)을 기록. CI 워크플로가 돌 OS도 여기서 온다 |  |
| `ssot/schemas` | 원본 JSON의 스키마(ssot validate) |  |
| `docs` | 저장소 전체의 설명 문서(원본 아님). 두 컴포넌트 이상에 걸치는 것만 |  |
| `src` | 제품 컴포넌트 |  |
| `src/*` | 컴포넌트 하나: 프로젝트, 테스트, 벤치마크, docs/를 함께 둠(지역성). 프로젝트는 역할별 폴더(src, gen, build, tests)에 둠(dotnet/runtime의 src/libraries/<Lib> 방식) |  |
| `src/*/src` | 컴포넌트의 런타임 프로젝트(net11.0). 프로젝트가 하나면 이 폴더에 바로 둠 |  |
| `src/*/gen` | 컴파일러가 불러오는 소스 생성기와 분석기(netstandard2.0, IsRoslynComponent). 따로 패키지를 내지 않고 런타임 프로젝트의 패키지에 들어감 |  |
| `src/*/build` | 컴포넌트 빌드가 부르는 빌드 시간 프로그램과 그 MSBuild 단계(net11.0). 패키지에 들어가지 않음 |  |
| `src/*/tests` | 컴포넌트의 테스트 프로젝트와 측정 장비. 테스트 프로젝트마다 하위 폴더 하나(예: Proofmark.Tests, 프레임워크별 프로젝트) |  |
| `src/*/docs/research` | 컴포넌트 조사 노트. 라이브러리별 노트는 libraries/<references.json의 dir>.md. 날짜 있는 스냅숏(머리에 기준 커밋), 규칙의 원천이 아님 |  |
| `src/*/benchmarks` | 그 컴포넌트를 재는 측정 장비(하니스, 말뭉치, 에이전트 과제). 측정 대상과 함께 바뀜 |  |
| `src/*/benchmarks/baselines` | 사람이 승인한 벤치마크 기준값. 측정 커밋, 머신, SDK를 함께 기록 |  |
| `tests` | 컴포넌트를 가로지르는 E2E 테스트만 |  |
| `examples` | 통합 예제. 기능을 함께 쓰는 실제 프로젝트 모양의 앱(공개 학습용). 마일스톤마다 자란다. 평가용 정답을 두지 않음 |  |
| `tutorials` | 튜토리얼. <ID>/에 글(README.md)과 그 코드를 함께 둔다. 마일스톤 튜토리얼(roadmap.json의 tut: ID)과 기능 튜토리얼(기능 표의 기능 ID) 두 단위. 마일스톤 튜토리얼 폴더의 walkthrough/는 페르소나 시나리오 |  |
| `docs/research` | 컴포넌트를 가로지르는 조사(기준치 근거 등). 날짜 있는 스냅숏(머리에 기준 커밋), 규칙의 원천이 아님 |  |
| `tools` | 저장소 도구(제품 아님). RepoTools는 tasks.cs가 컴파일하고, RepoTools.Tests(MSTest)가 규칙 사례와 다국어 범위를 검사하고, StyleAnalyzers(netstandard2.0)가 모든 C# 코드에 C# 15 문법을 강제 |  |

## 생성물 (`generated`)

git으로 추적하지만 직접 편집하지 않습니다. 원본에서 다시 생성합니다.

| 경로 | 목적 | 원천 · 재생성 |
|---|---|---|
| `ssot/roadmap.md` | 로드맵 문서. 원칙 문장은 사람이 쓰고(마일스톤 번호 없이) 표시된 구역의 표만 생성(부분 생성) | `ssot/roadmap.json, ssot/release-criteria.json` · `dotnet tasks.cs -- roadmap render` |
| `ssot/README.md` | 원본 지도. ssot/ 바로 아래 항목마다 소유하는 사실과 생성물. 문장은 사람이 쓰고 지도 표만 생성(부분 생성) | `ssot/layout.json` · `dotnet tasks.cs -- layout render` |
| `docs/feature-matrix.md` | 기능 비교표 전체: 비교 버전, 고정 커밋, 기준 연결, 측정값 | `ssot/feature-matrix.json, ssot/roadmap.json, ssot/references.json, results/` · `dotnet tasks.cs -- matrix render` |
| `docs/repo-layout.md` | 이 폴더 정책의 사람용 문서 | `ssot/layout.json` · `dotnet tasks.cs -- layout render` |
| `docs/glossary.md` | 용어집의 사람용 문서 | `ssot/glossary.json` · `dotnet tasks.cs -- glossary render` |
| `src/engine/src/llms.txt` | 패키지에 담는 공개 API 요약(시그니처와 요약 첫 문장, 숨긴 진입점 제외). 어긋나면 엔진 빌드가 오류로 멈춤 | `src/engine/src의 Compile 항목(공개 API)` · `dotnet build src/engine/src/Proofmark.csproj -p:UpdateLlmsTxt=true` |
| `src/engine/src/public-api.txt` | 엔진의 공개 API 전체(숨긴 진입점 포함). 태그끼리 비교해 API 변화를 본다. 패키지에 들어가지 않고, 어긋나면 엔진 빌드가 오류로 멈춤 | `컴파일한 Proofmark.dll` · `dotnet build src/engine/src/Proofmark.csproj -p:UpdateLlmsTxt=true` |
| `docs/experiments.md` | 모든 실험의 색인 | `experiments/**/experiment.json, src/*/experiments/**/experiment.json (archive 포함)` · `dotnet tasks.cs -- experiments render` |
| `docs/interview` | 인터뷰에서 정한 것의 사람용 문서: 색인, 주제마다 한 파일, 위임으로 정한 것의 목록, 마일스톤마다 정한 것의 목록 | `ssot/interview/` · `dotnet tasks.cs -- interview render` |
| `docs/decisions.md` | ADR 목록과 관계, 계산한 상태: refs render | `ssot/adr/*.md` · `dotnet tasks.cs -- refs render` |

## 실험 (`experiment`)

git으로 추적하지만 제품 빌드에서 빠지고, 제품 프로젝트가 참조하면 안 됩니다. 결론이 나면 판정을 experiment.json에 남기고, 결정이 바뀌면 ADR을 씁니다. 보관할 때는 코드가 있던 마지막 커밋에 exp/<slug> 태그를 달고 같은 컴포넌트의 experiments/archive/<slug>/로 옮겨 README와 experiment.json만 남깁니다.

| 경로 | 목적 | 원천 · 재생성 |
|---|---|---|
| `src/*/experiments` | 한 컴포넌트의 가설을 반증하는 버리는 실험. <slug>/에 experiment.json(원본), README.md(설계 노트), 코드. slug는 저장소 전체에서 유일(ADR 0008). 보관하면 archive/<slug>/. 제품은 참조 금지 |  |
| `experiments` | 여러 컴포넌트에 걸치는 가설의 실험. 규칙은 src/*/experiments와 같음 |  |

## 기록 (`record`)

추가만 할 수 있습니다. 마지막 커밋에 있던 기록 파일은 수정, 삭제할 수 없습니다.

| 경로 | 목적 | 원천 · 재생성 |
|---|---|---|
| `releases` | 버전마다 폴더 하나: 출시 판정 스냅샷 <version>/metrics.json(모든 지표 값과 다섯 가지 버전, 재현할 수 없는 측정)과 릴리스 노트 <version>/notes.md(영문, 기본), <version>/notes.ko.md(한국어). 마일스톤을 닫는 커밋에서만 추가 |  |
| `results` | 출시 기준의 측정 결과 <milestone>.json(추가만). release check가 판정에 쓴다. 기준 파일의 status는 결과가 아니라 문턱값의 근거 수준 |  |

## 재생성 가능 (`regenerable`)

git이 무시합니다. 언제든 지우고 다시 만들 수 있습니다.

| 경로 | 목적 | 원천 · 재생성 |
|---|---|---|
| `reference` | 서드파티 참조 소스. 신뢰하지 않음: 빌드·실행 금지. 폴더 = 라이선스 분류 | `ssot/references.json` · `dotnet tasks.cs -- reference fetch` |
| `artifacts` | 빌드, 테스트, 벤치마크 출력과 로그, 실험 원자료, 로컬 설명 페이지(추적 안 함) | `dotnet build / test / 벤치마크 실행` |

## 머신 로컬 (`machine-local`)

git이 무시하거나 저장소 밖에 있습니다. 사람과 머신마다 다릅니다.

| 경로 | 목적 | 원천 · 재생성 |
|---|---|---|
| `.mcp.json` | 사람마다 다른 MCP 설정(절대 경로 포함). 설정법은 CLAUDE.md |  |
| `.claude` | 사람마다 다른 Claude Code 설정(settings.local.json). 거버넌스 동결 동안 tools/ 편집에 권한 프롬프트를 거는 자리(AGENTS.md) |  |
| `$CBM_CACHE_DIR` (저장소 밖) | codebase-memory-mcp 인덱스. 소유자만 접근할 수 있는 폴더(설정법은 CLAUDE.md) |  |
| `$CBM_RUNTIME_DIR` (저장소 밖) | codebase-memory-mcp 런타임 설정. 소유자만 접근할 수 있는 폴더(설정법은 CLAUDE.md) |  |
