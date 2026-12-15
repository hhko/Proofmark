# 회고 기록: 걸어 다니는 골격

이 마일스톤을 닫을 때 회고하려고 남기는 기록입니다. 시작할 때의 계획은 고치지 않고, 진행 기록은 덧붙이기만 하며, 회고 구획은 닫을 때 채웁니다. 기록하는 규칙은 [`docs/how-we-work.md`](../how-we-work.md)의 마일스톤 닫기 절에 있습니다.

## 시작할 때의 계획

- 마일스톤은 2026-12-10에 시작했습니다(`current`를 옮긴 커밋 f85c874). 이슈 목록은 2026-12-15에 승인했습니다.
- 승인하기 전에 이미 PR 25개(#1~#28)를 병합했고, 모두 저장소 운영 작업이라 엔진 코드는 0줄이었습니다. 목표 항목에서 일을 정하기로 한 계기입니다(holdout 35번).
- 목표 항목 17개(기준 9, 수락할 결정 5, 닫기 의무 3)마다 부모 이슈 하나, 하위 이슈 14개, 합계 31개입니다(#29~#59). 하위 이슈는 튜토리얼 한 줄기를 먼저 끝까지 내는 순서이고, 단계마다 테스트를 먼저 red로 커밋합니다.
- 승인할 때 계획에서 바꾼 것:
  - 회고를 닫기 의무로 더했습니다(메인테이너, 2026-12-15). `release check`는 이 의무를 세지 않습니다(holdout 36번).
  - 측정을 기록하기만 하던 하위 이슈 하나를 뺐습니다. 기준의 부모 이슈를 닫는 PR이 측정을 기록하므로 같은 일이었습니다.
  - 목록을 만들다 출시 태그 이름이 `release check`와 `release.yml`에서 다른 것을 찾아 하위 이슈로 더했습니다(holdout 37번).

| 이슈 | 제목 | 목표 항목 | blocked by |
|---|---|---|---|
| #29 | Keep the tutorial code running in CI | `crit:ux.tutorial-runs`, 튜토리얼 `tut:requirement-to-green` | 없음 |
| └ #46 | Draft the requirement-to-green tutorial | 하위 일 | 없음 |
| └ #53 | Run the tutorial from examples in CI | 하위 일 | #52 |
| #30 | Keep AOT and trimming analyzers clean | `crit:pkg.aot-analyzers` | 없음 |
| └ #47 | Create the engine, generator and test projects | 하위 일 | #46 |
| #31 | Give the same verdict for the same seed everywhere | `crit:det.same-seed` | 없음 |
| └ #48 | Add Gen, Draw and the choice record | 하위 일 | #47 |
| └ #56 | Build the determinism benchmark across four runtimes | 하위 일 | #51 |
| #32 | Keep ambient inputs out of the result | `crit:det.no-ambient` | 없음 |
| └ #49 | Run a property with a fixed default seed | 하위 일 | #48 |
| #33 | Open the verdict path from red to proven | `crit:flow.thin-verdict` | 없음 |
| └ #50 | Give each property an ID from the source generator | 하위 일 | #49 |
| └ #52 | Record red and judge the three verdict cases | 하위 일 | #50, #51 |
| #34 | Reproduce a failure from its replay token on another OS | `crit:det.replay-token` | 없음 |
| └ #51 | Write the JSON report with a replay token | 하위 일 | #49 |
| #35 | Reach the known minimal counterexamples | `crit:shrink.minimal` | 없음 |
| └ #54 | Rewrite the shrinker from `ADR 0003` with a similarity review | 하위 일 | #48 |
| └ #55 | Rebuild the shrink challenges and measure the CsCheck baseline | 하위 일 | #54 |
| #36 | Ship an llms.txt generated from the public API | `crit:pkg.llms-txt` | 없음 |
| └ #57 | Generate llms.txt and fail the build on drift | 하위 일 | #52 |
| #37 | Pass doctor and every test on supported OSes | `crit:repo.doctor` | #53, #56, #57 |
| #38 | Accept the engine entry decision | `ADR draft-engine-entry` | #49, #53 |
| #39 | Accept the generator API decision | `ADR draft-generator-api` | #48, #53 |
| #40 | Accept the product identifiers decision | `ADR draft-product-identifiers` | #50 |
| #41 | Accept the evidence record decision | `ADR draft-evidence-record` | #52 |
| #42 | Accept the release publishing decision | `ADR 0021` | #47 |
| #43 | Recheck the comparison versions | 닫기 의무: 비교 버전 재확인(`release check#close`) | 없음 |
| #44 | Release v0.1 | 닫기 의무: 출시 태그(`release check#close`) | #29, #30, #31, #32, #33, #34, #35, #36, #37, #38, #39, #40, #41, #42, #43, #58 |
| └ #58 | Align the release tag name with release check | 하위 일 | 없음 |
| #45 | Hold the milestone retrospective | 닫기 의무: 회고(메인테이너가 2026-12-15에 더함) | #44 |
| └ #59 | Set up the milestone retrospective log | 하위 일 | 없음 |

## 진행 기록

계획과 달라진 일을 그 일을 담은 PR에서 한 줄씩 덧붙입니다. 이슈를 더하거나 나누거나 다시 열 때, 일이 막혔을 때, 범위를 바꿀 때, holdout에 줄을 더할 때, 동결 예외로 `tools/`를 고칠 때가 그렇습니다.

| 날짜 | 이슈나 PR | 계획과 무엇이 달랐나 | 어떻게 했나 |
|---|---|---|---|
| 2026-12-15 | #29~#59 | 승인한 이슈의 완료 조건이 문장 하나로 여러 조건을 섞어, 무엇이 끝났는지 다시 읽어야 알 수 있었다(메인테이너 지적) | 31개 모두 체크리스트로 바꾸고, 형식을 `docs/how-we-work.md`의 이슈 본문 규칙에 적었다(Q322) |
| 2026-12-15 | #29~#59 | 이슈에 라벨이 없어 어느 약속을 위한 일인지 보이지 않았다(메인테이너 지적). 종류만 두기로 한 Q307이 원본의 목표 축을 쓰지 않았다 | 목표 라벨 다섯을 더하고 원본에서 계산해 25개에 붙였다. 목표 라벨이 없는 6개는 운영 일이다(Q323) |
| 2026-12-15 | #60 | 병합하면 이슈는 닫히지만 체크리스트는 체크되지 않고, 완료 조건을 누가 언제 확인하는지 절차가 없었다(메인테이너 지적) | 병합 요청 전에 에이전트가 근거와 함께 검수하는 절차를 넣었다(Q324) |
| 2026-12-15 | #59 | 체크리스트를 체크하며 에이전트가 이슈 본문을 Windows 기본 인코딩으로 올려 한글이 모두 깨졌다. 에이전트의 화면도 같은 인코딩이라 알아채지 못했고 메인테이너가 발견했다 | 원래 본문으로 다시 올려 응답과 글자 단위로 대조했고, GitHub에 쓴 글 80건을 모두 확인해 다른 깨짐이 없음을 보았다. 쓴 뒤에는 응답을 보낸 값과 대조한다 |
| 2026-12-15 | #61 | #46의 튜토리얼이 요구사항 파일과 `[Covers]`를 코드 블록에 싣자 `refs check#prose-ref`가 코드를 산문으로 읽어 백틱을 요구했다. 계획에 없던 도구 수정이다 | 메인테이너가 동결 예외로 승인했고(Q325), #29의 하위 이슈로 만들어 #46을 막는 관계로 이었다. 표기 규칙이 코드 블록을 건너뛰게 했다 |
| 2026-12-15 | #46 | 예제 요구사항을 영어로 썼더니 메인테이너가 한국어나 다국어를 물었다. `ADR 0004`는 요구사항의 언어를 정하지 않았다 | 처음에는 문장과 값을 팀의 언어로 쓰기로 했다가(Q326), 메인테이너가 analyzer가 언어별 EARS 틀을 알아보기 전까지는 영어를 기본으로 하고 한국어는 주석으로 붙이자고 고쳤다. 예제를 그렇게 바꿨고, 언어별 틀은 마일스톤 없는 이슈 #64로 남겼다 |
| 2026-12-15 | #47 | 패키지 설명을 새로 쓰자 메인테이너가 저장소 About과 어긋남을 짚었다. About은 "AI가 쓴 코드"로 범위를 좁혀 README의 비전("누가 쓴 코드든")과도 달랐다 | 비전과 미션을 옮긴 한 문장을 `ssot/github.json`의 `description`에 두고 About과 NuGet 설명이 함께 쓰게 했다. NuGet 저자는 GitHub 계정으로 바꿨다(Q327) |
| 2026-12-15 | #66 | #47을 병합한 뒤 메인테이너가 컴포넌트 안을 `src`, `tests`로 나누기로 하지 않았느냐고 물었다. 기록을 보니 Q11의 그 구조를 Q13c가 프로젝트 이름 폴더로 바꿨는데, 출시 기준의 측정 장비 경로는 여전히 `src/engine/tests/…`였다 | dotnet/runtime처럼 `src`, `gen`, `tests`로 옮기기로 하고(Q328) #30의 하위 이슈 #66으로 옮겼다. 결정을 바꿀 때 그 결정을 가정한 다른 원본을 함께 찾지 않으면 이렇게 어긋난다 |
| 2026-12-15 | #29~#37, #55, #56 | 메인테이너가 마일스톤에 정량적인 완료 조건과 완료 판정의 역할이 보이지 않는다고 짚었다. 에이전트의 첫 권고는 목록을 손으로 하나 더 만드는 안이었고, 수정안에는 "측정 기록 방식이 없다"는 사실 오류가 있었다(방식은 `docs/how-we-work.md`에 이미 있었다) | 대화 맥락 없는 에이전트가 반박해 고쳤다(Q329~Q331). 마일스톤 설명에 "완료 = #45가 검수를 거쳐 닫힘" 한 문장만 더했고, 장비 이슈 #55, #56에 판정 줄 출력을, 부모 #29~#37의 기록 항목에 장비 출력과 CI 링크 근거를 더했다. 역할 규칙은 새로 만들지 않고 이 회고에서 본다. 권고 전에 원본을 다시 읽지 않으면 이미 있는 규칙을 새로 만들자고 하게 된다 |
| 2026-12-15 | #58 | 닫는 길을 막는 태그 이름 문제를 엔진 일보다 앞에 두었다(Q331) | `release check`가 SemVer 태그 `v0.1.<patch>`로 마일스톤을 닫게 고쳤다. 출시 결정과 어긋난 검사였고 동결 예외로 승인받았다(Q332) |
| 2026-12-15 | #58 | 메인테이너가 마일스톤 이름도 `0.1.0`으로 하자고 하자 에이전트가 반대했는데, 근거에 매몰 비용("#68의 방향을 되돌린다")과 비용을 원칙처럼 보인 논리가 섞여 있었다. 메인테이너가 회피라고 짚었다 | 장단점만 다시 보니 용어집의 "마일스톤은 버전 하나에 대응한다"와 맞는 쪽은 `0.1.0`이었다. 마일스톤 ID를 출시 버전과 같게 바꾸고 Q332를 Q333으로 대체했다. 권고를 지키고 싶어질 때는 근거 가운데 이미 한 일을 지키려는 것이 있는지 먼저 본다 |
| 2026-12-15 | #58 | 패치를 "서비스 마일스톤 `0.1.x`"로 낸다고 문서에 적었는데, 검사와 릴리스 워크플로는 태그와 이름이 같은 마일스톤만 찾아 첫 패치 출시가 막힐 수 있었다. 메인테이너가 리뷰에서 찾았다 | 패치도 그 버전을 ID로 하는 마일스톤(`0.1.1`)으로 낸다고 고쳤다. 임시 복제본에 마일스톤 `0.1.1`과 태그 `v0.1.1`을 더해 검사와 워크플로가 통과하는 것을 확인했다. 규칙 문장을 쓰면 그 문장대로 한 번 실행해 본다 |
| 2026-12-15 | #42 | 출시 결정을 수락하며 구현과 맞춰 볼 때, 워크플로가 `src/`의 프로젝트를 모두 묶는다는 것을 지금 있는 프로젝트로만 확인했다. 메인테이너가 리뷰에서 앞으로 생길 측정 장비 프로젝트가 nuget.org에 함께 올라갈 수 있다고 짚었다 | `src/`의 기본을 `IsPackable=false`로 바꾸고, 워크플로가 만든 패키지 목록이 결정의 목록과 같은지 확인하게 했다. 결정이 "하나"라고 못 박으면 그 수를 세는 단계가 있는지 본다 |
| 2026-12-15 | #48 | 정수 생성기를 범위 안에서 고르게만 뽑게 만들었다. 축소 실험 기록에 고른 분포로는 드문 값이 필요한 과제의 반례를 찾지 못했다는 근거가 있었는데도, 작게 끝내려고 결정으로 적지 않고 골랐다. 메인테이너가 리뷰에서 짚었다 | 경계값과 작은 값 쪽으로 기우는 분포를 넣고 테스트로 묶었다. 바뀐 코드는 별도 에이전트에게 다시 비교받았다. 단순화를 고를 때는 그것을 반박하는 근거를 이미 읽지 않았는지 보고, 고른다면 말한다 |
| 2026-12-16 | #73 | 계획에 없던 운영 변경으로 이슈 구현 방식을 도중에 바꿨다. 메인테이너가 한 에이전트가 테스트와 구현을 함께 쓰는 것을 짚었다. 에이전트의 권고는 독립 에이전트가 반박하고 판단해 일곱 곳을 고쳤다(Q335~Q350) | 동결 범위 안에서 규칙 문장과 절차만 넣고 #51부터 적용한다. 에이전트 명세와 hook은 holdout 41번으로 남겨 0.1.0을 닫은 뒤 정한다 |

## 닫을 때 계산할 것

모두 git과 GitHub에서 계산합니다. 손으로 세지 않습니다.

- 기간: 시작일부터 출시 태그의 날짜까지.
- 계획한 이슈와 닫을 때의 이슈: 도중에 더한 이슈 수, 그 가운데 목표 항목을 댈 수 없었던 것(0이어야 함).
- 이슈마다 걸린 시간: 처음 연결된 PR을 연 때부터 이슈를 닫은 때까지.
- 다시 연 이슈 수: 이슈를 닫았는데 `release check`에 항목이 남은 경우.
- PR 수, 이슈를 닫지 않은 PR 수.
- holdout에 더한 줄 수(35번 이후)와 동결 예외로 `tools/`를 고친 PR 수.
- `results/`에 `fail`로 기록된 측정 수.
- 리뷰가 찾은 테스트 빈틈 수: 진행 기록에서 메인테이너가 리뷰로 찾은, 테스트가 걸렀어야 할 빈틈의 줄 수를 테스트와 구현을 나누기 전(#48~#50)과 뒤(#51부터)로 나눠 셉니다(`docs/how-we-work.md`의 "이슈 하나를 구현하기"). 비교 실험이 아니라 세기만 합니다.
  - 회고에서 이 수를 보고 holdout 41번의 장치를 만들지 정합니다. 빈틈이 줄지 않았다면 만들지 않고 절차부터 다시 봅니다.
  - 만들기로 하면 다음 마일스톤의 이슈로 승인받아 진행합니다. 고칠 곳은 `.claude/agents/`의 명세 셋(테스트, 구현, 유사성 검토), 구현 명세의 테스트 경로 쓰기를 막는 hook과 그 hook이 부를 `tools/`의 명령, 명세만으로 모자랄 때의 `.claude/skills/`, `.gitignore`(`.claude/` 일부 추적), `ssot/layout.json`과 다시 렌더한 `docs/repo-layout.md`, `CLAUDE.md`의 가리키는 줄, AGENTS.md 규칙 문장의 검사 표시, holdout 41번의 결말입니다.

## 회고

닫을 때 메인테이너와 함께 채웁니다. 잘 된 것, 안 된 것, 다음 마일스톤에서 바꿀 운영 규칙입니다. 바꾸기로 한 것은 규칙 문장이나 holdout으로 옮기고, 여기에는 어디로 옮겼는지만 적습니다.
