# GitHub 운영 조사: 마일스톤, Projects, 이슈, 마일스톤 운영 방법

> 스냅숏(2026-12-14, 커밋 d8a5332 기준). 조사 당시의 기록이며 규칙의 원천이 아닙니다. 낡아도 고치지 않고, 다시 조사하면 이 문서를 새로 씁니다. 현재 규칙은 `AGENTS.md`와 `ssot/`에 있습니다.

## 질문

저장소의 계획 원본(마일스톤, 기능, 출시 기준, 설계 묶음)을 GitHub의 마일스톤, Projects, 이슈와 함께 운영하려면 GitHub이 무엇을 할 수 있고 무엇을 못 하는가. 기한 없이 범위로 닫는 마일스톤은 개발 방법론에서 어떤 위험이 있고, 비슷한 오픈 소스는 마일스톤과 이슈를 어떻게 쓰는가.

## 방법

- 코드를 쓰지 않는 에이전트 셋이 나눠 조사했다. 출처는 GitHub 문서(docs.github.com), GitHub 변경 기록(github.blog/changelog), REST와 GraphQL 참조, 방법론 저자의 원문, 비교 저장소의 공개 파일과 공개 API다.
- 사실마다 출처 URL을 달았다. GitHub 문서 페이지에는 날짜가 없다. 날짜는 변경 기록의 날짜다.
- 우리 저장소의 GitHub 상태는 `gh`로 읽기만 했다.

## 우리 저장소의 GitHub 상태

- 마일스톤 0개, 이슈 0개, 라벨은 GitHub 기본 10개, Projects 기능은 켜져 있고 Discussions는 꺼져 있다.
- 메인테이너 머신의 `gh` 토큰 권한은 `gist`, `read:org`, `repo`, `workflow`다. `project` 권한이 없어 Projects를 읽지 못한다.

## 마일스톤

- 필드는 `title`(필수), `state`(`open`, `closed`), `description`, `due_on`(없어도 됨). 응답에 `open_issues`, `closed_issues`가 있다. 만들기는 `POST /repos/{o}/{r}/milestones`, 고치고 닫기는 `PATCH .../milestones/{number}`. https://docs.github.com/en/rest/issues/milestones
- 마일스톤은 이슈와 PR을 함께 묶고, 페이지에 완료 비율과 열린·닫힌 수를 보인다. 비율 공식은 문서에 없다. 공개 저장소의 수치로 보면 닫힌 항목 수를 전체 항목 수로 나눈 값이다(추론). https://docs.github.com/en/issues/using-labels-and-milestones-to-track-work/about-milestones
- 항목 하나에 마일스톤은 하나다. `milestone` 인자가 숫자 하나나 `null`만 받는다(추론).
- PR의 마일스톤은 `PATCH /repos/{o}/{r}/issues/{n}`으로 단다. REST는 PR을 이슈로 다룬다. 쓰기 권한이 없으면 오류 없이 무시된다. https://docs.github.com/en/rest/issues/issues
- 필요한 권한은 Issues 쓰기나 Pull requests 쓰기다. Actions의 `GITHUB_TOKEN`에 `issues: write`를 주면 된다(권한 이름이 같다는 데서 추론). https://docs.github.com/en/rest/authentication/permissions-required-for-fine-grained-personal-access-tokens

## Projects

- 소유자는 사용자나 조직이다. 항목은 이슈, PR, 초안 이슈. 필드는 내장과 사용자 정의를 합쳐 50개까지, 사용자 정의 형식은 text, number, date, single select, iteration(그리고 2026-08-07부터 multi-select). https://docs.github.com/en/issues/planning-and-tracking-with-projects/learning-about-projects/about-projects
- 내장 필드에 Milestone, Labels, Linked pull requests, Repository, Parent issue, Sub-issues progress가 있다. https://docs.github.com/en/rest/projects/fields
- 항목은 50,000개까지다. 이 한도는 2025-02-26에 public preview로 발표됐고 GA 발표는 찾지 못했다. https://github.blog/changelog/2025-02-26-increased-items-in-github-projects-now-in-public-preview/
- 같은 소유자의 저장소에만 Project를 연결할 수 있다. https://docs.github.com/en/issues/planning-and-tracking-with-projects/managing-your-project/adding-your-project-to-a-repository
- 보기는 table, board, roadmap. roadmap의 날짜는 date나 iteration 필드에서만 오고, 마일스톤은 세로 표시선으로만 나온다. https://docs.github.com/en/issues/planning-and-tracking-with-projects/customizing-views-in-your-project/customizing-the-roadmap-layout
- 내장 자동화: 항목이 닫히거나 PR이 병합되면 Status를 Done으로(기본 켜짐), 자동 보관, 자동 추가. 자동 추가는 저장소 하나에 하나씩이고 필터는 `is`, `label`, `reason`, `assignee`, `no`뿐이라 마일스톤으로 거를 수 없다. 켠 뒤에 생기거나 바뀐 항목만 더한다. 자동 추가 수는 Free 1, Pro와 Team 5, Enterprise 20. https://docs.github.com/en/issues/planning-and-tracking-with-projects/automating-your-project/adding-items-automatically
- 자동화 권한: Actions의 `GITHUB_TOKEN`은 저장소 범위라 Project에 접근하지 못한다. 사용자 소유 Project는 classic PAT(`project`, `repo`)를 쓰라고 안내한다. https://docs.github.com/en/issues/planning-and-tracking-with-projects/automating-your-project/automating-projects-using-actions
- fine-grained PAT는 사용자 소유 Project에 접근하지 못한다. GitHub은 이 공백을 메우겠다고만 하고 날짜는 없다. https://docs.github.com/en/authentication/keeping-your-account-and-data-secure/managing-your-personal-access-tokens
- 관리 API는 GraphQL이 중심이다(`read:project`, `project` 범위). 필드 값을 바꾸는 `updateProjectV2ItemFieldValue`는 마일스톤, 라벨, 담당자를 바꾸지 못하고 그것은 이슈나 PR 쪽에서 바꾼다. https://docs.github.com/en/graphql/reference/projects
- `gh project`에 `create`, `link`, `field-create`, `item-add`, `item-edit`, `item-list` 등이 있고, 최소 권한은 `project`다. https://cli.github.com/manual/gh_project

## 이슈

- 이슈 폼(`.github/ISSUE_TEMPLATE/*.yml`)은 아직 public preview다. 필드는 `markdown`, `input`, `textarea`, `dropdown`, `checkboxes`, `upload`. `required`는 공개 저장소에서만 강제된다. 폼에 마일스톤 키는 없다. `labels`는 이미 있는 라벨만 붙고, `projects`는 여는 사람이 그 Project에 쓰기 권한이 있어야 한다. https://docs.github.com/en/communities/using-templates-to-encourage-useful-issues-and-pull-requests/syntax-for-issue-forms
- `config.yml`의 `blank_issues_enabled: false`는 빈 이슈를 읽기 권한 사용자에게서 숨긴다. `contact_links`로 다른 곳에 안내한다. 기본 브랜치에 있어야 효과가 있다. https://docs.github.com/en/communities/using-templates-to-encourage-useful-issues-and-pull-requests/configuring-issue-templates-for-your-repository
- 라벨을 코드로 관리하는 기능은 없다. REST(`POST /repos/{o}/{r}/labels`)로 맞춰야 한다. 라벨 만들기는 쓰기 권한이 있어야 한다. https://docs.github.com/en/rest/issues/labels
- 비공개 취약점 신고는 공개 저장소의 소유자가 켠다. API는 `GET`, `PUT`, `DELETE /repos/{o}/{r}/private-vulnerability-reporting`. 신고 알림은 저장소를 모든 활동이나 보안 알림으로 지켜볼 때만 온다. https://docs.github.com/en/code-security/security-advisories/working-with-repository-security-advisories/configuring-private-vulnerability-reporting-for-a-repository
- SECURITY.md, SUPPORT.md, CONTRIBUTING.md는 `.github/`, 루트, `docs/` 순서로 찾는다. https://docs.github.com/en/communities/setting-up-your-project-for-healthy-contributions/creating-a-default-community-health-file
- GitHub은 Discussions를 탐색과 의견 수렴에, 이슈를 범위가 정해진 버그와 계획된 개선에 쓰라고 권한다. https://docs.github.com/en/discussions/guides/best-practices-for-community-conversations-on-github
- 개인 저장소의 권한은 소유자와 협업자 둘뿐이다. triage와 moderate 역할은 조직 전용이다. https://docs.github.com/en/account-and-profile/reference/permission-levels-for-a-personal-account-repository
- 이슈를 닫는 이유(`state_reason`)는 `completed`, `not_planned`, `duplicate`. 고정 이슈는 셋까지. https://docs.github.com/en/rest/issues/issues
- 2026-06-29부터 이슈를 협업자만 열게 제한할 수 있다. 이 설정(`issueCreationPolicy`)과 Discussions 켜기는 GraphQL로만 쓸 수 있다. REST의 저장소 `PATCH`에는 `has_issues`, `has_projects`, `has_wiki`가 있다. https://github.blog/changelog/2026-06-29-restrict-issue-creation-to-collaborators-only/
- 이슈 유형과 이슈 필드는 2026-11-11에 개인 계정에도 GA가 됐다(각 25개까지). https://github.blog/changelog/2026-11-11-issue-types-and-fields-are-available-for-personal-accounts/
- 하위 이슈는 부모 하나에 100개, 8단계까지. https://docs.github.com/en/issues/tracking-your-work-with-issues/using-issues/adding-sub-issues
- 의존 관계(blocked by)는 2025-08-21에 GA. https://github.blog/changelog/2025-08-21-dependencies-on-issues/
- 이슈 상태와 저장소 보드는 2026-11-23에 public preview. https://github.blog/changelog/2026-11-23-issue-statuses-and-repository-boards-are-in-public-preview
- closing keyword(close, fix, resolve)는 PR이 기본 브랜치를 향할 때만 이슈를 잇는다. PR 하나에 이슈 10개, 이슈 하나에 PR 10개까지 손으로 잇는다. https://docs.github.com/en/issues/tracking-your-work-with-issues/using-issues/linking-a-pull-request-to-an-issue
- `issues` 이벤트의 워크플로는 기본 브랜치의 파일로 돈다. 이슈 제목과 본문은 믿을 수 없는 입력이라 환경 변수로 넘긴다. https://docs.github.com/en/actions/concepts/security/script-injections

## 저장소 파일과 GitHub을 맞추는 방법

마일스톤, 라벨, Project를 저장소 파일로 선언하는 GitHub 기능은 없다. 문서가 보여 주는 길은 Actions 워크플로에서 API를 부르는 것뿐이다. 마일스톤과 PR의 마일스톤은 `GITHUB_TOKEN`으로 맞출 수 있고, Project의 필드와 항목은 classic PAT를 비밀 값으로 둬야 한다(앞 절에서 추론).

## 마일스톤 운영 방법

| 방법 | 고정하는 것 | 끝의 판정 | 진척을 보이는 법 |
|---|---|---|---|
| Scrum | 시간(한 달 이하 스프린트), 스프린트 목표 | Definition of Done을 만족한 쓸 수 있는 증분 | 제품 목표 대비 점검, 번다운은 보조 |
| Kanban | 없음(시간 상자 없음), 진행 중 작업 한도 | 팀이 정한 작업 흐름의 끝 | 진행 중 작업, 처리량, 작업 나이, 사이클 타임 |
| Shape Up | 시간(6주 주기와 2주 휴지기), 범위는 깎음 | 주기 안에 배포 | 언덕 차트(모르는 것 대 실행) |
| 걸어 다니는 골격, 예광탄 | 범위(끝까지 얇게 연결) | 끝에서 끝까지 동작 | 정의 없음 |
| 출시 열차 | 시간(Rust는 6주) | 열차에 탄 것만 출시 | 채널(nightly, beta, stable) |

- Scrum: https://scrumguides.org/scrum-guide.html
- Kanban: https://kanbanguides.org/english/
- Shape Up: https://basecamp.com/shapeup/1.2-chapter-03, https://basecamp.com/shapeup/2.2-chapter-08, https://basecamp.com/shapeup/3.4-chapter-13
- 예광탄: https://www.artima.com/articles/tracer-bullets-and-prototypes
- Rust 출시 열차: https://doc.rust-lang.org/book/appendix-07-nightly-rust.html

**범위를 고정하고 기한이 없는 마일스톤의 위험과 대책**

- 범위가 자란다. Shape Up은 범위를 깎고, 있으면 좋은 것을 먼저 버릴 후보로 표시한다. https://basecamp.com/shapeup/3.5-chapter-14
- 닫히지 않는다. Shape Up은 시간 예산(appetite)과 자동 연장 없음(circuit breaker)으로 막는다. https://basecamp.com/shapeup/2.2-chapter-08
- 일이 주어진 시간만큼 늘어난다. Critical Chain은 개별 작업에 기한을 두지 않고 프로젝트 전체 완충만 둔다. https://en.wikipedia.org/wiki/Critical_chain_project_management
- Kanban은 작업 나이와 서비스 수준 기대치로 멈춘 일을 기한 없이 드러낸다. https://kanbanguides.org/english/
- ASP.NET Core는 후보를 순위대로 세우고 컷 라인을 긋고, 용량의 절반 정도만 계획한다. https://github.com/dotnet/aspnetcore/blob/main/docs/ReleasePlanning.md
- SemVer는 0.y.z에서는 무엇이든 바뀔 수 있고 1.0.0이 공개 API를 정한다고 본다. https://semver.org/

**비교 저장소의 마일스톤과 이슈(2026-12-14 공개 API)**

| 저장소 | 마일스톤의 뜻 | 기한 | 마일스톤을 다는 것 | 이슈 운영 |
|---|---|---|---|---|
| dotnet/runtime | 버전과 Future | 주 버전에 있음 | 이슈와 PR | 95% 확신할 때만 특정 마일스톤 |
| dotnet/roslyn | VS 버전, Next, Backlog | 있음 | 주로 PR(봇이 병합한 PR에 Next) | |
| dotnet/aspnetcore | 버전과 미리 보기, Planning, Backlog | 없음 | 주로 PR(봇) | 연간 계획, 컷 라인, Project 보드 |
| microsoft/TypeScript | 출시 단계(Beta, RC) | 없음 | 주로 이슈 | 출시마다 Iteration Plan 이슈 |
| HypothesisWorks/hypothesis | 쓰지 않음(2018 이후 없음) | | | PR마다 출시. 폼 없음, 기능은 먼저 논의 |
| xunit/xunit | 2017 이후 없음 | | | Discussions 켬, 재현 없는 버그는 닫음 |
| AnthonyLloyd/CsCheck | 없음 | | | 폼, CONTRIBUTING, SECURITY 없음 |
| fscheck/FsCheck | 없음 | | | `.github/` 폴더 없음 |

- dotnet/runtime: https://github.com/dotnet/runtime/blob/main/docs/project/issue-guide.md
- TypeScript: https://github.com/microsoft/TypeScript/wiki/TypeScript's-Release-Process
- Hypothesis: https://github.com/HypothesisWorks/hypothesis/blob/master/CONTRIBUTING.rst
- xunit: https://github.com/xunit/xunit/blob/main/.github/ISSUE_TEMPLATE.md
- fast-check: https://github.com/dubzzz/fast-check/blob/main/CONTRIBUTING.md

큰 .NET 팀은 버전 마일스톤을 쓰고 봇이 병합한 PR에 마일스톤을 단다. 혼자나 소수가 운영하는 PBT 라이브러리는 마일스톤을 사실상 쓰지 않고, 네 곳 모두 이슈 폼과 SECURITY.md가 없다.

**에이전트와 일하는 구조**

- GitHub은 코딩 에이전트에게 이슈를 프롬프트로 주라고 한다. 문제, 수용 기준, 관련 파일을 적고, 경계가 분명한 작업부터 맡긴다. https://docs.github.com/en/copilot/tutorials/coding-agent/get-the-best-results
- Claude Code 문서는 에이전트가 돌릴 수 있는 검사를 주라고 한다. 검사가 없으면 "끝난 것처럼 보이는 것"만 남는다. https://code.claude.com/docs/en/best-practices

**GitHub이 보이는 진척**

- 마일스톤 페이지는 완료 비율과 열린·닫힌 수를 보인다.
- Projects Insights의 번업 차트는 열린 것, 완료(완료로 닫힌 이슈와 병합한 PR), 계획 안 함을 센다. 보관하거나 지운 항목은 세지 않는다. https://docs.github.com/en/issues/planning-and-tracking-with-projects/viewing-insights-from-your-project/about-insights-for-projects
- 언덕 차트, 사이클 타임, 작업 나이, 가중치는 없다.

## 확인하지 못한 것

- 마일스톤 완료 비율의 공식, `open_issues`가 PR을 세는지.
- 사용자 범위 Projects REST가 fine-grained PAT나 GitHub App 토큰을 받는지, GitHub App이 사용자 소유 Project에 쓸 수 있는지.
- 이슈로 시작한 워크플로가 이슈를 연 사람과 관계없이 쓰기 토큰을 받는지(문서에 명시 없음, 추론).
- 비공개 취약점 신고가 사용자 소유 저장소에서 되는지(우리 저장소에 `GET`으로 확인 가능).
- 항목 50,000개 한도와 하위 이슈가 GA가 됐는지.
- Cockburn의 걸어 다니는 골격 원문 정의, SAFe 수치(2차 출처만 봄), Parkinson의 1955년 원문(가져오지 못함).
