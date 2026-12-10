# 이 저장소가 일하는 방식

Proofmark는 에이전트가 쓴 코드를 결정적인 검사로 믿게 하려는 패키지입니다. 이 저장소도 코딩 에이전트와 함께 개발하므로 같은 원리로 일합니다.
- 사람이 기억해야 할 규칙은 검사로 옮깁니다.
- 사실 하나는 원본 하나에만 둡니다.
- 판정은 그 원본에서 다시 계산합니다.

처음 왔다면 1절부터 차례로 읽으면 됩니다. 규칙 문장과 명령 옵션은 여기에 옮기지 않았습니다. 옮긴 사본은 낡으므로, 아래 표의 원본을 보세요.

| 알고 싶은 것 | 소유한 곳 |
|---|---|
| 기계가 검사하는 규칙과 이유 | `dotnet tasks.cs -- rules` |
| 명령 전체 | `dotnet tasks.cs -- help` |
| 리뷰로만 지키는 규칙, ADR 없는 결정 | [`AGENTS.md`](../AGENTS.md) |
| 사실마다 원본이 어디인가 | [`ssot/README.md`](../ssot/README.md) |
| 폴더마다 무엇을 두나 | [`docs/repo-layout.md`](../docs/repo-layout.md) |
| 결정과 그 이유 | [`docs/decisions.md`](../docs/decisions.md) |

## 결정적인 것과 아닌 것

| 결정적인 것: 원본이 같으면 결과가 같다 | 결정적이지 않은 것 |
|---|---|
| 검사: doctor, 커밋 메시지 검사, 빌드 규칙, CI | 무엇을 만들지, 어느 안을 고를지는 사람이 정합니다 |
| 생성 문서: README의 표, [`ssot/roadmap.md`](../ssot/roadmap.md), [`docs/`](../docs/)의 생성 문서 | 에이전트의 작업은 같은 지시에도 결과가 다릅니다 |
| 출시 판정(`release check`), 마일스톤 배치 규칙 | LLM 실험, 사람 관찰, 성능 수치는 기록만이 원천입니다 |

이 경계는 Proofmark의 원칙과 같습니다. 비결정적인 LLM은 밖에 두고, 결정성은 안에 둡니다(`ADR 0002`).

## 1. 큰 그림: 미션에서 태그까지

```mermaid
flowchart LR
    A["미션과 비전<br/>README.md"] --> B["세 가지 약속과<br/>목표 지표"]
    B --> C["기능의 연결<br/>serves · requires · design · risks<br/>ssot/feature-matrix.json"]
    C --> D["마일스톤<br/>ssot/roadmap.json"]
    D --> E["출시 기준<br/>ssot/release-criteria.json"]
    E --> F["측정 기록<br/>results/"]
    F --> G["release check<br/>0 통과 · 1 실패 · 2 남은 작업"]
    G --> H["태그 v&lt;마일스톤&gt;"]
```

- 모든 기능은 README의 세 가지 약속에 비추어 판단합니다(`ADR 0005`).
- 미션, 비전, 약속마다 출시 기준을 하나 이상 연결합니다. README의 "무엇으로 재나" 표가 그 연결과 판정을 보여 줍니다(`ADR 0014`).
- 고리마다 원본과 검사가 하나씩 있습니다. 고리를 끊는 변경은 커밋할 때 doctor가 막습니다.

## 2. 원본과 생성 문서

사실 하나는 파일 하나에만 적습니다. 다른 문서는 식별자로 그 파일을 가리키거나, 도구가 원본에서 생성합니다.

```mermaid
flowchart LR
    subgraph src["원본(사람이 고침)"]
        S1["ssot/*.json"]
        S2["ssot/adr/"]
        S3["*/experiments/*/experiment.json"]
        S4["results/"]
    end
    subgraph gen["생성(손대지 않음)"]
        G1["README의 표"]
        G2["ssot/roadmap.md의 표"]
        G3["docs/*.md"]
        G4["reference/SOURCES.md의 표"]
    end
    src -- "render" --> gen
    gen -- "check: 원본에서 다시 만든 것과 같은가" --> src
```

- 생성 구역은 `<!-- generated:… -->` 표시로 둘러쌉니다. 구역 안을 손으로 고치면 그 영역의 check가 실패합니다. 문장을 바꾸려면 원본이나 생성기를 고치세요.
- 생성 명령은 영역마다 있습니다: `matrix render`, `roadmap render`, `refs render`, `layout render`, `glossary render`, `experiments render`, `reference render`.
- 원본 JSON은 모두 [`ssot/schemas/`](../ssot/schemas/)의 스키마를 지킵니다(`ssot validate`).

## 3. 식별자로 부른다

- ADR, 실험, 출시 기준, 요구사항, 마일스톤, 고객, 약속, 튜토리얼, 출시는 식별자로 부릅니다. 문서에서는 백틱 안의 정식 표기를 씁니다. 예: `ADR 0008`, `exp:deterministic-scheduler`, `crit:det.same-seed`.
- 유형과 표기는 [`ssot/item-types.json`](../ssot/item-types.json)이 정합니다(`ADR 0008`).
- 식별자는 이름표입니다. 날짜, 상태, 범주, 순서는 넣지 않고 필드에 둡니다.
- `refs check`는 가리킨 항목이 실재하는지 봅니다. 옛 이름과 ADR 경로는 `refs fix`가 고칩니다.
- 용어는 [`ssot/glossary.json`](../ssot/glossary.json)이 정의합니다. 쓰지 않을 말은 `glossary check`가 잡습니다. 인용처럼 꼭 써야 하는 줄에는 `glossary-ignore` 표시를 답니다.

## 4. 받기

```
dotnet tasks.cs -- hooks install
```

- 모든 작업의 입구는 `tasks.cs` 하나입니다. .NET 11 파일 기반 앱이고, 셸 스크립트는 두지 않습니다. Linux와 macOS에서는 `./tasks.cs <명령>`도 됩니다.
- `hooks install`은 git hook 두 개(`pre-commit`, `commit-msg`)를 설치합니다. 또 `push.followTags`를 켜서 실험 보존 태그가 커밋과 함께 push되게 합니다.
- 참조 소스는 `dotnet tasks.cs -- reference fetch`로 고정 커밋을 받습니다(7절).
- 도구 출력은 영어가 기본입니다. 한국어로 보려면 `REPOTOOLS_LANG=ko`를 설정합니다.
- 임시 파일은 저장소 밖(OS나 세션의 임시 폴더)에 둡니다. 루트의 모든 항목은 [`ssot/layout.json`](../ssot/layout.json)에 등록되어 있어야 합니다.

## 5. 일하기: 사건마다 검사가 돈다

```mermaid
flowchart TB
    subgraph build["빌드할 때"]
        B1["PMB001~005: C# 15, net11.0,<br/>경고는 오류, 규칙 끄기 금지"]
        B2["PMS001~005: 최신 C# 문법 강제"]
    end
    subgraph commit["커밋할 때"]
        P1["pre-commit: doctor"]
        P2["tools/가 바뀌면 도구 테스트"]
        P3["commit-msg: 커밋 메시지 규칙"]
    end
    subgraph push["push할 때"]
        C1["CI: Windows와 Linux<br/>참조 소스 받기 → 전체 doctor → 도구 테스트"]
    end
    build --> commit --> push
```

**doctor가 보는 것:** 폴더 배치, 스키마, 용어, 출시 기준, 로드맵, 비교표와 마일스톤 배치, 실험, 식별자와 ADR, 참조 소스, 도구 문장, 커밋 기록. 도구 문장이란 언어 파일 사이의 키와 자리표시자를 말합니다.

**커밋 메시지 규칙:**
- Conventional Commits를 따르고, 제목은 영어, 본문은 한국어로 씁니다. 본문은 72열에서 줄을 바꿉니다(`ADR 0011`).
- 출시 판정 기록이나 실험 실행 기록을 더한 커밋, 실험 판정을 바꾼 커밋은 증거 꼬리말을 답니다(`Criterion:`, `Experiment:`, `Requirement:`). 그런 변경이 없으면 증거 꼬리말을 달지 않습니다.
- 커밋은 사람이 요청할 때만 합니다.

**검사에 막히면:** 메시지 앞의 `[명령#키]`가 어긴 규칙입니다. `--no-verify`로 hook을 건너뛰지 말고 원본을 고치세요. 규칙이 틀렸다면 규칙과 그 테스트를 함께 고칩니다.

## 6. 규칙은 어디에 있고, 어떻게 믿나

| 종류 | 어디에 | 어떻게 지키나 |
|---|---|---|
| 기계가 검사하는 규칙 | 검사 코드가 소유하고 `rules`가 보여 준다 | doctor, hook, CI |
| 빌드 규칙(PMB, PMS) | `Directory.Build.props`, [`tools/StyleAnalyzers/`](../tools/StyleAnalyzers/) | 모든 빌드에서 오류 |
| 리뷰로만 지키는 규칙 | [`AGENTS.md`](../AGENTS.md)(줄마다 `(검사: 리뷰)`) | 리뷰 |
| ADR 없는 결정 | [`AGENTS.md`](../AGENTS.md)의 "결정"(줄마다 `(이유: …)`) | 리뷰, 이유 표시는 검사 |

- **규칙은 강제하는 곳이 소유합니다(`ADR 0009`).** ADR에는 이유만 남깁니다.
- **검사한다고 적은 규칙은 먼저 실패하는 것을 보입니다(`ADR 0010`).** 규칙마다 어기는 사례와 지키는 사례를 도구 테스트([`tools/RepoTools.Tests`](../tools/RepoTools.Tests))에 둡니다.

## 7. 참조 소스와 라이선스

다른 PBT 라이브러리의 소스를 공부용으로 [`reference/`](../reference/)에 둡니다. 폴더 이름이 라이선스 분류입니다.

| 분류 | 할 수 있는 것 |
|---|---|
| `reference/permissive/` (MIT, Apache-2.0, BSD) | 출처를 밝히고 옮겨 올 수 있다. 원본 경로와 커밋을 주석으로 달고, THIRD-PARTY-NOTICES에 더한다 |
| `reference/copyleft/` (MPL, EPL, GPL) | 아이디어만 쓴다. 먼저 자기 말로 설계 노트를 쓰고 거기서 구현한다. 병합 전에 다른 에이전트가 원본과 비교한다 |
| `reference/no-license/` | 인용만 한다 |

- 고정 커밋과 분류는 [`ssot/references.json`](../ssot/references.json)이 소유합니다.
- `reference status`는 받은 소스가 고정 커밋과 맞는지 봅니다. `reference outdated`는 상류의 새 버전을 확인합니다.
- [`reference/`](../reference/)의 코드는 빌드하거나 실행하지 않습니다. 인터넷에서 내려받은 코드라 믿을 근거가 없습니다.

## 8. 결정하기

```mermaid
flowchart LR
    Q["질문"] --> D["ADR 초안<br/>ssot/adr/draft-&lt;slug&gt;.md<br/>배경 · 결정 · 기각한 안 · 결과"]
    D --> I["구현과 측정"]
    I --> A["adr accept &lt;slug&gt;<br/>번호를 받고 참조가 바뀜"]
    A --> F["동결: 본문은 바꾸지 않고<br/>정정 줄이나 새 ADR로"]
```

- ADR의 머리말에는 새 ADR이 옛 ADR과 맺는 관계(`supersedes`, `amends`)만 적습니다. 옛 ADR의 표시와 [`docs/decisions.md`](../docs/decisions.md)는 `refs render`가 만듭니다.
- 함께 설계해야 하는 결정은 설계 묶음([`ssot/roadmap.json`](../ssot/roadmap.json)의 `designs`)으로 둡니다. 묶음의 첫 마일스톤을 닫기 전에 그 묶음의 ADR을 모두 수락합니다.

## 9. 마일스톤 계획하기

마일스톤은 미션의 증거를 늘리는, 출시할 수 있는 수직 증분입니다. 기간이 다 되어서가 아니라 출시 기준을 통과해야 닫습니다. 어느 기능이 어느 마일스톤에 드는지는 기능의 연결에서 계산합니다(`ADR draft-milestone-slicing`).

```mermaid
flowchart LR
    F["기능"] -- serves --> G["미션 · 비전 · 약속 · 동등성"]
    F -- requires --> F2["먼저 있어야 하는 기능"]
    F -- design --> D["설계 묶음과 ADR"]
    F -- risks --> X["먼저 결론 낼 실험"]
    F -- milestone --> M["처음 생기는 마일스톤"]
    C["출시 기준"] -- "같거나 늦은 마일스톤" --> M
```

`matrix check#plan`이 나누는 기준 일곱을 검사합니다.

| 기준 | 뜻 |
|---|---|
| R1 한 곳에서 정한다 | 기능의 마일스톤 하나만 정하고, 범위 문장은 생성한다 |
| R2 의존 순서 | 필요한 기능은 같거나 이른 마일스톤에 있다 |
| R3 설계는 함께 | 묶음의 결정은 첫 마일스톤에 수락한다 |
| R4 위험 먼저 | 현재 마일스톤이 기능에 이르기 전에 실험이 결론 난다 |
| R5 증거로 닫는다 | 기능은 목표에 기여하고, 마일스톤은 튜토리얼로 닫는다 |
| R6 크기 예산 | 마일스톤 하나가 새로 여는 설계 묶음 수에 상한이 있다(가설) |
| R7 첫 마일스톤은 골격 | 0.1은 미션과 세 약속을 얇게 관통한다 |

- **튜토리얼을 먼저 씁니다.** 구현 전에 그 마일스톤의 튜토리얼 초안을 쓰고, 그 코드로 API를 검토합니다.
- **0.x 동안은 API가 바뀔 수 있습니다.** 1.0부터 SemVer로 지킵니다.

## 10. 기준을 정하고 판정하기

- **기준은 측정 전에 정합니다(`ADR 0006`).**
  - 비교할 기준선이 있으면 상대 규칙을 씁니다.
  - 근거 없는 절댓값은 `hypothesis`로 표시하고 재검토 조건(`reviewWhen`)을 붙입니다.
  - 문턱, 상태, 기준선을 바꾸면 이유를 `history`에 더합니다.
  - 기준의 정의가 바뀌면 정의 버전을 올립니다. 기준은 지우지 않고 `retired`로 둡니다. `criteria lint`가 직전 커밋과 비교해 검사합니다.
- **측정 결과는 `results/<마일스톤>.json`에 추가만 합니다.** 기준마다 마지막 기록이 현재 판정입니다. 출시 때는 모든 지표를 `releases/<버전>.json`에 스냅숏으로 남깁니다.
- **결정적인 지표는 태그에서 다시 계산해 검증합니다.** LLM 실행, 사람 관찰, 성능 수치는 다시 잴 수 없으므로 기록을 원천으로 씁니다.
- **비교는 같은 조건끼리만 합니다.** 같은 조건이란 정의 버전, 측정 장비, 기준선, LLM 모델과 effort, 파일 형식 버전이 모두 같다는 뜻입니다.

## 11. 가설은 실험으로 반증한다

```mermaid
stateDiagram-v2
    [*] --> proposed
    proposed --> running: 착수, 기한을 정함
    running --> concluded: confirmed · refuted · inconclusive
    concluded --> archived: 코드는 지우고 exp/&lt;id&gt; 주석 태그로 보존
```

- **실험마다 가설과 반증 조건을 실행 전에 적습니다.** 위치는 주제에 가까운 곳입니다. 엔진 실험은 [`src/engine/experiments/`](../src/engine/experiments/), 여러 컴포넌트에 걸치면 루트 [`experiments/`](../experiments/)입니다(`ADR 0007`).
- **생애주기는 `experiments check`가 검사합니다.** 대상은 기한, 판정 필드, 보존 위치, 보존 태그입니다.
- **제품 코드는 실험을 참조하지 않습니다.** 실험은 제품을 참조할 수 있습니다.
- **LLM을 쓰는 실험은 사람이 승인한 뒤에만 실행합니다.** 마일스톤을 닫을 때마다 하니스의 `subjects outdated`로 새 모델이 나왔는지 확인합니다.
- **에이전트 평가는 공개 학습 자료와 분리합니다.** `examples/order-service/`에는 평가 정답을 두지 않습니다. 평가용 버그는 실행할 때 commit–reveal seed로 만듭니다.

## 12. 조사는 스냅숏으로 남긴다

- **연구 문서는 그날의 기록입니다.** 위치는 [`docs/research/`](../docs/research/)나 `src/<컴포넌트>/docs/research/`입니다. 머리에 `> 스냅숏(날짜, 커밋 기준)` 줄을 두고, 커밋이 실재하는지 검사합니다.
- **낡은 연구 문서는 고치지 않고, 다시 조사해 새 문서를 씁니다.** 라이브러리 노트는 첫 줄에 라이선스 분류를 적습니다.

## 13. 마일스톤 닫기

```mermaid
flowchart LR
    R["release check<br/>--milestone &lt;ms&gt;가 0"] --> A["초안 ADR을<br/>모두 adr accept"]
    A --> T["v&lt;ms&gt; 태그"]
    T --> M["비교표 재평가<br/>reference outdated → matrix render"]
    M --> L["LLM 평가 대상 재확인<br/>subjects outdated"]
    L --> N["current를<br/>다음 마일스톤으로"]
```

순서와 각 단계의 정의는 [`AGENTS.md`](../AGENTS.md)가 소유합니다(`ADR 0013`). 지금 마일스톤은 [`ssot/roadmap.json`](../ssot/roadmap.json)의 `current`입니다.
