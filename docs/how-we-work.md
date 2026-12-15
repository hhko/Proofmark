# 이 저장소가 일하는 방식

Proofmark는 에이전트가 쓴 코드를 결정적인 검사로 믿게 하려는 패키지입니다. 이 저장소도 코딩 에이전트와 함께 개발하므로 같은 원리로 일합니다.
- 기억에 기대던 규칙은 검사로 옮깁니다.
- 사실 하나는 원본 하나에만 둡니다.
- 판정과 남은 일은 그 원본과 git 기록에서 다시 계산합니다.

처음이라면 1~3절을 읽으세요. 4절부터는 필요할 때 찾아 읽는 세부입니다. 규칙 문장과 명령 옵션은 옮기면 낡으므로 여기에 적지 않았습니다. 아래 표의 원본을 보세요.

| 알고 싶은 것 | 소유한 곳 |
|---|---|
| 기계가 검사하는 규칙과 이유 | `dotnet tasks.cs -- rules` |
| 명령 전체 | `dotnet tasks.cs -- help` |
| 지금 마일스톤에 남은 일 | `dotnet tasks.cs -- release check` |
| 리뷰로만 지키는 규칙, ADR 없는 결정 | [`AGENTS.md`](../AGENTS.md) |
| 사실마다 원본이 어디인가 | [`ssot/README.md`](../ssot/README.md) |
| 마일스톤과 그 내용 | [`ssot/roadmap.md`](../ssot/roadmap.md) |
| 폴더마다 무엇을 두나 | [`docs/repo-layout.md`](../docs/repo-layout.md) |
| 결정과 그 이유 | [`docs/decisions.md`](../docs/decisions.md) |

## 1. 결정적 업무 체계란

이 저장소가 지키려는 성질은 질문 하나로 적을 수 있습니다(`ADR 0019`).

> 같은 저장소 상태가 주어지면, 누가 일하든 같은 판정과 같은 **남은 일 목록**이 나오는가? green은 참인가? 사건이 일으키는 일까지 모든 일이 검사가 볼 수 있는 저장소 안에 있는가?

| 성질 | 뜻 | 깨지면 생기는 일 |
|---|---|---|
| 재현성 | 같은 상태에서 같은 판정과 같은 남은 일 | 누가 돌리느냐에 따라 결론이 다릅니다 |
| 정합성 | green이면 실제로 맞다 | 검사는 통과했는데 문서나 결정이 틀려 있습니다(거짓 green) |
| 완결성 | 해야 할 일이 모두 저장소 안에 있다 | 대화, 개인 메모리, 누군가의 기억에만 있는 규칙과 할 일이 생깁니다 |

무엇을 만들지, 어느 안을 고를지, 남은 일 가운데 무엇부터 할지는 메인테이너가 정합니다. 도구는 남은 일만 계산합니다.

| 결정적인 것: 원본이 같으면 결과가 같다 | 결정적이지 않은 것 |
|---|---|
| 검사: doctor, hook, 빌드 규칙, CI | 무엇을 만들지, 어느 안을 고를지 |
| 생성 문서: README의 표, [`ssot/roadmap.md`](../ssot/roadmap.md)와 [`ssot/README.md`](../ssot/README.md)의 표, [`docs/`](../docs/)의 생성 문서 | 에이전트의 작업(같은 지시에도 결과가 다릅니다) |
| 출시 판정과 남은 일(`release check`), 마일스톤 배치, ADR 동결 시점 | LLM 실험, 사람 관찰, 성능 수치(기록만이 원천입니다) |

이 경계는 Proofmark의 원칙과 같습니다. 비결정적인 LLM은 밖에 두고, 결정성은 안에 둡니다(`ADR 0002`).

## 2. 큰 그림

저장소는 세 층으로 움직입니다. 메인테이너와 코딩 에이전트가 **원본**을 고칩니다. 고친 것은 **관문**을 지나야 main에 들어갑니다. main의 상태에서 도구가 **판정과 남은 일**을 계산합니다.

```mermaid
flowchart LR
    subgraph who["일하는 주체"]
        H["메인테이너: 무엇을 만들지 결정, 병합"]
        AG["코딩 에이전트: 구현"]
    end
    subgraph src["원본 (무엇이 참인가)"]
        R1["README.md<br/>비전 · 미션 · 약속"]
        R2["ssot/*.json<br/>기능 · 마일스톤 · 기준 · 폴더 정책 · GitHub 설정"]
        R3["ssot/adr/<br/>결정의 이유"]
        R4["코드와 실험"]
    end
    subgraph gate["관문 (언제 검사하나)"]
        G1["빌드<br/>PMB · PMS"]
        G2["커밋<br/>pre-commit · commit-msg"]
        G3["push<br/>pre-push"]
        G4["PR<br/>CI: Windows · Linux"]
    end
    subgraph out["판정 (무엇이 남았나)"]
        O1["생성 문서"]
        O2["release check<br/>0 통과 · 1 실패 · 2 남은 일"]
        O3["태그 v&lt;버전&gt;"]
    end
    H --> src
    AG --> src
    src --> G1 --> G2 --> G3 --> G4 -->|"병합 커밋"| MAIN["main"]
    MAIN --> O1
    MAIN --> O2 --> O3
    O2 -.->|"남은 일"| H
```

- 메인테이너와 에이전트는 원본만 고칩니다. 도구가 원본에서 생성 문서를 다시 만들고, 둘이 어긋나면 관문이 커밋을 막습니다.
- 관문은 **커밋할 내용**을 **병합 전에** 봅니다. main에는 검사를 통과한 상태만 들어갑니다.
- `release check`가 계산한 남은 일이 다음 작업의 출발점입니다. 그 목록은 누가 돌려도 같습니다.

## 3. 변경 하나가 main에 들어가기까지

한 변경이 지나는 사건과 그때 도는 검사입니다. 모든 검사는 `tasks.cs`의 명령이므로 Windows, Linux, macOS에서 같게 돕니다.

```mermaid
sequenceDiagram
    autonumber
    actor W as 메인테이너 / 에이전트
    participant B as 빌드
    participant PC as pre-commit
    participant CM as commit-msg
    participant PP as pre-push
    participant CI as PR의 CI
    participant M as main
    W->>B: dotnet build
    B-->>W: C# 15 규칙 위반이면 오류
    W->>PC: git commit
    Note over PC: 스테이징한 내용만 임시 작업 트리에 꺼냄
    PC->>PC: doctor 전체 (참조 소스 상태 제외)
    PC->>PC: tools/가 바뀌면 도구 테스트
    PC->>CM: 통과하면 메시지 검사
    CM-->>W: 형식이 틀리면 커밋 거부
    W->>PP: git push (브랜치)
    PP-->>W: main으로 가는 push는 거부
    W->>CI: PR 열기
    CI->>CI: 참조 소스 받기 → doctor 전체 → 솔루션 빌드 → 도구 테스트
    CI-->>W: 실패하면 병합 불가 (브랜치 보호)
    W->>M: CI 통과 뒤 병합 커밋으로 병합, 브랜치 삭제
```

| 사건 | 관문 | 보는 것 | 어디에 정의 |
|---|---|---|---|
| 빌드 | PMB001~005 | C# 15, net11.0, 경고는 오류, 규칙 끄기 금지 | `Directory.Build.props` |
| 빌드 | PMS001~005 | 최신 C# 문법 | [`tools/StyleAnalyzers/`](../tools/StyleAnalyzers/) |
| 커밋 | pre-commit | 스테이징한 내용으로 doctor, [`tools/`](../tools/)가 바뀌면 도구 테스트 | `hooks pre-commit` |
| 커밋 | commit-msg | Conventional Commits, 제목 영어, 본문 한국어, 증거 꼬리말 | `commits check` |
| push | pre-push | main으로 바로 가는 push 거부 | `hooks pre-push` |
| PR | CI | Windows와 Linux에서 참조 소스를 받은 뒤 doctor 전체, 모든 프로젝트 빌드([`Proofmark.slnx`](../Proofmark.slnx)), 도구 테스트. 워크플로가 이 단계를 다 담는지는 doctor가 봅니다 | [`.github/workflows/ci.yml`](../.github/workflows/ci.yml), `hooks check` |
| 병합 | GitHub 브랜치 보호 | 필수 검사 두 개가 main의 최신 커밋 위에서 통과, 병합 커밋만 허용, 메인테이너도 예외 없음 | [`ssot/github.json`](../ssot/github.json), `github check` |
| 언제든 | doctor | 아래 목록 전체와 이 머신의 hook 설치 | `dotnet tasks.cs -- doctor` |

**doctor가 보는 것:** 폴더 배치와 원본 지도, 모든 프로젝트가 솔루션에 있는가, 스키마, 용어, 출시 기준, 로드맵, 비교표와 마일스톤 배치, 실험, 식별자와 ADR(동결 포함), 문서의 링크와 마일스톤 번호, 참조 소스, 도구 문장, 커밋 기록, hook 설치. 마지막 줄 `doctor: 통과` 또는 `doctor: 실패(…)`가 전체 판정입니다.

**pre-commit이 스테이징한 내용을 보는 이유:** 당신의 작업 트리에는 아직 스테이징하지 않은 고침이 있을 수 있습니다. hook이 작업 트리를 검사하면, 커밋에 들지 않은 그 고침 덕분에 깨진 커밋이 통과합니다. 그래서 hook은 인덱스를 임시 작업 트리로 꺼내 그곳에서 doctor를 돌립니다.

**main에 바로 push하지 않는 이유:** push한 뒤에 도는 CI는 실패를 알릴 뿐 막지 못합니다. 브랜치와 PR을 거치면 CI가 병합 전에 돕니다. GitHub의 브랜치 보호가 실패한 PR의 병합 버튼을 막고, 메인테이너도 이 보호를 건너뛰지 못합니다. 보호를 끄면 GitHub 감사 기록에 남습니다.

**병합 커밋으로 병합하는 이유:** rebase와 squash 병합은 커밋을 새로 써서 해시를 바꾸는데, 이 저장소는 커밋 해시를 기록으로 씁니다(연구 스냅숏, 측정값, 규칙의 이유, 실험 보존 태그). 병합 커밋은 브랜치의 커밋을 해시 그대로 main에 들입니다. 병합 커밋의 메시지는 GitHub가 만들므로 커밋 메시지 검사는 병합 커밋을 건너뜁니다.

**PR을 여럿 올려도 모두 main을 기준으로 여는 이유:** 앞 PR의 브랜치를 기준으로 삼으면 PR마다 자기 주제의 diff만 보이지만, 앞 PR을 병합하며 그 브랜치를 지우면 뒤 PR이 기준을 잃습니다. 실제로 그런 일이 있었습니다. 2026-12-14에 사슬로 연 PR 여섯 개(#10~#15)를 `gh pr merge --delete-branch`로 차례로 병합하자, GitHub는 뒤 PR의 기준을 main으로 옮기지 않고 #11, #13, #15를 닫았습니다. 그 사이 #12와 #14는 아직 남아 있던 앞 브랜치에 병합되어, 명령은 성공했는데 main에는 들어가지 않았습니다. 모두 main을 기준으로 열면 어느 브랜치를 지워도 닫히는 PR이 없고, 앞 PR이 병합될 때마다 뒤 PR의 diff가 자기 주제로 줄어듭니다. 사슬이 꼭 필요하면 앞 PR을 병합하기 전에 뒤 PR의 기준을 main으로 바꿉니다(`gh pr edit <번호> --base main`).

**모든 프로젝트를 CI에서 빌드하는 이유:** 어떤 관문도 빌드하지 않는 프로젝트 파일은 깨져도 검사가 green을 냅니다. 실제로 그런 일이 있었습니다. 도구 프로젝트 두 개가 XML 주석 속 `--` 때문에 열리지 않았지만, CI는 테스트 프로젝트만 빌드해서 아무도 몰랐습니다. 그래서 추적되는 프로젝트는 모두 [`Proofmark.slnx`](../Proofmark.slnx)에 넣고 CI가 그 솔루션을 빌드합니다. 솔루션에 빠진 프로젝트는 `layout check#projects-built`가 막습니다. 커밋 hook은 전체 빌드를 돌리지 않습니다. 느리고, 병합 전에 PR의 CI가 막기 때문입니다.

**CI가 스스로를 약하게 고치지 못하는 이유:** GitHub는 PR 브랜치에 있는 워크플로로 CI를 돌립니다. PR 하나가 워크플로에서 doctor를 빼면, 빠진 검사로 green을 받을 수 있습니다. 그래서 doctor(`hooks check#ci`)가 워크플로에 관문 단계가 다 있는지 봅니다. 그 doctor는 커밋할 때와 CI에서 모두 돕니다. CI가 돌 OS는 브랜치 보호의 필수 검사 이름에서 오므로, 두 곳이 어긋날 수 없습니다.

**GitHub 설정도 원본이 있습니다.** 브랜치 보호와 병합 방식은 GitHub에 있어서 저장소의 검사가 직접 읽지 못합니다. 그래서 기대하는 값을 [`ssot/github.json`](../ssot/github.json)에 두고, `dotnet tasks.cs -- github check`가 `gh`로 실제 설정을 읽어 비교합니다. 같으면 그 마일스톤에서 확인했다는 기록(`checkedFor`)을 남기고, `release check`가 마일스톤을 닫을 때 이 기록을 봅니다. 네트워크와 인증이 필요해서 doctor는 이 검사를 돌리지 않습니다.

**GitHub의 마일스톤, 이슈, Project는 원본을 비추는 뷰입니다.** 계획의 원본은 [`ssot/`](../ssot/README.md)에 있고, GitHub 화면은 그것을 사람이 보기 쉽게 옮긴 것입니다. 둘이 다르면 원본이 맞고, GitHub 쪽을 원본에 맞춥니다. 조사는 [`docs/research/github-operations.md`](research/github-operations.md)에 있습니다.
- **마일스톤:** 우리 마일스톤 하나가 GitHub 마일스톤 하나입니다. 제목은 커밋 제목처럼 영어로 `v<버전> <title>`(예: `v0.1.0 Walking skeleton`)이고, `title`은 [`ssot/roadmap.json`](../ssot/roadmap.json)에 있습니다. 설명은 한국어로 이름과 목표를 적습니다. 기한은 두지 않고, 그 버전을 출시하면 닫습니다. PR 절차를 만들기 전에 닫힌 첫 실험 단계도 닫힌 마일스톤으로 두고, 그 기록은 PR이 아니라 태그를 가리킵니다.
- **PR에 마일스톤을 답니다.** PR을 열 때 `current`의 마일스톤을 답니다(`gh pr create --milestone "v<버전> <title>"`). 진척은 Project의 이슈 보기(PR 제외)에서 닫힌 이슈의 비율로 읽습니다. 판정의 원본은 그래도 `release check`이고, 이슈를 닫았는데 그 항목이 `release check`에 남아 있으면 이슈를 다시 엽니다.
- **시작한 날과 닫은 날은 계산합니다.** 시작은 `current`가 그 마일스톤으로 옮겨진 커밋의 날짜, 닫은 날은 그 버전 태그의 날짜입니다. 원본에 날짜 필드를 따로 두지 않습니다. 기한이 없는 마일스톤이 닫히지 않는 위험은 이 두 날짜를 기준선으로 잰 뒤 시간 예산을 가설로 둘지 정합니다(`ADR 0006`).
- **마일스톤의 일은 목표 항목에서 나온 이슈로 미리 정합니다.** 일을 하다 드러난 부족함이 다음 일이 되면, 목표가 아니라 일이 일을 만듭니다(holdout 35번). 그래서 마일스톤을 시작하기 전에 그 마일스톤의 목표 항목마다 이슈를 하나 만듭니다. 목표 항목은 `release check`가 셉니다(기준, 수락할 결정, 닫기 의무). 튜토리얼처럼 여러 기준을 꿰는 큰 일은 하위 이슈로 나눕니다. 에이전트가 목록 초안을 쓰고, 메인테이너가 승인한 뒤에 시작합니다.
  - 본문에는 목표 항목(`crit:<id>`, `ADR draft-<slug>`, 닫기 의무), 완료 조건, 범위 밖을 적습니다. 순서가 있으면 GitHub의 의존 관계(blocked by)로 잇습니다.
  - 완료 조건은 하나씩 확인할 수 있는 체크리스트(`- [ ]`)로 씁니다. 체크는 사람이 누르는 표시라 사실과 어긋날 수 있으므로, 부모 이슈의 마지막 항목은 늘 "`release check`의 남은 일에서 이 항목이 사라졌다"입니다. 부모 이슈에는 문턱 판정과 기록처럼 자기 PR에서 하는 일만 적고, 하위 이슈에는 자기 산출물과 "테스트를 먼저 red로 커밋했다"를 적습니다. 하위 이슈의 진행률은 GitHub이 따로 보이므로 부모에 되풀이하지 않습니다. 체크리스트는 이슈에만 두고 PR 본문으로 옮기지 않습니다.
  - 제목은 커밋처럼 영어, 본문은 한국어입니다. 제목에 마일스톤, 순서, 상태를 넣지 않습니다. 그것은 마일스톤과 Project의 필드가 담습니다.
  - 작업 이슈는 폼 없이 `gh issue create`로 만듭니다. 폼은 바깥 사람도 보므로 버그와 제안만 둡니다.
- **도중에 생긴 일은 목표 항목을 댈 수 있을 때만 그 마일스톤의 이슈가 됩니다.** 댈 수 없는 운영 문제는 holdout에 한 줄 적고, 제품 아이디어는 마일스톤 없는 이슈로 둡니다. 목표 항목을 늘리거나 바꾸는 것은 범위 변경이라 원본을 고치는 PR로만 하고 메인테이너가 승인합니다.
- **PR 하나는 이슈 하나를 닫습니다**(`Closes #<번호>`). 동결 예외인 검사 버그 수정도 그 버그가 막는 목표 항목의 하위 이슈로 만듭니다.
- **이슈는 바깥에서 들어오는 입력도 받습니다.** 버그 신고, 제안, 질문은 마일스톤 없이 받고, 받아들이면 원본을 고치는 PR이나 목표 항목의 하위 이슈로 옮깁니다. 폼은 [버그](../.github/ISSUE_TEMPLATE/bug.yml)와 [제안](../.github/ISSUE_TEMPLATE/proposal.yml) 둘이고, 질문과 그 밖의 것은 빈 이슈로 받습니다. Discussions는 켜지 않습니다.
- **라벨은 종류와 목표 둘입니다.** 종류는 `bug`, `enhancement`, `question`, `documentation`이고, 목표는 `mission`, 세 약속(`determinism`, `no-vacuous-pass`, `red-first`), `parity`이고, 이름은 원본의 목표 이름 그대로입니다. 목록의 원본은 [`ssot/github.json`](../ssot/github.json)의 `labels`입니다. 목표 라벨은 고르지 않고 원본에서 계산합니다. 목표 항목이 기준이면 그 기준의 `promise`와 그 기준을 가진 기능의 `serves`를, 결정이면 그 설계 묶음이나 증거 항목의 기능의 `serves`를 모으고, 하위 이슈는 부모를 따릅니다. 목표 라벨이 없는 이슈는 제품 목표가 아닌 저장소 운영 일입니다. 중복, 무효, 하지 않음은 라벨이 아니라 이슈를 닫는 이유(`duplicate`, `not_planned`)로 남깁니다.
- **보안 문제는 비공개로 받습니다.** 비공개 취약점 신고를 켜고([`.github/SECURITY.md`](../.github/SECURITY.md)), 이슈 폼에서도 그쪽으로 안내합니다. 신고 알림은 저장소의 보안 알림을 구독해야 오므로, 메인테이너가 자기 계정에서 켭니다.
- **바깥 사람이 쓰는 글은 영어 먼저, 한국어를 함께 씁니다.** 이슈 폼, 보안 정책, 릴리스 노트가 그렇습니다. 마일스톤은 커밋처럼 제목만 영어입니다.
- **Project는 사용자 소유 `Proofmark` 하나입니다.** GitHub 내장 자동화만 씁니다. 저장소의 이슈와 PR을 자동으로 더하고, 닫히거나 병합되면 Done으로 옮깁니다. 보기는 Status별 보드와 Milestone별 표입니다. CI에 Project용 토큰(classic PAT)을 두지 않습니다. 저장소 전체 권한을 가진 비밀 값을 CI에 두는 위험이 Project 화면이 주는 가치보다 큽니다.
- **아직 손으로 맞춥니다.** 마일스톤 제목과 PR의 마일스톤, 라벨, 취약점 신고를 원본과 맞추고 검사하는 도구는 골격 마일스톤을 닫은 뒤에 만듭니다(holdout 34번). 그때까지는 원본을 고치는 PR에서 GitHub도 함께 고칩니다.

### PR 하나의 생명주기

```mermaid
stateDiagram-v2
    [*] --> 작업: git switch -c &lt;slug&gt;
    작업 --> 작업: 커밋 (pre-commit · commit-msg)
    작업 --> 검토: push → PR 열기
    검토 --> 검토: 버그 발견 → 같은 브랜치에 커밋 더하기 → CI 다시
    검토 --> 병합: CI 통과 → 병합 커밋
    검토 --> 닫힘: 버리기로 함
    병합 --> [*]: 원격 브랜치 자동 삭제, 로컬 브랜치 지우기
    닫힘 --> [*]: 원격 · 로컬 브랜치 지우기
```

- **PR을 연 뒤 버그를 찾으면** 같은 브랜치에 커밋을 더합니다. 이미 push한 커밋은 amend나 rebase로 다시 쓰지 않습니다. 다시 쓰면 올린 해시가 사라지고, 무엇이 바뀌었는지 따라가기 어렵습니다. 아직 push하지 않은 커밋은 고쳐도 됩니다.
- **병합을 요청하기 전에 닫을 이슈의 완료 조건을 검수합니다.** 병합하면 `Closes #<번호>`로 이슈가 닫히지만, GitHub은 체크리스트를 체크하지 않아 조건을 다 채우지 않아도 이슈가 "완료"로 닫힙니다. 그래서 에이전트가 PR을 연 뒤 항목을 하나씩 확인하고, 확인한 항목만 근거(커밋 고정 파일 링크, 명령과 결과, 테스트 이름)를 붙여 체크합니다. 채우지 못한 항목이 있으면 그 PR에서 마저 하거나, 메인테이너와 정해 다른 이슈로 옮기고 회고 기록에 남깁니다. 그 전에는 병합을 요청하지 않습니다. 메인테이너는 체크리스트와 근거를 보고 병합을 정합니다.
- **병합한 뒤 버그를 찾으면** 새 브랜치와 새 PR로 고칩니다. 병합한 PR은 다시 열지 않습니다.
- **PR 제목과 본문은 main의 기록이 됩니다.** 병합 커밋은 PR 제목을 제목으로, PR 본문을 본문으로 씁니다(GitHub의 병합 메시지 설정). 그래서 `git log --first-parent`로 main을 보면 PR마다 요약 하나가 보이고, 커밋 하나하나의 세부는 그 아래에 해시 그대로 남습니다.
  - 본문은 네 구획을 언제나 모두 씁니다. 구획 수가 늘 같아야 리뷰어가 빠뜨림과 "없음"을 구별하고, 나중에 기계가 검사할 수 있습니다. 리뷰어는 이 요약을 먼저 읽고, 세부가 필요할 때만 커밋을 엽니다. 커밋 본문을 다시 베끼지 않고 묶음 단위로 씁니다.
    - `배경`: 무엇이 문제였고 왜 지금 바꾸는지. 근거(PR, 커밋, ADR)를 함께 적습니다.
    - `변경`: 우리가 한 일의 목록입니다.
    - `결과`: 병합하면 달라지는 것, 참이 되는 것입니다. 한 일(변경)과 그 일로 생긴 것(결과)을 나눠야 리뷰어가 "병합하면 무엇이 달라지나"를 한곳에서 읽습니다.
    - `남은 것`: 일부러 하지 않은 것과 그 이유입니다. 없으면 "없음"이라고 씁니다.
    - 배경은 원인에서 이유로 이어지는 흐름이라 문단으로 쓰고, 나머지 셋은 서로 독립된 항목이라 목록으로 씁니다. 배경을 목록으로 쪼개면 "그런데", "그래서" 같은 연결이 끊깁니다.
  - 구획 이름은 `## 배경`처럼 마크다운 제목으로 씁니다. PR 화면에서는 제목으로 보이고, `git log`에는 `## 배경`이 글자 그대로 남습니다. git은 편집기로 메시지를 고칠 때 `#`으로 시작하는 줄을 지우지만, 병합 커밋은 GitHub가 편집기 없이 만들고 main은 브랜치 보호로 고칠 수 없어 그런 편집이 일어나지 않습니다.
  - 에이전트가 쓴 본문은 `남은 것` 다음에 빈 줄을 두고 커밋과 같은 `Co-Authored-By:` 꼬리말로 끝냅니다. 그래야 병합 커밋도 브랜치 커밋처럼 함께 쓴 사람을 git trailer로 남기고, GitHub가 공동 작성자로 표시합니다. git은 마지막 문단만 꼬리말로 읽으므로, 병합할 때 메시지 끝에 글을 덧붙이지 않습니다. 도구를 소개하는 줄은 넣지 않습니다. git이 읽지 않고 기록에 더하는 것이 없습니다.
  - CI 결과, 체크박스, 리뷰 상태, 테스트 개수처럼 병합 뒤에 바뀌거나 다른 곳에 원본이 있는 사실은 쓰지 않습니다. 쓰면 그 문장이 거짓이 된 채로 영구 기록에 남습니다. 검증의 원본은 PR의 필수 검사입니다.
  - 제목은 커밋 제목 규칙을 따릅니다. 커밋이 여럿이면 묶음을 부르는 제목을 직접 씁니다(`gh pr create --fill`은 브랜치 이름을 제목으로 씁니다).
  - 바깥 사례도 같습니다. Linux 커널은 병합 커밋에 들어오는 변경의 요약과 이유를 쓰고([rebasing-and-merging](https://docs.kernel.org/maintainer/rebasing-and-merging.html)), Git 프로젝트는 주제 브랜치 요약을 병합 메시지에 두며([SubmittingPatches](https://git-scm.com/docs/SubmittingPatches)), Rust의 병합 봇은 PR 제목과 본문을 병합 커밋에 넣습니다([rust-lang/bors](https://github.com/rust-lang/bors)).
- **병합할지는 메인테이너가 정합니다.** 메인테이너가 지시하면 에이전트가 `gh`로 병합할 수 있고, 스스로 병합하지는 않습니다. 누가 누르든 관문은 GitHub의 브랜치 보호가 지킵니다.

**브랜치는 일회용 그릇입니다.** 판정과 기록은 내용과 main의 역사에서만 계산하고, 브랜치의 이름이나 존재에 기대지 않습니다.
- 이름은 변경을 부르는 짧은 slug입니다. 범주(커밋 type이 담습니다), 상태, 날짜를 넣지 않습니다. 이름을 읽는 도구는 없습니다.
- 생명주기는 만들기, push, PR, 병합 또는 닫기, 삭제입니다. 오래 사는 브랜치(develop, release 등)는 두지 않고, 출시는 main의 태그로 표시합니다.
- 문서나 원본에 적은 커밋 해시와 보존 태그는 HEAD의 역사에서 닿아야 검사를 통과합니다. 지워질 브랜치에만 있는 커밋을 가리키면 새로 받은 저장소에서 깨지기 때문입니다.
- 끝났는데 남은 브랜치는 계산해서 보입니다. doctor는 이미 main에 들어갔거나 원격에서 사라진 로컬 브랜치를 경고하고(`git fetch --prune` 뒤에 정확합니다), `release check`는 main 밖에 남은 원격 브랜치를 마일스톤의 남은 일로 셉니다.

**검사에 막히면:** 메시지 앞의 `[명령#키]`가 어긴 규칙입니다. `--no-verify`로 hook을 건너뛰지 말고 원본을 고치세요. 규칙이 틀렸다면 규칙과 그 테스트를 함께 고칩니다.

## 4. 받기

```
dotnet tasks.cs -- hooks install
```

- 모든 작업의 입구는 `tasks.cs` 하나입니다. .NET 11 파일 기반 앱이고, 셸 스크립트는 두지 않습니다. Linux와 macOS에서는 `./tasks.cs <명령>`도 됩니다.
- `hooks install`은 git hook 셋(`pre-commit`, `commit-msg`, `pre-push`)을 설치하고, `push.followTags`를 켜서 실험 보존 태그가 push와 함께 올라가게 합니다. 빠졌으면 doctor의 `hooks check`가 알립니다. CI에는 hook이 없으므로 이 검사를 건너뜁니다.
- 참조 소스는 `dotnet tasks.cs -- reference fetch`로 고정 커밋을 받습니다(9절).
- 도구 출력은 영어가 기본입니다. 한국어로 보려면 `REPOTOOLS_LANG=ko`를 설정합니다.
- 임시 파일은 저장소 밖(OS나 세션의 임시 폴더)에 둡니다. 루트의 모든 항목은 [`ssot/layout.json`](../ssot/layout.json)에 등록되어 있어야 합니다.

## 5. 미션에서 태그까지

원본 사이의 사슬입니다. 고리마다 원본 하나와 검사 하나가 있어서, 고리를 끊는 변경은 커밋할 때 막힙니다.

```mermaid
flowchart LR
    A["비전과 미션<br/>README.md"] --> B["세 가지 약속과<br/>목표 지표"]
    B --> C["기능의 연결<br/>serves · requires · design · risks<br/>ssot/feature-matrix.json"]
    C --> D["마일스톤<br/>ssot/roadmap.json"]
    D --> E["출시 기준<br/>ssot/release-criteria.json"]
    E --> F["측정 기록<br/>results/"]
    F --> G["release check"]
    G --> H["태그 v&lt;버전&gt;"]
```

- 모든 기능은 README의 세 가지 약속에 비추어 판단합니다(`ADR 0005`).
- 비전은 맨 위의 목표이고, 미션은 그 아래에서 비전을 이루려고 하는 일입니다(`ADR draft-vision-above-mission`).
- 미션과 약속마다 출시 기준을 하나 이상 연결하고, 비전은 미션을 거쳐 잽니다. README의 "무엇으로 재나" 표가 그 연결과 판정을 보여 줍니다(`ADR 0014`).

## 6. 원본과 생성 문서

사실 하나는 파일 하나에만 적습니다. 다른 문서는 식별자로 그 파일을 가리키거나, 도구가 원본에서 생성합니다.

```mermaid
flowchart LR
    subgraph src["원본 (손으로 고침)"]
        S1["ssot/*.json"]
        S2["ssot/adr/"]
        S3["*/experiments/*/experiment.json"]
        S4["results/"]
    end
    subgraph gen["생성 (손대지 않음)"]
        G1["README의 표"]
        G2["ssot/roadmap.md의 표"]
        G5["ssot/README.md의 원본 지도"]
        G3["docs/*.md"]
        G4["옛 ADR의 표시 구역"]
    end
    src -- "render" --> gen
    gen -- "check: 원본에서 다시 만든 것과 같은가" --> src
```

- 생성 구역은 `<!-- generated:… -->` 표시로 둘러쌉니다. 구역 안을 손으로 고치면 그 영역의 check가 실패합니다. 문장을 바꾸려면 원본이나 생성기를 고치세요.
- 생성 명령은 영역마다 있습니다: `matrix render`, `roadmap render`, `refs render`, `layout render`, `glossary render`, `experiments render`, `reference render`.
- 원본 지도([`ssot/README.md`](../ssot/README.md))도 생성합니다. [`ssot/`](../ssot/) 바로 아래에 파일을 더하면 [`ssot/layout.json`](../ssot/layout.json)에 항목을 더해야 `layout check`가 통과합니다. 그래서 지도에서 원본이 빠질 수 없습니다.
- 원본 JSON은 모두 [`ssot/schemas/`](../ssot/schemas/)의 스키마를 지킵니다(`ssot validate`).

## 7. 식별자로 부른다

- ADR, 실험, 출시 기준, 요구사항, 마일스톤, 고객, 약속, 튜토리얼, 출시는 식별자로 부릅니다. 문서에서는 백틱 안의 정식 표기를 씁니다. 예: `ADR 0008`, `exp:deterministic-scheduler`, `crit:det.same-seed`.
- 유형과 표기는 [`ssot/item-types.json`](../ssot/item-types.json)이 정합니다(`ADR 0008`). 식별자는 이름표라서 날짜, 상태, 범주, 순서를 넣지 않고 필드에 둡니다.
- `refs check`는 가리킨 항목이 실재하는지 봅니다. 옛 이름과 ADR 경로는 `refs fix`가 고칩니다.
- **안내 문서와 초안 ADR에는 마일스톤 번호를 쓰지 않습니다.** 도구가 기능의 연결에서 마일스톤의 내용을 계산하므로, 마일스톤을 다시 나누면 산문의 번호가 틀리고 아무 검사도 그것을 알리지 않습니다. "골격", "추적 마일스톤"처럼 이름이나 목표로 부르고, 번호는 생성되는 [`ssot/roadmap.md`](../ssot/roadmap.md)에 맡깁니다. 버전은 우리 출시든 다른 라이브러리나 규격이든 `v1.0.0`처럼 `v`를 붙여 씁니다. 마일스톤 ID가 출시 버전과 같은 SemVer라서, `v` 없는 `1.0.0`은 검사가 마일스톤 번호로 읽고 커밋을 막습니다.
- **안내 문서의 저장소 경로는 실재하면 링크로 겁니다(`ADR 0016`).** `refs fix`가 링크를 겁니다.
- 용어는 [`ssot/glossary.json`](../ssot/glossary.json)이 정의합니다. 쓰지 않을 말은 `glossary check`가 잡습니다. 인용처럼 꼭 써야 하는 줄에는 `glossary-ignore` 표시를 답니다.

## 8. 규칙은 어디에 있고, 어떻게 믿나

| 종류 | 어디에 | 어떻게 지키나 |
|---|---|---|
| 기계가 검사하는 규칙 | 검사 코드가 소유하고 `rules`가 보여 준다 | doctor, hook, CI |
| 빌드 규칙(PMB, PMS) | `Directory.Build.props`, [`tools/StyleAnalyzers/`](../tools/StyleAnalyzers/) | 모든 빌드에서 오류 |
| 리뷰로만 지키는 규칙 | [`AGENTS.md`](../AGENTS.md)(줄마다 `(검사: 리뷰)`) | 리뷰 |
| ADR 없는 결정 | [`AGENTS.md`](../AGENTS.md)의 "결정"(줄마다 `(이유: …)`) | 리뷰, 이유 표시는 검사 |

- **규칙은 강제하는 곳이 소유합니다(`ADR 0009`).** ADR에는 이유만 남깁니다.
- **강제되는 규칙의 이유는 수락한 ADR입니다.** 초안을 이유로 대면 `refs check`가 막습니다.
- **검사한다고 적은 규칙은 먼저 실패하는 것을 보입니다(`ADR 0010`).** 규칙마다 어기는 사례와 지키는 사례를 도구 테스트([`tools/RepoTools.Tests`](../tools/RepoTools.Tests))에 둡니다.
- **리뷰 규칙은 기계 검사나 증거 검사로 옮깁니다.** 한 줄에 `(검사:` 뒤에 규칙 키와 `리뷰)`가 함께 있으면, 기계는 키의 부분을 보고, 리뷰는 판단이 필요한 나머지를 봅니다.

| 규칙 | 기계가 보는 것 | 리뷰가 보는 것 |
|---|---|---|
| [`reference/`](../reference/) 빌드 금지 | 빌드 정의가 [`reference/`](../reference/)를 넣는가(`reference check#no-build`) | 손으로 실행하지 않았는가 |
| permissive 코드 옮기기 | 원본 경로 줄의 커밋, THIRD-PARTY-NOTICES 항목(`refs check#permissive-evidence`) | 옮긴 범위, 저작권 표시 |
| copyleft 아이디어만 | 비교 기록이 있는가(`refs check#copyleft-evidence`) | 비교 내용 |
| ADR 초안 형식 | 배경, 결정, 기각한 안, 결과 절(`refs check#adr-sections`) | ADR로 쓸 결정인가 |
| 연구 문서는 고치지 않음 | 동결 판에서 바뀌었는가(`refs check#research-frozen`) | 다시 조사할 때인가 |
| 문턱값 | `hypothesis`에 `reviewWhen`이 있는가(`criteria lint#file`) | 지어낸 값인가 |
| 임시 파일 | 등록되지 않은 루트 항목(`layout check#root-registered`) | 하위 폴더의 임시 파일 |

판단만 남는 규칙(브랜치 이름, 식별자, ADR로 쓸 결정인가, 커밋 본문, 평가 정답 등)은 [`AGENTS.md`](../AGENTS.md)에 `(검사: 리뷰)`로 둡니다.

## 9. 참조 소스와 라이선스

다른 PBT 라이브러리의 소스를 공부용으로 [`reference/`](../reference/)에 둡니다. 폴더 이름이 라이선스 분류입니다.

| 분류 | 할 수 있는 것 |
|---|---|
| `reference/permissive/` (MIT, Apache-2.0, BSD) | 출처를 밝히고 옮겨 올 수 있다. 원본 경로와 커밋을 주석으로 달고, THIRD-PARTY-NOTICES에 더한다 |
| `reference/copyleft/` (MPL, EPL, GPL) | 아이디어만 쓴다. 먼저 자기 말로 설계 노트를 쓰고 거기서 구현한다. 코드를 쓰지 않은 에이전트가 원본과 비교한 기록을 코드 옆 `<이름>.similarity.md`에 남긴다(리뷰어, 비교한 원본 커밋) |
| `reference/no-license/` | 인용만 한다 |

- 고정 커밋과 분류는 [`ssot/references.json`](../ssot/references.json)이 소유합니다.
- `reference status`는 받은 소스가 고정 커밋과 맞는지 봅니다. `reference outdated`는 상류의 새 버전을 확인하고, 모두 최신이면 그 마일스톤에서 확인했다는 기록을 남깁니다.
- [`reference/`](../reference/)의 코드는 빌드하거나 실행하지 않습니다. 인터넷에서 내려받은 코드라 믿을 근거가 없습니다.

## 10. 결정하기

```mermaid
flowchart LR
    Q["질문"] --> D["ADR 초안<br/>ssot/adr/draft-&lt;slug&gt;.md<br/>배경 · 결정 · 기각한 안 · 결과"]
    D --> K{"머리말 scope의<br/>수락 사건"}
    K -->|"first-enforcement"| A1["처음 강제하는 커밋에서<br/>adr accept"]
    K -->|"evidence-close"| A2["증거 항목의 마일스톤을<br/>닫을 때 adr accept"]
    A1 --> F["동결: 수락 커밋부터<br/>본문은 정정 줄이나 새 ADR로만"]
    A2 --> F
```

- **ADR은 되돌리기 어려운 선택의 이유를, 그 선택을 다시 열려는 사람에게 남깁니다.** 판정은 ADR의 존재, 상태, 관계, 범주에만 기대고 본문 문장에는 기대지 않습니다.
- **ADR감인지 먼저 봅니다.** 되돌리기 어렵고, 맥락 없이 보면 놀랍고, 실제로 다른 안과 맞바꾼 결정만 ADR로 씁니다. 하나라도 빠지면 이유는 커밋 본문에 둡니다.
- **범주는 머리말의 `scope`로 선언합니다.** 범주의 목록과 뜻은 [`ssot/item-types.json`](../ssot/item-types.json)의 `adr.scopes`에 있습니다. [`docs/decisions.md`](../docs/decisions.md)가 그 등록부에서 범주별, 상태별 건수를 만듭니다.
- **수락은 결정이 현실에서 처음 확인되는 사건입니다.** 범주마다 `accept`에 도구가 판정하는 사건 하나를 적습니다. `first-enforcement`는 그 결정을 처음 강제하는 커밋에서 수락합니다. `evidence-close`의 초안은 증거 항목을 꼭 하나 갖고, 그 항목의 마일스톤을 닫을 때 수락합니다. 증거 항목은 기능과 함께 설계하는 결정이면 설계 묶음([`ssot/roadmap.json`](../ssot/roadmap.json)의 `designs`)이고, 그렇지 않으면 머리말 `evidence`가 가리키는 기준(`crit:<id>`)이나 기능(`feature:<id>`)입니다. 검사를 통과하려고 관계없는 묶음에 넣지 않습니다. 새 범주는 등록부 한 항목으로 더하고, 새 사건이 필요할 때만 도구를 고칩니다.
- **초안마다 끝나는 사건이 있습니다.** 열린 설계 묶음, 증거 항목의 마일스톤이 온 초안, `first-enforcement` 범주의 남은 초안은 `release check`가 남은 일로 보입니다. 그래서 초안이 기한 없이 남지 않습니다.
- **동결 시점은 git에서 계산합니다.** 수락한 ADR은 수락 커밋부터 본문을 바꾸지 않습니다. 첫 원격 push 전에 수락한 ADR은 그 push부터입니다. 손으로 적는 필드가 없으므로, 필드를 빠뜨려 동결이 꺼지는 일도 없습니다. 범주를 들이기 전에 동결된 ADR에는 머리말의 `scope` 줄 하나만 한 번 더할 수 있습니다.
- **옛 ADR의 표시 구역은 계산합니다.** `refs render`가 세 가지를 붙입니다. 수락한 ADR이 대체하거나 보완했는지, 초안이 바꾸려 하는지(수락 전), 본문의 마일스톤 번호가 수락 당시의 계획인지입니다.
- ADR의 머리말에는 범주(`scope`), 묶음 밖 초안의 증거 항목(`evidence`), 옛 ADR과의 관계(`supersedes`, `amends`)만 적습니다. 목록은 [`docs/decisions.md`](../docs/decisions.md)가 생성합니다.

## 11. 마일스톤 계획하기

마일스톤은 미션의 증거를 늘리는, 출시할 수 있는 수직 증분입니다. 출시 기준을 통과하면 닫습니다. 기한은 없습니다. 어느 기능이 어느 마일스톤에 드는지는 기능의 연결에서 계산합니다(`ADR 0017`).

```mermaid
flowchart LR
    F["기능"] -- serves --> G["미션 · 약속 · 동등성"]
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
| R3 설계는 함께 | 묶음의 결정은 첫 마일스톤에 수락한다. 묶음에는 기능과 함께 설계하는 결정만 넣는다 |
| R4 위험 먼저 | 현재 마일스톤이 기능에 이르기 전에 실험이 결론 난다 |
| R5 증거로 닫는다 | 기능은 목표에 기여하고, 마일스톤은 튜토리얼로 닫는다 |
| R6 크기 예산 | 마일스톤 하나가 새로 여는 설계 묶음 수에 상한이 있다(가설). 그 마일스톤에서 수락할 결정 수는 기준선을 다시 잴 때 쓰려고 기록만 한다 |
| R7 첫 마일스톤은 골격 | 첫 마일스톤은 미션과 세 약속을 얇게 관통한다 |

- **튜토리얼을 먼저 씁니다.** 구현 전에 그 마일스톤의 튜토리얼 초안을 쓰고, 그 코드로 API를 검토합니다.
- **정식 출시 전에는 API가 바뀔 수 있습니다.** `v1.0.0`부터 SemVer로 지킵니다.

## 12. 기준을 정하고 판정하기

- **기준은 측정 전에 정합니다(`ADR 0006`).**
  - 비교할 기준선이 있으면 상대 규칙을 씁니다.
  - 근거 없는 절댓값은 `hypothesis`로 표시하고 재검토 조건(`reviewWhen`)을 붙입니다.
  - 문턱, 상태, 기준선을 바꾸면 이유를 `history`에 더합니다.
  - 기준의 정의가 바뀌면 정의 버전을 올립니다. 기준은 지우지 않고 `retired`로 둡니다. `criteria lint`가 직전 커밋과 비교해 검사합니다.
- **측정 결과는 `results/<마일스톤>.json`에 추가만 합니다.** 기준마다 마지막 기록이 현재 판정입니다. 출시 때는 모든 지표를 `releases/<버전>.json`에 스냅숏으로 남깁니다.
- **측정 결과는 측정 장비가 한 줄로 출력하고, 메인테이너가 지시한 커밋에서 사람이나 에이전트가 덧붙입니다.** 커밋 본문에 측정한 커밋을 적습니다. CI는 저장소 파일에 쓰지 않으므로 결과를 커밋하지 않습니다. 같은 일이 자주 반복되면 그때 기록 명령을 측정 장비 예외로 만듭니다.
- **결정적인 지표는 태그에서 다시 계산해 검증합니다.** LLM 실행, 사람 관찰, 성능 수치는 다시 잴 수 없으므로 기록을 원천으로 씁니다.
- **비교는 같은 조건끼리만 합니다.** 같은 조건이란 정의 버전, 측정 장비, 기준선, LLM 모델과 effort, 파일 형식 버전이 모두 같다는 뜻입니다.

## 13. 가설은 실험으로 반증한다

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
- **에이전트 평가는 공개 학습 자료와 분리합니다.** [`examples/order-service/`](../examples/order-service/README.md)에는 평가 정답을 두지 않습니다. 평가용 버그는 실행할 때 commit–reveal seed로 만듭니다.

**LLM을 부르는 실험**은 공용 실행 장치 [`tools/LlmRun`](../tools/LlmRun)으로만 claude를 실행합니다. 이 장치는 실험이 아니므로 실험을 보존해도 사라지지 않습니다.

```mermaid
flowchart LR
    E["실험 하니스<br/>experiment.json: llm true<br/>subjects.json: 평가 대상 모델"] -->|"ProjectReference"| L["tools/LlmRun<br/>Live.Claude()"]
    L --> C1{"claude auth status가<br/>구독 로그인인가"}
    C1 -->|"아니오"| X["실행하지 않음"]
    C1 -->|"예"| C2["API 키 변수를 지운 환경에서<br/>claude -p 실행"]
```

- 메인테이너가 승인한 뒤에만 실행합니다. API 키로는 돌지 않으므로, API 키 인증만 받는 실행 방식은 이 장치로 쓸 수 없습니다.
- `experiments check`는 claude를 부르는 코드가 있는 실험이 `llm: true`인지, 평가 대상 파일이 있는지, 공용 장치를 참조하는지 봅니다.
- `dotnet tasks.cs -- llm check`는 이 머신이 구독 로그인인지, `llm outdated`는 평가 대상보다 새 모델이 나왔는지 봅니다.

## 14. 조사는 스냅숏으로 남긴다

- **연구 문서는 그날의 기록이고, 처음 커밋한 판부터 동결됩니다.** 위치는 [`docs/research/`](../docs/research/)나 `src/<컴포넌트>/docs/research/`입니다. 머리에 `> 스냅숏(날짜, 커밋 기준)` 줄을 두고, 커밋이 실재하는지 검사합니다.
- **낡은 연구 문서는 고치지 않고, 다시 조사해 새 문서를 씁니다.** 고치면 `refs check`가 막습니다. 틀린 사실은 `> 정정(` 줄로만 바로잡습니다. 라이브러리 노트는 첫 줄에 라이선스 분류를 적습니다.

## 15. 마일스톤 닫기

`release check`가 지금 마일스톤([`ssot/roadmap.json`](../ssot/roadmap.json)의 `current`)에 남은 일을 계산해 보여 주고, 목록이 비면 0을 냅니다. 닫는 절차를 외울 필요가 없습니다.

```mermaid
flowchart TB
    RC["dotnet tasks.cs -- release check"] --> C1["출시 기준<br/>results/의 기록이 문턱을 넘는가"]
    RC --> C2["설계 묶음과 증거 항목<br/>묶음의 ADR과, 증거 항목이 이 마일스톤까지인 ADR이 모두 수락됐나"]
    RC --> C3["비교 버전 재확인<br/>reference outdated가 이 마일스톤에서 기록했나"]
    RC --> C4["LLM 평가 대상 재확인<br/>llm outdated가 실험마다 기록했나"]
    RC --> C6["남은 브랜치와 초안<br/>main 밖의 원격 브랜치, 처음 강제할 때 수락하는 초안"]
    RC --> C7["GitHub 설정<br/>github check가 이 마일스톤에서 기록했나"]
    RC --> C5["태그 v&lt;버전&gt;<br/>다른 항목이 모두 통과한 main의 커밋에"]
    C1 & C2 & C3 & C4 & C6 & C7 & C5 --> V{"모두 통과"}
    V -->|"예: 0"| N["current를 다음 마일스톤으로"]
    V -->|"아니오: 1 또는 2"| W["남은 일을 처리"]
```

- 비교 버전이 낡았으면 [`ssot/feature-matrix.json`](../ssot/feature-matrix.json)을 갱신하고 `matrix render`를 돌린 뒤 `reference outdated`를 다시 돌립니다. 새 모델이 나왔으면 평가 대상을 더해 다시 잽니다.
- 마일스톤 하나가 출시 하나입니다. 마일스톤 ID는 SemVer `<major>.<minor>.<patch>`이고, 출시 태그는 `v<마일스톤>`, NuGet 버전도 같은 번호입니다. `release check`, `release.yml`, MinVer가 같은 번호를 씁니다. 패치도 출시 하나라서 마일스톤 하나입니다. 출시 뒤 패치가 필요해지면 그 패치 버전을 ID로 하는 마일스톤(`0.1.1`)을 그때 로드맵에 더하고, 태그 `v0.1.1`로 닫습니다.
- 출시 태그와 `current` 이동은 메인테이너가 따로 지시할 때만 합니다([`AGENTS.md`](../AGENTS.md)). 태그가 가리키는 커밋에서 `release check`가 남은 일 0이었는지는 도구가 보지 않으므로 리뷰가 봅니다.
- **릴리스 노트는 닫는 PR에서 씁니다.** `releases/<버전>.md`(영문, 기본)와 `releases/<버전>.ko.md`(한국어)를 함께 더합니다. 각 파일의 첫 줄은 상대 언어 파일을 태그 고정 링크(`https://github.com/hhko/Proofmark/blob/v<버전>/releases/<파일>`)로 가리킵니다. 영문 파일은 GitHub 릴리스 본문과 NuGet의 릴리스 노트에 그대로 들어가는데, nuget.org는 Markdown을 그리지 않으므로 제목, 목록, 절대 URL만 쓰고 표, 이미지, 상대 링크는 쓰지 않습니다.
- **[`src/`](../src/)의 프로젝트는 기본으로 패키지를 만들지 않습니다.** 내는 프로젝트만 `IsPackable=true`를 적고, 릴리스 워크플로의 `EXPECTED_PACKAGES`에 이름을 더합니다. 워크플로는 만든 패키지 목록이 그 목록과 정확히 같지 않으면 게시 전에 멈춥니다. 측정 장비와 실험 프로젝트는 아무것도 적지 않으면 됩니다.
- **태그를 push하면 [`release.yml`](../.github/workflows/release.yml)이 냅니다.** 태그가 main에 있는지, 그 마일스톤의 `release check`가 0인지, 노트 두 파일과 링크와 형식, 패키지 버전(MinVer가 태그에서 계산)을 확인한 뒤, environment `release`에서 메인테이너가 승인하면 GitHub 릴리스 초안을 만들고 NuGet에 신뢰 게시로 올린 뒤 릴리스를 공개합니다. nuget.org에 올린 버전은 지울 수 없으므로 승인 단계가 마지막 확인입니다(`ADR 0021`).
- 출시 태그는 병합한 뒤 main에서 겁니다. 브랜치에서 건 태그가 main의 역사에 없으면 남은 일로 나옵니다. 출시는 main의 태그라는 정의를 검사가 지킵니다.
- 각 항목의 근거는 도구가 남긴 기록과 git 태그입니다. 손으로 적는 날짜에 기대지 않으므로, 누가 돌려도 같은 남은 일이 나옵니다. 원격 브랜치는 마지막 `git fetch` 기준이므로 닫기 전에 `git fetch --prune`을 돌립니다.
- **마일스톤마다 회고 기록을 남깁니다.** [`docs/retrospectives/`](retrospectives/walking-skeleton.md)에 마일스톤 이름의 slug로 파일 하나를 둡니다. 이슈 목록을 승인할 때 시작할 때의 계획을 적고, 진행 중에는 계획과 달라진 일(이슈를 더하거나 나누거나 다시 엶, 막힘, 범위 변경, holdout 추가, 동결 예외)을 그 일을 담은 PR에서 한 줄씩 덧붙입니다. 기억에 기대면 닫을 때 남는 것은 마지막 며칠뿐입니다.
- **닫을 때 회고합니다.** 회고는 닫기 의무이고, 태그 다음, `current`를 옮기기 전에 합니다. 기간, 도중에 더한 이슈, 이슈마다 걸린 시간, 다시 연 이슈, holdout 증가, 동결 예외를 git과 GitHub에서 계산하고 계획과 비교합니다. 다음 마일스톤에서 바꿀 운영 규칙은 메인테이너와 정해 규칙 문장이나 holdout으로 옮깁니다. `release check`는 아직 이 의무를 세지 않습니다(holdout 36번).

## 16. 아직 남은 약점

이 체계가 아직 보장하지 못하는 것입니다. 고칠 때까지 리뷰가 메웁니다.

- **리뷰로만 지키는 규칙이 남아 있습니다.** [`AGENTS.md`](../AGENTS.md)의 `(검사: 리뷰)` 줄입니다. 우리는 이 규칙을 하나씩 기계 검사, 증거 검사, 원칙 가운데 하나로 옮깁니다.
- **리뷰어가 하나로 겹칠 수 있습니다.** 지금은 기여자 한 명과 코딩 에이전트가 일합니다. 그래서 "별도 에이전트"의 비교와 리뷰에는 누가 했는지 기록을 남깁니다.
- **GitHub 설정은 마일스톤마다 한 번 확인합니다.** `github check`는 마일스톤마다 한 번 돌면 그 마일스톤의 기록(`checkedFor`)을 남기므로, 그 사이에 누가 설정을 끄면 다음 닫기까지 모릅니다. 설정을 바꾸는 일 자체는 GitHub 감사 기록에 남습니다.
- **필수 리뷰는 걸 수 없습니다.** 메인테이너는 자기 PR을 승인할 수 없습니다. 같은 에이전트가 쓰고 검토하는 문제는 별도 에이전트의 기록(copyleft 유사성 기록 등)으로 막습니다. CI에서 LLM 리뷰를 돌리는 것은 결정성 원칙과 구독 전용 규칙에 맞지 않아 두지 않습니다.
