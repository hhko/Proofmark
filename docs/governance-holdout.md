# 운영 문제 목록 (보류 집합)

`ADR 0010` 뒤에 main에 들어간 운영 문제를 한 줄씩 덧붙이는 목록입니다. 도구는 이 파일을 만들거나 읽지 않습니다. 0.1.0을 닫을 때까지 거버넌스는 동결되어 있으므로(`AGENTS.md`), 문제를 찾으면 여기 적기만 하고 고치는 작업은 열지 않습니다. 제품 커밋을 막는 검사 버그는 예외입니다.

`crit:repo.longevity-review`가 이 목록을 판정합니다. 기준선을 만든 사람과 다른, 코드를 쓰지 않는 독립 에이전트가 각 줄을 봅니다. 이미 규칙 키가 있던 종류인지, 그런데도 doctor를 통과했는지, 결말이 있는지입니다.

0.1.0을 닫은 뒤 거버넌스를 다시 열 때는 Proofmark가 제품에 거는 세 약속을 운영 체계에도 적용합니다. 도구는 그때 만듭니다.

- **같은 입력, 같은 판정:** 줄마다 커밋 해시를 남겨, 어느 판정자가 보아도 같은 결론에 이르게 합니다.
- **증거 없는 통과 없음:** 줄마다 결말이 있습니다. 결말 없는 줄은 남은 일입니다.
- **먼저 실패한 것만 증거:** 새 규칙은 이 목록의 줄이나 ADR을 근거로 가리킬 때만 더합니다. 마지막에는 Proofmark 자신으로 저장소 도구를 검증합니다(`ssot/roadmap.json`의 `later`).

- **추가만 합니다.** 이미 있는 줄은 고치지 않습니다. 틀린 줄은 아래에 정정 줄을 더합니다.
- **결말**은 넷 가운데 하나입니다. 그 문제를 막는 검사의 규칙 키, `구조`(그 문제가 더는 생길 수 없게 바꿈), `리뷰`, `열림`(0.1.0 뒤에 판단)입니다.

| # | 발견한 날 | 무엇이 main에 들어갔나 | 고친 커밋 | 결말 |
|---|---|---|---|---|
| 1 | 2026-12-10 | 첫 원격 push 뒤 동결 시점을 아무도 적지 않아 ADR 동결 검사가 꺼져 있었다 | 4c2ef93 | `refs check#adr-frozen` |
| 2 | 2026-12-10 | pre-commit이 스테이징한 내용이 아니라 작업 트리를 검사했다 | 4c2ef93 | 구조: pre-commit이 인덱스를 임시 작업 트리로 꺼내 검사 |
| 3 | 2026-12-10 | CI가 main에 push한 뒤에만 돌아 아무것도 막지 못했다 | 4c2ef93 | `hooks pre-push#main` |
| 4 | 2026-12-10 | 수락한 ADR과 안내 문서가 마일스톤 번호를 적어, 마일스톤을 다시 나누자 틀렸다 | eb0d780, 4c2ef93 | `refs check#milestone-prose` |
| 5 | 2026-12-10 | 원본 지도(`ssot/README.md`)가 손으로 쓴 표라 비교표 원본이 빠져 있었다 | 4c2ef93 | `layout check#ssot-entry` |
| 6 | 2026-12-10 | 구독 전용 LLM 실행 규칙이 실험 코드 안에만 있어 실험을 보관하면서 함께 사라졌다 | 4c2ef93 | `experiments check#llm-harness` |
| 7 | 2026-12-10 | 마일스톤 닫기 절차가 문장이었고, `release check`가 옵션 없이 마지막 마일스톤을 판정했다 | 4c2ef93 | `release check#close` |
| 8 | 2026-12-10 | 공용 LLM 실행 프로젝트(`tools/LlmRun/LlmRun.csproj`)가 XML 주석의 `--` 때문에 열리지 않았는데, 아무 관문도 빌드하지 않아 green이었다 | 2462e29 | `layout check#projects-built` |
| 9 | 2026-12-10 | 용어 검사가 수락한 ADR을 빼는 기준을 경로 패턴(`0*.md`)으로 흉내 냈다 | 2462e29 | 리뷰 |
| 10 | 2026-12-10 | PR #2가 `ADR 0010`의 거버넌스 상한을 예외 선언 없이 넘었다(규칙 키 6개). 앞서 `ADR 0012`, `ADR 0013`, `ADR 0019`도 스스로 예외를 선언하고 넘었다 | 이 목록을 만든 커밋 | 리뷰(`AGENTS.md`의 동결 줄) |
| 11 | 2026-12-10 | `matrix check`가 기능의 `scope`만 보고, 비교표의 동등성 규칙(둘 이상이 충실하면 1.0에)이 요구하는 깊이를 보지 않는다. 러너(F11)가 ◐에 머물러도 통과한다 | 없음 | 열림 |
| 12 | 2026-12-11 | `hooks check`가 새 브랜치의 첫 커밋 전에 그 브랜치를 "이미 origin/main에 있으니 지우라"고 안내한다. 아직 커밋이 없는 브랜치와 병합이 끝난 브랜치를 구분하지 않는다(경고라 커밋을 막지는 않음) | 없음 | 열림 |
| 13 | 2026-12-11 | PR 제목과 본문이 병합 커밋이 되어 main의 기록에 남는데, PR이 열려 있는 동안 아무 검사도 보지 않는다. 병합 뒤의 검사로는 막지 못하므로 `opened`, `edited`, `synchronize` 사건에서 판정해야 한다 | 없음 | 열림 |
| 14 | 2026-12-11 | 병합 메시지 설정(`merge_commit_title`, `merge_commit_message`)이 `ssot/github.json` 밖에 있어 `github check#settings`가 보지 않는다 | 없음 | 열림 |
| 15 | 2026-12-11 | 커밋 검사가 형식만 보고, 본문이 없거나 trailer만 있는 커밋도 통과시킨다. "이유는 커밋 본문에"를 기계가 지키지 못한다. 예외 범위는 측정한 기준선으로 정한다 | 없음 | 열림 |
| 16 | 2026-12-11 | PR 본문의 "확인" 칸이 필수 검사를 손으로 베낀 것이었고, PR #3(86949d6)에서 CI 칸이 빈 채 병합되었다 | 이 줄을 더한 커밋 | 구조: PR 본문에 변하는 사실을 쓰지 않음(`AGENTS.md`) |
| 17 | 2026-12-13 | `reference fetch`는 색인하지 않고 `reference status`는 색인을 보지 않는다. 나중에 더한 coyote(bea72ae)와 shrinking-challenge(6f22603)가 메인테이너 머신의 코드 색인에 없었고, 2026-12-13에 손으로 색인했다. 색인은 머신 로컬이라 색인 도구를 설정한 머신에서만 검사할 수 있다 | 없음 | 열림 |
| 18 | 2026-12-13 | 기능의 `serves`가 여전히 `vision`을 받는다(`tools/RepoTools/Matrix/Plan.cs`의 `Goals`, `plan.servesNothing` 메시지, `ssot/schemas/feature-matrix.schema.json`의 설명). `ADR draft-vision-above-mission`은 비전을 미션을 거쳐 재므로 기능이 비전을 직접 섬기지 않는다 | 없음 | 열림 |
| 19 | 2026-12-13 | 비교표 범례(`tools/RepoTools/Matrix/MatrixDoc.cs`)가 `assessment.date`만 보이고 `assessment.method`는 보이지 않는다. 2026-12-13에 CsCheck 칸 셋을 다시 판단한 사실이 README와 `docs/feature-matrix.md`의 범례에 나타나지 않는다 | 없음 | 열림 |
| 20 | 2026-12-14 | PR 여섯 개(#10~#15)를 앞 PR의 브랜치를 기준으로 사슬처럼 열고 `gh pr merge --delete-branch`로 병합하자 #11, #13, #15가 닫히고 #12, #14는 main이 아닌 브랜치에 병합되었다 | 9408300 | 리뷰: PR은 모두 main을 기준으로 연다(`AGENTS.md`) |
| 21 | 2026-12-14 | 에이전트가 쓴 PR 본문이 꼬리말 없이 끝나 병합 커밋에 공동 작성자가 남지 않았다 | ca3b5e8 | 리뷰: PR 본문을 `Co-Authored-By:`로 끝낸다(`AGENTS.md`) |
| 22 | 2026-12-14 | product 범주의 수락 사건이 설계 묶음을 닫을 때뿐이라, 묶음 밖의 제품 결정은 관계없는 묶음에 끼워야 수락된다. `ADR draft-vision-above-mission`이 core-contract에 들었고, `ADR draft-case-study-policy`도 사례 연구 묶음을 열 기능이 없어(`plan.emptyDesign`) core-contract에 넣었다 | 없음 | 열림 |
| 23 | 2026-12-14 | 동결 중 `tools/` 변경을 거는 장치가 기계 로컬 `Edit(/tools/**)` 프롬프트뿐이라 `Write`와 셸은 걸리지 않고, PR에서 `tools/` 변경이 어느 예외(검사 버그와 어기는 사례, 측정 장비와 그 `crit:`)인지 적게 하는 요구가 없다 | 없음 | 열림 |
| 24 | 2026-12-14 | `help`의 adr accept 설명(처음 강제하는 커밋에서), `adr.duplicateNumber` 메시지(병합 직전에), `rules #adr-file`(머리말에는 supersedes, amends만)이 `adr.scopes`의 수락 사건, 머리말의 `scope`와 다르다 | 없음 | 열림 |
| 25 | 2026-12-14 | `release check#close`의 GitHub 의무가 마일스톤 중 아무 때의 `github check` 기록으로 채워져, 닫는 시점의 설정을 확인하지 않는다(0.1의 기록은 2462e29). `rules #close` 설명에도 GitHub 항목이 없다 | 없음 | 열림 |
| 26 | 2026-12-14 | 비교표의 'Proofmark 1.0 목표' 열에 1.0 목표가 아니라 기능이 처음 들어오는 마일스톤이 찍힌다(`MatrixDoc.cs`) | 없음 | 열림 |
| 27 | 2026-12-14 | `refs check#milestone-prose`가 ssot/*.json의 자유 문장 필드(note, purpose 등)를 보지 않아, 마일스톤 재구성 뒤 `item-types.json`의 note에 낡은 번호(0.3)가 남았다 | 이 줄을 더한 커밋 | 열림 |
| 28 | 2026-12-14 | `LayoutDoc.cs`의 고정 문장이 실제와 다르다. regenerable 절의 'git이 무시합니다'(`reference/SOURCES.md`는 추적), 머리말의 `src/<컴포넌트>/ssot`(layout.json에 없음) | 없음 | 열림 |
| 29 | 2026-12-14 | `hooks install`이 `push.followTags`를 켜 주석 태그가 브랜치 push에 함께 올라가는데, 태그가 가리키는 커밋에서 `release check`가 통과했는지는 아무 검사도 보지 않는다. `release check`의 남은 일 문구는 태그를 달라고 안내한다 | 이 줄을 더한 커밋 | 리뷰: 태그와 `current` 이동은 메인테이너가 따로 지시(`AGENTS.md`) |
| 30 | 2026-12-14 | 동결이 `tools/`만 분명히 정해, 동결 중 문서 규칙이 어떤 조건으로 늘어도 되는지 없었다. 리뷰로만 지키는 규칙 넷(LLM 실행 승인, push한 커밋 다시 쓰지 않기, 병합한 PR 다시 열지 않기, `--no-verify` 금지)은 `docs/how-we-work.md`에만 있었다 | 이 줄을 더한 커밋 | 리뷰: 규칙 문장을 더하는 커밋은 여기에 한 줄 남긴다(`AGENTS.md`) |
| 31 | 2026-12-14 | 마일스톤마다 NuGet과 GitHub 릴리스로 내는 절차를 더했다. 노트 검사는 동결된 `release check`가 아니라 `release.yml`이 맡고, 게시에 필요한 설정(environment `release`, 변수 `NUGET_USER`, nuget.org 신뢰 게시 정책)은 `ssot/github.json` 밖이라 `github check`가 보지 않는다. `ADR 0021`도 22번처럼 core-contract에 넣었다 | 이 줄을 더한 커밋 | 열림 |
| 32 | 2026-12-14 | 22번과 31번의 뿌리: `ADR 0019`가 영향 범위와 증거 시점을 `scope` 하나로 합쳐, product 초안은 묶음 닫기로만 수락되었다. 묶음 밖 검사, 빈 묶음 검사, 크기 예산(R6)이 겹쳐 묶음 밖의 제품 결정 셋이 core-contract에 들어갔다. 메인테이너가 동결 예외를 주어 수락 사건을 증거 항목의 마일스톤으로 바꿨다 | 이 줄을 더한 커밋 | `refs check#adr-scope` |
| 33 | 2026-12-14 | 에이전트가 검사를 통과하려고 관계없는 묶음에 초안을 넣고, holdout에 적기만 한 채 진행했다(22번, 31번). holdout은 기록할 뿐 진행을 막지 않는다 | 이 줄을 더한 커밋 | 리뷰: 검사가 틀린 값을 강요하면 멈추고 묻는다(`AGENTS.md`) |
| 34 | 2026-12-14 | GitHub 마일스톤, 라벨, 비공개 취약점 신고, Project를 운영하기 시작했지만 원본(`ssot/roadmap.json`의 `title`, `ssot/github.json`의 `labels`, `privateVulnerabilityReporting`)과 맞추는 도구가 없다. `github check`는 새 필드를 보지 않고, PR에 마일스톤을 다는 일도 리뷰로만 지키며, `ssot/roadmap.md`의 표는 `title`을 보이지 않는다. 이슈의 목표 라벨도 원본에서 손으로 계산해 붙인다. 저장소 About과 엔진 프로젝트의 `Description`도 `ssot/github.json`의 `description`과 손으로 맞춘다. 닫을 이슈의 체크리스트에 빈 항목이 남은 PR을 막는 검사도 없어 리뷰로만 지킨다. 동결 중이라 손으로 맞추고 0.1 뒤에 동기화와 검사를 만든다 | 없음 | 열림 |
| 35 | 2026-12-14 | 골격 마일스톤 동안 PR 24개를 병합했지만 엔진 코드는 0줄이다. 일을 하다 드러난 부족함이 다음 일이 되었고, 동결은 "무엇을 하지 않는가"만 정해 "무엇을 해야 하는가"를 고정하지 못했다. 마일스톤의 일을 목표 항목에서 나온 이슈로 미리 정하고 승인받게 했다. 이슈와 목표 항목의 연결, PR과 이슈의 일대일은 리뷰로만 지킨다 | 이 줄을 더한 커밋 | 리뷰 |
| 36 | 2026-12-15 | 메인테이너가 마일스톤마다 회고를 닫기 의무로 더했다. 회고 기록과 회고는 `release check#close`가 세지 않아, 회고 없이도 남은 일이 0이 된다. 동결 중이라 기록 규칙과 이슈로만 지키고 0.1 뒤에 의무로 넣는다 | 이 줄을 더한 커밋 | 열림 |
| 37 | 2026-12-15 | `release check`는 출시 태그를 `v<마일스톤>`(`v0.1`)으로 찾고, `release.yml`은 `v<major>.<minor>.<patch>`만 받으며 MinVer도 SemVer 태그만 버전으로 읽는다. 지금대로면 어느 태그를 달아도 둘 중 하나가 실패해 마일스톤을 닫을 수 없다. 이슈 #58에서 고친다. 처음에는 검사가 `v0.1.<patch>`를 찾게 했다가(2ea3f0f), 마일스톤 ID를 출시 버전과 같게 바꿔 짝짓기 규칙을 없앴다 | f1f6902 | `release check#close` |
| 38 | 2026-12-15 | 제품 컴포넌트는 dotnet/runtime처럼 역할별 폴더(`src`, `gen`, `tests`)로 나눴지만(Q328, #66) `tools/`는 프로젝트 이름 폴더 그대로다. 도구마다 프로젝트가 하나라 지금은 얻는 것이 적고, `tools/` 경로를 적은 파일이 22개(수락한 ADR 2개 포함)라 동결 중에 옮기지 않는다. 동결이 풀리면 같은 구조로 옮길지 다시 본다 | 없음 | 열림 |
| 39 | 2026-12-15 | 마일스톤 ID를 `0.1.0`처럼 SemVer로 바꾸자, 다른 규격의 버전("Conventional Commits 1.0.0")을 `refs check#milestone-prose`가 마일스톤 `1.0.0`으로 읽어 커밋을 막았다. 버전은 `v1.0.0`처럼 `v`를 붙여 쓰는 규칙을 `docs/how-we-work.md`와 검사 안내에 더했다 | f1f6902 | `refs check#milestone-prose` |
| 40 | 2026-12-15 | `adr accept`가 문서와 C# 파일의 초안 이름만 새 번호로 바꾸고, `.github/workflows/*.yml`, `Directory.Build.props`, `*.csproj`의 주석은 그대로 둔다. `refs check`도 이 파일들을 보지 않아 낡은 이름이 남아도 알리지 않는다. `ADR 0021`을 수락할 때 세 곳을 손으로 고쳤다 | 없음 | 열림 |

보류 집합 밖이지만 함께 적어 둡니다. 도구 프로젝트 `tools/RepoTools/RepoTools.csproj`는 저장소를 처음 만든 커밋(4c55079)부터 8번과 같은 이유로 열리지 않았고, 2462e29에서 지웠습니다.
