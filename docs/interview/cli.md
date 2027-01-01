<!-- 생성됨: ssot/interview/ → dotnet tasks.cs -- interview render. 직접 편집하지 마세요. -->
# CLI와 리포트

결정 25개입니다. [색인으로](README.md)

<a name="q10"></a>
## Q10. 협업 계층은 CLI부터 제공

`지금 유효` · 2026-12-08 · 메인테이너가 정함

**질문:** 협업 계층을 어떤 경로로 먼저 낼까?

**결정:** dotnet tool CLI와 짧은 에이전트 문서를 먼저 내고, MCP 서버는 나중에 같은 계약을 감싼다.

**이유:** CLI는 여러 에이전트와 CI의 공통분모다. 문서를 짧게 두는 것은 큰 스킬 파일이 비용만 늘린다는 연구 결과를 따른 것이다.

**배경:** 협업 계층을 코딩 에이전트와 CI에 어떤 경로로 먼저 제공할지 정해야 했다. 에이전트마다 지원하는 연결 방식이 달라 공통으로 쓸 수 있는 경로가 필요했다.

**검토한 안**

- **택함:** 종료 코드와 JSON 리포트를 내는 dotnet tool CLI와 짧은 에이전트 문서를 먼저 낸다.
  - 이유: CLI와 종료 코드는 여러 에이전트와 CI가 모두 쓸 수 있다.
- **버림:** MCP 서버도 처음부터 함께 낸다.
  - 이유: CLI 계약이 안정된 뒤 같은 계약을 감싸는 형태로 추가하면 된다.

[색인으로](README.md)

<a name="q93"></a>
## Q93. 실행 ID 없이 실패 서명으로 부르기

`지금 유효` · 2026-12-09 · 메인테이너가 정함

**질문:** 리포트에서 실행과 실패를 무엇으로 부를까?

**결정:** 실행 ID를 두지 않고, 실패는 property ID와 재현 토큰에서 계산한 값으로 부른다.

**이유:** 결정성 약속을 리포트에서도 검사할 수 있기 때문이다.

**배경:** 리포트에서 실행이나 실패를 무엇으로 가리킬지 정해야 했다. 실행마다 무작위나 시각으로 ID를 붙이면 같은 코드와 같은 seed로 돌려도 리포트가 달라진다.

**검토한 안**

- **버림:** 실행마다 무작위 ID나 시각 ID를 붙인다.
- **택함:** 실행 ID를 두지 않고 실패를 property ID와 재현 토큰의 해시로 부르며, 시각은 필드에만 둔다.
  - 이유: 같은 코드와 같은 seed라면 리포트 내용이 바이트 단위로 같아진다.

**관계**

- 이 결정을 참고한 것: [Q97](evidence.md#q97)

[색인으로](README.md)

<a name="q110"></a>
## Q110. 실패 메시지의 순서와 내용

`지금 유효` · 2026-12-09 · 메인테이너가 정함

**질문:** 실패 메시지에 무엇을 어떤 순서로 보일까?

**결정:** property ID, 최소 반례, 예외, 재현 토큰과 재현 방법 한 줄의 순서로 보인다. 값의 길이 상한은 뒤에 없앴고 스택은 [Q451](engine.md#q451)이 다시 정했다.

**이유:** JSON 리포트는 같은 내용을 구조화한 것이므로 문구가 달라도 필드는 같게 맞춘다. 길이 상한의 수치는 근거가 없어 가설로 둔다.

**배경:** 0.1에서 사람이 읽는 실패 메시지에 무엇을 어떤 순서로 보일지 정해야 했다. 0.2에서는 같은 내용을 JSON 리포트로도 낼 계획이었다.

**검토한 안**

- **택함:** property ID, 최소 반례, 예외, 재현 토큰과 붙여 넣을 재현 방법 한 줄의 순서로 보이고, 값 길이에 상한을 두며 스택은 사용자 코드만 남긴다.

**관계**

- 참고한 결정: [Q109](engine.md#q109)
- ADR: [`ADR 0025`](../../ssot/adr/0025-engine-entry.md)
- 커밋: [`1894719`](https://github.com/hhko/Proofmark/commit/1894719)

[색인으로](README.md)

<a name="q232"></a>
## Q232. 증명 판정과 리포트는 얇은 CLI가 담당

`일부 바뀜` · 2026-12-10 · 0.1.0 · 메인테이너가 정함

> **일부를 바꾼 결정:** [Q541](#q541) VSTest를 지원하지 않음

**질문:** 증명 판정을 테스트 프레임워크에 알릴까?

**결정:** 프레임워크에는 통과와 실패만 알리고 판정은 얇은 CLI가 낸다.

**이유:** 예외만으로는 네 판정을 구분해 전할 수 없다.

**배경:** 판정은 통과, 실패, 남은 작업, 증명 아님의 넷인데, 테스트 프레임워크에는 예외로 실패만 전할 수 있다. 병렬로 도는 property들의 결과를 실행이 끝날 때 하나로 모을 자리도 없었다.

**검토한 안**

- **택함:** property마다 결과 파일을 남기고, 0.1에 report와 verify를 하는 얇은 CLI를 둔다
  - 이유: CLI가 먼저라는 기존 결정과 맞고 어떤 러너에서든 같게 돈다
- **버림:** Microsoft.Testing.Platform 확장 하나로 결과를 모은다
  - 이유: 이 플랫폼을 쓰지 않는 VSTest 사용자가 빠지므로, 0.3에서 IDE 표시를 개선하는 일로 둔다

[색인으로](README.md)

<a name="q267"></a>
## Q267. JSON 리포트에는 결정적인 값만

`지금 유효` · 2026-12-14 · 0.1.0 · 메인테이너가 정함

**질문:** JSON 리포트에 무엇을 담을까?

**결정:** 결정적인 값만 담는다.

**이유:** 기준을 그대로 지키면서 에이전트가 읽는 계약을 가장 작게 유지한다. 시각은 git과 CI 기록에 이미 남는다.

**배경:** 0.1 기준은 seed가 같으면 OS가 달라도 JSON 리포트가 바이트 단위로 같아야 한다고 정했다. 그런데 설계 초안은 실행과 머신마다 달라지는 시각, 스택, 예외 메시지를 리포트에 담고 있었다.

**검토한 안**

- **택함:** JSON 리포트에는 결정적인 값만 두고, 시각과 스택과 예외 메시지는 테스트 프레임워크 출력에만 둔다.
  - 이유: 기준을 바꾸지 않아도 되고 에이전트가 읽는 계약이 가장 작다.
- **버림:** 리포트를 결정적인 본문과 메타 정보로 나누고 바이트 동일성은 본문에만 요구한다.
  - 이유: 기준의 정의를 바꿔야 한다.
- **버림:** 경로와 문화권을 맞추는 규칙으로 스택과 메시지를 정규화한다.

**관계**

- 이슈와 PR: [PR #22](https://github.com/hhko/Proofmark/pull/22)

[색인으로](README.md)

<a name="q383"></a>
## Q383. red 기록이 생기기 전의 종료 코드 0

`지금 유효` · 2026-12-17 · 0.1.0 · 메인테이너가 정함

**질문:** red 기록이 생기기 전에는 통과를 어떤 종료 코드로 낼까?

**결정:** #51에서는 0으로 내고, red 기록이 생기는 #52에서 2로 바꾼다.

**이유:** #51에서 종료 코드 셋을 모두 시험할 수 있고, 나중에 바뀌는 지점이 이슈에 남는다.

**배경:** 진입점 초안은 구현 전 실패 기록(red 기록) 없이 통과한 property를 '증명 아님'(종료 코드 2)으로 본다. 그런데 red 기록은 #52에서 만들 예정이라, 리포트를 만드는 #51에서는 0이 나올 수 없었다.

**검토한 안**

- **택함:** #51에서는 통과를 0으로 내고, #52가 red 기록이 없는 통과를 2로 바꾼다.
  - 이유: #51의 테스트가 0, 1, 2를 모두 확인할 수 있고, 바뀌는 지점이 #52의 완료 조건에 드러난다.

**관계**

- 이 결정을 참고한 것: [Q400](github.md#q400)
- 이슈와 PR: [PR #79](https://github.com/hhko/Proofmark/pull/79)
- 인용한 파일: [`src/collab/src/Report.cs`](../../src/collab/src/Report.cs), [`src/collab/tests/Proofmark.Cli.Tests/EvidenceTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/EvidenceTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/ExitCodeTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/ExitCodeTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/Harness.cs`](../../src/collab/tests/Proofmark.Cli.Tests/Harness.cs), [`src/collab/tests/Proofmark.Cli.Tests/SessionTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/SessionTests.cs)

[색인으로](README.md)

<a name="q391"></a>
## Q391. 기본과 다른 seed를 결과에 표시

`지금 유효` · 2026-12-17 · 0.1.0 · 메인테이너가 정함

**질문:** 기본과 다른 seed로 통과한 실행을 표시할까?

**결정:** 쓴 seed를 결과에 적는다.

**이유:** 같은 리포트를 다시 만들려면 그 seed가 필요하다.

**배경:** 탐색으로 찾은 토큰을 재생해 통과하면 seed가 없는 평범한 통과로 기록되었다. 그래서 그 통과가 기본 seed가 아닌 탐색 seed에서 나왔다는 사실이 사라졌다.

**검토한 안**

- **택함:** 기본 seed와 다르면 결과와 리포트에 쓴 seed를 적는다.
  - 이유: 같은 리포트를 다시 만들려면 그 seed가 필요하다.

**관계**

- 이슈와 PR: [PR #79](https://github.com/hhko/Proofmark/pull/79)
- 인용한 파일: [`src/collab/tests/Proofmark.Cli.Tests/ReportTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/ReportTests.cs), [`src/engine/src/Prop.cs`](../../src/engine/src/Prop.cs)

[색인으로](README.md)

<a name="q393"></a>
## Q393. 열거하지 않은 시퀀스의 형식 이름 제외

`지금 유효` · 2026-12-17 · 0.1.0 · 메인테이너가 정함

**질문:** 열거하지 않은 시퀀스 값을 실패 메시지에 어떻게 적을까?

**결정:** 형식 이름을 보이지 않고 열거하지 않았다고 적는다.

**이유:** 리포트의 바이트가 런타임 버전에 따라 달라지면 안 된다.

**배경:** 반례에 열거하지 않은 시퀀스를 적을 때 런타임 내부 반복기의 형식 이름을 함께 썼다. .NET 버전이 바뀌면 이 이름도 바뀌어, 같은 seed와 코드라도 리포트의 바이트가 달라질 수 있었다.

**검토한 안**

- **택함:** 형식 이름을 빼고 `<sequence, not enumerated>`로만 적는다.
  - 이유: 리포트의 바이트가 런타임 버전에 기대지 않게 하고, 내부 이름은 사용자에게도 쓸모가 없다.

**관계**

- 이슈와 PR: [PR #79](https://github.com/hhko/Proofmark/pull/79)
- 인용한 파일: [`src/engine/src/ValueText.cs`](../../src/engine/src/ValueText.cs), [`src/engine/tests/Proofmark.Tests/ReplayTokenTests.cs`](../../src/engine/tests/Proofmark.Tests/ReplayTokenTests.cs)

[색인으로](README.md)

<a name="q401"></a>
## Q401. red 기록은 --record를 줄 때만 쓰기

`지금 유효` · 2026-12-17 · 0.1.0 · 메인테이너가 정함

**질문:** red 기록을 언제 쓸까?

**결정:** --record를 명시했을 때만 쓴다.

**이유:** 숨은 입력인 환경 변수 대신 명시한 플래그로 동작이 드러나게 한다.

**배경:** 처음 쓴 테스트에서는 `report --project`가 red 기록을 읽는 동시에 이번 실행의 단언 실패를 기록에 썼다. 그런데 증거 기록 초안은 CI가 기록을 읽기만 한다고 정했다.

**검토한 안**

- **택함:** `report --project`는 읽기만 하고, `--record`를 붙였을 때만 red 기록을 쓴다.
  - 이유: 명령만 보고 무엇을 하는지 알 수 있다.
- **버림:** 환경 변수 `CI`가 참이면 쓰지 않는다.
  - 이유: 환경 변수로 동작을 바꾸면 결정성 기준이 막으려는 숨은 입력이 된다.

**관계**

- ADR: [`ADR 0023`](../../ssot/adr/0023-evidence-record.md)
- 인용한 파일: [`src/collab/src/Program.cs`](../../src/collab/src/Program.cs), [`src/collab/src/Report.cs`](../../src/collab/src/Report.cs), [`src/collab/tests/Proofmark.Cli.Tests/ExitCodeTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/ExitCodeTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/Harness.cs`](../../src/collab/tests/Proofmark.Cli.Tests/Harness.cs), [`src/engine/tests/verdict/Bench.cs`](../../src/engine/tests/verdict/Bench.cs), [`src/engine/tests/verdict/RedRecordTests.cs`](../../src/engine/tests/verdict/RedRecordTests.cs)

[색인으로](README.md)

<a name="q403"></a>
## Q403. 관문을 끈 실행에 실패가 있으면 1

`지금 유효` · 2026-12-17 · 0.1.0 · 메인테이너가 정함

**질문:** 관문을 끈 실행의 종료 코드를 무엇으로 할까?

**결정:** 실패가 있으면 1, 없으면 2로 한다.

**이유:** 초안의 2는 '증명됨'이 없다는 뜻이었고, 실패는 남은 작업보다 앞선다.

**배경:** 증거 기록 초안은 '증명됨'의 조건을 확인하는 관문을 끈 실행이 종료 코드 2로 끝난다고 했다. 그 실행에 실패한 property가 있을 때의 종료 코드는 분명하지 않았다.

**검토한 안**

- **택함:** 실패가 있으면 1, 없으면 2로 하고 초안의 문장도 그렇게 다듬는다.
  - 이유: 실패는 언제나 남은 작업보다 앞선다는 #51의 규칙과 맞다.

**관계**

- 인용한 파일: [`src/collab/src/Program.cs`](../../src/collab/src/Program.cs), [`src/engine/tests/verdict/GateTests.cs`](../../src/engine/tests/verdict/GateTests.cs)

[색인으로](README.md)

<a name="q410"></a>
## Q410. red가 없는 property의 다음 할 일 안내

`지금 유효` · 2026-12-17 · 0.1.0 · 메인테이너가 정함

**질문:** red가 없는 property에 무엇을 안내할까?

**결정:** report가 다음 할 일을 알려 주고 튜토리얼에 예를 싣는다.

**이유:** '증명 아님'은 정직한 판정이고, 빠져 있던 것은 사용자가 다음에 무엇을 할지 아는 길이다.

**배경:** 기본값을 돌려주는 stub에서 우연히 통과하는 property는 red를 얻지 못해, 구현한 뒤에도 '증명 아님'과 종료 코드 2로 남는다고 메인테이너가 지적했다. 그 property를 어기는 stub으로 바꾸면 red를 얻을 수 있지만, 이 방법을 안내하는 곳이 없었다.

**검토한 안**

- **택함:** 판정은 그대로 두고, `report`가 다음 할 일을 한 줄로 알리며 튜토리얼에 두 번째 stub의 예를 싣는다.
  - 이유: 판정을 받은 사람이 다음에 할 일을 알게 된다.
- **버림:** 이런 property를 '증명됨'으로 바꾼다.
  - 이유: stub과 올바른 구현을 가려내지 못한 property라 잘못된 통과가 된다.

**관계**

- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/collab/src/Report.cs`](../../src/collab/src/Report.cs), [`src/collab/tests/Proofmark.Cli.Tests/OutdatedRedTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/OutdatedRedTests.cs), [`src/engine/tests/verdict/ThreeCaseTests.cs`](../../src/engine/tests/verdict/ThreeCaseTests.cs)

[색인으로](README.md)

<a name="q425"></a>
## Q425. 돌지 않은 property에도 covers 표시

`지금 유효` · 2026-12-18 · 0.1.0 · 메인테이너가 정함

**질문:** 돌지 않은 property에도 covers를 실을까?

**결정:** 싣는다.

**이유:** 연결이 빠지면 0.4.0의 추적 리포트가 증명이 빈 곳을 셀 수 없고, 이 일은 #89의 완료 조건 안에 든다.

**배경:** 일부 테스트만 돌리면 돌지 않은 property가 리포트에 `not-run`으로 나오는데, 여기에는 `covers`가 없었다. 그래서 어느 요구사항의 property가 돌지 않았는지 리포트만으로는 알 수 없었다.

**검토한 안**

- **택함:** ID 목록 파일에도 `covers`를 실어 `not-run` 항목에 `covers`가 나오게 한다.
  - 이유: 요구사항의 증명이 빈 곳을 리포트에서 볼 수 있다.

**관계**

- 이슈와 PR: [PR #95](https://github.com/hhko/Proofmark/pull/95)
- 인용한 파일: [`src/collab/src/Report.cs`](../../src/collab/src/Report.cs), [`src/collab/tests/Proofmark.Cli.Tests/RequirementTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/RequirementTests.cs), [`src/engine/src/ResultFiles.cs`](../../src/engine/src/ResultFiles.cs)

[색인으로](README.md)

<a name="q490"></a>
## Q490. 돌지 않은 property도 리포트에

`지금 유효` · 2026-12-20 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 테스트 실행이 읽었지만 property가 하나도 돌지 않은 테스트 어셈블리를 어떻게 할까? 그 어셈블리가 참조하는 라이브러리는?

**결정:** 읽은 테스트 어셈블리와 그것이 참조하는(직접이든 건너서든) 라이브러리의 property는 돌지 않아도 리포트에 나온다.

**배경:** property가 모두 걸러지거나 무시된 테스트 프로젝트가 리포트에서 통째로 사라지고 성공으로 끝났다.

**관계**

- 이슈와 PR: [#187](https://github.com/hhko/Proofmark/issues/187)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/collab/src/Evidence.cs`](../../src/collab/src/Evidence.cs), [`src/collab/src/Report.cs`](../../src/collab/src/Report.cs), [`src/collab/tests/Proofmark.Cli.Tests/KeptResultsCommandTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/KeptResultsCommandTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/KeptResultsLibraryTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/KeptResultsLibraryTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/KeptResultsTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/KeptResultsTests.cs), [`src/engine/gen/LibraryBlocks.cs`](../../src/engine/gen/LibraryBlocks.cs), [`src/engine/gen/PropositionGenerator.cs`](../../src/engine/gen/PropositionGenerator.cs), [`src/engine/src/PropertyRegistry.cs`](../../src/engine/src/PropertyRegistry.cs), [`src/engine/src/ResultFiles.cs`](../../src/engine/src/ResultFiles.cs)

[색인으로](README.md)

<a name="q492"></a>
## Q492. 판정을 흐리는 인자

`지금 유효` · 2026-12-20 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** `proofmark test`에 옛 빌드를 쓰거나 실패를 숨기는 인자를 주면 어떻게 할까?

**결정:** 지금 빌드하지 않거나 실패를 숨기는 인자를 거부한다.

**배경:** `--no-build`로 옛 빌드를 판정하거나 종료 코드를 무시하게 해 실패를 숨겨도 "증명됨"이 나왔다.

**관계**

- 이슈와 PR: [#188](https://github.com/hhko/Proofmark/issues/188)

[색인으로](README.md)

<a name="q533"></a>
## Q533. CLI 출력의 인코딩

`지금 유효` · 2026-12-24 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** CLI의 출력을 어떤 인코딩으로 쓸까?

**결정:** 읽는 쪽으로 가른다. 리디렉션된 흐름은 BOM 없는 UTF-8 바이트로, 콘솔에 바로 쓰는 흐름은 그 콘솔에서 글자가 바르게 보이게 쓴다. 콘솔의 코드 페이지는 바꾸지 않는다.

**이유:** 같은 출력을 프로그램은 바이트로, 사람은 글자로 읽는다. 사람에게 코드 페이지를 바꾸라고 문서로 안내하면 문제가 사용자에게 넘어간다.

**배경:** CLI는 늘 UTF-8 바이트를 써서, 코드 페이지가 949인 콘솔에서 CLI 자신의 한글이 깨졌다. 에이전트와 CI는 파이프로 읽으므로 UTF-8이 맞다.

**검토한 안**

- **택함:** 읽는 쪽으로 가름
- **버림:** 늘 UTF-8로 쓰고 문서로 안내
- **버림:** 콘솔의 코드 페이지를 바꿈

**관계**

- 이슈와 PR: [#221](https://github.com/hhko/Proofmark/issues/221)

[색인으로](README.md)

<a name="q541"></a>
## Q541. VSTest를 지원하지 않음

`지금 유효` · 2026-12-25 · 0.1.0 · 위임받아 에이전트가 정함(메인테이너가 출시 전에 굳이 지원해야 하는지 물었고, 에이전트가 정함)

**질문:** `proofmark test`가 VSTest로 도는 프로젝트도 지원할까?

**결정:** Microsoft.Testing.Platform만 지원한다. VSTest면 테스트를 돌리기 전에 멈추고 바꿀 설정을 알린다. 엔진은 막지도 지원한다고 적지도 않는다.

**이유:** 두 실행 방식을 계속 함께 확인하지 않아도 된다. 나중에 더하기는 쉽고 약속한 뒤 빼기는 어렵다. [Q232](#q232)가 플랫폼 확장을 버린 까닭(VSTest 사용자가 빠짐)은 이제 맞지 않지만, CLI가 판정을 내는 결론은 그대로다.

**배경:** 아직 출시하지 않아 지킬 사용자가 없다. MSTest, xUnit v3, NUnit, TUnit이 모두 이 플랫폼에서 돌고, Microsoft는 MSTest에 이쪽 실행기를 권한다. `dotnet test`의 기본값은 아직 VSTest다.

**검토한 안**

- **택함:** Microsoft.Testing.Platform만
- **버림:** 둘 다 지원한다
  - 이유: 보호와 사본을 두 방식에서 계속 확인해야 한다

**관계**

- 이 결정이 일부를 바꾼 것: [Q232](#q232)
- 이슈와 PR: [#226](https://github.com/hhko/Proofmark/issues/226), [#236](https://github.com/hhko/Proofmark/issues/236)

[색인으로](README.md)

<a name="q579"></a>
## Q579. 증명하지 않은 까닭의 이름

`일부 바뀜` · 2026-12-28 · 0.1.0 · 위임받아 에이전트가 정함

> **일부를 바꾼 결정:** [Q604](#q604) 호스트를 죽이지 않은 예외의 까닭

**질문:** 새 방법이 거르는 실패를 리포트에 어떤 까닭으로 적을까?

**결정:** JSON의 `reason`에 다섯을 더한다: `not-called`(제품을 부르지 않았다), `only-time`(걸린 시간만 보고 실패했다), `endless`(끝나지 않아 끊었다), `crashed`(프로세스를 끝냈다), `not-compared`(원래 코드와 견주지 못했다). 견줬다는 표시가 없는 실패는 세지 않는다.

**배경:** 있던 이름으로는 약한 테스트와 도구가 견주지 못한 것을 가를 수 없었다. 사용자는 까닭에 따라 고칠 곳이 다르다.

**관계**

- 참고한 결정: [Q556](evidence.md#q556)
- 이 결정을 참고한 것: [Q582](evidence.md#q582), [Q584](evidence.md#q584), [Q586](evidence.md#q586), [Q605](#q605), [Q607](evidence.md#q607), [Q614](evidence.md#q614), [Q687](evidence.md#q687), [Q688](evidence.md#q688)
- 이슈와 PR: [#237](https://github.com/hhko/Proofmark/issues/237), [#245](https://github.com/hhko/Proofmark/issues/245), [#246](https://github.com/hhko/Proofmark/issues/246), [#268](https://github.com/hhko/Proofmark/issues/268), [#273](https://github.com/hhko/Proofmark/issues/273)
- 인용한 파일: [`src/collab/tests/Proofmark.Cli.Tests/RejectionReportTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/RejectionReportTests.cs)

[색인으로](README.md)

<a name="q587"></a>
## Q587. 멈춘 stub 호스트를 알아보는 기준

`지금 유효` · 2026-12-28 · 0.1.0 · 위임받아 에이전트가 정함(배수와 1분은 가설이다. Q577과 함께 확정한다)

**질문:** stub 호스트가 끝나지 않을 때, 멈춘 것인지 오래 걸리는 것인지를 무엇으로 가릴까?

**결정:** property가 하나도 시작하거나 끝나지 않은 시간으로 가린다. 그 시간이 `dotnet test`가 걸린 시간의 세 배(적어도 1분)를 넘으면 끊는다.

**이유:** 나아가는 동안에는 결과가 나온다. 틀린 코드가 만든 끝없는 반복은 나아가지 않으므로 그대로 걸린다. 조금씩 나아가기만 하는 호스트의 전체 시간에는 한도가 없다. 시간 표에서 확인한다.

**배경:** 새 방법은 느린 property를 여러 번 되풀이한다. 전체 시간으로 끊으면 잘 나아가던 호스트도 끊겨, 맞는 property가 증명을 잃는다.

**검토한 안**

- **택함:** 나아가지 않은 시간으로 가린다
- **버림:** 전체 시간으로 가린다
  - 이유: 느린 앱에서 맞는 property가 판정 없이 끝난다
- **버림:** 끊지 않는다
  - 이유: 준비 코드가 끝없이 돌면 명령이 끝나지 않는다

**관계**

- 참고한 결정: [Q577](evidence.md#q577)
- 이 결정을 참고한 것: [Q597](evidence.md#q597)
- 이슈와 PR: [#246](https://github.com/hhko/Proofmark/issues/246), [#275](https://github.com/hhko/Proofmark/issues/275)

[색인으로](README.md)

<a name="q589"></a>
## Q589. 사본을 뜰 때까지 테스트를 붙잡기

`지금 유효` · 2026-12-28 · 0.1.0 · 위임받아 에이전트가 정함(10초는 가설이다. 붙잡는 시간을 재어 Q577과 함께 확정한다)

**질문:** stub 호스트가 쓸 자료 파일의 사본을, 그 파일을 바꿀 수 있는 사용자의 테스트와 겹치지 않게 뜨려면 어떻게 할까?

**결정:** 사용자의 테스트 앱은 뜨자마자 멈춰 서서, 자료 파일과 허락한 폴더의 사본이 만들어질 때까지 기다린다. 10초가 지나면 기다리지 않고 시작한다.

**이유:** 테스트의 코드가 돌기 전에 뜬 사본은 늘 같다. 기다리는 것은 자료 파일의 복사뿐이고, 코드 파일은 그 뒤에 읽는다. 10초를 넘긴 앱에서는 그 뒤에 바뀐 파일을 앞 실행이 남긴 것으로 세므로, 틀린 증명은 나오지 않는다.

**배경:** 사본은 테스트가 도는 동안 만들어졌다. 테스트가 파일을 먼저 바꾸면 사본에 그 내용이 들어가, 같은 코드의 판정이 실행마다 달라졌다. DB를 허락한 앱에서 맞는 property 하나가 그렇게 증명을 잃었다.

**검토한 안**

- **택함:** 사본이 만들어질 때까지 테스트를 붙잡는다
- **버림:** 지금처럼 테스트와 함께 뜬다
  - 이유: 판정이 때에 달린다
- **버림:** 테스트가 끝난 뒤에 뜬다
  - 이유: 테스트가 쓴 답이 사본에 들어가고, 미리 세우는 이득도 없다
- **버림:** 테스트를 시작하기 전에 CLI가 먼저 뜬다
  - 이유: `dotnet test`가 빌드한 뒤에야 파일이 정해진다

**관계**

- 참고한 결정: [Q577](evidence.md#q577)
- 이 결정을 참고한 것: [Q592](#q592), [Q595](#q595)
- 이슈와 PR: [#237](https://github.com/hhko/Proofmark/issues/237), [#275](https://github.com/hhko/Proofmark/issues/275)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q590"></a>
## Q590. 되풀이할 때 부를 테스트

`지금 유효` · 2026-12-28 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 틀린 코드와 원래 코드에서 property를 되풀이할 때, 같은 앱의 다른 테스트도 함께 돌릴까?

**결정:** 돌리지 않는다. 되풀이할 property의 테스트와 그 준비 코드만 이름으로 골라 부른다. 고를 수 없는 앱에서만 모두 부르고, 그때만 다른 테스트가 멈춘 실패를 버린다([Q586](evidence.md#q586)).

**이유:** 이웃이 돌지 않으면 이웃이 남긴 것도 없으므로, 잃는 증명 없이 틀린 증명을 막는다. 보통의 테스트가 느린 xUnit 앱에서 테스트 뒤의 시간이 5.0초에서 0.2초로 줄었다. 고를 이름은 CLI가 빌드에서 읽고 첫 실행이 그 이름을 시험하므로, 이름이 다른 테스트는 거르지 않고 다시 돈다.

**배경:** xUnit과 TUnit 앱은 되풀이할 때마다 보통의 테스트까지 모두 다시 돌았다. 5초 걸리는 테스트가 있는 앱은 그만큼 더 기다렸다. 게다가 정리 코드가 틀린 코드에서 예외로 끝나면 [Q586](evidence.md#q586) 때문에 맞는 property가 증명을 잃었다. CI에서 떨어진 테스트 여럿이 그런 모양이었다.

**검토한 안**

- **택함:** 필요한 property의 테스트만 부른다
- **버림:** 지금처럼 모두 부르고, 다른 테스트가 멈춘 실패를 버린다
  - 이유: 맞는 property가 증명을 잃고 느리다
- **버림:** 모두 부르고, 제 정리 코드의 예외만 가려낸다
  - 이유: 예외가 어느 테스트의 것인지 늘 알 수는 없고 시간은 그대로다
- **버림:** 엔진이 프레임워크마다 어댑터를 둔다
  - 이유: 프레임워크와 무관하다는 결정을 깬다

**관계**

- 참고한 결정: [Q577](evidence.md#q577), [Q586](evidence.md#q586)
- 이슈와 PR: [#275](https://github.com/hhko/Proofmark/issues/275), [#276](https://github.com/hhko/Proofmark/issues/276), [#303](https://github.com/hhko/Proofmark/issues/303)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q592"></a>
## Q592. 프로세스를 나열하는 앱이 있을 때

`지금 유효` · 2026-12-28 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 한 앱의 테스트가 프로세스를 나열하면, 다른 앱의 stub 호스트는 미리 세워도 될까?

**결정:** 세우지 않는다. 이번에 빌드한 테스트 프로젝트나 그것이 참조하는 프로젝트 가운데 하나라도 프로세스를 나열하면, 모든 앱의 stub 호스트를 `dotnet test`가 끝난 뒤에 세운다. 다른 프로그램을 띄우기만 하는 앱은 제 stub 호스트만 늦게 세운다.

**이유:** `dotnet test`는 앱을 띄우기 전에 모두 빌드하므로, 첫 앱이 뜰 때 모든 앱의 코드를 볼 수 있다. 그 솔루션은 겹쳐서 버는 시간을 잃지만 사용자의 테스트는 바뀌지 않는다.

**배경:** 앱마다 제 코드만 보고 정했더니, 프로세스를 나열하는 앱이 다른 앱의 stub 호스트를 보았다. 이름이 같은 프로세스가 둘이 되어 사용자의 테스트 결과가 달라질 수 있다.

**검토한 안**

- **택함:** 하나라도 나열하면 모두 늦게 세운다
- **버림:** 앱마다 제 코드만 본다
  - 이유: 다른 앱의 stub 호스트가 보인다
- **버림:** stub 호스트의 이름을 바꾼다
  - 이유: 같은 실행 파일을 띄워야 하고, 나열하는 코드는 이름만 보지 않는다

**관계**

- 참고한 결정: [Q589](#q589)
- 이슈와 PR: [#275](https://github.com/hhko/Proofmark/issues/275)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q595"></a>
## Q595. CLI가 스레드를 쓰는 방법

`지금 유효` · 2026-12-28 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** `proofmark test`가 테스트 앱 여러 개를 함께 다룰 때 스레드를 어떻게 쓸까?

**결정:** 기다리는 일은 제 스레드에서 하고, 스레드 풀은 계산만 한다. 앱의 연락을 듣는 스레드가 하나, 연락마다 하나, 준비하는 앱마다 하나, 뜨기를 기다리는 stub 호스트마다 하나다. CLI에서는 PLINQ를 쓰지 않는다.

**이유:** 기다리는 일이 풀에 없으면 계산이 밀려도 연락을 제때 받는다. 고친 뒤에는 CPU를 가득 채워도 연락이 0.1초 안에 닿았고, 앱 아홉 개짜리 솔루션이 32초에서 25\~28초로 줄었다.

**배경:** 앱 여러 개를 함께 준비하면 PLINQ가 풀의 자리를 붙잡은 채 다른 자리를 기다려 준비가 10초 가까이 멈췄다. 그동안 앱의 연락을 받지 못해, 맞는 property가 stub을 하나도 받지 못했다. 바쁠 때 여덟 번 가운데 일곱 번 그랬다.

**검토한 안**

- **택함:** 기다림은 제 스레드, 계산만 풀
- **버림:** 앱이 더 오래 기다리게 한다
  - 이유: 풀이 밀리는 만큼 사용자의 테스트가 늦어진다
- **버림:** 풀의 최소 스레드 수를 늘린다
  - 이유: 얼마나 늘려야 하는지가 앱의 수와 컴퓨터에 달린다

**관계**

- 참고한 결정: [Q589](#q589)
- 이슈와 PR: [#275](https://github.com/hhko/Proofmark/issues/275)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q604"></a>
## Q604. 호스트를 죽이지 않은 예외의 까닭

`지금 유효` · 2026-12-28 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 틀린 코드에서 스택이 넘치거나 사례가 띄운 스레드가 예외로 끝난 property의 까닭을 무엇이라고 적을까?

**결정:** `threw`로 적고 그 예외의 이름을 보인다. `crashed`는 호스트가 정말로 죽었을 때만 쓴다.

**이유:** 무슨 일이 일어났는지를 예외의 이름이 더 정확히 말한다. 어느 쪽이든 거부로 세지 않는 것은 같다.

**배경:** 전에는 이런 일이 프로세스를 끝냈으므로 까닭이 `crashed`였다. 지금은 스택이 넘치기 전에 멈추고 스레드의 예외를 그 사례의 것으로 받으므로 호스트가 죽지 않는다.

**검토한 안**

- **택함:** `threw`와 예외의 이름
- **버림:** 전처럼 `crashed`
  - 이유: 죽지 않은 것을 죽었다고 말한다

**관계**

- 이 결정이 일부를 바꾼 것: [Q579](#q579)
- 참고한 결정: [Q548](evidence.md#q548)
- 이슈와 PR: [#273](https://github.com/hhko/Proofmark/issues/273)

[색인으로](README.md)

<a name="q605"></a>
## Q605. stub 실행에 없는 옛 파일을 말한다

`지금 유효` · 2026-12-28 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 고정된 자리의 옛 파일을 읽는 property는, 테스트가 그 파일을 고치면 stub 실행에서 통과하지 못한다. 까닭을 무엇이라고 말할까?

**결정:** 까닭을 `blocked`로 적고, 읽으려던 파일의 이름과 그 폴더를 허락하는 설정을 보인다. 단언에 닿지 못한 실패는 원래 코드에서 한 번 더 돌려, 거기서 통과하면 그 파일은 까닭이 아니므로 전처럼 예외를 말한다. 픽스처가 그 파일을 읽다 실패해도 같은 까닭을 말한다.

**이유:** 비우고 시작하는 규칙은 틀린 증명됨을 막으므로 그대로 둔다. 고칠 것은 말이다. 원래 코드에서 한 번 더 돌리는 비용은 그런 파일을 읽고 단언에 닿지 못한 property에만 든다.

**배경:** stub 실행은 이 명령 안에 바뀐 파일을 비운 채로 시작한다. 앞 실행이 남긴 것이 판정에 닿지 않게 하려는 것이다. 개발용 SQLite 파일처럼 옛 내용이 있어야 도는 맞는 property는 증명되지 않는데, 까닭이 예외로만 나와 사용자가 무엇을 고칠지 알 수 없었다.

**검토한 안**

- **택함:** 파일과 설정을 말한다
- **버림:** 예외만 말한다
  - 이유: 사용자는 우리가 파일을 비웠다는 것을 알 길이 없다
- **버림:** 옛 내용을 넣어 준다
  - 이유: 구현 실행이 이미 고쳐 명령 전의 내용이 남아 있지 않다. 남긴 것을 넣으면 앞 실행이 판정에 닿는다

**관계**

- 참고한 결정: [Q539](evidence.md#q539), [Q579](#q579)
- 이 결정을 참고한 것: [Q607](evidence.md#q607), [Q614](evidence.md#q614)
- 이슈와 PR: [#237](https://github.com/hhko/Proofmark/issues/237)

[색인으로](README.md)

<a name="q682"></a>
## Q682. 보통 테스트는 답을 보인 뒤에 이어서 돌린다

`일부 바뀜` · 2026-12-31 · 0.1.0 · 위임받아 에이전트가 정함

> **일부를 바꾼 결정:** [Q685](mission.md#q685) 백 배의 시간은 명령이 끝날 때까지 센다

**질문:** 켜 둔 프로그램으로 판정할 때 property가 아닌 보통 테스트는 어떻게 하는가?

**결정:** 요구사항의 답을 먼저 보이고, 보통 테스트를 이어서 돌린 뒤 종료 코드를 낸다. 보통 테스트가 실패하면 지금처럼 1로 끝난다. 백 배는 답이 나올 때까지의 시간이다. 보통 테스트를 빼는 선택을 두고, 뺐으면 몇 개를 돌리지 않았는지 알린다. 있는지 확실하지 않으면 있는 것으로 본다.

**이유:** 종료 코드의 뜻을 좁히면 사용자의 CI가 실패를 놓친다. 대가로, 보통 테스트가 있는 프로젝트는 명령이 끝날 때까지는 백 배가 아니다. 테스트 55개를 새로 띄워 돌리면 1.7\~2.2초, 켜 둔 채 다시 돌리면 0.08\~0.14초였다(한 컴퓨터, xUnit, NUnit, TUnit).

**배경:** 지금 명령은 `dotnet test`를 돌리므로 보통 테스트의 실패도 알린다. 켜 둔 프로그램의 시제품은 property만 다시 돌린다. 이대로 켜면 보통 테스트가 깨졌는데 0으로 끝날 수 있다. 기준 앱에 보통 테스트가 없어 측정에서는 드러나지 않았다.

**검토한 안**

- **택함:** 답을 먼저 보이고 보통 테스트를 이어서 돌린다
- **버림:** 보통 테스트를 돌리지 않는다
  - 이유: 실패를 알리던 명령이 조용히 0으로 끝난다
- **버림:** 보통 테스트가 끝난 뒤에 함께 답한다
  - 이유: 요구사항의 답이 사용자의 테스트만큼 늦어진다
- **버림:** 보통 테스트도 켜 둔 채 다시 돌린다
  - 이유: 앞 실행이 남긴 상태를 사용자의 테스트가 볼 수 있다. 결과가 같은지 센 뒤에 정한다

**관계**

- 참고한 결정: [Q675](measurement.md#q675), [Q679](mission.md#q679)
- 이슈와 PR: [#357](https://github.com/hhko/Proofmark/issues/357)
- 인용한 파일: [`src/collab/benchmarks/speed/Results.cs`](../../src/collab/benchmarks/speed/Results.cs), [`src/collab/tests/Proofmark.Cli.Tests/RejectionCommandTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/RejectionCommandTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/SpeedBenchmarkTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/SpeedBenchmarkTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/SpeedRecordTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/SpeedRecordTests.cs)

[색인으로](README.md)
