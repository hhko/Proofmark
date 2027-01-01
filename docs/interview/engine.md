<!-- 생성됨: ssot/interview/ → dotnet tasks.cs -- interview render. 직접 편집하지 마세요. -->
# 엔진

결정 37개입니다. [색인으로](README.md)

<a name="q19"></a>
## Q19. 엔진은 테스트 프레임워크와 무관

`지금 유효` · 2026-12-08 · 메인테이너가 정함

**질문:** 테스트 프레임워크와 어떻게 연결할까?

**결정:** 엔진은 프레임워크와 무관하게 두고 MVP에는 어댑터를 두지 않는다.

**이유:** 예외를 던지는 방식만으로 여러 프레임워크에서 돌고 CsCheck도 같은 방식을 쓴다. JSON 리포트와 종료 코드는 협업 CLI가 맡는다.

**배경:** 엔진을 xUnit, NUnit, MSTest, TUnit 같은 테스트 프레임워크와 어떻게 연결할지 정해야 했다. 프레임워크마다 어댑터를 만들면 MVP의 범위가 늘어난다.

**검토한 안**

- **택함:** 엔진은 프레임워크에 의존하지 않고 실패하면 예외를 던지며, 어댑터는 MVP 뒤로 미룬다.
  - 이유: 어느 프레임워크에서든 연동 코드 없이 돌아간다.

[색인으로](README.md)

<a name="q107"></a>
## Q107. property 진입점은 속성과 Prop.Check

`지금 유효` · 2026-12-09 · 메인테이너가 정함

**질문:** property의 실행 진입점을 어떻게 표시할까?

**결정:** 테스트 메서드에 특성을 붙이고 그 안에서 Prop.Check를 부른다. 특성의 이름은 뒤에 [Proposition]으로 정했다.

**이유:** 에이전트가 빠뜨려도 생성기가 진단으로 알려 줄 수 있고 표시가 눈에 보인다.

**배경:** property ID를 소스 생성기가 잡기로 했으므로 생성기가 property를 찾을 표시가 필요했다. 테스트 프레임워크에 묶이지 않고 실패하면 예외를 던진다는 결정은 그대로 지켜야 했다.

**검토한 안**

- **택함:** 테스트 메서드에 [Property] 속성을 붙이고 안에서 Prop.Check를 부른다.
  - 이유: 표시가 눈에 보이고, 빠뜨리면 생성기가 진단으로 알려 줄 수 있다.
- **버림:** 속성 없이 Prop.Check 호출만 두고 생성기가 호출 지점을 찾아 인터셉터로 ID를 넣는다.
  - 이유: 쓰기는 가장 짧지만 구현이 복잡하다.

**관계**

- 참고한 결정: [Q95](evidence.md#q95)
- ADR: [`ADR 0025`](../../ssot/adr/0025-engine-entry.md)
- 커밋: [`1894719`](https://github.com/hhko/Proofmark/commit/1894719)

[색인으로](README.md)

<a name="q108"></a>
## Q108. 기본 seed는 property ID의 해시

`지금 유효` · 2026-12-09 · 메인테이너가 정함

**질문:** 기본 seed를 무엇으로 할까?

**결정:** property ID의 해시로 하고, 무작위 탐색은 명시적으로 켤 때만 하며 쓴 seed를 남긴다.

**이유:** 실행마다 결과가 같으면서 property마다 다른 입력을 쓴다. 무작위 탐색은 명시적으로 켤 때만 하고 쓴 seed를 반드시 출력한다.

**배경:** 사용자가 seed를 주지 않았을 때 무엇을 쓸지 정해야 했다. 실행마다 무작위로 정하면 같은 코드가 다른 결과를 낼 수 있어 결정성 약속과 어긋난다.

**검토한 안**

- **버림:** 모든 property가 같은 상수 seed를 쓴다.
- **택함:** property ID의 해시로 seed를 정한다.
  - 이유: 같은 property는 실행마다 같은 입력을 받고, property끼리는 서로 다른 입력을 받는다.
- **버림:** 실행마다 무작위로 정한다.
  - 이유: ADR 0005의 결정성 약속에 어긋난다.

**관계**

- 이 결정을 참고한 것: [Q606](evidence.md#q606)
- ADR: [`ADR 0025`](../../ssot/adr/0025-engine-entry.md)
- 커밋: [`1894719`](https://github.com/hhko/Proofmark/commit/1894719)

[색인으로](README.md)

<a name="q109"></a>
## Q109. 실행 예산 기본값은 가설로

`지금 유효` · 2026-12-09 · 메인테이너가 정함

**질문:** 실행 예산의 기본값을 어떻게 정할까?

**결정:** 근거가 없으므로 가설로 두고 축소 기준선을 잰 뒤 다시 본다.

**이유:** 근거 있는 숫자가 없으므로 측정한 뒤 다시 본다.

**배경:** property마다 돌릴 예제 수와 축소 한도의 기본값이 필요했지만 근거 있는 숫자가 없었다. 이 프로젝트는 근거 없는 문턱값을 확정된 값으로 쓰지 않기로 하고 있었다.

**검토한 안**

- **택함:** 수치를 hypothesis로 두고 CsCheck와 비교하는 축소 기준선을 잰 뒤 다시 보며, 첫 숫자는 축소 실험의 측정값에서 가져온다.
  - 이유: 근거 있는 숫자가 아직 없기 때문이다.

**관계**

- 이 결정을 참고한 것: [Q110](cli.md#q110)
- ADR: [`ADR 0025`](../../ssot/adr/0025-engine-entry.md)
- 커밋: [`1894719`](https://github.com/hhko/Proofmark/commit/1894719)

[색인으로](README.md)

<a name="q169"></a>
## Q169. 상태·병렬 PBT 글의 연구 노트

`지금 유효` · 2026-12-10 · 0.1.0 · 메인테이너가 정함

**질문:** 상태 테스트와 병렬 테스트를 다룬 글을 어떻게 남길까?

**결정:** 엔진의 연구 노트로 남긴다.

**배경:** 메인테이너가 PBT 라이브러리에 상태 테스트와 병렬 테스트가 부족하다고 지적한 2024년 글을 읽고 의견을 달라고 했다. 이 글은 병렬 테스트를 나중에 더한 라이브러리가 없다고 했고, .NET 쪽 사실은 CsCheck 저자의 반론도 함께 봐야 했다.

**검토한 안**

- **택함:** 글의 요지, CsCheck 저자의 반론, Coyote의 라이선스와 활동성을 담은 새 노트를 src/engine/docs/research/에 쓴다.
  - 이유: 연구 문서는 그날의 스냅숏이라는 규칙에 따라 새 노트로 남긴다.

**관계**

- 이 결정을 참고한 것: [Q173](#q173)

[색인으로](README.md)

<a name="q170"></a>
## Q170. 상태 테스트의 모델로 fake를 검토

`지금 유효` · 2026-12-10 · 0.1.0 · 메인테이너가 정함

**질문:** 상태 테스트의 모델을 어떻게 쓰게 할까?

**결정:** 메모리 안의 참조 구현(fake)을 모델로 쓰는 안을 첫 후보로 둔다.

**이유:** fake는 상태 머신 명세보다 쓰기 쉽고 요구사항 추적과 업무 이해를 함께 보여 준다.

**배경:** 상태 테스트의 걸림돌은 명세를 쓰는 부담이라는 글의 지적이 있었다. 글은 상태 머신 대신 메모리 안의 참조 구현(fake)을 모델로 쓰자고 제안했고, 이는 테스트만 읽어도 업무가 보인다는 Proofmark의 주장과 이어졌다.

**검토한 안**

- **택함:** 0.6 설계에서 fake를 모델로 쓰는 안을 첫 후보로 올리고, 요구사항 ID를 fake의 규칙에 연결하는 방법과 fake를 계약 검사하는 방법을 함께 검토한다.
  - 이유: fake는 개발자에게 익숙하고, 요구사항에서 쓴 fake는 실행되는 업무 규칙이 된다.

[색인으로](README.md)

<a name="q171"></a>
## Q171. 병렬 테스트를 상태 테스트와 함께 계획

`바뀜` · 2026-12-10 · 0.1.0 · 메인테이너가 정함

> **이 결정을 바꾼 결정:** [Q175](mission.md#q175) 마일스톤을 미션 증거의 수직 조각으로 정의

**질문:** 병렬 테스트를 1.0 뒤로 미룰까?

**결정:** 메인테이너의 이의로 1.0 안에 상태 테스트와 함께 두기로 했고, 마일스톤은 [Q175](mission.md#q175)의 계산으로 다시 나눴다.

**이유:** 병렬 테스트는 나중에 더하기 어렵고 상태 테스트와 같은 모델을 쓰도록 함께 설계해야 한다. 메인테이너는 받아들이면서 커진 0.6을 세분하자고 덧붙였다.

**배경:** 처음에는 병렬 테스트를 1.0 이후로 두고 0.6에서 검토 조건만 걸자고 했다. 메인테이너는 나중에 더하기 어렵다는 글의 경고가 그대로 일어날 수 있다며 처음부터 계획에 넣자고 했다.

**검토한 안**

- **버림:** 병렬 테스트는 1.0 이후로 두고, 0.6 상태 테스트 API를 정할 때 병렬을 얹을 수 있는지 검토한다.
  - 이유: 결국 나중에 더하는 안이라 글이 경고한 실패를 따라간다.
- **택함:** 병렬 테스트를 0.6으로 옮겨 상태 테스트와 함께 설계하고 내며, 0.1 설계 초안에 병렬을 막지 않는 조건을 더하고 결정적 스케줄러 없이는 병렬 실행을 내지 않는다.
  - 이유: 같은 모델을 재사용하는 설계는 상태 테스트 API를 처음 정할 때 함께 정해야 한다.
- **택함:** 0.6이 너무 커지지 않도록 마일스톤을 더 잘게 나눈다.
  - 이유: 두 기능을 한 마일스톤에 넣으면 0.6의 범위가 지나치게 커진다.

**관계**

- 이 결정을 참고한 것: [Q174](mission.md#q174)

[색인으로](README.md)

<a name="q173"></a>
## Q173. Coyote를 참조 소스에 추가

`지금 유효` · 2026-12-10 · 0.1.0 · 메인테이너가 정함

**질문:** Coyote를 참조 소스에 넣을까?

**결정:** 넣는다.

**이유:** 공부하는 외부 코드는 라이선스 분류로 고정하는 것이 저장소 규칙이고, 스케줄러를 직접 만들지 판단하려면 소스를 봐야 한다.

**배경:** 약속한 대로 같은 입력에 같은 판정을 내면서 병렬 테스트를 하려면 결정적 스케줄러가 필요했다. 메인테이너는 이 역할을 하는 Microsoft Coyote의 소스도 reference로 관리해야 하지 않느냐고 물었다.

**검토한 안**

- **택함:** microsoft/coyote를 v1.7.11 커밋으로 reference/permissive/coyote에 고정해 읽기만 하고, IL을 다시 쓰는 방식이 AOT 원칙과 맞는지와 스케줄러의 최소 구성을 연구 노트에 정리한다.
  - 이유: 라이선스가 MIT이고, 의존성으로 쓸지 아이디어만 공부할지 판단하려면 소스가 필요하다.

**관계**

- 참고한 결정: [Q169](#q169)

[색인으로](README.md)

<a name="q231"></a>
## Q231. 진입점 이름 [Property]를 바꾸기로 결정

`바뀜` · 2026-12-10 · 0.1.0 · 메인테이너가 정함

> **이 결정을 바꾼 결정:** [Q238](#q238) 특성 이름을 [Proposition]으로

**질문:** property를 표시하는 특성의 이름 [Property]를 바꿀까?

**결정:** 바꾸기로 하고 이름은 조사한 뒤 [Q238](#q238)에서 정했다.

**이유:** 진입점은 나중에 바꾸면 API가 깨지므로 0.1 제품 코드를 쓰기 전에 정해야 한다.

**배경:** 마일스톤 검토에서 테스트 프레임워크 지원이 한 줄로만 적혀 있어 여러 결정이 빠진 것이 드러났다. NUnit에는 이미 PropertyAttribute가 있어, 두 네임스페이스를 함께 쓰면 이름이 모호하다는 컴파일 오류가 난다.

**검토한 안**

- **택함:** 이름을 바꾸되, 프레임워크의 확장 API를 조사한 뒤에 새 이름을 정한다
  - 이유: 이름 충돌을 피하고, 아직 확인하지 않은 프레임워크까지 본 뒤에 고를 수 있다

[색인으로](README.md)

<a name="q235"></a>
## Q235. 취소 토큰 자리와 호스트 병렬 실행 명시

`지금 유효` · 2026-12-10 · 0.1.0 · 메인테이너가 정함

**질문:** 취소 토큰과 호스트의 병렬 실행을 결정성 기준에 넣을까?

**결정:** 넣는다.

**이유:** 취소를 나중에 더하면 API가 깨진다.

**배경:** 프레임워크마다 취소 토큰을 주는 방법이 다르고, TUnit은 테스트를 기본으로 병렬 실행한다. 진입점 시그니처와 결정성 기준에는 이런 호스트의 차이가 반영되어 있지 않았다.

**검토한 안**

- **택함:** 비동기 진입점이 CancellationToken을 받게 하고, det.no-ambient 기준에 호스트의 병렬 실행과 테스트 순서 무작위화를 넣는다
  - 이유: seed가 property ID의 해시이므로 호스트의 실행 순서가 달라도 결과가 같아야 한다

[색인으로](README.md)

<a name="q238"></a>
## Q238. 특성 이름을 [Proposition]으로

`지금 유효` · 2026-12-10 · 0.1.0 · 메인테이너가 정함

**질문:** property를 표시하는 특성의 이름을 무엇으로 할까?

**결정:** 여러 안을 되물은 끝에 [Proposition]으로 한다.

**이유:** 첫 고객이 한국어로 일하는 개발자와 에이전트이므로 처음 보고 알아보는 이름을 우선했다. 아직 증명되지 않은 주장을 뜻해 판정 이름과도 겹치지 않는다.

**배경:** property를 표시하는 특성의 초안 이름은 [Property]였다. 테스트 프레임워크를 조사해 보니 NUnit과 TUnit에 같은 이름의 특성이 이미 있어 컴파일 오류가 났다. 에이전트는 [Proof], [Claim], [Proposition], [Holds]를 차례로 권했고, 메인테이너는 후보를 종합해 추천 순서로 보여 달라고 했다.

**검토한 안**

- **택함:** [Proposition]으로 한다.
  - 이유: 증명의 대상을 부르는 말이라 "증명됨" 판정과 부딪히지 않고, 한국어 화자에게도 익숙하다.
- **버림:** [Holds]로 한다.
  - 이유: 이 뜻의 hold는 영어 원어민이 아닌 개발자가 바로 알아보기 어렵다.
- **버림:** [Prove]로 한다.
  - 이유: 특성 이름에 명령형 동사를 쓰는 관례가 .NET에 드물다.
- **버림:** [Proof]로 한다.
  - 이유: 증명이 끝난 결과물을 부르는 말이라, 구현 전 실패를 거치지 않은 property에는 맞지 않는다.
- **버림:** [Claim]으로 한다.
  - 이유: .NET에 System.Security.Claims.Claim이 있어 인증의 claim이 먼저 떠오른다.
- **버림:** [Property]를 그대로 쓴다.
  - 이유: NUnit, TUnit의 특성과 컴파일 충돌이 난다.

**관계**

- 이 결정이 바꾼 것: [Q231](#q231)

[색인으로](README.md)

<a name="q262"></a>
## Q262. Spec을 설계의 비교 기준으로

`지금 유효` · 2026-12-14 · 0.1.0 · 메인테이너가 정함

**질문:** 공허함, 승인, 상태 테스트를 설계할 때 CsCheck Spec을 어떻게 쓸까?

**결정:** 비교 기준으로 쓰고, 상태 테스트 기준(stateful.model)에 같은 관문을 더한다.

**이유:** 조사 문서를 지금 쓰면 0.5 전에 낡는다. 상태 property에도 관문을 걸어야 0.7에서 Spec과 다른 점이 계획에 남는다.

**배경:** CsCheck Spec과 비교하면서, 두 제품이 직접 겹치는 0.7 상태 테스트의 기준에 Proofmark만의 차이가 적혀 있지 않다는 것을 찾았다. Spec을 참고 후보로 적어 두었지만 언제 어느 설계에서 볼지는 정하지 않았다.

**검토한 안**

- **택함:** 공허성 측정, 승인, 명령 모델을 설계할 때 Spec과 비교하고, stateful.model 기준에 상태 property도 같은 관문을 거친다는 조건을 더한다.
  - 이유: Spec이 같은 문제를 .NET에서 푼 가장 가까운 사례이고, 기준에 적으면 차이를 실제로 잴 수 있다.

**관계**

- 이슈와 PR: [PR #17](https://github.com/hhko/Proofmark/pull/17)
- 인용한 파일: [`ssot/release-criteria.json`](../../ssot/release-criteria.json)

[색인으로](README.md)

<a name="q268"></a>
## Q268. 메서드 하나에 Prop.Check 하나

`지금 유효` · 2026-12-14 · 0.1.0 · 메인테이너가 정함

**질문:** property 하나의 단위를 무엇으로 할까?

**결정:** [Proposition] 메서드 하나와 그 안의 Prop.Check 호출 하나로 한다.

**이유:** 하위 ID는 바뀌는 정보를 식별자에 넣지 않는다는 ADR 0008의 원칙과 어긋난다.

**배경:** property ID는 메서드에서 만든다. 그런데 한 메서드가 Prop.Check를 두 번 부르거나 [Theory], [TestCase]처럼 매개변수마다 따로 도는 경우, 무엇을 property 하나로 볼지 정해지지 않았다.

**검토한 안**

- **택함:** property 하나를 [Proposition] 메서드 하나이자 Prop.Check 호출 하나로 고정하고, 어기면 소스 생성기가 오류로 알린다.
  - 이유: 식별자가 안정되고, 단위는 나중에 넓히기는 쉬워도 좁히기는 어렵다.
- **버림:** 호출 순번이나 인자 값으로 하위 ID를 만든다.
  - 이유: 순서나 값이 바뀌면 커밋된 회귀 파일과 red 기록의 키가 깨진다.

**관계**

- 이 결정이 바꾼 것: [Q90](evidence.md#q90)
- 이슈와 PR: [PR #22](https://github.com/hhko/Proofmark/pull/22)
- ADR: [`ADR 0025`](../../ssot/adr/0025-engine-entry.md)

[색인으로](README.md)

<a name="q294"></a>
## Q294. 0.1 엔진을 짓는 순서

`지금 유효` · 2026-12-14 · 0.1.0 · 메인테이너가 정함

**질문:** 0.1.0의 일을 어떤 순서로 할까?

**결정:** 튜토리얼 한 줄기를 먼저 끝까지 잇고, 단계마다 red를 먼저 쓴다.

**이유:** API 초안을 가장 빨리 검증하고, red를 먼저 커밋해 제품의 세 번째 약속을 이 저장소에서도 지킨다.

**배경:** 0.1을 닫는 데 남은 일을 확인하니 엔진 코드가 한 줄도 없었고, 출시 기준 9개도 모두 측정 전이었다. 엔진을 어느 부분부터 쌓을지 정해야 했다.

**검토한 안**

- **택함:** 튜토리얼 requirement-to-green 하나가 처음부터 끝까지 통과하는 가장 얇은 경로를 먼저 만들고, 그 위에 측정 장비를 붙인다.
  - 이유: 생성기 API 초안의 확정 조건인 튜토리얼을 엔진으로 써 보는 일을 가장 빨리 채운다.
- **버림:** 기준 9개의 측정 장비를 먼저 모두 만들고 엔진을 채운다.
  - 이유: 아직 없는 API를 향해 장비를 쓰게 되어 장비 코드를 두 번 쓰게 된다.
- **버림:** 선택 기록과 축소기를 먼저 만들고 진입점과 리포트는 나중에 붙인다.

**관계**

- 이 결정을 참고한 것: [Q313](github.md#q313)
- 이슈와 PR: [PR #63](https://github.com/hhko/Proofmark/pull/63)

[색인으로](README.md)

<a name="q297"></a>
## Q297. 엔진 테스트는 MSTest 하나로

`지금 유효` · 2026-12-14 · 0.1.0 · 메인테이너가 정함

**질문:** 엔진의 테스트에 어떤 프레임워크를 쓸까?

**결정:** MSTest(MSTest.Sdk)를 쓰고, 네 프레임워크의 스모크 테스트는 뒤로 미룬다.

**이유:** 0.1의 기준이 네 프레임워크 지원을 재지 않는다.

**배경:** 엔진의 단위 테스트와 측정 장비를 쓸 테스트 프레임워크를 정해야 했다. 제품은 네 프레임워크에서 어댑터 없이 돈다고 주장하지만, 0.1 기준 9개 가운데 그 주장을 재는 것은 없었다.

**검토한 안**

- **택함:** 도구 테스트와 같은 MSTest.Sdk와 Microsoft.Testing.Platform을 쓰고, xUnit v3, NUnit, MSTest, TUnit 스모크 테스트는 뒤로 미룬다.
  - 이유: 네 프레임워크의 증거는 러너 기능의 동등성 기준이 정하는 마일스톤의 일이다.

**관계**

- 인용한 파일: [`src/engine/tests/Proofmark.Tests/Proofmark.Tests.csproj`](../../src/engine/tests/Proofmark.Tests/Proofmark.Tests.csproj)

[색인으로](README.md)

<a name="q351"></a>
## Q351. property ID를 interceptor로 넘기기

`지금 유효` · 2026-12-16 · 0.1.0 · 메인테이너가 정함

**질문:** property ID를 실행기에 어떻게 넘길까?

**결정:** 생성기가 interceptor로 Prop.Check 호출에 ID를 직접 넘긴다.

**이유:** 빈틈을 하나씩 막지 않고 원인을 없앤다. interceptor는 확인 결과 .NET 9.0.2xx SDK부터 정식 기능이다.

**배경:** 실행할 때 파일 이름과 줄로 property ID를 찾는 방식은 같은 이름의 파일이 있으면 다른 property의 ID를 붙일 수 있었다. 구현을 보지 않은 에이전트의 검토에서 이 방식 때문에 생기는 빈틈이 여럿 나왔다.

**검토한 안**

- **택함:** 소스 생성기가 interceptor로 각 Prop.Check 호출을 가로채, 컴파일할 때 정한 ID를 직접 넘긴다.
  - 이유: 파일 이름과 줄로 찾는 일이 없어져 빈틈 여럿과 어셈블리 사이의 겹침이 함께 사라진다.
- **버림:** 지금 방식을 유지하고 빈틈마다 진단과 실행 검사를 더한다.
  - 이유: 빈틈이 생기는 원인이 그대로 남는다.

**관계**

- 이 결정을 참고한 것: [Q356](repository.md#q356), [Q358](#q358)
- 이슈와 PR: [PR #72](https://github.com/hhko/Proofmark/pull/72)
- ADR: [`ADR 0022`](../../ssot/adr/0022-product-identifiers.md)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/engine/tests/Proofmark.Tests/GeneratorTests.cs`](../../src/engine/tests/Proofmark.Tests/GeneratorTests.cs), [`src/engine/tests/Proofmark.Tests/PackageTests.cs`](../../src/engine/tests/Proofmark.Tests/PackageTests.cs)

[색인으로](README.md)

<a name="q354"></a>
## Q354. ID의 매개변수 형식 표기법

`지금 유효` · 2026-12-16 · 0.1.0 · 메인테이너가 정함

**질문:** ID에 들어가는 매개변수 형식을 어떻게 적을까?

**결정:** 리플렉션의 형식 이름 규칙으로 적는다.

**이유:** .NET 개발자가 스택 추적에서 보는 표기라 처음 보는 사람도 읽을 수 있다.

**배경:** ID에 들어가는 매개변수 형식의 표기가 정해지지 않아, P(int)와 P(ref int)의 ID가 겹치거나 nullable 표시처럼 오버로드를 가르지 않는 표기가 ID를 바꿀 수 있었다.

**검토한 안**

- **택함:** 리플렉션의 형식 이름 규칙을 따르고, 오버로드를 가르지 않는 nullable 참조 표시, 튜플 요소 이름, dynamic과 object의 차이는 뺀다.
  - 이유: 이미 정한 중첩 형식과 제네릭 표기도 이 규칙에서 왔다.
- **버림:** C# 문서 주석 ID 형식을 쓴다.
  - 이유: 중첩 형식을 점으로 이어 이미 고정한 + 표기와 다르다.

**관계**

- 이 결정을 참고한 것: [Q356](repository.md#q356)
- 이슈와 PR: [PR #72](https://github.com/hhko/Proofmark/pull/72)
- 인용한 파일: [`src/engine/tests/Proofmark.Tests/GeneratorTests.cs`](../../src/engine/tests/Proofmark.Tests/GeneratorTests.cs)

[색인으로](README.md)

<a name="q358"></a>
## Q358. ID 전달 방식을 진입점 ADR 초안에 기록

`지금 유효` · 2026-12-16 · 0.1.0 · 메인테이너가 정함

**질문:** ID 전달 방식을 어디에 기록할까?

**결정:** 진입점 ADR 초안에 방식과 기각한 이유를 적는다.

**이유:** 초안이 기각한 이유 중 구현의 복잡함은 여전히 해당하므로, 그래도 이 방식을 고른 근거를 기록해야 한다.

**배경:** property ID를 `Prop.Check` 호출에 넘기는 방법으로 interceptor를 골랐는데, 진입점 ADR 초안은 인터셉터로 ID를 주입하는 안을 기각한 안으로 적어 두었다. 기각한 이유 가운데 '표시가 보이지 않는다'는 `[Proposition]`을 유지하는 지금 방식에 해당하지 않지만 '구현이 복잡하다'는 그대로 해당했다. 그래서 초안을 고치지 않아도 된다던 앞선 판단을 바로잡아야 했다.

**검토한 안**

- **택함:** 아직 수락하지 않은 진입점 초안에 interceptor로 ID를 넘기는 결정과 기각한 안(파일 이름과 줄로 실행할 때 찾기)을 적는다.
  - 이유: 초안의 기각한 안과 새 선택이 어긋나 보이므로, 표시를 없애는 안만 기각했다는 구분과 근거를 남겨야 한다.

**관계**

- 참고한 결정: [Q351](#q351)
- 이슈와 PR: [PR #72](https://github.com/hhko/Proofmark/pull/72)
- ADR: [`ADR 0025`](../../ssot/adr/0025-engine-entry.md)

[색인으로](README.md)

<a name="q359"></a>
## Q359. interceptor가 부를 엔진 진입점의 공개 방식

`지금 유효` · 2026-12-16 · 0.1.0 · 메인테이너가 정함

**질문:** interceptor가 부르는 진입점을 어떻게 공개할까?

**결정:** 공개로 두되 편집기 제안에서 숨긴다.

**이유:** 기존 `PropertyRegistry`와 방식이 같고, 계약이 공개 API 목록에 보인다.

**배경:** interceptor 코드는 사용자 어셈블리 안에 생성되므로 엔진의 internal `Check`를 부를 수 없다. 생성 코드가 부를 수 있는 진입점을 어떤 방식으로 둘지 정해야 했다.

**검토한 안**

- **택함:** `[EditorBrowsable(Never)]`를 붙인 공개 진입점을 두고, 생성 코드만 부른다고 문서에 적는다.
  - 이유: `PropertyRegistry`가 이미 같은 방식이고, 계약이 공개 API 목록에 드러난다.
- **버림:** `UnsafeAccessor`로 internal 메서드를 부른다.
  - 이유: 접근 제한을 우회하므로 엔진의 내부 이름이 사실상 계약이 된다.

**관계**

- 이슈와 PR: [PR #72](https://github.com/hhko/Proofmark/pull/72)
- 인용한 파일: [`src/engine/tests/Proofmark.Tests/PropTests.cs`](../../src/engine/tests/Proofmark.Tests/PropTests.cs)

[색인으로](README.md)

<a name="q362"></a>
## Q362. ID에 제네릭 형식 매개변수를 적는 방법

`지금 유효` · 2026-12-16 · 0.1.0 · 메인테이너가 정함

**질문:** ID에서 제네릭 형식 매개변수를 어떻게 적을까?

**결정:** 이름 대신 위치로 적는다.

**이유:** 제네릭 메서드를 허용하는 ID 초안의 뜻을 따르면서, 이름 변경에 ID가 흔들리지 않게 한다.

**배경:** 리플렉션 표기를 따르면 제네릭 메서드의 ID에 형식 매개변수의 이름이 들어간다. 그러면 `T`를 `TItem`으로 바꾸기만 해도 property의 ID가 바뀐다.

**검토한 안**

- **택함:** IL 표기처럼 이름 대신 위치(`!!0`)로 적는다.
  - 이유: 매개변수 이름을 바꿔도 ID가 그대로다.
- **버림:** 제네릭 `[Proposition]` 메서드를 빌드 오류로 막는다.
  - 이유: ID 초안이 제네릭 인자 수를 ID에 넣으라고 했으므로, 제네릭 메서드를 허용하는 것이 초안의 뜻이다.

**관계**

- 이슈와 PR: [PR #72](https://github.com/hhko/Proofmark/pull/72)
- 인용한 파일: [`src/engine/tests/Proofmark.Tests/GeneratorTests.cs`](../../src/engine/tests/Proofmark.Tests/GeneratorTests.cs)

[색인으로](README.md)

<a name="q428"></a>
## Q428. 실행 중에 async void 본문 잡기

`지금 유효` · 2026-12-19 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 정적 검사가 놓친 async void 본문을 실행할 때 잡을까?

**결정:** 잡아서 단언이 아닌 실패로 끝내고 red로 세지 않는다.

**이유:** 정적 검사가 놓친 async void의 실패는 같은 seed라도 실행 순서에 따라 통과로 남을 수 있기 때문이다.

**배경:** async void 메서드는 끝났는지, 실패했는지를 바깥에서 알 수 없다. 빌드 때의 정적 검사가 이런 호출을 놓치면 실패가 스레드 풀로 새어, 같은 seed라도 실행 순서에 따라 테스트가 통과로 남을 수 있었다.

**검토한 안**

- **택함:** 사례마다 async void의 시작을 세고, 하나라도 시작했으면 그 property를 단언이 아닌 실패로 끝내며 red로 세지 않는다.
  - 이유: 실패가 실행 순서에 따라 통과로 남는 일을 막는다.

**관계**

- 이 결정을 참고한 것: [Q435](#q435), [Q438](#q438), [Q443](#q443)
- 이슈와 PR: [#77](https://github.com/hhko/Proofmark/issues/77), [PR #101](https://github.com/hhko/Proofmark/pull/101)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/collab/tests/Proofmark.Cli.Tests/FreshRunCalledTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/FreshRunCalledTests.cs), [`src/engine/src/AsyncVoidWatch.cs`](../../src/engine/src/AsyncVoidWatch.cs), [`src/engine/src/Prop.cs`](../../src/engine/src/Prop.cs), [`src/engine/tests/Proofmark.Tests/AsyncVoidBodyTests.cs`](../../src/engine/tests/Proofmark.Tests/AsyncVoidBodyTests.cs), [`src/engine/tests/Proofmark.Tests/RepeatedFailureTests.cs`](../../src/engine/tests/Proofmark.Tests/RepeatedFailureTests.cs), [`src/engine/tests/verdict/AsyncVoidTests.cs`](../../src/engine/tests/verdict/AsyncVoidTests.cs)

[색인으로](README.md)

<a name="q435"></a>
## Q435. 세는 문맥이 원래 문맥을 감싸기

`지금 유효` · 2026-12-19 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** async void를 세는 문맥이 본문의 원래 실행 문맥을 바꾸는 문제를 어떻게 할까?

**결정:** 세는 문맥이 원래 문맥을 감싸 그대로 넘긴다.

**이유:** 스레드에 묶인 코드가 property 안에서도 평소처럼 돌게 하고, 부작용을 문서로 감수하는 대신 없애기 위해서다.

**배경:** async void를 세려고 엔진은 사례마다 동기화 문맥(await 뒤의 코드를 어느 스레드에서 이어 갈지 정하는 객체)을 자기 것으로 바꿨다. 그러면 UI 스레드처럼 특정 스레드에 묶인 코드가 property 안에서만 다르게 돌 수 있다고 메인테이너가 짚었고, 이 부작용은 이슈에 적혀 있지 않았다.

**검토한 안**

- **택함:** 세는 문맥이 원래 문맥을 감싸, 받은 콜백과 알림을 원래 문맥에 그대로 넘긴다.
  - 이유: 부작용을 감수하지 않고 없앨 수 있다.
- **버림:** 원래 문맥이 사라지는 한계를 문서에 적거나 감수한다.
  - 이유: 부작용은 감수하기 전에 없앨 방법부터 찾는다.

**관계**

- 참고한 결정: [Q428](#q428)
- 이 결정을 참고한 것: [Q437](#q437)
- 이슈와 PR: [#77](https://github.com/hhko/Proofmark/issues/77)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/engine/src/AsyncVoidWatch.cs`](../../src/engine/src/AsyncVoidWatch.cs), [`src/engine/src/Prop.cs`](../../src/engine/src/Prop.cs), [`src/engine/tests/Proofmark.Tests/AsyncVoidBodyTests.cs`](../../src/engine/tests/Proofmark.Tests/AsyncVoidBodyTests.cs)

[색인으로](README.md)

<a name="q437"></a>
## Q437. async void를 세는 문맥의 책임 범위

`지금 유효` · 2026-12-19 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** async void를 세는 문맥이 어디까지 책임질까?

**결정:** 사례 동안만 세고, 콜백을 기다리거나 삼키지 않는다.

**이유:** 엔진은 async void를 찾는 데 필요한 일만 하고 나머지는 Proofmark가 없을 때와 같아야 한다고 보았다. 사용자 코드가 돌리는 백그라운드 작업의 타이밍은 결정성 보장 밖으로 두었다.

**배경:** 판정이 타이밍에 흔들리지 않게 하려고, 엔진은 사례를 끝내기 전에 본문이 예약한 콜백을 시간 한도 없이 모두 기다리게 바뀌었다. 메인테이너는 주기적으로 갱신하는 캐시처럼 끝나지 않는 백그라운드 작업을 테스트하면 property가 멈춘다고 병합 전에 짚었다.

**검토한 안**

- **택함:** 사례 동안만 async void를 세고 떨어져 나가며, 콜백을 기다리지도 그 예외를 삼키지도 않는다.
  - 이유: async void를 찾는 일 말고는 Proofmark가 없을 때와 똑같이 동작한다.
- **버림:** 본문이 예약한 콜백이 모두 끝날 때까지 기다린다.
  - 이유: 끝나지 않는 백그라운드 작업이 있으면 테스트가 멈춘다.
- **버림:** 기다리되 시간 한도를 둔다.
  - 이유: 판정이 시간에 기대게 되어 결정성 약속에 어긋난다.

**관계**

- 참고한 결정: [Q435](#q435)
- 이 결정을 참고한 것: [Q438](#q438)
- 이슈와 PR: [#77](https://github.com/hhko/Proofmark/issues/77)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/engine/src/AsyncVoidWatch.cs`](../../src/engine/src/AsyncVoidWatch.cs), [`src/engine/src/Prop.cs`](../../src/engine/src/Prop.cs), [`src/engine/tests/Proofmark.Tests/AsyncVoidBodyTests.cs`](../../src/engine/tests/Proofmark.Tests/AsyncVoidBodyTests.cs)

[색인으로](README.md)

<a name="q438"></a>
## Q438. async void를 본 사례의 콜백 예외 삼키기

`바뀜` · 2026-12-19 · 0.1.0 · 위임받아 에이전트가 정함

> **이 결정을 바꾼 결정:** [Q443](#q443) async void 자신의 예외만 잡기

**질문:** async void를 본 사례에서 콜백이 던진 예외를 어떻게 할까?

**결정:** 그 사례의 문맥을 거친 콜백 예외를 모두 기록하고 삼킨다.

**이유:** async void를 본 property는 이미 실패로 끝나므로, 뒤의 예외를 삼켜도 숨는 것이 없다고 보았다.

**배경:** 세는 문맥이 콜백 예외를 삼키지 않는다는 결정([Q437](#q437))이, async void의 예외가 테스트 프로세스를 죽이지 않기를 기대하는 기존 테스트 셋([Q428](#q428))과 부딪쳤다. 둘을 함께 만족시킬 규칙이 필요했다.

**검토한 안**

- **택함:** async void를 본 사례의 문맥을 거친 콜백 예외는 모두 기록하고 삼키며, 보지 않은 사례의 예외는 그대로 흘린다.
  - 이유: 그 property는 이미 async void 때문에 실패했으므로 삼켜도 숨는 것이 없다고 보았다.

**관계**

- 참고한 결정: [Q428](#q428), [Q437](#q437)
- 이슈와 PR: [#77](https://github.com/hhko/Proofmark/issues/77)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q443"></a>
## Q443. async void 자신의 예외만 잡기

`지금 유효` · 2026-12-19 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** async void를 본 사례에서 어떤 예외만 잡아야 다른 예외가 숨지 않을까?

**결정:** 센 async void 자신의 예외만 잡고 나머지는 흘린다.

**이유:** Proofmark가 없을 때 드러났을 다른 예외를 숨기지 않기 위해서다.

**배경:** async void를 본 사례의 콜백 예외를 모두 삼키기로 했더니([Q438](#q438)), 같은 사례에서 시작한 다른 백그라운드 작업의 예외까지 묻혔다. 메인테이너는 Proofmark가 없었다면 크게 드러났을 예외라고 짚었다.

**검토한 안**

- **택함:** 문맥이 센 async void 자신의 예외만 잡아 기록하고, 다른 콜백의 예외는 그대로 흘린다.
  - 이유: 이미 실패로 센 예외만 잡으므로 관계없는 예외가 숨지 않는다.
- **버림:** async void를 본 사례의 콜백 예외를 모두 삼킨다.
  - 이유: 같은 사례의 관계없는 백그라운드 예외까지 숨긴다.

**관계**

- 이 결정이 바꾼 것: [Q438](#q438)
- 참고한 결정: [Q428](#q428)
- 이슈와 PR: [#77](https://github.com/hhko/Proofmark/issues/77)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/engine/src/AsyncVoidWatch.cs`](../../src/engine/src/AsyncVoidWatch.cs), [`src/engine/tests/Proofmark.Tests/AsyncVoidBodyTests.cs`](../../src/engine/tests/Proofmark.Tests/AsyncVoidBodyTests.cs)

[색인으로](README.md)

<a name="q451"></a>
## Q451. 실패 스택에서 엔진 프레임 숨기기

`지금 유효` · 2026-12-20 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 실패 스택에서 엔진 프레임을 어디까지 숨길까?

**결정:** 본문을 실행하는 방식은 그대로 두고 속성으로 숨기며, 런타임이 남기는 본문 호출 프레임 하나는 받아들인다.

**이유:** 남은 프레임 하나까지 지우려면 실행 방식을 바꿔야 하는데, 그 대가를 받아들일 수 없다고 보았다.

**배경:** 실패 스택에 엔진의 프레임이 사용자 코드 사이에 섞여, 에이전트가 엔진을 고칠 곳으로 오해할 수 있었다. 첫 구현은 본문을 따로 띄운 작업에서 돌려 엔진 프레임을 모두 숨겼지만, 스케줄러와 스레드가 바뀌어 되돌렸다.

**검토한 안**

- **택함:** 본문을 실행하는 방식은 그대로 두고 속성으로 숨기며, 런타임이 남기는 본문 호출 프레임 하나는 받아들인다.
  - 이유: 실행을 바꾸지 않고도 다섯 개 넘던 엔진 프레임이 동기 본문에서 하나로 준다.
- **버림:** 본문을 따로 띄운 작업 안에서 돌려 엔진 프레임을 모두 숨긴다.
  - 이유: 스케줄러와 스레드가 바뀌어 스레드에 기대는 사용자 코드의 동작이 달라진다.

**관계**

- 이슈와 PR: [#116](https://github.com/hhko/Proofmark/issues/116), [PR #119](https://github.com/hhko/Proofmark/pull/119)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/engine/src/Prop.cs`](../../src/engine/src/Prop.cs), [`src/engine/tests/Proofmark.Tests/FailureStackTests.cs`](../../src/engine/tests/Proofmark.Tests/FailureStackTests.cs), [`src/engine/tests/Proofmark.Tests/NUnitTests.cs`](../../src/engine/tests/Proofmark.Tests/NUnitTests.cs)

[색인으로](README.md)

<a name="q456"></a>
## Q456. NUnit 때문에 어댑터를 두지 않기

`지금 유효` · 2026-12-20 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** NUnit의 기록을 떼어 놓으려고 어댑터나 리플렉션을 쓸까?

**결정:** 쓰지 않는다. 엔진은 프레임워크에 의존하지 않고 어댑터 패키지도 두지 않는다.

**이유:** 엔진이 프레임워크와 무관하고 AOT와 트리밍에 호환되어야 한다는 결정(`ADR 0012`)을 지키기 위해서다.

**배경:** NUnit의 단언은 예외를 던지기 전에 실패를 테스트 문맥에 적는다. 그래서 축소하며 시도한 실패가 메시지에 쌓이고, 여러 단언을 묶는 범위 안에서는 던지지 않아 엔진이 실패를 놓쳤다.

**검토한 안**

- **택함:** 엔진은 프레임워크에 의존하지 않고 리플렉션도 쓰지 않으며, 어댑터 패키지도 두지 않는다.
  - 이유: 프레임워크와 무관하고 AOT와 호환된다는 앞선 결정을 지킨다.
- **버림:** 엔진이 리플렉션으로 NUnit의 기록을 떼어 놓는다.
  - 이유: AOT와 트리밍 호환을 깨고, 이름이 바뀌어도 컴파일러가 알려 주지 않는다.
- **버림:** NUnit용 어댑터 패키지를 따로 둔다.
  - 이유: 프레임워크마다 따로 유지해야 하고, 프레임워크와 무관하다는 결정과 맞지 않는다.

**관계**

- 이슈와 PR: [#130](https://github.com/hhko/Proofmark/issues/130), [PR #133](https://github.com/hhko/Proofmark/pull/133)
- 인용한 파일: [`src/engine/gen/NUnitIsolation.cs`](../../src/engine/gen/NUnitIsolation.cs), [`src/engine/src/PropertyRegistry.cs`](../../src/engine/src/PropertyRegistry.cs), [`src/engine/tests/Proofmark.Tests/NUnitTests.cs`](../../src/engine/tests/Proofmark.Tests/NUnitTests.cs)

[색인으로](README.md)

<a name="q457"></a>
## Q457. 본문 안 NUnit 경고는 표시하지 않기

`지금 유효` · 2026-12-20 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 본문 안 Assert.Warn의 경고가 표시되지 않아도 되는가?

**결정:** 표시되지 않아도 되며 문서에 적는다.

**이유:** 본문의 경고는 사례마다 쌓이는 기록이기 때문이다.

**배경:** 축소하며 시도한 실패가 쌓이지 않도록 사례마다 NUnit의 기록을 떼어 놓기로 했다. 그러면 본문 안에서 `Assert.Warn`으로 남긴 경고도 테스트 결과에 나타나지 않는다.

**검토한 안**

- **택함:** 경고가 표시되지 않는 것을 받아들이고 문서에 적는다.
  - 이유: 경고도 사례마다 쌓이는 기록이다.

**관계**

- 이슈와 PR: [#130](https://github.com/hhko/Proofmark/issues/130), [PR #133](https://github.com/hhko/Proofmark/pull/133)
- 인용한 파일: [`src/engine/tests/Proofmark.Tests/NUnitTests.cs`](../../src/engine/tests/Proofmark.Tests/NUnitTests.cs)

[색인으로](README.md)

<a name="q459"></a>
## Q459. 본문의 단언은 NUnit 횟수에서 제외

`지금 유효` · 2026-12-20 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 본문 안의 단언이 NUnit의 단언 횟수에 들지 않아도 되는가?

**결정:** 들지 않아도 된다. 축소 시도까지 센 수는 뜻이 없다.

**이유:** 축소하며 시도한 것까지 센 횟수는 뜻이 없기 때문이다.

**배경:** 사례마다 NUnit의 기록을 떼어 놓으면, 본문 안의 단언이 NUnit이 결과에 보이는 단언 횟수(`asserts`)에 들지 않는다. 이를 받아들일지 정해야 했다.

**검토한 안**

- **택함:** 본문 안의 단언이 횟수에 들지 않는 것을 받아들인다.
  - 이유: 축소하며 시도한 단언까지 센 수는 뜻이 없다.

**관계**

- 이슈와 PR: [#130](https://github.com/hhko/Proofmark/issues/130), [PR #133](https://github.com/hhko/Proofmark/pull/133)

[색인으로](README.md)

<a name="q460"></a>
## Q460. 본문 안 NUnit 첨부 파일은 버리기

`지금 유효` · 2026-12-20 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 본문 안에서 더한 NUnit 첨부 파일이 남지 않아도 되는가?

**결정:** 남지 않아도 되며 문서에 적는다.

**이유:** 본문의 첨부 파일은 사례마다 쌓이는 기록이기 때문이다.

**배경:** 사례마다 NUnit의 기록을 떼어 놓도록 구현하자, 본문 안에서 더한 첨부 파일도 테스트 결과에 남지 않았다. 이를 받아들일지 정해야 했다.

**검토한 안**

- **택함:** 첨부 파일이 남지 않는 것을 받아들이고 문서에 적는다.
  - 이유: 첨부 파일도 사례마다 쌓이는 기록이다.

**관계**

- 이슈와 PR: [#130](https://github.com/hhko/Proofmark/issues/130), [PR #133](https://github.com/hhko/Proofmark/pull/133)

[색인으로](README.md)

<a name="q461"></a>
## Q461. 기록을 떼어 놓을 수 없는 NUnit

`지금 유효` · 2026-12-20 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 기록을 떼어 놓을 수 없는 NUnit에서는 어떻게 할까?

**결정:** 경고 없이 예전대로 돌고, 확인한 버전을 출시 노트에 적는다.

**배경:** NUnit의 기록을 떼어 놓는 코드는 NUnit에 필요한 API가 있을 때만 생성할 수 있다. 옛 버전이나 별칭(extern alias)으로 참조한 NUnit에서는 쓸 수 없어, 그때의 동작을 정해야 했다.

**검토한 안**

- **택함:** 경고 없이 예전대로 돌고, 확인한 NUnit 버전을 출시 노트에 적는다.

**관계**

- 이슈와 PR: [#130](https://github.com/hhko/Proofmark/issues/130), [PR #133](https://github.com/hhko/Proofmark/pull/133)

[색인으로](README.md)

<a name="q462"></a>
## Q462. 먼저 시작한 스레드의 단언은 한계로

`지금 유효` · 2026-12-20 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** property보다 먼저 시작한 스레드의 단언을 어떻게 다룰까?

**결정:** 떼어 놓지 못하는 한계로 문서에 적는다.

**이유:** property의 판정에서는 빠져도 테스트가 실패하고 `proofmark test`가 1로 끝나므로 한계로 두었다.

**배경:** NUnit의 기록을 떼어 놓는 방법은 property보다 먼저 시작한 스레드(예: `[SetUp]`에서 띄운 작업)의 단언에는 닿지 않는다. 그 단언의 실패는 결과에 쌓이고, 여러 단언을 묶는 범위 안이면 property의 판정에서 빠진다.

**검토한 안**

- **택함:** 떼어 놓지 못하는 한계로 문서에 적는다.
  - 이유: 이때도 테스트는 실패하고 `proofmark test`는 종료 코드 1로 끝난다.

**관계**

- 이슈와 PR: [#130](https://github.com/hhko/Proofmark/issues/130), [PR #133](https://github.com/hhko/Proofmark/pull/133)
- 인용한 파일: [`src/engine/gen/NUnitIsolation.cs`](../../src/engine/gen/NUnitIsolation.cs)

[색인으로](README.md)

<a name="q463"></a>
## Q463. 버린 사례에서 삼킨 실패도 버리기

`지금 유효` · 2026-12-20 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 버린 사례에서 본문이 삼킨 실패를 어떻게 할까?

**결정:** 사례와 함께 버린다.

**이유:** 버린 사례는 요구사항의 범위 밖이기 때문이다.

**배경:** 본문이 `catch`로 삼킨 NUnit 단언의 실패도 property의 실패로 세기로 했다. 조건에 맞지 않아 버린 사례에서 그런 실패가 있었다면 이것도 셀지 정해야 했다.

**검토한 안**

- **택함:** 사례를 버리면 그 사례에서 삼킨 실패도 함께 버린다.
  - 이유: 버린 사례는 요구사항의 범위 밖이다.

**관계**

- 이슈와 PR: [#130](https://github.com/hhko/Proofmark/issues/130), [PR #133](https://github.com/hhko/Proofmark/pull/133)
- 인용한 파일: [`src/engine/gen/NUnitIsolation.cs`](../../src/engine/gen/NUnitIsolation.cs)

[색인으로](README.md)

<a name="q477"></a>
## Q477. 소수 계산의 보장 범위를 언제 코드로 만들까?

`지금 유효` · 2026-12-20 · 0.1.0 · 메인테이너가 정함

**결정:** v0.1.0에는 범위를 글로만 적고, 다음 버전에서 측정부터 한다. 경고와 비교 도우미는 측정 결과로 정한다.

**관계**

- 이슈와 PR: [#146](https://github.com/hhko/Proofmark/issues/146), [#151](https://github.com/hhko/Proofmark/issues/151)

[색인으로](README.md)

<a name="q482"></a>
## Q482. 엔진의 기본값(사례 100개, 경계값 비율 10%, 선택 한도 8192)을 0.1.0 전에 바꿀까?

`지금 유효` · 2026-12-20 · 0.1.0 · 위임받아 에이전트가 정함

**결정:** 경계값 비율과 선택 한도는 그대로 내고 0.2.0에서 정한다(#163). 사례 수는 100개로 두되, 시간을 재지 않고 정한 것이라 0.1.0 안에서 재고 메인테이너가 다시 정한다(#202). 13과제 × seed 100에서 100개는 18%, 1,000개는 1%의 버그를 놓친다.

**관계**

- 이슈와 PR: [#155](https://github.com/hhko/Proofmark/issues/155), [#163](https://github.com/hhko/Proofmark/issues/163), [#202](https://github.com/hhko/Proofmark/issues/202)
- ADR: [`ADR 0025`](../../ssot/adr/0025-engine-entry.md)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/engine/src/Choices.cs`](../../src/engine/src/Choices.cs), [`src/engine/src/Choices.similarity.md`](../../src/engine/src/Choices.similarity.md), [`src/engine/src/Gen.cs`](../../src/engine/src/Gen.cs), [`src/engine/src/Prop.cs`](../../src/engine/src/Prop.cs)

[색인으로](README.md)

<a name="q531"></a>
## Q531. 기본 사례 수 500

`지금 유효` · 2026-12-23 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** property의 기본 사례 수를 몇으로 둘까?

**결정:** 500으로 둔다. 근거는 놓침 곡선이 꺾이는 곳이고, 그 규칙(사례를 늘려도 놓침이 앞 구간의 절반 넘게 줄지 않는 첫 지점)은 가설로 두어 다른 기계와 사례 연구 뒤에 다시 본다. 사례 수를 줄이는 방법을 문서에 안내한다.

**이유:** 놓친 버그는 증명됨으로 나오므로 놓침을 먼저 줄이되, 그 뒤로 효과가 작은 곳에서 멈춘다. 100을 둔 까닭인 시간은 잰 적이 없었고, 재 보니 빠른 property에서는 몇 ms였다.

**배경:** 100에서는 shrink 13과제의 18.0%, 외부 BST 과제의 23.5%를 놓쳤다. 놓침은 200에서 500으로 9.0%p와 6.3%p, 500에서 1000으로 2.4%p와 3.2%p 줄었다. 빠른 property는 500에서 1.26\~1.68배, 1000에서 2.36\~2.43배 걸렸고 느린 property는 사례 수에 비례했다. 가운데 값에서만 틀리는 버그는 10,000사례로도 거의 잡히지 않았다.

**검토한 안**

- **택함:** 500
- **버림:** 100 유지
- **버림:** 1000

**관계**

- 이 결정을 참고한 것: [Q554](evidence.md#q554), [Q696](measurement.md#q696), [Q700](measurement.md#q700)
- 이슈와 PR: [#202](https://github.com/hhko/Proofmark/issues/202), [#163](https://github.com/hhko/Proofmark/issues/163)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q671"></a>
## Q671. 요구사항을 잇는 특성은 [Requirement]다

`지금 유효` · 2026-12-30 · 0.1.0 · 메인테이너가 정함(메인테이너가 이름을 바꿀지 물었고, 메인 에이전트가 권한 이름을 승인했다.)

**질문:** TUnit에도 있는 [Covers]라는 이름을 그대로 쓸까?

**결정:** `[Covers]`를 `[Requirement]`로 바꾼다. 리포트의 `covers` 항목은 그대로 둔다.

**이유:** 우리 공개 형식 9개와 후보 9개를 네 테스트 도구의 고정 버전 DLL에 대 보니 겹치는 것은 `Covers`뿐이었다. 리포트의 항목은 겹치지 않고, 따르기로 한 요구사항 형식의 말이다.

**배경:** TUnit은 제 이름들을 모든 파일에 자동으로 들여온다. TUnit 1.95부터 같은 이름의 특성이 있어, `[Covers]`를 쓰면 처음부터 CS0104로 빌드가 멈춘다. 뜻도 다르다. TUnit의 것은 테스트를 형식에 잇고, 우리 것은 요구사항에 잇는다. 게시한 뒤에는 사용자가 코드를 고쳐야 하므로 지금 바꾼다.

**검토한 안**

- **택함:** `[Requirement]`로 바꾼다
- **버림:** `[Covers]`를 두고 `[Proofmark.Covers]`로 쓰라고 README에 적는다
  - 이유: TUnit을 쓰는 사람마다 우회법을 알아야 하고, 뜻이 다른 두 이름을 헷갈린다
- **버림:** `[Proves]`로 바꾼다
  - 이유: 증명되지 않은 테스트에도 증명한다고 붙는다
- **버림:** `[Verifies]`로 바꾼다
  - 이유: 요구사항을 적는 자리라는 것이 이름에 없다

**관계**

- 참고한 결정: [Q416](evidence.md#q416), [Q668](release.md#q668)
- 이슈와 PR: [#89](https://github.com/hhko/Proofmark/issues/89)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/engine/tests/Proofmark.Tests/ToolNamesTests.cs`](../../src/engine/tests/Proofmark.Tests/ToolNamesTests.cs)

[색인으로](README.md)
