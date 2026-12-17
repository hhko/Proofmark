# 프로젝트 규칙

이 저장소에서 일하는 모든 코딩 에이전트의 규칙입니다. `CLAUDE.md`가 이 파일을 가져오므로 여기만 고칩니다.
기계가 검사하는 규칙은 여기 적지 않습니다. 목록과 설명은 `dotnet tasks.cs -- rules`가 보여 주고, 어기면 그 검사가 `[명령#키]` 메시지로 알려 줍니다(`ADR 0009`).

## 진입점

- 모든 작업은 `dotnet tasks.cs -- <명령>`입니다(Linux, macOS: `./tasks.cs <명령>`). 셸 스크립트는 두지 않습니다. 명령 목록은 `dotnet tasks.cs -- help`.
- 처음 받으면 `dotnet tasks.cs -- hooks install`. 커밋 전에 스테이징한 내용으로 doctor가 돌고, `tools/`가 바뀌면 도구 테스트(`dotnet test --project tools/RepoTools.Tests`)도 돕니다. 손으로 돌릴 때는 `dotnet tasks.cs -- doctor`.
- 변경은 브랜치에 커밋해 올리고, PR에서 CI가 통과하면 병합 커밋으로 병합합니다(커밋 해시가 바뀌지 않게). main에는 바로 push하지 않습니다(pre-push hook이 막습니다). 브랜치 이름은 변경을 부르는 짧은 slug이고 범주, 상태, 날짜를 넣지 않습니다. 브랜치는 병합하거나 닫으면 지웁니다. PR을 여럿 함께 올리면 모두 main을 기준으로 엽니다. 앞 PR의 브랜치를 기준으로 삼으면, 앞 PR을 병합하며 그 브랜치를 지울 때 뒤 PR이 닫히거나 main이 아닌 브랜치에 병합됩니다. 병합할지는 메인테이너가 정하고, 에이전트는 메인테이너가 지시할 때만 병합합니다. PR을 열 때 `ssot/roadmap.json`의 `current`에 해당하는 GitHub 마일스톤을 답니다(`gh pr create --milestone`). PR 하나는 이슈 하나를 닫습니다(`Closes #<번호>`). 병합을 요청하기 전에 에이전트가 그 이슈의 완료 조건을 하나씩 확인해 근거와 함께 체크하고, 채우지 못한 항목이 있으면 병합을 요청하지 않습니다. 마일스톤의 일은 시작 전에 그 목표 항목(`release check`가 세는 기준, 수락할 결정, 닫기 의무)마다 이슈로 정하고 메인테이너의 승인을 받습니다. 도중에 생긴 일은 목표 항목을 댈 수 있을 때만 그 마일스톤의 이슈가 되고, 아니면 holdout에 적거나 마일스톤 없는 이슈로 둡니다. 계획과 달라진 일은 그 PR에서 `docs/retrospectives/`의 그 마일스톤 기록에 한 줄 덧붙이고, 닫을 때 그 기록으로 회고합니다. PR 제목과 본문은 병합 커밋의 제목과 본문이 되어 main의 기록에 남습니다. 제목은 커밋 제목 규칙을 따르고, 본문은 혼자 읽어도 통하게 `배경`(문단), `변경`, `결과`, `남은 것`(목록, 없으면 "없음") 네 구획을 모두 쓰고, 구획 이름은 `## 배경`처럼 마크다운 제목으로 씁니다. 에이전트가 쓴 본문은 마지막 구획 다음에 빈 줄을 두고 커밋과 같은 `Co-Authored-By:` 꼬리말로 끝냅니다. CI 결과, 체크박스, 리뷰 상태처럼 변하는 사실은 쓰지 않습니다. 이슈와 PR 본문은 목표에 직접 닿는 간결한 문장으로 씁니다. 완료 조건은 검사할 수 있는 한 문장이고, 결정 경위, 커밋 해시 나열, 구현 세부는 커밋 본문에 둡니다. GitHub 설정(필수 검사, 병합 방식, 관리자 적용, 라벨, 취약점 신고)은 `ssot/github.json`이, 마일스톤의 이름은 `ssot/roadmap.json`이 원본이고, GitHub의 마일스톤, 라벨, Project는 그것을 비추는 뷰입니다. (검사: `hooks pre-push#main` | `github check#settings` | 리뷰) (이유: `ADR 0019`)
- 작업은 마일스톤 단위로 끊습니다. 지금 마일스톤은 `ssot/roadmap.json`의 `current`입니다. 닫을 때는 `release check`(기본이 지금 마일스톤)가 보여 주는 남은 일을 0이 될 때까지 처리하고, `current`를 다음 마일스톤으로 옮깁니다. 비교 버전이 낡았으면 `ssot/feature-matrix.json`을 갱신해 `matrix render`, 새 모델이 나왔으면 평가 대상을 더해 다시 잽니다. (검사: `release check#close` | 리뷰) (이유: `ADR 0019`)
- 원본의 위치는 `ssot/README.md`, 폴더의 분류는 `docs/repo-layout.md`, 결정 목록은 `docs/decisions.md`에 있습니다.
- 모든 기능은 `README.md`의 세 가지 약속에 비추어 판단합니다(`ADR 0005`).
- 도구 출력은 영어가 기본입니다. 한국어로 보려면 `REPOTOOLS_LANG=ko`.

## 참조 코드와 라이선스

`reference/`의 외부 라이브러리는 공부용입니다. 폴더가 곧 라이선스 분류입니다. 각 저장소 루트의 `_LICENSE_POLICY.md`는 그 분류를 표시만 합니다. (검사: 리뷰)
- `reference/permissive/`(MIT, Apache-2.0, BSD): 옮겨 올 수 있습니다. 원본 저작권 표시를 지키고, 우리 THIRD-PARTY-NOTICES에 라이브러리를 더하고, 옮긴 코드에 원본 경로와 커밋을 주석으로 답니다. Apache-2.0에서 옮긴 코드(CsCheck, fsharp-hedgehog)는 MIT 패키지 안에서도 Apache-2.0으로 남습니다. Apache 머리말을 지키고, 바꾼 파일이라고 표시하고, 원본 NOTICE가 있으면 THIRD-PARTY-NOTICES에 옮겨 적습니다. 원본 커밋과 THIRD-PARTY-NOTICES 항목이 있는지는 `refs check`가, 옮긴 범위와 저작권 표시는 리뷰가 봅니다. (검사: `refs check#permissive-evidence` | 리뷰)
- `reference/copyleft/`(MPL-2.0, EPL, GPL-3.0): **아이디어만** 씁니다. 코드, 주석, 문서를 복사하거나 번역하거나 가깝게 바꿔 쓰지 않습니다. 먼저 자기 말로 설계 노트를 쓰고, 노트에서 구현합니다. 같은 문제를 푸는 코드는 파일 머리에 `// idea: reference/copyleft/<저장소>` 주석을 답니다. 병합 전에 코드를 쓰지 않는 별도 에이전트가 그 원본과 비교해(구조, 이름, 주석, 상수, 순서) 결과를 코드 옆 `<이름>.similarity.md`에 남깁니다. 그 경로를 적은 파일에 기록이 있는지는 `refs check`가, 비교 내용은 리뷰가 봅니다. (검사: `refs check#copyleft-evidence` | 리뷰) (이유: `ADR 0019`)
- `reference/no-license/`: 인용만 합니다. 아무것도 복사하지 않습니다. (검사: 리뷰)
- 코드 색인(codebase-memory-mcp)의 검색 결과는 쓰기 전에 어느 분류에서 왔는지 확인합니다. 프로젝트 이름이 폴더를 따릅니다. (검사: 리뷰)
- `reference/`의 코드는 빌드하거나 실행하지 않습니다. 내려받은, 믿을 수 없는 소스입니다. 빌드 정의가 `reference/`를 넣으면 `reference check`가 막고, 손으로 실행하지 않는 것은 리뷰가 봅니다. (검사: `reference check#no-build` | 리뷰)

## 리뷰로만 지키는 규칙

- **걸어 다니는 골격 마일스톤을 닫을 때까지 거버넌스를 동결합니다.** `tools/` 변경은 두 종류만 합니다. 제품 커밋을 막는 검사 버그 수정(어기는 사례와 함께)과 그 마일스톤의 출시 기준을 재는 측정 장비입니다. 예외는 메인테이너만 줍니다(`tools/` 편집 권한 프롬프트와 PR 병합). ADR은 예외를 만들지 않고, 새 ADR은 `scope: product`만 씁니다. 운영 문제를 찾으면 `docs/governance-holdout.md`에 한 줄 덧붙이기만 합니다. 동결 중에도 이 파일과 `docs/how-we-work.md`의 규칙 문장은 고칠 수 있고, 운영 규칙을 더하는 커밋은 같은 커밋에서 holdout에 그 계기를 한 줄 남깁니다. (검사: 리뷰) (이유: `ADR 0010` | 커밋 0611efb)
- 제품 코드(`src/`)의 이슈는 테스트와 구현을 다른 에이전트가 합니다. 테스트 에이전트는 메인 에이전트의 구현 계획을 받지 않고 red 테스트와 껍데기를 씁니다. 구현 에이전트는 red 커밋 뒤에 시작하고 테스트를 고치지 않습니다. 넘겨줄 것, 이의 절차, 가정 목록은 `docs/how-we-work.md`의 "이슈 하나를 구현하기"에 있습니다. (검사: 리뷰)
- 식별자는 이름표입니다. 날짜, 상태, 범주, 순서를 넣지 않고 필드에 둡니다. (검사: 리뷰) (이유: `ADR 0008`)
- ADR은 되돌리기 어렵고, 맥락 없이 보면 놀랍고, 실제로 다른 안과 맞바꾼 결정만 씁니다. 하나라도 빠지면 이유는 커밋 본문에 둡니다. (검사: 리뷰) (이유: `ADR 0019`)
- 새 결정은 `ssot/adr/draft-<slug>.md`에 이유만(배경, 결정, 기각한 안, 결과) 쓰고, 머리말에 범주(`scope`)를 둡니다. 기능과 함께 설계하지 않는 제품 결정은 자기를 처음 확인할 기준이나 기능도 머리말 `evidence`에 적습니다. 범주와 그 수락 시점은 `ssot/item-types.json`의 `adr.scopes`에 있고, 그 시점에 `adr accept <slug>`. 명세는 규칙의 주인(스키마, 도구, 이 파일)에 둡니다. 수락한 ADR은 수락 커밋부터 동결됩니다(`refs check`가 git에서 계산). (검사: `refs check#adr-sections` | `refs check#adr-scope` | 리뷰) (이유: `ADR 0019`)
- 문턱값을 지어내지 않습니다. 측정한 기준선에 대한 상대 규칙을 먼저 쓰고, 근거 없는 절댓값은 `hypothesis`와 `reviewWhen`으로 둡니다. (검사: `criteria lint#file` | 리뷰) (이유: `ADR 0006`)
- 연구 문서는 그날의 스냅숏입니다. 낡으면 고치지 않고 새로 조사해서 씁니다. 라이브러리 노트는 `src/<컴포넌트>/docs/research/libraries/<dir>.md`에 두고 첫 줄에 라이선스 분류를 적습니다. (검사: `refs check#research-frozen` | 리뷰) (이유: `ADR 0009`)
- `examples/order-service/`는 공개 학습 자료입니다. 평가 정답을 두지 않습니다. 에이전트 평가는 실행할 때 commit–reveal 시드로 만든 버그를 씁니다. (검사: 리뷰) (이유: `ADR 0007`)
- LLM을 부르는 실험과 측정은 메인테이너가 승인한 뒤에만 실행합니다. (검사: 리뷰)
- push한 커밋은 amend나 rebase로 다시 쓰지 않습니다. PR을 연 뒤 찾은 버그는 같은 브랜치에 새 커밋으로, 병합한 뒤 찾은 버그는 새 브랜치와 PR로 고치고, 병합한 PR은 다시 열지 않습니다. (검사: 리뷰)
- 검사를 통과하려고 원본에 뜻이 틀린 값을 넣지 않습니다(관계없는 묶음, 지어낸 연결 등). 검사가 그런 값을 강요하면 holdout에 적고 진행하지 말고, 멈추고 메인테이너에게 묻습니다. (검사: 리뷰) (이유: `ADR 0020`)
- `--no-verify`로 hook을 건너뛰지 않습니다. 규칙이 틀렸다면 규칙과 그 테스트를 함께 고칩니다. (검사: 리뷰)
- 임시 파일은 OS나 세션의 임시 폴더에 둡니다. (검사: `layout check#root-registered` | 리뷰) (이유: `ADR 0007`)

## 커밋

Conventional Commits v1.0.0과 일곱 규칙(cbea.ms)을 따릅니다. 제목은 영어, 본문은 한국어. 형식(type, scope, 길이, 줄바꿈, 본문 언어)은 `commit-msg` hook과 doctor가 검사하고, 목록은 `rules`가 보여 줍니다.
- 제목은 명령형으로, 본문은 어떻게가 아니라 무엇과 왜를 간결하게 씁니다. 경위를 늘어놓지 않습니다. 꼬리말(`Co-Authored-By:` 등)은 맨 끝에 git trailer 형식으로. (검사: 리뷰)
- 메인테이너가 요청할 때만 커밋합니다. 커밋을 요청받으면 브랜치 push와 PR 열기까지 합니다. 출시 태그를 달거나 `ssot/roadmap.json`의 `current`를 옮기는 일은 병합처럼 메인테이너가 따로 지시할 때만 합니다. `hooks install`이 `push.followTags`를 켜 두므로, 지시 없이 주석 태그를 만들지 않습니다. (검사: 리뷰)

## 결정

ADR 없는 결정 (줄마다 이유 표시):
- 패키지·저장소 이름은 **Proofmark**입니다. "proof"는 결정적 테스트, "mark"는 통과한 뒤에만 남는 추적 가능한 증거입니다. NuGet ID는 비어 있고, npm·PyPI의 `proofmark`(이웃한 LLM 출력 품질 분야)는 받아들입니다. (이유: 커밋 4c55079)
- 패키지 라이선스는 **MIT**, `Copyright (c) 2026 The Proofmark Authors`입니다(기여자는 git 기록). NOTICE 파일은 두지 않습니다. (이유: 커밋 4c55079)
- 협업 계층의 경로는 `dotnet tool` CLI가 먼저입니다(종료 코드 0 통과, 1 실패, 2 남은 작업, JSON 리포트)와 짧은 에이전트 문서(AGENTS.md, llms.txt, 한 쪽짜리 skill). MCP 서버는 나중에 같은 계약을 감쌉니다. (이유: 커밋 4c55079)
- 엔진은 테스트 프레임워크와 무관합니다. 실패한 property는 예외를 던지므로 xUnit, NUnit, MSTest, TUnit에서 어댑터 없이 돕니다. MVP에는 어댑터를 두지 않고, 다음 후보는 Microsoft.Testing.Platform 확장입니다. (이유: 커밋 4c55079)
- 런타임 코드의 대상은 net11.0만, C# 15(`LangVersion=15`), AOT·트리밍 호환(소스 생성기, 리플렉션 없음)입니다. 컴파일러가 불러오는 구성 요소(소스 생성기, 분석기)만 `IsRoslynComponent=true`와 netstandard2.0을 씁니다. C# 15 문법은 빌드가 오류로 강제합니다. (이유: `ADR 0012`)
