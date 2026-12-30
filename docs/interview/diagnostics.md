<!-- 생성됨: ssot/interview/ → dotnet tasks.cs -- interview render. 직접 편집하지 마세요. -->
# 빌드 진단

결정 32개입니다. [색인으로](README.md)

<a name="q102"></a>
## Q102. C# 15 빌드 설정을 지금 도입

`지금 유효` · 2026-12-09 · 메인테이너가 정함

**질문:** C# 15 문법을 강제하는 설정을 지금 들일까?

**결정:** 제품 코드가 생기기 전인 지금 들이고 언어 버전을 고정한다.

**이유:** 컴파일러가 판정하므로 결과가 결정적이고, 엔진 코드가 아직 없어 고칠 비용이 가장 적다.

**배경:** 메인테이너가 자신의 다른 저장소에 있는 C# 15 문법 강제 기능을 들여올 가치가 있는지 물었다. 이 저장소는 언어 버전을 정해 두었지만 .editorconfig가 없어 코드 스타일 규칙이 실제로는 강제되지 않았고, 도구 코드에 옛 문법이 이미 들어와 있었다.

**검토한 안**

- **택함:** C# 규칙을 담은 .editorconfig와 LangVersion 덮어쓰기를 막는 빌드 설정을 원본 커밋을 밝혀 옮기고, 도구의 옛 문법을 고친다.
  - 이유: 새 도구가 아니라 빌드 설정이라 운영 작업 상한에 걸리지 않는다.

[색인으로](README.md)

<a name="q103"></a>
## Q103. 옛 문법 검사를 만들 곳

`바뀜` · 2026-12-09 · 메인테이너가 정함

> **이 결정을 바꾼 결정:** [Q106](#q106) 옛 문법 검사를 Roslyn 분석기로 변경

**질문:** 옛 문법을 찾는 검사를 도구 명령으로 만들까?

**결정:** 그렇게 하기로 했다가 [Q106](#q106)에서 Roslyn 분석기로 바꿨다.

**이유:** 대상 프레임워크 원칙을 지키면서 규칙마다 위반과 통과 사례를 두는 기존 방식을 쓸 수 있다. 메인테이너는 동의하면서 netstandard2.0과 net11.0을 함께 쓰는 안의 의견도 물었다.

**배경:** C# 14와 15의 새 문법 가운데 일부는 기존 분석기가 없어 구문 트리를 읽는 자체 규칙이 필요했다. 이 규칙을 Roslyn 분석기로 만들지 저장소 도구의 명령으로 만들지 정해야 했고, 분석기는 netstandard2.0을 대상으로 해야 해서 net11.0만 쓴다는 결정과 충돌했다.

**검토한 안**

- **버림:** Roslyn 분석기 프로젝트로 만든다.
  - 이유: IDE와 컴파일에서 바로 보이지만 netstandard2.0 예외가 필요하고 만드는 비용이 크다.
- **택함:** 저장소 도구에 csharp check 명령을 두고 doctor와 커밋 hook에 넣으며, 오탐이 있거나 엔진 설계를 미리 정하는 규칙 둘은 뒤로 미룬다.
  - 이유: net11.0 원칙을 지키고 기존 검사 체계를 그대로 쓴다.

**관계**

- 이 결정을 참고한 것: [Q104](repository.md#q104), [Q105](#q105)

[색인으로](README.md)

<a name="q105"></a>
## Q105. 컴파일러 구성 요소만 netstandard2.0

`지금 유효` · 2026-12-09 · 메인테이너가 정함

**질문:** 컴파일러가 불러오는 구성 요소도 net11.0으로 만들까?

**결정:** 소스 생성기와 분석기만 netstandard2.0을 쓴다.

**이유:** Visual Studio가 아직 .NET Framework 위에서 돌아 분석기에는 netstandard2.0이 필요하고, 런타임까지 넓히면 잃는 것이 크다.

**배경:** 메인테이너가 대상 프레임워크를 netstandard2.0과 net11.0으로 바꾸는 편이 낫지 않은지 물었다. 확인해 보니 소스 생성기와 분석기는 컴파일러가 불러오므로 netstandard2.0이어야 했다. 소스 생성기를 쓰면서 net11.0만 대상으로 한다는 기존 결정은 지킬 수 없는 모순이었다.

**검토한 안**

- **택함:** 런타임 라이브러리는 net11.0만 유지하고, 컴파일러가 불러오는 소스 생성기와 분석기만 netstandard2.0으로 한다.
  - 이유: 컴파일러의 요구를 맞추면서 런타임에서는 최신 API를 쓸 수 있다.
- **버림:** 런타임 라이브러리까지 netstandard2.0으로 넓힌다.
  - 이유: 최신 API를 쓰지 못하고 AOT와 트리밍 보장이 약해지며 일부 C# 15 기능에 폴리필이 필요하다.

**관계**

- 이 결정이 바꾼 것: [Q6](release.md#q6)
- 참고한 결정: [Q103](#q103)

[색인으로](README.md)

<a name="q106"></a>
## Q106. 옛 문법 검사를 Roslyn 분석기로 변경

`지금 유효` · 2026-12-09 · 메인테이너가 정함

**질문:** 옛 문법 검사를 어디서 할까?

**결정:** 저장소 안의 Roslyn 분석기로 빌드 때 검사한다.

**이유:** 분석기 프로젝트가 어차피 필요해졌고, 빌드할 때 바로 오류를 보여 줄 수 있다.

**배경:** 앞서 옛 문법 검사를 저장소 도구의 명령으로 만들기로 했는데, 소스 생성기와 분석기에 netstandard2.0을 허용하면서 분석기를 피할 이유가 줄었다. 엔진의 소스 생성기 때문에 분석기 프로젝트는 어차피 필요했다.

**검토한 안**

- **택함:** 저장소 안의 분석기 프로젝트로 만들어 모든 C# 프로젝트가 참조하게 하고, 위반은 빌드 오류로 낸다.
  - 이유: IDE와 빌드가 같은 오류를 바로 보여 주고, 에이전트도 doctor를 따로 돌리지 않고 빌드 오류로 받는다.
- **버림:** 앞서 정한 대로 저장소 도구의 명령으로 만든다.
  - 이유: 대상 프레임워크 제약이 풀려 이 방식을 택할 이유가 줄었다.

**관계**

- 이 결정이 바꾼 것: [Q103](#q103)
- 참고한 결정: [Q104](repository.md#q104)

[색인으로](README.md)

<a name="q352"></a>
## Q352. 상속되는 자리의 [Proposition] 금지

`지금 유효` · 2026-12-16 · 0.1.0 · 메인테이너가 정함

**질문:** 파생 클래스 여럿이 실행할 수 있는 자리의 [Proposition]을 막을까?

**결정:** 빌드 오류로 막는다.

**이유:** 서로 다른 실행이 같은 ID와 seed, 회귀 기억을 쓰는 것을 막는다.

**배경:** 추상 base 클래스에 둔 [Proposition]을 파생 클래스 여럿이 실행하면 ID, seed, 회귀 기억을 함께 쓰게 된다는 빈틈이 검토에서 나왔다.

**검토한 안**

- **택함:** abstract 클래스, 제네릭 클래스, 같은 컴파일 안에 파생 클래스가 있는 클래스의 [Proposition]을 빌드 오류로 막고, 다른 어셈블리의 파생은 문서에 적는다.
  - 이유: 생성기가 볼 수 있는 범위에서 ID를 함께 쓰는 일을 막는다.
- **버림:** 파생 클래스마다 다른 ID를 준다.
  - 이유: 호출 지점이 하나라서 실행할 때 형식을 섞어야 한다.

**관계**

- 이 결정을 참고한 것: [Q356](repository.md#q356), [Q373](#q373)
- 이슈와 PR: [PR #72](https://github.com/hhko/Proofmark/pull/72)
- 인용한 파일: [`src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs`](../../src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs)

[색인으로](README.md)

<a name="q353"></a>
## Q353. 겹치거나 빈 ID를 빌드 오류로

`지금 유효` · 2026-12-16 · 0.1.0 · 메인테이너가 정함

**질문:** ID가 겹치거나 비었거나 줄바꿈이 들면 어떻게 할까?

**결정:** 빌드 오류로 막는다.

**이유:** 리포트와 재현 토큰에서 ID가 깨지지 않게 한다.

**배경:** 검토에서 생성된 ID끼리, 또는 직접 적은 Id와 겹칠 수 있고 빈 Id도 허용된다는 빈틈이 나왔다. ID는 한 줄짜리 리포트와 재현 토큰에 들어간다.

**검토한 안**

- **택함:** 한 컴파일 안에서 ID가 겹치거나, 직접 적은 Id가 비었거나 공백뿐이거나 줄바꿈이 들면 빌드 오류로 한다.
  - 이유: ID가 한 줄짜리 리포트와 재현 토큰에 들어가므로 줄바꿈이 있으면 안 된다.

**관계**

- 이 결정을 참고한 것: [Q356](repository.md#q356)
- 이슈와 PR: [PR #72](https://github.com/hhko/Proofmark/pull/72)
- 인용한 파일: [`src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs`](../../src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs)

[색인으로](README.md)

<a name="q355"></a>
## Q355. Prop.Check 자리와 횟수의 빌드 진단

`지금 유효` · 2026-12-16 · 0.1.0 · 메인테이너가 정함

**질문:** Prop.Check의 자리와 횟수를 어기는 코드의 진단을 지금 넣을까?

**결정:** 지금 넣고, 매개변수가 있는 테스트는 #38에서 다룬다.

**이유:** 검사 없이 통과하는 테스트를 막는다. 테스트 프레임워크를 알아야 하는 경우만 뒤로 미룬다.

**배경:** property ID를 interceptor로 넘기면 생성기가 Prop.Check의 모든 호출 지점을 본다. 그래서 진입점 ADR 초안이 요구한 진단을 이번에 함께 넣을지 물었다.

**검토한 안**

- **택함:** [Proposition] 밖의 호출, 두 번 부르기, 부르지 않는 [Proposition], 로컬 함수와 명시적 인터페이스 구현과 속성에 붙인 [Proposition]을 빌드 오류로 막는다.
  - 이유: Prop.Check를 부르지 않는 [Proposition]은 검사 없이 통과해 증거 없는 통과를 막는다는 약속에 걸린다.

**관계**

- 이 결정을 참고한 것: [Q356](repository.md#q356)
- 이슈와 PR: [PR #72](https://github.com/hhko/Proofmark/pull/72)
- 인용한 파일: [`src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs`](../../src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs)

[색인으로](README.md)

<a name="q361"></a>
## Q361. Prop.Check를 둘 수 있는 위치 제한

`지금 유효` · 2026-12-16 · 0.1.0 · 메인테이너가 정함

**질문:** Prop.Check를 본문의 어디에 둘 수 있게 할까?

**결정:** 본문의 최상위 문장으로만 허용한다. 정리 코드의 예외는 [Q365](#q365)가 분명히 했다.

**이유:** 한 번 부른다는 초안의 규칙을 문법으로 보장하고, 검사를 건너뛴 통과를 막는다.

**배경:** 반복문이나 로컬 함수 안의 `Prop.Check`는 같은 ID로 여러 번 돌고, `if` 안에 있으면 한 번도 돌지 않아 검사 없이 통과할 수 있다. 진입점 초안은 한 번 부른다고 정했지만, 테스트 에이전트는 람다와 로컬 함수 안의 호출을 허용하는 쪽으로 테스트를 썼다.

**검토한 안**

- **택함:** 메서드 본문의 최상위 문장이나 식 본문에서만 허용하고, 반복문, 조건문, 람다, 로컬 함수 안의 호출은 빌드 오류로 한다.
  - 이유: 한 번 부른다는 규칙을 문법으로 보장하고, 조건에 따라 검사를 건너뛰는 잘못된 통과까지 막는다.
- **버림:** 반복문과 로컬 함수만 막고 조건문은 허용한다.
  - 이유: 조건에 따라 검사가 돌지 않은 채 통과할 수 있다.

**관계**

- 이 결정을 참고한 것: [Q364](#q364), [Q365](#q365), [Q367](#q367)
- 이슈와 PR: [PR #72](https://github.com/hhko/Proofmark/pull/72)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs`](../../src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs), [`src/engine/tests/Proofmark.Tests/PropTests.cs`](../../src/engine/tests/Proofmark.Tests/PropTests.cs)

[색인으로](README.md)

<a name="q363"></a>
## Q363. 쓸 수 없는 대상과 ID를 빌드 오류로 처리

`지금 유효` · 2026-12-16 · 0.1.0 · 메인테이너가 정함

**질문:** 연산자나 생성자에 붙인 특성, 앞뒤 공백이 있는 ID, 대소문자만 다른 ID를 막을까?

**결정:** 모두 빌드 오류로 막는다.

**이유:** 회귀 기억과 리포트가 ID를 파일 이름처럼 쓰면, 대소문자만 다른 ID 둘이 한 파일로 섞일 수 있다.

**배경:** ID 생성 규칙을 테스트로 옮기던 중 정하지 않은 경우가 나왔다. 연산자나 생성자에 붙인 `[Proposition]`, 앞뒤에 공백이 있는 명시 `Id`, 대소문자만 다른 두 ID가 그것이다.

**검토한 안**

- **택함:** 세 경우를 모두 빌드 오류로 막는다.
  - 이유: 대소문자만 다른 ID는 대소문자를 가리지 않는 파일 시스템에서 섞일 수 있고, 나머지 둘은 메서드가 아닌 대상이거나 쓸 수 없는 ID다.

**관계**

- 이슈와 PR: [PR #72](https://github.com/hhko/Proofmark/pull/72)
- 인용한 파일: [`src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs`](../../src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs)

[색인으로](README.md)

<a name="q364"></a>
## Q364. 진단 번호와 생성 이름공간 등 가정 수용

`지금 유효` · 2026-12-16 · 0.1.0 · 메인테이너가 정함

**질문:** 테스트 에이전트가 초안 밖에서 세운 가정을 받아들일까?

**결정:** 진단 번호(PMG001\~007)와 생성 이름공간 등을 받아들인다.

**배경:** 테스트 에이전트가 초안에 없는 세부를 스스로 정해 테스트를 썼다. 생성 이름공간 `Proofmark.Generated`, 진단 번호 PMG001\~007, 줄바꿈으로 볼 문자, `Id = null`의 뜻이 그것이다.

**검토한 안**

- **택함:** 네 가지 가정을 그대로 받아들인다.

**관계**

- 참고한 결정: [Q361](#q361)
- 이슈와 PR: [PR #72](https://github.com/hhko/Proofmark/pull/72)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs`](../../src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs)

[색인으로](README.md)

<a name="q365"></a>
## Q365. 정리 코드로 감싼 Prop.Check 허용

`지금 유효` · 2026-12-16 · 0.1.0 · 메인테이너가 정함

**질문:** Prop.Check를 감싸는 블록 가운데 무엇을 막을까?

**결정:** 실패를 삼킬 수 있는 catch 자리만 막고 finally, using, lock은 허용한다.

**이유:** 실패가 그대로 전파되는지와 한 번만 도는지로 나누면, 감싸는 블록 가운데 문제가 생기는 자리는 `catch` 쪽뿐이다.

**배경:** 승인된 범위는 반복문, 조건문, 람다, 로컬 함수 안의 호출을 막는 것이었는데, 에이전트의 지시와 초안에 try/catch와 using 블록까지 들어갔다. 그러면 사용자가 `try`/`finally`나 `using` 블록으로 정리하는 테스트를 쓸 수 없다고 메인테이너가 지적했다.

**검토한 안**

- **택함:** 승인 범위에 더해 `catch`가 있는 `try`의 본문과 `catch` 블록만 막고, `try`/`finally`, `using` 블록, `lock`, 맨 블록은 허용한다.
  - 이유: 허용한 블록 안에서는 호출이 한 번만 돌고 실패가 그대로 전파된다.
- **버림:** try/catch, `using` 블록, `lock`, 맨 블록, `try`/`finally`를 모두 막는다.
  - 이유: 승인한 범위를 넘고, 한 번 돌며 실패를 전파하는 정리 코드까지 막을 이유가 없다.

**관계**

- 참고한 결정: [Q361](#q361)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs`](../../src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs), [`src/engine/tests/Proofmark.Tests/GeneratorTests.cs`](../../src/engine/tests/Proofmark.Tests/GeneratorTests.cs)

[색인으로](README.md)

<a name="q366"></a>
## Q366. 기다리지 않은 CheckAsync를 빌드 오류로

`지금 유효` · 2026-12-16 · 0.1.0 · 메인테이너가 정함

**질문:** CheckAsync를 기다리지 않는 코드를 막을까?

**결정:** 빌드 오류로 막고, 호출 뒤의 문장과 동기 대기는 허용한다.

**이유:** 기다리지 않은 호출을 막는 것은 증거 없는 통과를 두지 않는다는 약속에서 바로 나온다.

**배경:** 테스트 에이전트가 승인 목록에 없던 규칙을 더했다. `Prop.CheckAsync`의 결과를 기다리지 않거나 변수에 담기만 하면 실패를 관찰하지 못해 검사 없이 통과하므로, 이를 오류로 정했다. 호출 뒤의 문장과 동기 대기를 허용할지도 정해지지 않은 상태였다.

**검토한 안**

- **택함:** 기다리지 않은 `CheckAsync`는 오류로 하고, 호출 뒤의 문장과 최상위 문장인 `GetAwaiter().GetResult()`는 허용한다.
  - 이유: 앞의 것은 실패를 관찰하지 못하고, 뒤의 둘은 호출이 이미 돌았거나 결과가 관찰된다.

**관계**

- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs`](../../src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs), [`src/engine/tests/Proofmark.Tests/GeneratorTests.cs`](../../src/engine/tests/Proofmark.Tests/GeneratorTests.cs)

[색인으로](README.md)

<a name="q367"></a>
## Q367. 호출 전에 빠져나가는 return, goto 금지

`지금 유효` · 2026-12-16 · 0.1.0 · 메인테이너가 정함

**질문:** Prop.Check에 닿기 전에 빠져나가는 return이나 goto를 막을까?

**결정:** PMG008로 막는다.

**이유:** 조건에 따라 검사를 건너뛰는 잘못된 통과를 막는다는 앞선 위치 규칙과 이유가 같다.

**배경:** `if (x) return; Prop.Check(...);`처럼 호출 앞에서 메서드를 빠져나가면 검사가 돌지 않은 채 테스트가 통과한다. 구현의 빈틈을 찾는 점검에서 이 경우가 드러났다.

**검토한 안**

- **택함:** 호출 앞의 `return`, `goto`, `break`, `continue`, `yield`를 PMG008로 막고, `throw`는 허용한다.
  - 이유: 검사를 건너뛴 통과를 막으며, `throw`는 테스트를 실패시키므로 문제가 없다.

**관계**

- 참고한 결정: [Q361](#q361)
- 인용한 파일: [`src/engine/gen/CallPlacement.cs`](../../src/engine/gen/CallPlacement.cs), [`src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs`](../../src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs)

[색인으로](README.md)

<a name="q368"></a>
## Q368. 사용자가 끌 수 없는 빌드 진단

`지금 유효` · 2026-12-16 · 0.1.0 · 메인테이너가 정함

**질문:** 사용자가 설정으로 이 진단들을 끌 수 있게 할까?

**결정:** 끌 수 없게 한다.

**이유:** 증거 없는 통과를 두지 않는다는 약속을 사용자 설정 하나로 끌 수 있으면 안 된다.

**배경:** `<NoWarn>PMG003</NoWarn>`으로 진단을 끄면 `Prop.Check`가 없는 `[Proposition]`도 빌드되고 통과한다. 다른 규칙은 꺼도 호출을 가로채지 않아 실행할 때 멈추지만, 이 경우는 검사 없는 통과가 된다.

**검토한 안**

- **택함:** 진단 여덟 개를 모두 끌 수 없게(`NotConfigurable`) 한다.
  - 이유: 이 규칙들은 스타일이 아니라 증거의 정확성을 지킨다.

**관계**

- 인용한 파일: [`src/engine/gen/Rules.cs`](../../src/engine/gen/Rules.cs), [`src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs`](../../src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs)

[색인으로](README.md)

<a name="q369"></a>
## Q369. Prop.Check에 넘긴 async 람다 금지

`지금 유효` · 2026-12-16 · 0.1.0 · 메인테이너가 정함

**질문:** async 람다를 Prop.Check에 넘기면 어떻게 할까?

**결정:** 빌드 오류로 막고 Prop.CheckAsync를 쓰라고 안내한다.

**이유:** async void가 되면 실패가 실행기를 거치지 않고 빠져나간다.

**배경:** `Prop.Check(async d => { ... })`의 람다는 async void가 된다. 본문의 실패가 실행기를 거치지 않고 빠져나가 실행기가 그 실패를 볼 수 없다.

**검토한 안**

- **택함:** 빌드 오류로 막고 `Prop.CheckAsync`를 쓰라고 안내한다.
  - 이유: 실행기가 실패를 관찰하지 못하는 본문이기 때문이다.

**관계**

- 이 결정을 참고한 것: [Q370](#q370), [Q374](#q374)
- 인용한 파일: [`src/engine/gen/UnobservableBodies.cs`](../../src/engine/gen/UnobservableBodies.cs), [`src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs`](../../src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs)

[색인으로](README.md)

<a name="q370"></a>
## Q370. async void [Proposition] 메서드 금지

`지금 유효` · 2026-12-16 · 0.1.0 · 메인테이너가 정함

**질문:** async void [Proposition] 메서드를 막을까?

**결정:** 빌드 오류로 막는다.

**이유:** 테스트 프레임워크가 실패를 보지 못한다.

**배경:** `async void` 메서드는 부른 쪽이 실패를 볼 수 없다. `[Proposition]` 메서드가 이 형태면 테스트 프레임워크가 property의 실패를 알 수 없다.

**검토한 안**

- **택함:** `async void` `[Proposition]`을 빌드 오류로 막는다.
  - 이유: async 람다를 `Prop.Check`에 넘기는 경우처럼 실패를 관찰할 수 없다.

**관계**

- 참고한 결정: [Q369](#q369)
- 인용한 파일: [`src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs`](../../src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs)

[색인으로](README.md)

<a name="q371"></a>
## Q371. 정리 블록 안의 CheckAsync에 await 요구

`지금 유효` · 2026-12-16 · 0.1.0 · 메인테이너가 정함

**질문:** 정리 블록 안의 return Prop.CheckAsync를 허용할까?

**결정:** 정리 코드가 먼저 돌지 않도록 await를 요구한다.

**이유:** 기다리지 않으면 property가 도는 도중에 정리 코드가 먼저 돈다.

**배경:** async가 아닌 메서드가 `using`이나 `try`/`finally` 안에서 `return Prop.CheckAsync(...)`를 쓰면, property가 끝나기 전에 정리 코드가 먼저 돈다. 구현의 빈틈을 찾는 점검에서 이 경우가 드러났다.

**검토한 안**

- **택함:** 정리 블록 안에서는 `await`를 요구하고(PMG008), 정리 블록 밖의 `return Prop.CheckAsync(...)`는 계속 허용한다.
  - 이유: property가 끝난 뒤에 정리 코드가 돌게 한다.

**관계**

- 인용한 파일: [`src/engine/gen/CallPlacement.cs`](../../src/engine/gen/CallPlacement.cs), [`src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs`](../../src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs)

[색인으로](README.md)

<a name="q372"></a>
## Q372. 알 수 없는 ConfigureAwait 옵션 금지

`지금 유효` · 2026-12-16 · 0.1.0 · 메인테이너가 정함

**질문:** ConfigureAwait에 넘긴 옵션을 알 수 없으면 어떻게 할까?

**결정:** 빌드 오류로 막는다.

**이유:** 값을 모르면 실패가 숨겨지는지 확인할 수 없고, 변수로 넘길 이유가 거의 없다.

**배경:** `ConfigureAwait`에 `SuppressThrowing`을 넘기면 실패한 작업이 성공처럼 끝나 property가 검사 없이 통과한다. 옵션을 변수로 넘기면 생성기는 그 값이 `SuppressThrowing`인지 알 수 없다.

**검토한 안**

- **택함:** bool을 받는 형태와 `SuppressThrowing`이 없는 상수 옵션만 받고, 값을 알 수 없으면 막는다.
  - 이유: 실패를 숨기는 옵션인지 판단할 수 없고, 그렇게 쓸 이유도 거의 없다.

**관계**

- 인용한 파일: [`src/engine/gen/CallPlacement.cs`](../../src/engine/gen/CallPlacement.cs), [`src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs`](../../src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs)

[색인으로](README.md)

<a name="q373"></a>
## Q373. 다른 어셈블리의 상속은 한계로 기록

`지금 유효` · 2026-12-16 · 0.1.0 · 메인테이너가 정함

**질문:** 다른 어셈블리에서 [Proposition] 클래스를 상속하는 경우를 막을까?

**결정:** 막지 않고 한계로 기록한다.

**이유:** 막으려면 실행 중에 형식을 알아내야 하는데, 그 방법은 앞서 권하지 않은 것이다.

**배경:** 다른 어셈블리에서 `[Proposition]` 클래스를 상속하면 같은 ID의 property가 두 번 돈다. 소스 생성기는 다른 어셈블리를 보지 못하므로 빌드할 때 막을 수 없다.

**검토한 안**

- **택함:** 지금은 막지 않고 PR의 '남은 것'에 기록한다.
  - 이유: 생성기로는 볼 수 없는 경우다.
- **버림:** 실행 중에 형식을 알아내 막는다.
  - 이유: 형식을 실행 중에 알아내는 방법은 앞선 질문에서 이미 권하지 않았다.

**관계**

- 참고한 결정: [Q352](#q352)
- 이 결정을 참고한 것: [Q382](github.md#q382)
- 이슈와 PR: [#77](https://github.com/hhko/Proofmark/issues/77), [PR #72](https://github.com/hhko/Proofmark/pull/72)

[색인으로](README.md)

<a name="q374"></a>
## Q374. Task를 버리는 동기 본문 금지

`지금 유효` · 2026-12-16 · 0.1.0 · 메인테이너가 정함

**질문:** Task를 버리는 동기 본문을 막을까?

**결정:** PMG009로 막는다.

**이유:** 버려진 Task의 실패는 보이지 않으므로, 이미 막기로 한 async 람다와 위험이 같다.

**배경:** `Prop.Check(d => SaveAsync(d))`처럼 동기 `Prop.Check`의 본문이 Task를 돌려주는 식이면 그 Task가 버려진다. 컴파일러 경고도 없이 검사 없이 통과하는데, async 람다가 아니라서 기존 규칙에 걸리지 않았다.

**검토한 안**

- **택함:** PMG009로 막고 `Prop.CheckAsync`를 쓰라고 안내한다.
  - 이유: async 람다와 마찬가지로 실패를 볼 수 없는 본문이다.

**관계**

- 참고한 결정: [Q369](#q369)
- 이 결정을 참고한 것: [Q377](#q377), [Q379](#q379)
- 인용한 파일: [`src/engine/gen/UnobservableBodies.cs`](../../src/engine/gen/UnobservableBodies.cs), [`src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs`](../../src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs)

[색인으로](README.md)

<a name="q375"></a>
## Q375. PMG009를 적용하는 범위

`지금 유효` · 2026-12-16 · 0.1.0 · 메인테이너가 정함

**질문:** PMG009를 어디까지 적용할까?

**결정:** [Proposition] 안에서 `Action<Drawer>`로 바뀌는 모든 async 본문에 적용한다. 범위는 [Q378](#q378)이 컴파일 전체로 넓혔다.

**이유:** 문법 규칙이 값의 흐름을 따라가는 것보다 단순하며, `[Proposition]` 안에서 이런 람다를 쓸 정당한 이유가 없다고 보았다.

**배경:** async 람다를 `Action<Drawer>` 지역 변수에 담아 넘기면 구현이 놓쳐 검사 없이 통과했다. 구현이 `Prop.Check`의 인자 자리에 직접 있는 람다만 보았기 때문이다.

**검토한 안**

- **택함:** `[Proposition]` 메서드 안에서 `Action<Drawer>`로 바뀌는 async 람다와 Task를 돌려주는 식 람다를 위치와 상관없이 막는다.
  - 이유: 값이 흘러가는 길을 따라가지 않고 문법으로 막으면 단순하고, 지역 변수, 필드, 형 변환, `?:`를 거치는 경우까지 덮는다.

**관계**

- 인용한 파일: [`src/engine/gen/UnobservableBodies.cs`](../../src/engine/gen/UnobservableBodies.cs), [`src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs`](../../src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs)

[색인으로](README.md)

<a name="q376"></a>
## Q376. 우선순위가 낮은 진단 빈틈의 처리

`지금 유효` · 2026-12-16 · 0.1.0 · 메인테이너가 정함

**질문:** 우선순위가 낮은 빈틈 넷을 어떻게 처리할까?

**결정:** ConfigureAwaitOptions는 형식까지 확인하게 고치고, 드문 오탐은 그대로 둔다.

**이유:** 고치는 비용이 적은 것만 지금 고치고, 오탐을 없애려고 흐름 분석을 들이지 않는다.

**배경:** 두 번째 빈틈 점검에서 우선순위가 낮은 항목 넷이 나왔다. 이름만 보는 `ConfigureAwaitOptions` 판정, `if (false) return;`의 오탐, 호출 뒤에서 앞으로 가는 `goto`의 오탐, 메타데이터의 async void 메서드 그룹이다.

**검토한 안**

- **택함:** `ConfigureAwaitOptions`는 형식까지 확인하게 고치고, 오탐 둘은 그대로 두며, 메타데이터의 async void 메서드 그룹은 기록만 한다.
  - 이유: 첫 항목은 고치는 비용이 적고, 오탐을 없애려면 흐름 분석을 들여야 해 비용이 더 크다.

**관계**

- 인용한 파일: [`src/engine/gen/CallPlacement.cs`](../../src/engine/gen/CallPlacement.cs), [`src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs`](../../src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs)

[색인으로](README.md)

<a name="q377"></a>
## Q377. 문장 람다 안에서 버린 Task도 금지

`지금 유효` · 2026-12-16 · 0.1.0 · 메인테이너가 정함

**질문:** 문장 람다 안에서 버린 Task도 막을까?

**결정:** "_ ="로 버린 것까지 PMG009로 막는다.

**이유:** 본문에서 기다리지 않은 Task는 실패를 볼 수 없으니 증거가 되지 못한다.

**배경:** `Prop.Check(d => { SaveAsync(d); })`처럼 문장 본문 안에서 Task를 버려도 검사 없이 통과한다. 앞선 규칙은 식 람다만 다뤘고, 컴파일러 경고 CS4014도 async 문맥에서만 나온다.

**검토한 안**

- **택함:** `[Proposition]` 안의 람다 본문에서 Task나 ValueTask를 버리면 `_ =`로 버린 것까지 PMG009로 막는다.
  - 이유: 기다리지 않은 Task는 실패를 볼 수 없어 증거가 되지 못하며, 정당한 쓰임은 `Prop.CheckAsync`로 옮기면 된다.
- **버림:** 지금은 막지 않고 PR의 '남은 것'에 기록한다.

**관계**

- 참고한 결정: [Q374](#q374)
- 인용한 파일: [`src/engine/gen/UnobservableBodies.cs`](../../src/engine/gen/UnobservableBodies.cs), [`src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs`](../../src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs)

[색인으로](README.md)

<a name="q378"></a>
## Q378. 메서드 밖에 둔 본문까지 검사

`지금 유효` · 2026-12-16 · 0.1.0 · 메인테이너가 정함

**질문:** [Proposition] 밖에 둔 본문도 검사할까?

**결정:** 검사 범위를 컴파일 전체로 넓힌다.

**이유:** 기존 문법 규칙의 범위만 넓히면 되어 규칙이 하나로 유지된다.

**배경:** 본문 람다를 클래스의 static 필드나 `Action<Drawer>`를 돌려주는 도우미 메서드에 두면 기존 규칙이 보지 못해 검사 없이 통과한다. 여러 property가 본문을 함께 쓰려고 이렇게 쓸 수 있다.

**검토한 안**

- **택함:** 컴파일 전체에서 `Action<Drawer>`로 바뀌는 async 본문, Task를 버리는 본문, async 메서드 그룹을 PMG009로 막는다.
  - 이유: 규칙이 하나로 유지되고, `Action<Drawer>`는 Proofmark의 형식이라 다른 용도와 부딪히지 않는다.
- **버림:** 본문이 도는 동안 자체 `SynchronizationContext`를 걸어 async void를 실행할 때 잡는다.
  - 이유: 실행 문맥을 바꾸는 일이라 병렬 결정과 엮이고, Task를 버리는 경우는 잡지 못한다.
- **버림:** 빌드 검사와 실행할 때의 검사를 둘 다 한다.
  - 이유: 실행할 때의 검사가 병렬 결정과 엮이므로 지금은 하지 않는다.

**관계**

- 이 결정을 참고한 것: [Q380](repository.md#q380), [Q382](github.md#q382)
- 인용한 파일: [`src/engine/gen/HiddenEntryAnalyzer.cs`](../../src/engine/gen/HiddenEntryAnalyzer.cs), [`src/engine/gen/PropositionGenerator.cs`](../../src/engine/gen/PropositionGenerator.cs), [`src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs`](../../src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs)

[색인으로](README.md)

<a name="q379"></a>
## Q379. 버리면 안 되는 값을 awaitable 전체로 확대

`지금 유효` · 2026-12-16 · 0.1.0 · 메인테이너가 정함

**질문:** Task가 아닌 기다릴 수 있는 값을 버리는 경우도 막을까?

**결정:** 기다릴 수 있는 모든 값으로 넓힌다.

**이유:** 판정이 '기다릴 수 있는 값을 버렸나' 하나로 단순해진다.

**배경:** `d => SaveAsync(d).ConfigureAwait(false)`는 Task가 아니라 `ConfiguredTaskAwaitable`을 버린다. 기존 규칙은 이 경우를 놓친다.

**검토한 안**

- **택함:** `GetAwaiter()`가 있는 모든 형식을 버리면 안 되는 값으로 본다.
  - 이유: Task를 버리는 것과 위험이 같고, 판정 기준이 하나로 단순해진다.

**관계**

- 참고한 결정: [Q374](#q374)
- 이 결정을 참고한 것: [Q380](repository.md#q380)
- 인용한 파일: [`src/engine/gen/UnobservableBodies.cs`](../../src/engine/gen/UnobservableBodies.cs), [`src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs`](../../src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs)

[색인으로](README.md)

<a name="q381"></a>
## Q381. extension 블록 안의 [Proposition] 거부

`지금 유효` · 2026-12-16 · 0.1.0 · 메인테이너가 정함

**질문:** extension 블록 안의 [Proposition]을 어떻게 할까?

**결정:** PMG004로 거부한다.

**이유:** 테스트 프레임워크가 찾지 못하는 자리이고, 대안인 컴파일러 생성 이름은 안정적이지 않다.

**배경:** C# 14의 `extension` 블록 안에 `[Proposition]`을 두면 ID에 이름 없는 구간이 생긴다. 두 블록에 같은 이름의 멤버가 있으면 서로 다른 property가 같은 ID를 받는 버그였다.

**검토한 안**

- **택함:** 메서드가 아닌 대상과 같은 진단 PMG004로 거부한다.
  - 이유: 테스트 프레임워크가 테스트 메서드로 찾지 못하는 자리라 property로 쓸 이유가 없다.
- **버림:** 컴파일러가 만드는 구현 메서드의 이름으로 ID를 준다.
  - 이유: 그 이름은 컴파일러 버전에 따라 바뀔 수 있어 ID가 흔들린다.

**관계**

- 인용한 파일: [`src/engine/gen/PropositionGenerator.cs`](../../src/engine/gen/PropositionGenerator.cs)

[색인으로](README.md)

<a name="q389"></a>
## Q389. 생성 코드 밖의 숨긴 진입점 호출 금지

`지금 유효` · 2026-12-17 · 0.1.0 · 메인테이너가 정함

**질문:** 숨긴 진입점을 사용자 코드가 부르면 어떻게 할까?

**결정:** 생성 코드 밖의 호출을 PMG011로 막는다.

**이유:** 생성기가 이미 보는 호출에서 함께 잡을 수 있다.

**배경:** `PropertyEntry.Check`와 `PropertyRegistry.Register`는 생성 코드가 부르도록 공개되어 있다. 사용자 코드가 직접 부르면 아무 ID에나 통과 증거를 쓸 수 있었다.

**검토한 안**

- **택함:** 생성 코드 밖에서 이 둘을 부르면 빌드 오류 PMG011을 낸다.
  - 이유: 생성기가 이미 모든 호출을 보고 있어 같은 자리에서 잡을 수 있다.

**관계**

- 이슈와 PR: [PR #79](https://github.com/hhko/Proofmark/pull/79)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/engine/gen/HiddenEntryAnalyzer.cs`](../../src/engine/gen/HiddenEntryAnalyzer.cs), [`src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs`](../../src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs)

[색인으로](README.md)

<a name="q413"></a>
## Q413. 컴파일러 오류가 있으면 PMG003은 생략

`지금 유효` · 2026-12-18 · 0.1.0 · 메인테이너가 정함

**질문:** 컴파일러 오류가 이미 원인을 설명할 때도 PMG003을 낼까?

**결정:** 내지 않는다.

**이유:** 원인은 컴파일러 오류가 이미 설명하고, 빌드가 실패한 상태라 잘못된 통과가 날 일도 없다.

**배경:** `Prop.Check(...)`에서 `using Proofmark;`가 빠지면 호출이 없다는 진단 PMG003이 나오지 않는다. 그런데 `using static Proofmark.Prop;`가 빠진 `Check(...)`에는 컴파일러 오류 CS0103과 PMG003이 함께 나와 두 경우의 동작이 달랐다.

**검토한 안**

- **택함:** 컴파일러 오류가 호출이 없는 이유를 이미 설명하면 PMG003을 내지 않는다.
  - 이유: PMG003이 함께 나오면 에이전트가 `Prop.Check`를 하나 더 써 넣을 수 있다.

**관계**

- 이슈와 PR: [PR #88](https://github.com/hhko/Proofmark/pull/88)
- 인용한 파일: [`src/engine/gen/PropositionGenerator.cs`](../../src/engine/gen/PropositionGenerator.cs), [`src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs`](../../src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs)

[색인으로](README.md)

<a name="q426"></a>
## Q426. 매개변수가 있는 [Proposition] 막기

`지금 유효` · 2026-12-19 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 매개변수가 있는 테스트 메서드의 [Proposition]을 무엇으로 가려 막을까?

**결정:** 특성 이름이 아니라 매개변수로 가려 빌드 오류로 막고, CancellationToken만 허용한다.

**이유:** 매개변수 테스트는 모든 행이 같은 ID로 돌아 증거가 행을 가르지 못하기 때문이다.

**배경:** Proofmark는 테스트 메서드에 `[Proposition]`을 붙이고 그 안에서 `Prop.Check`를 불러 property 하나를 검사한다. `[Theory]`나 `[TestCase]` 같은 매개변수 테스트에 이 특성을 붙이면 행마다 같은 property ID로 돌아, 남은 증거가 어느 행의 것인지 가르지 못한다.

**검토한 안**

- **택함:** 메서드에 매개변수가 있으면 빌드 오류로 막고, 프레임워크가 넣는 `CancellationToken`만 허용한다.
  - 이유: 행마다 같은 ID로 돌면 증거가 행을 가르지 못한다.
- **버림:** `[Theory]`, `[DataRow]`, `[TestCase]` 같은 특성 이름으로 가린다.

**관계**

- 이슈와 PR: [#77](https://github.com/hhko/Proofmark/issues/77), [PR #101](https://github.com/hhko/Proofmark/pull/101)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/engine/gen/PropositionGenerator.cs`](../../src/engine/gen/PropositionGenerator.cs), [`src/engine/gen/Rules.cs`](../../src/engine/gen/Rules.cs), [`src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs`](../../src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs), [`src/engine/tests/Proofmark.Tests/GeneratorTests.cs`](../../src/engine/tests/Proofmark.Tests/GeneratorTests.cs)

[색인으로](README.md)

<a name="q427"></a>
## Q427. 읽지 않은 awaitable 지역 변수 진단

`지금 유효` · 2026-12-19 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 기다리지 않은 채 지역 변수에 담은 awaitable을 어떻게 판단할까?

**결정:** 한 번도 읽지 않으면 버린 것으로 보고 PMG009로 막는다.

**이유:** 한 번도 읽지 않은 작업은 버린 것과 같고, 읽은 작업은 관찰했을 수 있어 진단하지 않는다.

**배경:** property 본문이 비동기 작업을 기다리지 않으면 엔진은 그 작업의 끝과 실패를 볼 수 없다. 작업을 지역 변수에 담기만 하고 기다리지 않는 본문은 아직 빌드 진단에 걸리지 않았다.

**검토한 안**

- **택함:** awaitable을 담은 지역 변수를 본문에서 한 번도 읽지 않으면 버린 것으로 보고 PMG009로 막는다.
  - 이유: 읽지 않은 작업은 본문이 그 끝과 실패를 관찰하지 않은 것이다.
- **버림:** 한 번이라도 읽은 지역 변수까지 진단한다.
  - 이유: 읽었다면 본문이 그 작업을 관찰했을 수 있다.

**관계**

- 이슈와 PR: [#77](https://github.com/hhko/Proofmark/issues/77), [PR #101](https://github.com/hhko/Proofmark/pull/101)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/engine/gen/UnobservableBodies.cs`](../../src/engine/gen/UnobservableBodies.cs), [`src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs`](../../src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs)

[색인으로](README.md)

<a name="q430"></a>
## Q430. llms.txt의 어긋남을 빌드 오류로

`지금 유효` · 2026-12-19 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** llms.txt가 공개 API와 어긋나면 어디서 어떻게 알릴까?

**결정:** 엔진 빌드의 오류로 알리고, 메시지에 다시 생성하는 명령을 적는다.

**이유:** 어긋난 요약은 에이전트에게 잘못된 호출을 가르치기 때문이다.

**배경:** `llms.txt`가 실제 공개 API와 어긋나면 이를 읽은 에이전트가 잘못된 호출을 배운다. 출시 기준도 어긋나면 빌드가 실패할 것을 요구해, 어느 빌드에서 어떻게 알릴지 정해야 했다.

**검토한 안**

- **택함:** 엔진 프로젝트를 빌드할 때 오류로 알리고, 오류 메시지에 다시 생성하는 명령을 적는다.
  - 이유: 고치는 방법을 오류 메시지에서 바로 알 수 있다.
- **버림:** 패키지를 쓰는 사용자의 빌드에도 이 검사를 넣는다.

**관계**

- 이 결정을 참고한 것: [Q458](docs.md#q458)
- 이슈와 PR: [#57](https://github.com/hhko/Proofmark/issues/57), [PR #104](https://github.com/hhko/Proofmark/pull/104)
- 인용한 파일: [`src/engine/build/LlmsTxt.targets`](../../src/engine/build/LlmsTxt.targets), [`src/engine/build/Proofmark.LlmsTxt.csproj`](../../src/engine/build/Proofmark.LlmsTxt.csproj), [`src/engine/src/Proofmark.csproj`](../../src/engine/src/Proofmark.csproj), [`src/engine/tests/Proofmark.Tests/LlmsTxtTests.cs`](../../src/engine/tests/Proofmark.Tests/LlmsTxtTests.cs)

[색인으로](README.md)

<a name="q493"></a>
## Q493. 숨긴 규칙 위반

`지금 유효` · 2026-12-20 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 억제한 규칙 위반이 있는 빌드를 어떻게 할까?

**결정:** 규칙 위반은 숨겨도 컴파일 오류로 남는다.

**배경:** 어셈블리에 건 억제로 빌드가 멈추면 옛 테스트 어셈블리가 남아 그대로 판정되었다.

**관계**

- 이슈와 PR: [#188](https://github.com/hhko/Proofmark/issues/188)

[색인으로](README.md)
