<!-- 생성됨: ssot/interview/ → dotnet tasks.cs -- interview render. 직접 편집하지 마세요. -->
# 생성기와 축소

결정 13개입니다. [색인으로](README.md)

<a name="q9"></a>
## Q9. 선택 기록을 줄이는 축소 방식

`지금 유효` · 2026-12-08 · 메인테이너가 정함

**질문:** 엔진의 축소 방식을 무엇으로 할까?

**결정:** 생성하며 내린 선택의 기록(choice sequence)을 줄이는 방식으로 한다.

**이유:** 결정성과 회귀 기억이라는 강점에 바로 이어지고, Select, SelectMany, Where 뒤에서도 축소가 유지된다. 높은 구현 난도는 축소 벤치마크를 통과 조건으로 두어 관리한다.

**배경:** 실패한 입력을 작은 반례로 줄이는 방식은 엔진의 핵심 설계라 먼저 정해야 했다. 생성 중의 선택을 기록해 줄이는 방식과, 옮겨 올 수 있는 코드가 있는 통합 rose tree가 후보였다.

**검토한 안**

- **택함:** 생성하며 내린 선택을 기록하고 그 기록을 줄이는 choice sequence 방식을 논문 기반으로 새로 설계한다.
  - 이유: 선택 기록이 그대로 재현 키와 회귀 기억이 된다.
- **버림:** fsharp-hedgehog의 통합 rose tree를 옮겨 온다.
  - 이유: 빠르게 만들 수 있지만 SelectMany 뒤의 축소가 약하고 결정적인 회귀 기록이 어렵다.

[색인으로](README.md)

<a name="q22"></a>
## Q22. 생성기 작성 방식 결정을 로드맵 뒤로

`지금 유효` · 2026-12-08 · 메인테이너가 정함

**질문:** 생성기를 LINQ, 명령형 draw, 타입 기반 가운데 어떻게 쓰게 할까?

**결정:** 메인테이너의 요청으로 로드맵과 출시 기준을 먼저 쓰고 미뤘다가, `Gen<T>` 하나에 명령형 Draw와 LINQ를 함께 두고 문서는 명령형을 앞세우기로 했다(`ADR 0024`).

**이유:** 세부 API보다 전체 계획과 1.0의 점검 기준이 먼저 있어야 한다고 보았다.

**배경:** 생성기를 작성하는 방식은 엔진의 첫 API라서 LINQ 조합, 명령형 draw, 타입 기반 자동 생성을 비교해 물었다. 메인테이너는 API를 정하기 전에 전체 로드맵과 1.0 출시 기준을 먼저 쓰자고 답했다.

**검토한 안**

- **버림:** MVP부터 Gen\<T>의 LINQ 조합과 명령형 draw를 함께 제공하고 타입 기반 자동 생성은 뒤로 미룬다.
  - 이유: 로드맵에서 마일스톤의 범위를 정한 뒤로 결정을 미뤘다.
- **택함:** 전체 로드맵과 1.0 출시 기준을 먼저 쓰고 MVP의 기능을 마일스톤에 배치한다.
  - 이유: 생성기 API 같은 세부는 마일스톤의 위치가 정해진 뒤에 정하는 편이 맞다.

**관계**

- 이 결정을 참고한 것: [Q41](measurement.md#q41), [Q42](measurement.md#q42), [Q98](#q98), [Q101](#q101)
- ADR: [`ADR 0024`](../../ssot/adr/0024-generator-api.md)
- 인용한 파일: [`src/engine/experiments/archive/choice-sequence-shrink/README.md`](../../src/engine/experiments/archive/choice-sequence-shrink/README.md), [`ssot/adr/0024-generator-api.md`](../../ssot/adr/0024-generator-api.md)

[색인으로](README.md)

<a name="q98"></a>
## Q98. 생성기 하나에 명령형과 LINQ 함께

`지금 유효` · 2026-12-09 · 메인테이너가 정함

**질문:** 생성기 API를 몇 가지로 둘까?

**결정:** Gen\<T> 하나에 명령형과 LINQ를 함께 둔다.

**이유:** 같은 선택 기록 위에서 동작하므로 Select로 값을 바꿔도 축소가 망가지지 않고, 두 방식의 축소 품질이 같다.

**배경:** 생성기를 쓰는 방식은 축소 실험을 해 본 뒤 정하기로 미뤄 두었다. 로드맵에는 LINQ 조합과 명령형 draw가 모두 들어 있어, 남은 질문은 둘의 관계였다. 실험에서는 13개 과제를 모두 명령형으로 썼고 불편한 곳이 없었다.

**검토한 안**

- **택함:** Gen\<T> 하나를 명령형과 LINQ 두 방식으로 쓰게 하고, LINQ는 draw 위의 얇은 층으로 만든다.
  - 이유: 축소가 값이 아니라 선택 기록을 줄이므로 두 방식의 축소 품질이 같다.

**관계**

- 참고한 결정: [Q22](#q22)
- 이 결정을 참고한 것: [Q101](#q101)

[색인으로](README.md)

<a name="q100"></a>
## Q100. 축소 구간은 자동으로, API에서는 숨김

`지금 유효` · 2026-12-09 · 메인테이너가 정함

**질문:** 축소에 쓰는 구간을 사용자가 다루게 할까?

**결정:** 엔진이 자동으로 나누고 공개 API에는 두지 않는다.

**이유:** 구간 표시를 빠뜨리면 드러나지 않게 축소 품질이 떨어지므로 사용자에게 맡기지 않는다.

**배경:** 축소 실험에서는 선택 기록의 구간을 손으로 표시했는데, 표시를 빠뜨려도 오류가 나지 않고 축소만 약해졌다. 사용자가 이 구간을 직접 다루게 할지 정해야 했다.

**검토한 안**

- **택함:** Draw마다 엔진이 구간을 자동으로 열고 닫으며 공개 API에는 두지 않고, 손으로 표시할 사례가 실제로 나오면 그때 공개한다.
  - 이유: 사람이든 에이전트든 구간 표시를 잊을 수 없다.

**관계**

- 이 결정을 참고한 것: [Q101](#q101)
- 인용한 파일: [`tools/RepoTools.Tests/InterviewTests.cs`](../../tools/RepoTools.Tests/InterviewTests.cs)

[색인으로](README.md)

<a name="q101"></a>
## Q101. 생성기 API는 튜토리얼로 확인 뒤 확정

`지금 유효` · 2026-12-09 · 메인테이너가 정함

**질문:** 생성기 API 결정을 언제 확정할까?

**결정:** 초안으로 두고 튜토리얼에서 써 본 뒤 확정한다.

**이유:** 튜토리얼 초안을 보고 정한다는 이전 합의를 지키기 위해서다.

**배경:** 생성기 작성 방식은 축소 실험의 하니스와 첫 튜토리얼 초안을 보고 정하기로 합의했었다. 실험은 끝났지만 튜토리얼 초안은 아직 없었다.

**검토한 안**

- **택함:** 지금은 번호 없는 ADR 초안으로 적고, 첫 튜토리얼을 0.1 엔진으로 실제로 써 본 뒤 어색한 곳이 없으면 확정한다.
  - 이유: 어색한 곳이 있으면 그 기록을 근거로 초안을 고칠 수 있다.

**관계**

- 참고한 결정: [Q22](#q22), [Q98](#q98), [Q99](docs.md#q99), [Q100](#q100)

[색인으로](README.md)

<a name="q168"></a>
## Q168. API 요약과 이름 원칙을 0.1에 반영

`지금 유효` · 2026-12-10 · pre-0.1.0 · 메인테이너가 정함

**질문:** 에이전트가 API를 잘못 기억하는 문제를 0.1에서 어떻게 다룰까?

**결정:** 공개 API에서 생성한 요약(llms.txt)과 이름 원칙을 0.1에 넣는다.

**이유:** 공개 API의 이름은 처음 정할 때 가장 싸게 고칠 수 있고, 나중에 바꾸면 사용자 코드가 깨진다.

**배경:** 방법 비교 실험에서 실행 세 번이 CsCheck에 없는 API를 써서 컴파일 오류가 났고, 고치는 데 턴과 토큰을 썼다. 에이전트용 문서는 0.2에 계획되어 있어 0.1에서 이 관찰을 어떻게 다룰지 정해야 했다.

**검토한 안**

- **택함:** 공개 API에서 생성한 한 쪽짜리 요약(llms.txt 형태)과, 흔한 이름을 따르고 중복 이름을 두지 않으며 진단이 실제 이름을 알려 준다는 설계 원칙을 0.1에 넣는다.
  - 이유: 요약을 만드는 비용이 작고, 0.1 사용자 상당수가 에이전트일 것이라 효과가 0.1부터 난다.
- **버림:** 설계 원칙만 0.1에 넣고 API 요약은 0.2에 둔다.
- **버림:** 계획을 바꾸지 않고 관찰만 기록한다.

**관계**

- 참고한 결정: [Q166](repository.md#q166)

[색인으로](README.md)

<a name="q295"></a>
## Q295. 실험 축소기를 새로 쓰기

`지금 유효` · 2026-12-14 · 0.1.0 · 메인테이너가 정함

**질문:** 실험에서 쓴 축소기 코드를 제품으로 옮길까?

**결정:** 옮기지 않고 새로 쓰며, 유사성 검사도 다시 한다.

**이유:** 실험 코드의 API와 지원 범위가 엔진의 설계와 맞지 않는다.

**배경:** 실험 태그에 축소기 코드가 있었다. MPL 라이선스인 Hypothesis의 소스를 열지 않고 썼고 유사성 검사도 통과했다. 하지만 API가 확정 초안과 다르고 async와 병렬 문맥을 다루지 않았다.

**검토한 안**

- **택함:** 실험 코드는 참고만 하고 ADR 0003과 실험 README를 설계 노트로 삼아 새로 쓰며, 별도 에이전트가 유사성 검사를 다시 한다.
  - 이유: 실험의 API가 확정 초안의 Gen\<T>와 Draw와 다르고 async와 병렬 문맥이 빠져 있다.

**관계**

- 이슈와 PR: [PR #65](https://github.com/hhko/Proofmark/pull/65)

[색인으로](README.md)

<a name="q446"></a>
## Q446. 축소 중 같은 실패로 볼 조건

`지금 유효` · 2026-12-19 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 축소하는 동안 무엇을 처음과 같은 실패로 볼까?

**결정:** 예외 형식이 같고 처음 실패와 같은 쪽(본문이나 생성기)에서 던진 실패로 보며, 던진 줄은 비교하지 않는다.

**이유:** 던진 곳을 비교하면 축소 결과가 JIT의 타이밍에 따라 달라져 같은 seed의 결과가 같다는 약속이 깨진다. 본문이 같은 형식의 다른 예외로 옮겨 가도 그것은 여전히 property의 진짜 반례라고 보았다.

**배경:** 축소는 실패를 유지하면서 입력을 줄이는데, 예외 형식만 같으면 다른 버그의 실패로 옮겨 갈 수 있다. 구현을 공격하는 테스트가 이 문제를 찾았고, 테스트 에이전트는 예외를 던진 곳까지 같아야 한다는 규칙을 냈다.

**검토한 안**

- **택함:** 예외 형식이 같고 생성기가 아니라 본문에서 던진 실패를 같은 실패로 보며, 던진 곳은 비교하지 않는다.
  - 이유: 판정이 실행마다 흔들리지 않는다.
- **버림:** 예외를 던진 곳도 같아야 같은 실패로 본다.
  - 이유: Release 빌드에서는 JIT가 실행 도중 인라인을 바꿔, 같은 실패의 던진 곳이 10만 번 중 38%에서 달라졌다.

**관계**

- 이 결정을 참고한 것: [Q449](#q449)
- 이슈와 PR: [PR #110](https://github.com/hhko/Proofmark/pull/110)
- ADR: [`ADR 0024`](../../ssot/adr/0024-generator-api.md)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/engine/src/Gen.cs`](../../src/engine/src/Gen.cs), [`src/engine/src/Prop.cs`](../../src/engine/src/Prop.cs), [`src/engine/tests/Proofmark.Tests/RepeatedFailureTests.cs`](../../src/engine/tests/Proofmark.Tests/RepeatedFailureTests.cs), [`src/engine/tests/Proofmark.Tests/ShrinkTests.cs`](../../src/engine/tests/Proofmark.Tests/ShrinkTests.cs), [`ssot/adr/0024-generator-api.md`](../../ssot/adr/0024-generator-api.md)

[색인으로](README.md)

<a name="q447"></a>
## Q447. 축소가 상한에 닿았음을 알리기

`지금 유효` · 2026-12-19 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 축소가 후보 상한에 닿아 멈추면 사용자에게 알릴까?

**결정:** 반례를 덜 줄였을 수 있다고 실패 메시지에서 알린다.

**배경:** 축소기는 시도할 후보의 수에 상한을 둔다. 상한에 닿아 멈추면 반례가 덜 줄었을 수 있는데, 사용자는 실패 메시지만 보고는 이를 알 수 없었다.

**검토한 안**

- **택함:** 상한에 닿아 멈추면 반례가 최소가 아닐 수 있다고 실패 메시지에서 알린다.

**관계**

- 이슈와 PR: [#54](https://github.com/hhko/Proofmark/issues/54), [PR #110](https://github.com/hhko/Proofmark/pull/110)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/engine/src/Prop.cs`](../../src/engine/src/Prop.cs), [`src/engine/tests/Proofmark.Tests/ShrinkTests.cs`](../../src/engine/tests/Proofmark.Tests/ShrinkTests.cs)

[색인으로](README.md)

<a name="q449"></a>
## Q449. 처음 찾은 실패도 함께 보이기

`지금 유효` · 2026-12-19 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 축소하다 다른 버그로 옮겨 갔을 수 있으면 어떻게 알릴까?

**결정:** 줄인 실패의 메시지가 처음과 다르면 처음 실패의 예외와 토큰도 보인다.

**이유:** 던진 곳을 비교해 옮겨 가는 것을 막을 수 없으므로, 그 대신 메시지에서 드러내기로 했다.

**배경:** 축소는 예외 형식이 같으면 같은 실패로 보므로([Q446](#q446)), 처음 찾은 버그 대신 다른 버그를 최소 반례로 보일 수 있다. 메인테이너는 이를 받아들일지, 실패 메시지에 처음 찾은 실패도 보일지 정하라고 짚었다.

**검토한 안**

- **택함:** 줄인 실패의 메시지가 처음 실패와 다르면 처음 실패의 예외와 재현 토큰도 함께 보인다.
  - 이유: 축소가 다른 버그로 옮겨 갔을 수 있다는 것을 드러낸다.
- **버림:** 다른 버그로 옮겨 갈 수 있음을 알리지 않고 받아들인다.
  - 이유: 처음 찾은 버그 대신 다른 버그만 보일 수 있다.

**관계**

- 참고한 결정: [Q446](#q446)
- 이 결정을 참고한 것: [Q450](#q450)
- 이슈와 PR: [#54](https://github.com/hhko/Proofmark/issues/54), [PR #110](https://github.com/hhko/Proofmark/pull/110)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/engine/src/Prop.cs`](../../src/engine/src/Prop.cs), [`src/engine/tests/Proofmark.Tests/NUnitSample.cs`](../../src/engine/tests/Proofmark.Tests/NUnitSample.cs), [`src/engine/tests/Proofmark.Tests/NUnitTests.cs`](../../src/engine/tests/Proofmark.Tests/NUnitTests.cs), [`src/engine/tests/Proofmark.Tests/ShrinkTests.cs`](../../src/engine/tests/Proofmark.Tests/ShrinkTests.cs)

[색인으로](README.md)

<a name="q450"></a>
## Q450. 실패 메시지는 첫 줄만 비교

`지금 유효` · 2026-12-19 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 같은 버그인데 값만 달라 처음 실패까지 보이는 일을 어떻게 막을까?

**결정:** [Q449](#q449)의 비교를 메시지의 첫 줄로만 한다.

**이유:** 단언 메시지는 둘째 줄부터 사례의 값을 실어, 전체를 견주면 같은 버그도 다르게 보이기 때문이다.

**배경:** 줄인 실패의 메시지가 처음과 다르면 처음 실패도 보이기로 했는데([Q449](#q449)), 실제 튜토리얼을 돌리자 같은 버그에도 그 줄이 붙었다. MSTest 4의 단언 메시지는 첫 줄이 같고 다음 줄부터 그 사례의 값을 싣기 때문이다.

**검토한 안**

- **택함:** 두 실패의 메시지를 첫 줄만 비교한다.
  - 이유: 값이 둘째 줄부터 나오는 단언에서 같은 버그를 다른 실패로 보지 않는다.
- **버림:** 메시지 전체를 비교한다.
  - 이유: 같은 버그인데도 거의 모든 단언 실패에 처음 실패 줄이 붙는다.

**관계**

- 참고한 결정: [Q449](#q449)
- 이슈와 PR: [#54](https://github.com/hhko/Proofmark/issues/54), [PR #110](https://github.com/hhko/Proofmark/pull/110)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/engine/src/Prop.cs`](../../src/engine/src/Prop.cs), [`src/engine/tests/Proofmark.Tests/ShrinkTests.cs`](../../src/engine/tests/Proofmark.Tests/ShrinkTests.cs)

[색인으로](README.md)

<a name="q452"></a>
## Q452. 뽑은 값의 이름 API는 미루기

`지금 유효` · 2026-12-20 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 뽑은 값에 이름을 붙이는 API를 지금 넣을까?

**결정:** 넣지 않고 실패 리포트를 잴 때(`crit:contract.tokens`) 다시 본다.

**이유:** 나중에 더해도 기존 코드를 깨지 않으므로 첫 엔진에서는 미뤘다.

**배경:** 튜토리얼을 첫 엔진으로 써 보니 반례가 뽑은 값을 이름 없이 순서대로만 보여, 값의 뜻은 property 코드를 봐야 알 수 있었다. 생성기 API 결정의 초안이 이런 어색한 점을 확정할 때 항목마다 정하기로 해 두었다.

**검토한 안**

- **택함:** 지금은 넣지 않고, 실패 리포트의 길이와 충분함을 잴 때(`crit:contract.tokens`) 다시 본다.
  - 이유: 이름을 받는 `Draw`는 나중에 더해도 기존 코드를 깨지 않는다.
- **버림:** 이름을 받는 `Draw`를 첫 엔진에 넣는다.
  - 이유: 나중에 더해도 되므로 지금 넣을 필요가 없다.

**관계**

- 이슈와 PR: [PR #121](https://github.com/hhko/Proofmark/pull/121)
- ADR: [`ADR 0024`](../../ssot/adr/0024-generator-api.md)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`ssot/adr/0024-generator-api.md`](../../ssot/adr/0024-generator-api.md)

[색인으로](README.md)

<a name="q453"></a>
## Q453. 소수(decimal) 생성기는 미루기

`지금 유효` · 2026-12-20 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 소수(decimal) 생성기를 지금 넣을까?

**결정:** 넣지 않고 자동 도출이 decimal을 다룰 때 정한다.

**이유:** 나중에 더해도 기존 코드를 깨지 않으므로 첫 엔진에서는 미뤘다.

**배경:** 튜토리얼을 첫 엔진으로 써 보니 소수 생성기가 없어 금액을 정수를 100으로 나눠 만들어야 했다. 금액을 다루는 요구사항에서 흔히 나올 모양이라 지금 넣을지 정해야 했다.

**검토한 안**

- **택함:** 지금은 넣지 않고, 타입에서 생성기를 자동으로 도출하는 기능이 `decimal`을 다룰 때 정한다.
  - 이유: 생성기를 더하는 일은 기존 코드를 깨지 않는다.
- **버림:** 첫 엔진에 소수 생성기를 넣는다.
  - 이유: 나중에 더해도 되므로 지금 넣을 필요가 없다.

**관계**

- 이슈와 PR: [PR #121](https://github.com/hhko/Proofmark/pull/121)
- ADR: [`ADR 0024`](../../ssot/adr/0024-generator-api.md)
- 인용한 파일: [`ssot/adr/0024-generator-api.md`](../../ssot/adr/0024-generator-api.md)

[색인으로](README.md)
