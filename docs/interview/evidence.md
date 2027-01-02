<!-- 생성됨: ssot/interview/ → dotnet tasks.cs -- interview render. 직접 편집하지 마세요. -->
# 증거와 판정

결정 178개입니다. [색인으로](README.md)

<a name="q8"></a>
## Q8. 요구사항은 EARS 문장과 이름 기반 ID

`지금 유효` · 2026-12-08 · 메인테이너가 정함

**질문:** 요구사항을 어떤 형식으로 쓸까?

**결정:** \*.req.md에 EARS 한 문장, 이름과 리비전으로 된 ID, Domain 필드, hash 잠금으로 쓴다.

**이유:** 사람이 읽고 승인하기 쉽고 추적성을 빌드할 때 결정적으로 확인할 수 있다. EARS에는 입력 정의역을 나타내는 표현이 없어 생성기의 근거가 될 Domain 필드를 더했다.

**배경:** 요구사항을 사람이 승인하고 기계가 추적할 수 있는 형식이 필요했다. 첫 제안은 Markdown, EARS, 일련번호 ID였고, 메인테이너가 자료를 더 조사해 다시 권고하라고 요청해 추적 도구 네 종과 관련 표준을 확인했다.

**검토한 안**

- **택함:** \*.req.md에 요구사항마다 EARS 문장 하나를 쓰고, 이름과 리비전으로 된 ID, Domain 필드, content hash 잠금 파일을 둔다.
  - 이유: 절 순서가 고정된 문장은 결정적으로 파싱되고, hash는 리비전을 올리지 않은 변경을 잡는다.
- **버림:** ID를 REQ-001 같은 일련번호로 쓴다.
  - 이유: 브랜치끼리 번호가 충돌한다.
- **버림:** Gherkin으로 쓴다.
  - 이유: 예제 중심이라 모든 입력에 대해 말하는 property와 맞지 않는다.
- **버림:** C# attribute에만 쓴다.
  - 이유: 요구사항 원문이 코드 밖에 남지 않아 사람이 승인하기 어렵다.
- **버림:** 자유 형식으로 쓴다.
  - 이유: 기계가 검증할 수 없다.

[색인으로](README.md)

<a name="q60"></a>
## Q60. 제품 식별자는 별도 ADR로 먼저

`지금 유효` · 2026-12-08 · 메인테이너가 정함

**질문:** 제품이 쓰는 식별자도 같은 결정에 넣을까?

**결정:** 별도 ADR로 나누고 엔진 API보다 먼저 정한다.

**이유:** 재현 토큰과 회귀 기억이 0.1 기준이므로 엔진 API보다 먼저 정해야 한다.

**배경:** 식별자 논의가 ADR, 실험 같은 저장소 운영 항목에 머물러 있었는데, 독립 반박에서 사용자에게 보이는 제품 식별자가 빠졌다는 지적이 나왔다. 재현 토큰과 회귀 기억은 0.1 출시 기준에 이미 들어 있었다.

**검토한 안**

- **택함:** property ID, 회귀 기억 키, 재현 토큰, 리포트 ID, [Covers] 문자열을 다루는 ADR을 0.1 엔진 API 전에 별도 라운드로 정하고 같은 원칙을 적용한다.

[색인으로](README.md)

<a name="q86"></a>
## Q86. 기준의 근거 수준과 측정 결과 분리

`지금 유효` · 2026-12-09 · 메인테이너가 정함

**질문:** 마일스톤의 측정 판정을 어디에 남길까?

**결정:** results/에 덧붙이기만 하는 기록으로 남긴다.

**이유:** 측정 결과를 적을 자리가 없는 것이 독립 검증에서 찾은 원인 가운데 하나였다.

**배경:** 출시 기준의 status는 문턱값의 근거가 어느 수준인지 나타내는데, 실제로 측정한 결과를 적을 자리는 없었다. 근거가 있다고 표시한 기준도 적어 둔 측정 장비의 경로가 거의 존재하지 않았다.

**검토한 안**

- **택함:** status는 근거 수준으로 두고 측정 결과는 추가만 하는 results/\<milestone>.json에 적으며, release check는 실패 기록이 있으면 1, 측정이 없으면 2, 모두 통과면 0을 낸다.

[색인으로](README.md)

<a name="q90"></a>
## Q90. property ID의 기본값과 고정 방법

`바뀜` · 2026-12-09 · 메인테이너가 정함

> **이 결정을 바꾼 결정:** [Q268](engine.md#q268) 메서드 하나에 Prop.Check 하나

**질문:** property의 ID를 무엇으로 할까?

**결정:** 컴파일할 때 잡은 이름을 기본값으로 하고 사용자가 고정할 수 있게 하며, 고정하는 방법은 뒤에 [Q268](engine.md#q268)이 정했다.

**이유:** 이름을 바꾸면 기억 파일의 주인이 없다는 stale 보고로 드러나고, 그때 ID를 고정하면 된다.

**배경:** property ID는 회귀 기억, 리포트, [Covers]가 모두 가리키는 키라서 0.1 엔진 API 전에 정해야 했다. 메서드 이름을 그대로 쓰면 이름을 바꿀 때 기록이 끊기고, 사람이 매번 직접 쓰게 하면 빠뜨리거나 지어내기 쉬웠다.

**검토한 안**

- **버림:** 네임스페이스, 클래스, 메서드의 전체 이름을 쓴다.
  - 이유: 메서드 이름만 바꿔도 회귀 기억이 끊긴다.
- **버림:** Prop.Check에 slug를 매번 직접 쓴다.
  - 이유: 쓸 것이 늘고 LLM이 빠뜨리거나 지어내기 쉽다.
- **택함:** 컴파일할 때 소스 생성기가 잡은 이름을 기본값으로 하고, 원하면 [PropertyId]로 고정한다.
  - 이유: 작성 부담이 없고 리플렉션을 쓰지 않아 AOT 원칙을 지킨다.

**관계**

- 이 결정을 참고한 것: [Q95](#q95)

[색인으로](README.md)

<a name="q91"></a>
## Q91. 재현 토큰에 담을 내용

`지금 유효` · 2026-12-09 · 메인테이너가 정함

**질문:** 재현 토큰에 무엇을 담을까?

**결정:** 형식 버전, seed, 크기, 축소된 선택 기록을 담고 맞지 않으면 seed로 다시 찾기로 했으며, 크기는 뒤에 ADR 0022에서 뺐다.

**이유:** seed로 되돌아가는 동작이 생성기 변경에 강한 재현 키가 없다는 공백을 메운다.

**배경:** 실패를 다시 돌려 보는 한 줄짜리 재현 토큰에 무엇을 담을지 정해야 했다. seed만 담으면 축소를 다시 해야 하고, 축소된 선택 기록을 담으면 생성기를 고쳤을 때 기록이 맞지 않게 된다. 조사한 라이브러리들에는 생성기 변경에 강한 재현 키가 없었다.

**검토한 안**

- **버림:** seed만 담는다.
  - 이유: 다시 돌릴 때 축소도 다시 해야 한다.
- **택함:** 형식 버전, seed, 크기, 축소된 선택 기록을 담고, 맞지 않으면 seed로 다시 찾아 축소하며 토큰이 낡았다고 리포트에 적는다.
  - 이유: 최소 반례가 바로 재현되고 생성기가 바뀌어도 멈추지 않는다.

[색인으로](README.md)

<a name="q92"></a>
## Q92. 회귀 기억 파일과 장기 운영 규칙

`지금 유효` · 2026-12-09 · 메인테이너가 정함

**질문:** 회귀 기억을 어떤 파일로 저장할까?

**결정:** property마다 커밋하는 JSONL 파일 하나로 두고 장기 운영 규칙을 함께 정한다.

**이유:** 실패만 저장하므로 파일이 끝없이 늘 가능성은 낮고, 다른 도구가 실제로 겪은 문제는 규칙으로 막을 수 있다. 세션이 바뀌어도 실패 기록이 남는다.

**배경:** 실패한 반례를 property마다 JSONL 파일 하나에 적어 git에 커밋하자는 안에 대해, 메인테이너가 오래 운영해도 합리적인지 확인을 요청했다. proptest와 ephyra 등의 사례를 조사하니 이름 변경으로 남는 고아 파일, 생성기 변경으로 의미를 잃는 회귀, 병합 충돌, 파일 이름 충돌이 실제로 생길 수 있었다.

**검토한 안**

- **택함:** property마다 JSONL 파일 하나를 커밋하고, 파일 이름에 ID 해시 넣기, 정렬해 다시 쓰기, stale을 통과로 세지 않기, CI에서는 쓰지 않기 같은 장기 운영 규칙을 더한다.
  - 이유: 충돌이 property 단위로 좁아지고 사람과 에이전트, 리뷰가 같은 파일을 읽는다.
- **버림:** git이 무시하는 로컬 DB에 둔다.
- **버림:** 파일 하나에 모든 반례를 둔다.

**관계**

- 이 결정을 참고한 것: [Q97](#q97)

[색인으로](README.md)

<a name="q94"></a>
## Q94. [Covers] 리비전 유지와 무마 방지

`지금 유효` · 2026-12-09 · 메인테이너가 정함

**질문:** [Covers]의 요구사항 문자열에 리비전을 넣을까?

**결정:** ADR 0004대로 넣고, 번호만 올려 무마하는 일을 드러내는 장치를 더한다.

**이유:** 형식을 바꿔서는 무마를 막을 수 없으므로 형식은 두고 무마가 드러나게 한다. 리비전을 쓰면 요구사항이 바뀔 때 낡은 덮음이 드러난다.

**배경:** 테스트가 덮는 요구사항을 [Covers]에 적을 때 리비전까지 쓸지 물었고, 메인테이너가 전수 조사를 요청했다. 조사해 보니 ADR 0004가 이미 리비전을 넣기로 정해 두었다. 실제 위험은 에이전트가 테스트를 다시 보지 않고 리비전 번호만 올려 낡았다는 경고를 끄는 것이었다.

**검토한 안**

- **택함:** ADR 0004의 형식을 유지하고, 번호를 올려 주는 자동 수정을 만들지 않기, 요구사항 문장의 차이 보여 주기, 리비전만 바뀐 변경을 리포트에 표시하기를 더한다.
  - 이유: 무마를 막지는 못해도 리뷰어에게 드러낸다.
- **버림:** 이름만 쓰고 해시로 요구사항의 변경을 잡는다.
  - 이유: 전부 승인 한 번으로 경고를 끄는 같은 구멍이 있다.

**관계**

- 이 결정을 참고한 것: [Q97](#q97)

[색인으로](README.md)

<a name="q95"></a>
## Q95. property ID의 충돌 방지와 stale 판정

`지금 유효` · 2026-12-09 · 메인테이너가 정함

**질문:** property ID에 무엇까지 넣어야 겹치지 않을까?

**결정:** 네임스페이스, 제네릭 인자 수, 오버로드의 매개변수까지 넣고, 없어진 ID는 전체 목록과 비교해 찾는다.

**이유:** 일부 테스트만 돌린 실행에서 나머지를 stale로 오판하지 않으려면 전체 목록과 비교해야 한다.

**배경:** property ID를 컴파일할 때 잡은 이름으로 하기로 했지만 어디까지 넣을지는 구체적이지 않았다. 제네릭이나 오버로드가 있으면 ID가 겹칠 수 있고, 테스트를 일부만 돌리면 나머지 기억 파일을 주인 없는 것으로 잘못 볼 수 있었다.

**검토한 안**

- **택함:** 네임스페이스를 포함한 전체 이름에 제네릭 인자 수와 오버로드의 매개변수 형식을 더하고, 소스 생성기가 만든 전체 ID 목록과 비교해 stale을 판정한다.
  - 이유: 테스트를 일부만 돌려도 나머지를 stale로 오판하지 않는다.

**관계**

- 참고한 결정: [Q90](#q90)
- 이 결정을 참고한 것: [Q97](#q97), [Q107](engine.md#q107)

[색인으로](README.md)

<a name="q96"></a>
## Q96. suspect 진단의 정의

`지금 유효` · 2026-12-09 · 메인테이너가 정함

**질문:** 의심스러운 연결(suspect)을 무엇으로 정의할까?

**결정:** 본문은 바뀌었는데 리비전이 그대로인 요구사항으로 한다.

**배경:** 요구사항 추적 분석기의 출시 기준에 suspect라는 진단이 들어 있었지만, 전수 조사 결과 어느 문서에도 정의가 없었다.

**검토한 안**

- **택함:** suspect를 hash lock 위반, 곧 본문은 바뀌었는데 리비전이 그대로인 요구사항으로 정의한다.

**관계**

- 이 결정을 참고한 것: [Q97](#q97)

[색인으로](README.md)

<a name="q97"></a>
## Q97. 제품 식별자 결정을 초안 하나에

`지금 유효` · 2026-12-09 · 메인테이너가 정함

**질문:** 제품 식별자 결정을 어디에 적을까?

**결정:** ADR 초안 하나에 모아 적고 ADR 0004와 0008을 보완한다.

**이유:** 요구사항의 리비전은 일부러 링크를 무효로 만들어 재검토를 강제하는 장치이므로 예외로 둔다는 설명이 필요했다.

**배경:** 회귀 기억, [Covers], property ID, suspect에 관한 결정을 어디에 기록할지 정해야 했다. ADR 0008이 0.1 엔진 API 전에 제품 식별자를 별도 ADR로 정하라고 예고했고, 요구사항만 식별자에 리비전을 넣는 이유는 문서에 없었다.

**검토한 안**

- **택함:** 쓰고 있는 제품 식별자 ADR 초안 하나에 함께 적고, ADR 0004와 0008을 보완한다고 표시하며 요구사항만 예외인 이유를 적는다.
  - 이유: 이 초안이 ADR 0008이 예고한 별도 ADR이다.

**관계**

- 참고한 결정: [Q92](#q92), [Q93](cli.md#q93), [Q94](#q94), [Q95](#q95), [Q96](#q96)

[색인으로](README.md)

<a name="q233"></a>
## Q233. 첫 마일스톤에 얇은 증명 판정 기준 추가

`지금 유효` · 2026-12-10 · 0.1.0 · 메인테이너가 정함

**질문:** 첫 마일스톤에서 증명 판정을 어떻게 잴까?

**결정:** 얇은 증명 판정을 재는 기준 crit:flow.thin-verdict를 더한다.

**이유:** 목표를 재는 기준이 없으면 목표를 이루지 못해도 마일스톤이 닫힐 수 있다.

**배경:** 0.1의 목표는 red에서 green을 거쳐 리포트로 증명하는 것인데, 0.1의 출시 기준 가운데 red 기록이나 증명됨 판정을 보는 것이 하나도 없었다.

**검토한 안**

- **택함:** red 없이 통과하면 증명 아님, 검사를 한 번도 하지 않으면 거부, red 다음에 green이면 증명됨이라는 세 사례로 판정하는 기준을 둔다
  - 이유: 0.1의 목표가 처음부터 끝까지 이어졌는지를 직접 확인한다

[색인으로](README.md)

<a name="q239"></a>
## Q239. "증명 아님"은 통과, 검사 0회는 실패

`지금 유효` · 2026-12-10 · 0.1.0 · 메인테이너가 정함

**질문:** red 기록 없이 통과한 property를 테스트에서 어떻게 보일까?

**결정:** 테스트로는 통과로 두고, 값을 한 번도 검사하지 못하면 실패로 한다.

**이유:** red 기록이 없는 것은 남은 작업이지 테스트 실패가 아니다. 이 판정은 CLI가 종료 코드로 알리므로 CI에서 막을 수 있다.

**배경:** Proofmark는 구현 전 실패(red) 기록이 없는 통과를 "증명 아님"으로 판정한다. 조사해 보니 특정 테스트 프레임워크를 참조하지 않고는 판정 보류나 건너뜀을 알릴 방법이 거의 없었다. 그래서 이런 판정을 테스트 결과의 통과와 실패 가운데 어느 쪽으로 보일지 정해야 했다.

**검토한 안**

- **택함:** "증명 아님"은 테스트 통과로 보이고 CLI가 종료 코드 2로 알리며, 값을 한 번도 검사하지 못한 실행만 예외를 던져 실패로 보인다.
  - 이유: 처음 쓴 property에 red 기록이 없는 것은 자연스럽고, 검사 0회는 증거가 전혀 없으며 실행 중에 바로 알 수 있다.
- **버림:** "증명 아님"도 테스트 실패로 보인다.
  - 이유: property를 처음 쓸 때마다 실패로 보여 평소 개발 흐름이 막힌다.

[색인으로](README.md)

<a name="q265"></a>
## Q265. red 증거를 커밋하는 기록으로

`일부 바뀜` · 2026-12-14 · 0.1.0 · 메인테이너가 정함

> **일부를 바꾼 결정:** [Q525](#q525) 판정마다 엔진 stub으로 다시 확인

**질문:** red 증거를 어떻게 남길까?

**결정:** 커밋하는 기록으로 남긴다.

**이유:** 커밋하지 않으면 새 클론과 CI의 판정이 달라진다. 본문 해시는 red를 얻은 뒤 property를 약하게 고치는 것을 막는다.

**배경:** README는 구현 전 실패(red)의 기록을 증거로 남긴다고 하면서 git 밖의 증거 DB는 만들지 않는다고 했다. 그러나 저장소 전체 리뷰에서 그 기록이 무엇이고 어디에 누가 남기는지 정해지지 않은 것이 드러났다. 이 기록에 기대는 0.1과 0.6 기준의 정의도 서로 달랐다.

**검토한 안**

- **택함:** property마다 본문 해시와 재현 토큰을 담은 red 기록을 테스트 프로젝트에 커밋하고, 쓰기는 로컬 CLI가, CI는 읽기만 한다.
  - 이유: 기록을 남긴다는 것과 git 밖 DB를 두지 않는다는 것을 함께 지키는 유일한 안이다.
- **버림:** 실행할 때마다 stub에 대고 실패하는지 다시 계산한다.
  - 이유: 0.1에 stub을 만드는 장치가 필요하다.
- **버림:** 기록을 커밋하고 CI가 재현 토큰을 다시 돌려 확인한다.

**관계**

- 이슈와 PR: [PR #22](https://github.com/hhko/Proofmark/pull/22)
- 인용한 파일: [`ssot/release-criteria.json`](../../ssot/release-criteria.json)

[색인으로](README.md)

<a name="q266"></a>
## Q266. 단언으로 반증된 실패만 red로

`일부 바뀜` · 2026-12-14 · 0.1.0 · 메인테이너가 정함

> **일부를 바꾼 결정:** [Q528](#q528) 약속 3은 거부에 대한 사실

**질문:** 어떤 실패를 red로 셀까?

**결정:** 단언으로 반증된 실패만 red로 센다.

**이유:** 예외만 던지는 stub의 실패까지 세면 약속 3이 아무것도 거르지 못한다.

**배경:** stub이 NotImplementedException을 던지기만 해도 property는 실패한다. 이런 실패까지 구현 전 실패(red)로 세면 모든 property가 저절로 red를 얻어, 먼저 실패한 것만 증거로 삼는다는 약속 3이 아무것도 거르지 못한다.

**검토한 안**

- **택함:** property의 단언이 실패한 경우만 red로 세고 NotImplementedException은 세지 않는다.
  - 이유: 실제로 요구사항이 반증된 실패만 증거가 된다.
- **버림:** 실패라면 모두 red로 센다.
  - 이유: 모든 property가 저절로 red를 얻는다.

**관계**

- 인용한 파일: [`ssot/release-criteria.json`](../../ssot/release-criteria.json)

[색인으로](README.md)

<a name="q269"></a>
## Q269. 병합된 요구사항을 승인으로

`지금 유효` · 2026-12-14 · 0.1.0 · 메인테이너가 정함

**질문:** 0.1에서 승인한 요구사항이란 무엇인가?

**결정:** 병합되어 main에 들어온 요구사항이다.

**이유:** 새 도구 없이 기존 병합 권한으로 승인을 정의할 수 있다. 승인 뒤의 변경은 ADR 0004의 해시 잠금이 잡는다.

**배경:** 미션은 승인한 요구사항에서 시작한다. 그런데 문서마다 "승인"이 요구사항, property 목록, 잠금, 리뷰어의 판단이라는 서로 다른 대상을 가리켰고, 이를 정할 설계 묶음에는 ADR이 없었다.

**검토한 안**

- **택함:** PR로 병합되어 main에 들어온 \*.req.md 요구사항을 승인된 것으로 본다.
  - 이유: 새 도구가 필요 없고, 병합 권한이 메인테이너에게 있다는 저장소 규칙과 같은 모양이다.
- **버림:** CLI 명령이 lock 파일에 해시를 쓰는 것을 승인으로 본다.
  - 이유: 0.1에 새 명령이 필요하다.
- **버림:** 0.1에서는 승인을 정의하지 않는다.

**관계**

- 이슈와 PR: [PR #22](https://github.com/hhko/Proofmark/pull/22)

[색인으로](README.md)

<a name="q276"></a>
## Q276. 관문을 끄는 스위치를 공개할지

`지금 유효` · 2026-12-14 · 0.1.0 · 메인테이너가 정함

**질문:** 판정 관문을 끄는 스위치를 공개할까?

**결정:** 공개하되, 관문을 끈 실행은 "증명됨"을 내지 않는다.

**이유:** 하니스가 공개 API만 쓰면 측정이 타당해진다. 관문을 꺼도 증거가 생기지 않으므로 에이전트가 이를 이용해 통과할 수 없다.

**배경:** 사례 연구는 판정 관문을 끈 실행과 켠 실행을 비교해야 한다. 그런데 관문을 끄는 스위치를 사용자에게 열면, 증거 없는 통과를 막는 약속 2와 먼저 실패한 것만 증거로 삼는 약속 3이 설정 하나로 무력해질 수 있었다.

**검토한 안**

- **택함:** 스위치를 공개하되, 끈 실행은 리포트에 "관문 꺼짐"을 남기고 증명 판정 없이 종료 코드 2를 낸다.
  - 이유: 공개 API만으로 측정할 수 있고, 관문을 꺼서 통과를 얻을 수도 없다.
- **버림:** 공개하지 않고 측정 하니스만 내부 진입점으로 끈다.

**관계**

- 이슈와 PR: [PR #22](https://github.com/hhko/Proofmark/pull/22)

[색인으로](README.md)

<a name="q384"></a>
## Q384. 결과 파일의 기본 위치와 지난 결과 판정

`일부 바뀜` · 2026-12-17 · 0.1.0 · 메인테이너가 정함

> **일부를 바꾼 결정:** [Q387](#q387) 이번 실행의 결과만 증거로 세기

**질문:** 결과 파일을 어디에 두고 지난 결과를 증거로 셀까?

**결정:** 테스트 어셈블리 옆 proofmark/에 두고 같은 빌드의 지난 결과도 센다. 지난 결과를 세는 부분은 [Q387](#q387)이 뒤집었고 위치는 유효하다.

**이유:** 종료 코드 2의 뜻을 정하는 일이라 #51의 완료 조건에 속하고, 결정적 빌드에서는 코드가 같으면 MVID도 같다.

**배경:** 지난 실행의 결과 파일이 남아 있으면, 지금은 실패하는 property가 필터 때문에 돌지 않았을 때도 리포트에 통과로 보일 수 있다. 결과 파일을 어디에 쓰고 어떤 지난 결과를 증거로 셀지 정해야 했다.

**검토한 안**

- **택함:** 테스트 어셈블리 옆 `proofmark/`에 쓰고, 같은 빌드(어셈블리 MVID)의 결과가 없는 ID는 남은 작업(2)으로 본다.
  - 이유: 같은 코드와 같은 seed는 같은 판정을 내므로 같은 빌드의 결과는 필터로 이번에 돌지 않았어도 유효하다고 보았다.

**관계**

- 이슈와 PR: [PR #79](https://github.com/hhko/Proofmark/pull/79)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/collab/src/Report.cs`](../../src/collab/src/Report.cs), [`src/collab/tests/Proofmark.Cli.Tests/EvidenceTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/EvidenceTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/ExitCodeTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/ExitCodeTests.cs)

[색인으로](README.md)

<a name="q387"></a>
## Q387. 이번 실행의 결과만 증거로 세기

`일부 바뀜` · 2026-12-17 · 0.1.0 · 메인테이너가 정함

> **일부를 바꾼 결정:** [Q504](#q504) 한 세션 안의 여러 실행

**질문:** 지난 실행의 결과를 증거로 셀까?

**결정:** 세지 않고 이번 실행의 결과만 증거로 센다.

**이유:** 증거는 전체 실행에서 나와야 하며, 필터로 돌린 실행이 2를 내는 것은 사실 그대로다.

**배경:** 제품 코드의 본문만 바꾸고 다시 빌드하면 테스트 어셈블리의 MVID가 그대로다. 그래서 필터로 일부만 돌리면 리포트가 예전 통과를 같은 빌드의 증거로 세어 0을 낼 수 있다고 메인테이너가 지적했다.

**검토한 안**

- **택함:** 이번 실행에서 돈 결과만 증거로 세고, 돌지 않은 property는 남은 작업(2)으로 본다.
  - 이유: 제품 본문뿐 아니라 데이터 파일, 설정, 네이티브 라이브러리가 바뀐 경우도 막는다.
- **버림:** 참조 어셈블리의 MVID를 빌드 지문에 더한다.
  - 이유: 코드가 아닌 입력이 바뀐 경우를 막지 못하고, 참조 닫힘 전체의 MVID를 모아야 한다.

**관계**

- 이 결정이 일부를 바꾼 것: [Q384](#q384)
- 이슈와 PR: [PR #79](https://github.com/hhko/Proofmark/pull/79)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/collab/tests/Proofmark.Cli.Tests/EvidenceTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/EvidenceTests.cs), [`src/engine/src/PropertyRegistry.cs`](../../src/engine/src/PropertyRegistry.cs), [`src/engine/tests/verdict/RecordTrustTests.cs`](../../src/engine/tests/verdict/RecordTrustTests.cs)

[색인으로](README.md)

<a name="q388"></a>
## Q388. 돌지 않은 어셈블리의 결과는 #52에서

`지금 유효` · 2026-12-17 · 0.1.0 · 메인테이너가 정함

**질문:** 이번에 돌지 않은 어셈블리의 지난 결과를 지금 막을까?

**결정:** 지금은 막지 않고 #52로 넘긴다.

**이유:** 기본 결과 폴더는 어셈블리마다 따로라서, `PROOFMARK_RESULTS`로 폴더를 함께 쓸 때만 생기는 빈틈이다.

**배경:** 두 테스트 어셈블리가 결과 폴더 하나를 함께 쓰고 이번에 하나만 돌리면, 다른 어셈블리의 ID 목록과 결과는 둘 다 지난 실행 것이라 서로 맞아 보인다. 이번 실행의 결과만 세는 방법으로도 이 경우는 막지 못한다.

**검토한 안**

- **택함:** #51의 '남은 것'에 적고 #52의 완료 조건으로 넘긴다.
  - 이유: 어떤 실행을 증거로 볼지는 red 기록과 '증명됨' 판정을 정하는 #52에서 함께 정하는 것이 맞다.

**관계**

- 이 결정을 참고한 것: [Q392](#q392), [Q400](github.md#q400)
- 이슈와 PR: [PR #79](https://github.com/hhko/Proofmark/pull/79)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q390"></a>
## Q390. 결과 폴더에 쓸 수 없을 때의 처리

`지금 유효` · 2026-12-17 · 0.1.0 · 메인테이너가 정함

**질문:** 결과 폴더에 쓸 수 없으면 어떻게 할까?

**결정:** 기본 폴더면 통과를 유지하고, 사용자가 지정한 폴더면 실패한다.

**이유:** 기본 폴더에서는 증거만 남지 않을 뿐이고, 그 사실은 CLI가 2로 알린다.

**배경:** 엔진이 결과를 쓰지 못하면 통과한 property도 그 예외로 실패했다. 그러면 bin 폴더를 쓸 수 없는 환경에서는 모든 테스트가 실패한다.

**검토한 안**

- **택함:** 기본 폴더면 통과를 유지하고 리포트에 not-run으로 보이게 하며, `PROOFMARK_RESULTS`를 지정했을 때만 실패로 한다.
  - 이유: 기본 폴더에 쓰지 못해도 테스트 결과는 맞고, 폴더를 지정한 사용자는 증거를 원한 것이다.

**관계**

- 이 결정을 참고한 것: [Q392](#q392)
- 이슈와 PR: [PR #79](https://github.com/hhko/Proofmark/pull/79)
- 인용한 파일: [`src/collab/tests/Proofmark.Cli.Tests/EvidenceTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/EvidenceTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/KeptResultsTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/KeptResultsTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/SessionTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/SessionTests.cs), [`src/engine/src/Prop.cs`](../../src/engine/src/Prop.cs), [`src/engine/src/ResultFiles.cs`](../../src/engine/src/ResultFiles.cs)

[색인으로](README.md)

<a name="q392"></a>
## Q392. 쓸 수 없게 된 폴더의 지난 증거

`지금 유효` · 2026-12-17 · 0.1.0 · 메인테이너가 정함

**질문:** 쓸 수 없게 된 결과 폴더에 남은 지난 증거를 어떻게 할까?

**결정:** 지금은 한계로 적고 #52로 넘긴다.

**이유:** 이미 #52로 넘긴, 돌지 않은 어셈블리의 지난 결과와 같은 종류의 빈틈이다.

**배경:** 앞 실행의 증거가 든 기본 폴더가 나중에 읽기 전용이 되면 엔진이 ID 목록을 바꾸지 못해 지난 증거가 계속 맞아 보인다. 기본 폴더에 쓰지 못해도 통과를 유지하기로 했으므로 엔진만으로는 이 경우를 알 수 없다.

**검토한 안**

- **택함:** 진입점 초안에 알려진 한계로 적고 #52의 완료 조건으로 넘긴다.
  - 이유: #52가 어떤 실행을 증거로 볼지 정하는 이슈다.

**관계**

- 참고한 결정: [Q388](#q388), [Q390](#q390)
- 이 결정을 참고한 것: [Q400](github.md#q400)
- 이슈와 PR: [PR #79](https://github.com/hhko/Proofmark/pull/79)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q394"></a>
## Q394. 출시용 엔진에서 InternalsVisibleTo 제거

`지금 유효` · 2026-12-17 · 0.1.0 · 메인테이너가 정함

**질문:** 출시하는 엔진이 다른 어셈블리에 내부를 열어 둘까?

**결정:** InternalsVisibleTo를 빼고 형식 정의를 소스로 공유하며, PMG011의 예외도 없앤다.

**이유:** 어셈블리 이름만으로 증거를 위조할 수 있는 상태로 내보내지 않는다.

**배경:** 엔진 어셈블리에 서명이 없어 `InternalsVisibleTo`는 어셈블리 이름만 본다. 사용자가 테스트 어셈블리 이름을 `Proofmark.Tests`나 `Proofmark.Cli`로 지으면 PMG011이 나지 않고 internal 진입점까지 불러 증거를 위조할 수 있었다.

**검토한 안**

- **택함:** Release 빌드에서 `InternalsVisibleTo`를 빼고, CLI는 형식 정의를 소스로 공유하며, PMG011의 예외를 없애고 패키지 테스트로 확인한다.
  - 이유: 이름 하나로 증거를 위조할 수 있는 상태로 출시하지 않으며, 고치는 비용도 작다.
- **버림:** 어셈블리에 서명한다.
  - 이유: 공개 저장소에 둔 키로는 누구나 서명할 수 있어 막지 못한다.

**관계**

- 이 결정을 참고한 것: [Q640](#q640)
- 이슈와 PR: [PR #79](https://github.com/hhko/Proofmark/pull/79)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/collab/src/Proofmark.Cli.csproj`](../../src/collab/src/Proofmark.Cli.csproj), [`src/engine/gen/GeneratorOutput.cs`](../../src/engine/gen/GeneratorOutput.cs), [`src/engine/gen/HiddenEntryAnalyzer.cs`](../../src/engine/gen/HiddenEntryAnalyzer.cs), [`src/engine/src/Proofmark.csproj`](../../src/engine/src/Proofmark.csproj), [`src/engine/src/ResultFormat.cs`](../../src/engine/src/ResultFormat.cs), [`src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs`](../../src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs), [`src/engine/tests/Proofmark.Tests/PackageTests.cs`](../../src/engine/tests/Proofmark.Tests/PackageTests.cs), [`src/engine/tests/Proofmark.Tests/PropTests.cs`](../../src/engine/tests/Proofmark.Tests/PropTests.cs)

[색인으로](README.md)

<a name="q396"></a>
## Q396. 빌드 검사가 막는 범위는 실수까지

`지금 유효` · 2026-12-17 · 0.1.0 · 메인테이너가 정함

**질문:** 빌드 검사가 막을 범위를 어디까지로 할까?

**결정:** 실수까지만 막고, 작정한 위조는 CI와 커밋된 기록이 막는다.

**이유:** 작정한 위조는 에이전트가 손댈 수 없는 CI와 커밋된 기록에서 막아야 한다.

**배경:** 증거를 위조할 수 있는 구멍을 막아 왔지만, 어디까지 막을지 정한 결정이 없다고 메인테이너가 지적했다. 결과 폴더에 파일을 손으로 쓰기만 해도 CLI가 그대로 믿으므로, 작정한 위조는 빌드 검사로 막을 수 없었다.

**검토한 안**

- **택함:** 빌드 검사와 결과 판정은 실수로 생기는 잘못된 통과까지만 막고, 작정한 위조는 CI와 커밋된 기록에서 막는다.
  - 이유: 에이전트가 쓸 수 있는 작업 트리 안의 검사로는 그 에이전트를 끝내 막을 수 없다.

**관계**

- 참고한 결정: [Q395](repository.md#q395)
- 이 결정을 참고한 것: [Q397](#q397), [Q400](github.md#q400)
- 이슈와 PR: [#80](https://github.com/hhko/Proofmark/issues/80), [PR #79](https://github.com/hhko/Proofmark/pull/79)

[색인으로](README.md)

<a name="q397"></a>
## Q397. 한 실행에서 한 번 실패하면 실패로 유지

`지금 유효` · 2026-12-17 · 0.1.0 · 메인테이너가 정함

**질문:** 한 실행에서 같은 ID가 실패한 뒤 통과하면 어떻게 판정할까?

**결정:** 한 번이라도 실패했으면 실패로 남긴다.

**이유:** 매개변수 테스트를 빌드 오류로 막는 일(#77) 전까지 이 빈틈이 남는다. 재시도로 통과해도 실패로 남는 비용이 있지만, 그 실패는 실제로 일어난 것이다.

**배경:** `[DataRow]`처럼 매개변수가 있는 테스트는 한 실행에서 같은 ID가 여러 번 돈다. 첫 행이 실패하고 다음 행이 통과하면 마지막 결과가 남아 리포트가 통과와 0을 냈다.

**검토한 안**

- **택함:** 같은 실행에서 같은 ID가 한 번이라도 실패하면 뒤에 통과해도 실패로 남긴다.
  - 이유: 실수로 생기는 잘못된 통과를 막는 보수적인 쪽이다.

**관계**

- 참고한 결정: [Q396](#q396)
- 이슈와 PR: [PR #79](https://github.com/hhko/Proofmark/pull/79)
- 인용한 파일: [`src/collab/tests/Proofmark.Cli.Tests/EvidenceTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/EvidenceTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/KeptResultsTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/KeptResultsTests.cs), [`src/engine/src/ResultFiles.cs`](../../src/engine/src/ResultFiles.cs)

[색인으로](README.md)

<a name="q406"></a>
## Q406. 본문 해시가 덮는 코드의 범위

`지금 유효` · 2026-12-17 · 0.1.0 · 메인테이너가 정함

**질문:** property 본문의 해시가 어디까지 덮을까?

**결정:** 본문이 닿는 테스트 프로젝트 안의 코드 전부를 덮는다.

**이유:** red 뒤에 property를 고치면 무효라는 약속이 도우미 하나로 깨지지 않게 한다. 자주 무효가 되는 쪽이 안전하다.

**배경:** red 기록은 property 본문의 해시를 담아, 본문이 바뀌면 무효가 된다. 그런데 해시가 `[Proposition]` 메서드의 본문만 덮어, 다른 메서드를 넘기거나 도우미를 쓰면 단언을 지워도 '증명됨'과 0이 나왔다.

**검토한 안**

- **택함:** 본문이 가리키는 테스트 프로젝트 안의 코드 전부(메서드, 로컬 함수, 초기값, 상수)를 재귀로 따라가 해시한다.
  - 이유: 약해진 property가 '증명됨'으로 남는 것을 막고, 지나치게 무효가 되어도 red를 다시 기록하면 된다.

**관계**

- 이 결정을 참고한 것: [Q409](terms.md#q409), [Q411](terms.md#q411)
- ADR: [`ADR 0023`](../../ssot/adr/0023-evidence-record.md)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/collab/tests/Proofmark.Cli.Tests/OutdatedRedTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/OutdatedRedTests.cs), [`src/engine/gen/CodeHashes.cs`](../../src/engine/gen/CodeHashes.cs), [`src/engine/gen/PropositionGenerator.cs`](../../src/engine/gen/PropositionGenerator.cs), [`src/engine/tests/verdict/Bench.cs`](../../src/engine/tests/verdict/Bench.cs), [`src/engine/tests/verdict/BodyHashTests.cs`](../../src/engine/tests/verdict/BodyHashTests.cs)

[색인으로](README.md)

<a name="q407"></a>
## Q407. 뜻이 같은 수정도 red 기록을 무효로

`지금 유효` · 2026-12-17 · 0.1.0 · 메인테이너가 정함

**질문:** 뜻이 같은 수정도 red 기록을 무효로 만드는 문제를 어떻게 할까?

**결정:** 한계로 두고, stub 커밋에서 다시 돌려 푸는 일을 #81로 남긴다.

**이유:** 토큰 해시는 잘못된 통과가 나지 않는 안전한 방향이고, 실행으로 다시 확인하는 일은 property의 약화를 잡는 v0.6.0의 출시 기준과 같은 문제다.

**배경:** 본문 해시는 공백과 주석만 빼고 토큰 단위로 비교하므로, 변수 이름이나 서식을 바꾼 수정도 red 기록을 무효로 만든다. 처음에는 알려진 한계로 두자고 했으나, 메인테이너가 1.0.0까지 남는 한계인지와 풀 방법이 없는지를 물어 질문을 고쳐 썼다.

**검토한 안**

- **택함:** #52에서는 토큰 해시를 유지하고, red를 얻은 커밋의 stub에 대고 다시 돌려 red를 얻는 일을 v0.6.0의 새 이슈로 만든다.
  - 이유: 두 코드의 뜻이 같은지 판정하는 대신, 고친 property가 구현 전 코드에서 여전히 실패하는지를 실행으로 확인할 수 있다.
- **버림:** 풀 계획 없이 알려진 한계로만 두고 정규화를 나중으로 미룬다.
  - 이유: 그대로 두면 1.0.0까지 남는 한계가 된다.
- **버림:** 토큰 대신 컴파일러의 의미 구조(연산 트리)를 해시한다.
  - 이유: 흔한 경우는 덮지만 완벽하지 않으므로, 불편이 먼저 드러나면 앞당긴다.

**관계**

- 이슈와 PR: [#81](https://github.com/hhko/Proofmark/issues/81)
- 인용한 파일: [`src/engine/gen/CodeHashes.cs`](../../src/engine/gen/CodeHashes.cs), [`src/engine/tests/verdict/BodyHashTests.cs`](../../src/engine/tests/verdict/BodyHashTests.cs)

[색인으로](README.md)

<a name="q416"></a>
## Q416. 0.1.0에 [Covers]의 최소 연결 포함

`지금 유효` · 2026-12-18 · 0.1.0 · 메인테이너가 정함

**질문:** 요구사항과 property를 잇는 [Covers]를 0.1.0에 넣을까?

**결정:** 최소한의 연결만 넣고 검증은 0.4.0에서 한다.

**이유:** 첫 마일스톤은 얇게라도 미션 전체를 거쳐야 한다.

**배경:** 튜토리얼은 요구사항과 property를 잇는 `[Covers]`와 리포트의 `covers`를 보여 주지만, 엔진에는 둘 다 없었다. 기능 표는 0.1.0에 이 연결이 있다고 적었는데 만들 이슈도 없었다.

**검토한 안**

- **택함:** `[Covers]` 특성의 문자열을 결과 파일과 리포트의 `covers`에 싣는 최소 연결만 넣고, 검증과 `[Derived]`는 0.4.0에서 한다.
  - 이유: 튜토리얼이 약속하는 '요구사항이 증명되었다'가 이 연결이 있어야 참이 된다.
- **버림:** 연결을 빼고 튜토리얼에서도 지운다.
  - 이유: 0.1.0의 판정이 요구사항이 아니라 property만 증명하게 된다.

**관계**

- 이 결정을 참고한 것: [Q671](engine.md#q671)
- 이슈와 PR: [#89](https://github.com/hhko/Proofmark/issues/89), [PR #95](https://github.com/hhko/Proofmark/pull/95)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/collab/tests/Proofmark.Cli.Tests/RequirementTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/RequirementTests.cs)

[색인으로](README.md)

<a name="q439"></a>
## Q439. 이번 세션의 결과만 증거로 세기

`지금 유효` · 2026-12-19 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 어떤 결과를 이번 실행의 증거로 셀까?

**결정:** 같은 세션(PROOFMARK_SESSION)의 결과만 센다.

**이유:** 이번 실행을 가르는 값이 있어야 지난 결과를 증거에서 뺄 수 있기 때문이다.

**배경:** 리포트는 결과 폴더에 남은 지난 결과도 증거로 세어, 이번에 돌지 않은 테스트의 지난 통과가 통과로 보였다. 이번 실행의 결과를 가르는 값이 없었기 때문이다.

**검토한 안**

- **택함:** 엔진이 `PROOFMARK_SESSION` 값을 결과에 적고, `report --session`은 그 세션의 결과만 증거로 센다.
  - 이유: 이번에 돌지 않은 어셈블리나 쓸 수 없는 폴더에 남은 지난 결과가 증거에서 빠진다.

**관계**

- 이 결정을 참고한 것: [Q444](#q444), [Q448](#q448)
- 이슈와 PR: [#80](https://github.com/hhko/Proofmark/issues/80), [PR #109](https://github.com/hhko/Proofmark/pull/109)
- 인용한 파일: [`.github/workflows/ci.yml`](../../.github/workflows/ci.yml), [`src/collab/src/Program.cs`](../../src/collab/src/Program.cs), [`src/collab/src/Report.cs`](../../src/collab/src/Report.cs), [`src/collab/src/TestCommand.cs`](../../src/collab/src/TestCommand.cs), [`src/collab/tests/Proofmark.Cli.Tests/Harness.cs`](../../src/collab/tests/Proofmark.Cli.Tests/Harness.cs), [`src/collab/tests/Proofmark.Cli.Tests/SessionTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/SessionTests.cs), [`src/engine/src/ResultFiles.cs`](../../src/engine/src/ResultFiles.cs), [`src/engine/src/ResultFormat.cs`](../../src/engine/src/ResultFormat.cs), [`src/engine/tests/verdict/CleanRunTests.cs`](../../src/engine/tests/verdict/CleanRunTests.cs), [`src/engine/tests/verdict/RedRecordTests.cs`](../../src/engine/tests/verdict/RedRecordTests.cs)

[색인으로](README.md)

<a name="q440"></a>
## Q440. 세션 없는 리포트는 로컬 보기

`바뀜` · 2026-12-19 · 0.1.0 · 위임받아 에이전트가 정함

> **이 결정을 바꾼 결정:** [Q444](#q444) proofmark test가 이번 실행을 연다

**질문:** 세션 없이 낸 리포트를 어떻게 볼까?

**결정:** 증거가 아닌 로컬 보기로 둔다.

**배경:** 같은 세션의 결과만 증거로 세기로 하면서([Q439](#q439)), 세션을 주지 않고 `proofmark report`를 돌렸을 때의 뜻도 정해야 했다.

**검토한 안**

- **택함:** 세션 없는 리포트는 `session: null`을 실은 로컬 보기로 두고 증거로 받지 않으며, 판정 방식은 그대로 둔다.

**관계**

- 이슈와 PR: [#80](https://github.com/hhko/Proofmark/issues/80)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/collab/tests/Proofmark.Cli.Tests/SessionTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/SessionTests.cs)

[색인으로](README.md)

<a name="q441"></a>
## Q441. 나눠 돌린 실행의 판정 단위

`바뀜` · 2026-12-19 · 0.1.0 · 위임받아 에이전트가 정함

> **이 결정을 바꾼 결정:** [Q511](#q511) 나눠 돌린 CI의 판정

**질문:** 여러 조각으로 나눈 실행(CI 매트릭스)을 어떻게 판정할까?

**결정:** 폴더 하나만 판정하고 조각을 합치지 않으며, 다른 실행의 결과는 not-run으로 본다.

**배경:** CI 매트릭스처럼 테스트를 여러 조각으로 나눠 돌리면 결과가 흩어진다. 깨끗한 실행의 증거만 받으려면 이런 실행을 어떻게 판정할지 정해야 했다.

**검토한 안**

- **택함:** 리포트는 폴더 하나만 판정하고 조각을 합치지 않으며, 다른 실행의 결과는 not-run으로 본다.
- **버림:** 여러 조각의 결과를 합쳐 판정한다.

**관계**

- 이 결정을 참고한 것: [Q448](#q448)
- 이슈와 PR: [#80](https://github.com/hhko/Proofmark/issues/80), [PR #109](https://github.com/hhko/Proofmark/pull/109)
- 인용한 파일: [`.github/workflows/ci.yml`](../../.github/workflows/ci.yml), [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/collab/src/Report.cs`](../../src/collab/src/Report.cs), [`src/collab/src/TestCommand.cs`](../../src/collab/src/TestCommand.cs), [`src/collab/tests/Proofmark.Cli.Tests/KeptResultsCommandTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/KeptResultsCommandTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/SessionTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/SessionTests.cs)

[색인으로](README.md)

<a name="q442"></a>
## Q442. 분석기를 끈 빌드의 결과 거부

`지금 유효` · 2026-12-19 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 분석기를 끈 빌드의 결과를 증거로 받을까?

**결정:** 받지 않는다.

**이유:** 검사를 끈 빌드에서는 PMG011이 돌 수 없기 때문이다. 소스 생성기의 진단은 끌 수 없음을 확인해 분석기만 문제로 보았다.

**배경:** 빌드 검사는 속성 하나(`RunAnalyzers=false`)로 끌 수 있다. 그러면 사용자 코드가 숨긴 진입점을 직접 부르지 못하게 막는 분석기(PMG011)도 돌지 않는데, 그런 빌드의 결과도 증거로 세고 있었다.

**검토한 안**

- **택함:** 분석기를 끈 빌드의 결과는 증거로 세지 않는다.
  - 이유: 숨긴 진입점의 직접 호출을 막는 검사가 돌지 않은 결과다.

**관계**

- 이 결정을 참고한 것: [Q640](#q640)
- 이슈와 PR: [#80](https://github.com/hhko/Proofmark/issues/80), [PR #109](https://github.com/hhko/Proofmark/pull/109)
- 인용한 파일: [`src/collab/src/Evidence.cs`](../../src/collab/src/Evidence.cs), [`src/collab/src/Report.cs`](../../src/collab/src/Report.cs), [`src/engine/gen/PropositionGenerator.cs`](../../src/engine/gen/PropositionGenerator.cs), [`src/engine/src/PropertyRegistry.cs`](../../src/engine/src/PropertyRegistry.cs), [`src/engine/src/ResultFiles.cs`](../../src/engine/src/ResultFiles.cs), [`src/engine/src/build/Proofmark.targets`](../../src/engine/src/build/Proofmark.targets), [`src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs`](../../src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs), [`src/engine/tests/Proofmark.Tests/PackageTests.cs`](../../src/engine/tests/Proofmark.Tests/PackageTests.cs), [`src/engine/tests/verdict/CleanRunTests.cs`](../../src/engine/tests/verdict/CleanRunTests.cs)

[색인으로](README.md)

<a name="q444"></a>
## Q444. proofmark test가 이번 실행을 연다

`지금 유효` · 2026-12-19 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 이번 실행의 경계를 누가 정할까?

**결정:** proofmark test가 세션을 열어 실행하고 판정하며, 세션 없는 report는 판정하지 않는다.

**이유:** 리포트는 결과 파일만 보므로 이번 결과와 지난 결과를 가르지 못한다. 증거를 받는 CI뿐 아니라 에이전트가 일하는 로컬 흐름도 지켜야 한다고 보았다.

**배경:** 세션 없는 리포트를 로컬 보기로 두자([Q440](#q440)), 로컬에서는 이번에 돌지 않은 테스트의 지난 통과가 여전히 통과로 보인다고 메인테이너가 짚었다. 로컬에서 리포트를 보고 일이 끝났는지 판단하는 에이전트가 지난 결과에 속을 수 있었다.

**검토한 안**

- **택함:** `proofmark test`가 새 세션을 열어 `dotnet test`를 돌리고 그 세션만 판정하며, 세션 없는 `report`는 판정하지 않는다.
  - 이유: 이번 실행의 경계는 테스트를 돌린 쪽만 안다.
- **버림:** 세션 없는 리포트를 증거가 아닌 로컬 보기로 둔다.
  - 이유: 에이전트가 로컬에서 지난 통과를 보고 일이 끝났다고 판단할 수 있다.
- **버림:** 결과가 나온 시각으로 이번 실행을 가른다.
  - 이유: 판정이 시간에 기대게 되어 결정성 약속에 어긋난다.

**관계**

- 이 결정이 바꾼 것: [Q440](#q440)
- 참고한 결정: [Q439](#q439)
- 이 결정을 참고한 것: [Q507](#q507)
- 이슈와 PR: [#80](https://github.com/hhko/Proofmark/issues/80)
- 인용한 파일: [`.github/workflows/ci.yml`](../../.github/workflows/ci.yml), [`docs/governance-holdout.md`](../../docs/governance-holdout.md), [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/collab/src/Program.cs`](../../src/collab/src/Program.cs), [`src/collab/src/Report.cs`](../../src/collab/src/Report.cs), [`src/collab/src/TestCommand.cs`](../../src/collab/src/TestCommand.cs), [`src/collab/tests/Proofmark.Cli.Tests/ExitCodeTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/ExitCodeTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/Harness.cs`](../../src/collab/tests/Proofmark.Cli.Tests/Harness.cs), [`src/collab/tests/Proofmark.Cli.Tests/PackageReadmeTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/PackageReadmeTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/RequirementTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/RequirementTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/SessionTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/SessionTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/TestCommandTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/TestCommandTests.cs), [`src/engine/benchmarks/determinism/Hosts.cs`](../../src/engine/benchmarks/determinism/Hosts.cs), [`src/engine/benchmarks/determinism/Measurement.cs`](../../src/engine/benchmarks/determinism/Measurement.cs), [`src/engine/tests/verdict/CleanRunTests.cs`](../../src/engine/tests/verdict/CleanRunTests.cs), [`ssot/release-criteria.json`](../../ssot/release-criteria.json), [`tools/RepoTools.Tests/RuleCases.cs`](../../tools/RepoTools.Tests/RuleCases.cs), [`tools/RepoTools.Tests/TutorialTests.cs`](../../tools/RepoTools.Tests/TutorialTests.cs), [`tools/RepoTools/Tutorials/TutorialCommands.cs`](../../tools/RepoTools/Tutorials/TutorialCommands.cs), [`tools/RepoTools/Tutorials/Tutorials.cs`](../../tools/RepoTools/Tutorials/Tutorials.cs)

[색인으로](README.md)

<a name="q448"></a>
## Q448. 중복 ID 검사는 이번 세션만

`지금 유효` · 2026-12-19 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 중복 ID 검사가 다른 세션의 오래된 ID 목록까지 볼까?

**결정:** 이번 세션의 ID 목록만 본다.

**이유:** 이번 세션의 결과만 증거로 세고 폴더 하나만 판정한다는 앞선 결정과 맞추기 위해서다.

**배경:** 리포트는 서로 다른 property가 같은 ID를 쓰면 오류(65)로 끝난다. 구현을 공격하는 테스트에서, 이름을 바꾸기 전 어셈블리처럼 다른 세션이 남긴 오래된 ID 목록이 이번 세션의 판정을 막는 틈이 드러났다.

**검토한 안**

- **택함:** 중복 ID 검사는 판정하는 세션의 ID 목록만 본다.
  - 이유: 이번 세션의 결과만 증거로 센다는 결정과 맞는다.
- **버림:** 폴더에 남은 다른 세션의 ID 목록까지 본다.
  - 이유: 오래된 목록이 이번 세션의 판정을 막는다.

**관계**

- 참고한 결정: [Q439](#q439), [Q441](#q441)
- 이슈와 PR: [#80](https://github.com/hhko/Proofmark/issues/80), [PR #109](https://github.com/hhko/Proofmark/pull/109)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/collab/src/Evidence.cs`](../../src/collab/src/Evidence.cs), [`src/collab/src/Report.cs`](../../src/collab/src/Report.cs)

[색인으로](README.md)

<a name="q472"></a>
## Q472. 구현이 테스트 프로젝트 안에 있어 red 기록이 계속 무효가 되는 사용자를 어떻게 할까?

`지금 유효` · 2026-12-20 · 0.1.0 · 위임받아 에이전트가 정함

**결정:** 무효로 보는 범위는 그대로 두고, 무효가 된 이유와 할 일을 알린다.

**관계**

- 이슈와 PR: [#143](https://github.com/hhko/Proofmark/issues/143)
- 인용한 파일: [`src/collab/src/Report.cs`](../../src/collab/src/Report.cs), [`src/collab/tests/Proofmark.Cli.Tests/OutdatedRedTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/OutdatedRedTests.cs)

[색인으로](README.md)

<a name="q475"></a>
## Q475. 구현 뒤에 다시 얻은 red의 표시

`일부 바뀜` · 2026-12-20 · 0.1.0 · 위임받아 에이전트가 정함

> **일부를 바꾼 결정:** [Q528](#q528) 약속 3은 거부에 대한 사실

**질문:** 무효가 된 뒤 stub으로 되돌려 다시 얻은 red를 무엇으로 기록할까?

**결정:** 구현이 이미 있으므로 retrofit을 표시하게 안내하고, `proofmark test --record`도 `--retrofit`을 받는다.

**이유:** 리뷰어가 증거를 잘못 읽지 않게 언제 얻은 실패인지 사실대로 남긴다. 판정은 같다.

**배경:** 무효가 된 기록의 안내를 그대로 따르면, 구현한 뒤 stub으로 되돌려 얻은 실패가 구현 전에 얻은 것처럼 기록되었다.

**관계**

- 이슈와 PR: [#143](https://github.com/hhko/Proofmark/issues/143)
- ADR: [`ADR 0023`](../../ssot/adr/0023-evidence-record.md)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/collab/src/Program.cs`](../../src/collab/src/Program.cs), [`src/collab/src/Report.cs`](../../src/collab/src/Report.cs), [`src/collab/src/TestCommand.cs`](../../src/collab/src/TestCommand.cs), [`src/collab/tests/Proofmark.Cli.Tests/OutdatedRedTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/OutdatedRedTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/TestCommandTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/TestCommandTests.cs), [`ssot/adr/draft-evidence-by-rejection.md`](../../ssot/adr/draft-evidence-by-rejection.md)

[색인으로](README.md)

<a name="q484"></a>
## Q484. 운으로 실패한 것을 red로 세지 않기

`지금 유효` · 2026-12-20 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 뽑지 않은 것(시계, 난수, 공유 상태) 때문에 운으로 실패한 것을 red로 셀까?

**결정:** 보일 반례를 같은 값으로 한 번 더 돌려 같은 방식으로 다시 실패할 때만 red로 센다. 다시 실패하지 않아도 테스트는 실패하고, 메시지와 리포트가 그것을 알린다.

**배경:** 시계나 난수처럼 뽑지 않은 값 때문에 우연히 한 번 실패한 것도 red로 기록되었다. 실제 프로젝트에서 틀린 구현을 그대로 두고 12번 되풀이하자 5번 "증명됨"이 나왔다.

**관계**

- 이슈와 PR: [#177](https://github.com/hhko/Proofmark/issues/177), [PR #185](https://github.com/hhko/Proofmark/pull/185)
- 인용한 파일: [`src/collab/src/Program.cs`](../../src/collab/src/Program.cs), [`src/collab/src/Report.cs`](../../src/collab/src/Report.cs), [`src/collab/tests/Proofmark.Cli.Tests/Harness.cs`](../../src/collab/tests/Proofmark.Cli.Tests/Harness.cs), [`src/collab/tests/Proofmark.Cli.Tests/ReproducedTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/ReproducedTests.cs), [`src/engine/src/Gen.cs`](../../src/engine/src/Gen.cs), [`src/engine/src/Prop.cs`](../../src/engine/src/Prop.cs), [`src/engine/src/Refutations.cs`](../../src/engine/src/Refutations.cs), [`src/engine/src/ResultFiles.cs`](../../src/engine/src/ResultFiles.cs), [`src/engine/tests/Proofmark.Tests/NUnitTests.cs`](../../src/engine/tests/Proofmark.Tests/NUnitTests.cs), [`src/engine/tests/Proofmark.Tests/RepeatedFailureTests.cs`](../../src/engine/tests/Proofmark.Tests/RepeatedFailureTests.cs), [`src/engine/tests/Proofmark.Tests/ShrinkTests.cs`](../../src/engine/tests/Proofmark.Tests/ShrinkTests.cs), [`src/engine/tests/verdict/NUnitVerdictTests.cs`](../../src/engine/tests/verdict/NUnitVerdictTests.cs), [`src/engine/tests/verdict/RepeatedFailureTests.cs`](../../src/engine/tests/verdict/RepeatedFailureTests.cs), [`ssot/schemas/interview.schema.json`](../../ssot/schemas/interview.schema.json), [`tools/RepoTools.Tests/InterviewTests.cs`](../../tools/RepoTools.Tests/InterviewTests.cs)

[색인으로](README.md)

<a name="q485"></a>
## Q485. 보이지 않는 단언 도우미

`지금 유효` · 2026-12-20 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 단언을 담은 도우미가 다른 프로젝트에 있어 red 기록이 보지 못하면 어떻게 할까?

**결정:** 그 도우미에 기댄 property는 증명하지 않는다.

**배경:** 다른 프로젝트의 도우미에서 단언을 지우자 틀린 구현이 "증명됨"을 받는 것을 실제 프로젝트에서 확인했다.

**관계**

- 이슈와 PR: [#178](https://github.com/hhko/Proofmark/issues/178), [#164](https://github.com/hhko/Proofmark/issues/164)

[색인으로](README.md)

<a name="q489"></a>
## Q489. 한 세션의 실패는 남는다

`지금 유효` · 2026-12-20 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 한 세션에서 실패한 property가 다시 돌아 통과하면 무엇으로 판정할까?

**결정:** 한 세션에서 한 번 실패한 property는 실패로 남는다.

**배경:** `--retry-failed-tests`는 새 프로세스를 띄운다. 처음에 실패한 결과를 다시 돌린 결과가 덮어써 "증명됨"이 나왔다.

**관계**

- 이슈와 PR: [#187](https://github.com/hhko/Proofmark/issues/187)
- 인용한 파일: [`src/collab/src/Evidence.cs`](../../src/collab/src/Evidence.cs), [`src/collab/tests/Proofmark.Cli.Tests/Harness.cs`](../../src/collab/tests/Proofmark.Cli.Tests/Harness.cs), [`src/collab/tests/Proofmark.Cli.Tests/KeptResultsTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/KeptResultsTests.cs), [`src/engine/src/ResultFiles.cs`](../../src/engine/src/ResultFiles.cs)

[색인으로](README.md)

<a name="q491"></a>
## Q491. 결과가 여럿이면 가장 나쁜 것

`지금 유효` · 2026-12-20 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 이름이 같은 두 빌드처럼 한 세션에 같은 ID의 결과가 여럿이면 어느 것을 쓸까?

**결정:** 가장 나쁜 것을 쓴다. 나쁜 순서는 실패, 거부, 취소, 실행 안 됨, 통과다.

**배경:** 이름이 같은 두 테스트 프로젝트나 두 프레임워크의 빌드가 같은 파일에 써서, 나중에 쓴 쪽의 결과만 남았다.

**관계**

- 이 결정을 참고한 것: [Q516](#q516)
- 이슈와 PR: [#187](https://github.com/hhko/Proofmark/issues/187)
- 인용한 파일: [`src/collab/src/Evidence.cs`](../../src/collab/src/Evidence.cs), [`src/collab/src/Report.cs`](../../src/collab/src/Report.cs), [`src/collab/tests/Proofmark.Cli.Tests/KeptResultsCommandTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/KeptResultsCommandTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/KeptResultsTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/KeptResultsTests.cs)

[색인으로](README.md)

<a name="q494"></a>
## Q494. red 기록이 덮는 범위

`지금 유효` · 2026-12-20 · 0.1.0 · 메인테이너가 정함

**질문:** red 기록이 property가 기대는 준비 코드와 비교 코드까지 덮어야 할까?

**결정:** 덮는다.

**이유:** 나중에 넓히면 이미 커밋된 기록이 모두 무효가 된다.

**배경:** red 뒤에 준비 코드나 비교 코드를 느슨하게 고친 26건을 지금은 하나도 알아채지 못했고, 시제품은 25건을 알아챘다.

**관계**

- 이 결정을 참고한 것: [Q510](#q510), [Q513](#q513)
- 이슈와 PR: [#189](https://github.com/hhko/Proofmark/issues/189)
- 인용한 파일: [`ssot/release-criteria.json`](../../ssot/release-criteria.json)

[색인으로](README.md)

<a name="q495"></a>
## Q495. 적게 검사한 통과

`지금 유효` · 2026-12-20 · 0.1.0 · 메인테이너가 정함

**질문:** 요청한 수보다 적게 검사했거나 단언에 닿지 않은 통과를 증명으로 볼까?

**결정:** 증명이 아니다.

**배경:** 100개를 검사하기로 한 property가 걸러져 3개만 검사해도 "증명됨"이 나왔다. 거짓 판정 24건 가운데 8건은 단언에 한 번도 닿지 않았다.

**관계**

- 이슈와 PR: [#157](https://github.com/hhko/Proofmark/issues/157)

[색인으로](README.md)

<a name="q496"></a>
## Q496. 기록한 반례의 재확인

`지금 유효` · 2026-12-20 · 0.1.0 · 메인테이너가 정함

**질문:** 통과한 실행에서 red 기록의 반례를 다시 검사할까?

**결정:** 다시 검사하고, 그 반례가 지금도 실패하면 증명이 아니다.

**배경:** 재현 토큰으로 red를 기록한 뒤 평소처럼 돌리면 기본 입력에 그 반례가 없어, 여전히 실패하는 구현이 "증명됨"이 되었다.

**관계**

- 이슈와 PR: [#190](https://github.com/hhko/Proofmark/issues/190)

[색인으로](README.md)

<a name="q497"></a>
## Q497. 그대로인 제품 코드

`지금 유효` · 2026-12-20 · 0.1.0 · 메인테이너가 정함

**질문:** red 뒤에 제품 코드가 그대로인 통과를 증명으로 볼까?

**결정:** 증명이 아니다. 일정이 밀리면 네 가지 가운데 가장 먼저 뺀다.

**배경:** red가 준비 코드의 오타나 없는 파일 때문에 났는데, 제품 코드를 고치지 않고 "증명됨"이 되었다.

**관계**

- 이슈와 PR: [#191](https://github.com/hhko/Proofmark/issues/191)

[색인으로](README.md)

<a name="q504"></a>
## Q504. 한 세션 안의 여러 실행

`지금 유효` · 2026-12-21 · 0.1.0 · 메인테이너가 정함

**질문:** 한 세션 안에서 프로세스가 여럿이면 어느 실행의 통과를 셀까?

**결정:** 세션을 다시 쓰지 못하게 막은 뒤, 한 세션의 통과는 어느 실행의 것이든 센다. 한 번이라도 실패하면 실패이고, 다른 세션의 통과는 세지 않는다.

**이유:** 지금 판정하려는 코드의 증거는 그 코드로 돌려서 나온 통과뿐이다.

**배경:** "마지막 실행만" 규칙([Q387](#q387))은 세션([Q439](#q439))이 없던 때의 대용이었다. 재시도가 실패한 테스트만 다시 돌리면 먼저 통과한 property가 돌지 않음이 되었다. 규칙만 없애면 손으로 정한 세션 값을 다시 쓸 때 고치기 전의 통과가 섞인다.

**검토한 안**

- **버림:** 그대로 둔다
- **버림:** 규칙만 없앤다
- **택함:** 세션을 다시 쓰지 못하게 막고 규칙을 없앤다

**관계**

- 이 결정이 일부를 바꾼 것: [Q387](#q387)
- 이 결정을 참고한 것: [Q507](#q507)
- 이슈와 PR: [#187](https://github.com/hhko/Proofmark/issues/187), [#193](https://github.com/hhko/Proofmark/issues/193)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/collab/src/Evidence.cs`](../../src/collab/src/Evidence.cs), [`src/collab/tests/Proofmark.Cli.Tests/EvidenceTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/EvidenceTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/ReusedSessionTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/ReusedSessionTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/SessionTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/SessionTests.cs)

[색인으로](README.md)

<a name="q505"></a>
## Q505. 라이브러리의 ID 얻기

`지금 유효` · 2026-12-21 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 참조한 라이브러리의 property ID를 어떻게 알까?

**결정:** 라이브러리의 ID를 알려고 그 라이브러리를 불러오거나 실행하지 않는다. 테스트 어셈블리의 메타데이터에 빌드 때 적은 목록을 읽는다.

**배경:** 라이브러리의 목록을 얻으려고 테스트를 불러올 때 라이브러리도 불러왔다. 그러면 라이브러리의 준비 코드가 돌아 공유 상태를 바꿀 수 있었다.

**관계**

- 이슈와 PR: [#187](https://github.com/hhko/Proofmark/issues/187)
- 인용한 파일: [`src/collab/src/Evidence.cs`](../../src/collab/src/Evidence.cs), [`src/collab/tests/Proofmark.Cli.Tests/KeptResultsLibraryTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/KeptResultsLibraryTests.cs), [`src/engine/gen/LibraryBlocks.cs`](../../src/engine/gen/LibraryBlocks.cs), [`src/engine/src/DeployedLibraries.cs`](../../src/engine/src/DeployedLibraries.cs), [`src/engine/src/PropertyRegistry.cs`](../../src/engine/src/PropertyRegistry.cs), [`src/engine/src/ReferencedLibrary.cs`](../../src/engine/src/ReferencedLibrary.cs), [`src/engine/src/ResultFiles.cs`](../../src/engine/src/ResultFiles.cs)

[색인으로](README.md)

<a name="q506"></a>
## Q506. 본문마다 red 기록

`바뀜` · 2026-12-20 · 0.1.0 · 위임받아 에이전트가 정함

> **이 결정을 바꾼 결정:** [Q525](#q525) 판정마다 엔진 stub으로 다시 확인

**질문:** 대상 프레임워크마다 본문이 다르면 red 기록을 어떻게 담을까?

**결정:** red 기록은 property의 본문마다 하나씩 담는다.

**배경:** 기록이 본문 하나의 해시만 담아, 대상마다 #if로 본문이 갈리면 둘 다 red를 거쳐도 증명되지 않고 다시 기록해도 벗어날 수 없었다.

**관계**

- 이슈와 PR: [#203](https://github.com/hhko/Proofmark/issues/203)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q507"></a>
## Q507. 봉인한 세션

`지금 유효` · 2026-12-21 · 0.1.0 · 메인테이너가 정함

**질문:** 손으로 정한 세션 값을 다시 써서 고치기 전의 통과를 증거로 삼는 길을 어떻게 막을까?

**결정:** 증명됨과 종료 코드 0은 `proofmark test`만 낸다. 새 세션을 열어 실행하고 봉인한 뒤 판정한다. report는 봉인한 세션만 다시 보고, 증명됨과 0은 내지 않는다. 엔진은 봉인한 세션에 결과를 더하지 않고 크게 실패한다.

**이유:** 이번 실행의 경계는 테스트를 돌린 쪽만 알고, 봉인하면 그 경계를 엔진도 지킨다.

**배경:** 세션 값을 손으로 정하면 고친 뒤에도 고치기 전의 통과가 섞여 0이 나오는 경우가 넷 있었다. 처음 권고는 report를 없애는 것이었는데, 메인테이너가 그 대가를 받아들이지 말고 돌파하라고 했다.

**검토한 안**

- **버림:** report를 없앤다
- **택함:** 봉인한 세션만 report가 다시 본다
- **버림:** 그대로 둔다

**관계**

- 참고한 결정: [Q444](#q444), [Q504](#q504)
- 이 결정을 참고한 것: [Q666](#q666)
- 이슈와 PR: [#187](https://github.com/hhko/Proofmark/issues/187), [#208](https://github.com/hhko/Proofmark/issues/208), [#209](https://github.com/hhko/Proofmark/issues/209)
- 인용한 파일: [`docs/governance-holdout.md`](../../docs/governance-holdout.md), [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/collab/src/Evidence.cs`](../../src/collab/src/Evidence.cs), [`src/collab/src/HarnessEntry.cs`](../../src/collab/src/HarnessEntry.cs), [`src/collab/src/Program.cs`](../../src/collab/src/Program.cs), [`src/collab/src/Proofmark.Cli.csproj`](../../src/collab/src/Proofmark.Cli.csproj), [`src/collab/src/Report.cs`](../../src/collab/src/Report.cs), [`src/collab/src/TestCommand.cs`](../../src/collab/src/TestCommand.cs), [`src/collab/tests/Proofmark.Cli.Tests/EvidenceTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/EvidenceTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/ExitCodeTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/ExitCodeTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/Harness.cs`](../../src/collab/tests/Proofmark.Cli.Tests/Harness.cs), [`src/collab/tests/Proofmark.Cli.Tests/PackagedCliTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/PackagedCliTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/ReportBytesTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/ReportBytesTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/ReusedSessionTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/ReusedSessionTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/SealedSessionTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/SealedSessionTests.cs), [`src/engine/benchmarks/determinism/Hosts.cs`](../../src/engine/benchmarks/determinism/Hosts.cs), [`src/engine/benchmarks/determinism/Measurement.cs`](../../src/engine/benchmarks/determinism/Measurement.cs), [`src/engine/src/Prop.cs`](../../src/engine/src/Prop.cs), [`src/engine/src/PropertyRegistry.cs`](../../src/engine/src/PropertyRegistry.cs), [`src/engine/src/ResultFiles.cs`](../../src/engine/src/ResultFiles.cs), [`src/engine/src/ResultFormat.cs`](../../src/engine/src/ResultFormat.cs), [`src/engine/tests/verdict/CleanRunTests.cs`](../../src/engine/tests/verdict/CleanRunTests.cs), [`src/engine/tests/verdict/ThreeCaseTests.cs`](../../src/engine/tests/verdict/ThreeCaseTests.cs)

[색인으로](README.md)

<a name="q508"></a>
## Q508. 라이브러리 목록의 키

`지금 유효` · 2026-12-21 · 0.1.0 · 메인테이너가 정함

**질문:** 테스트 어셈블리에 적는 라이브러리 목록의 메타데이터 키를 어떻게 쓸까?

**결정:** 자기 목록은 `Proofmark.Propositions`, 옮겨 적은 라이브러리 목록은 그 이름으로 시작하는 서로 다른 키를 쓴다.

**배경:** 자기 목록과 옮겨 적은 목록이 같은 키를 써서, 메타데이터를 읽는 도구가 하나만 보거나 순서에 기대야 했다.

**검토한 안**

- **택함:** 키를 각각 다르게 쓴다
- **버림:** 같은 키를 여러 번 쓴다

**관계**

- 이 결정을 참고한 것: [Q516](#q516)
- 이슈와 PR: [#187](https://github.com/hhko/Proofmark/issues/187)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/collab/tests/Proofmark.Cli.Tests/KeptResultsCommandTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/KeptResultsCommandTests.cs), [`src/engine/gen/LibraryBlocks.cs`](../../src/engine/gen/LibraryBlocks.cs), [`src/engine/gen/PropositionGenerator.cs`](../../src/engine/gen/PropositionGenerator.cs), [`src/engine/src/DeployedLibraries.cs`](../../src/engine/src/DeployedLibraries.cs)

[색인으로](README.md)

<a name="q509"></a>
## Q509. 다른 명령을 감싸는 판정

`지금 유효` · 2026-12-20 · 0.1.0 · 메인테이너가 정함

**질문:** proofmark test가 dotnet test 대신 아무 명령을 감싸 판정하는 기능은 언제 할까?

**결정:** v0.2.0에서 한다.

**배경:** 지금은 dotnet test만 감싸므로 dotnet-coverage collect로 감싼 실행이나 테스트 실행 파일을 직접 돌린 실행은 판정을 받지 못한다.

**검토한 안**

- **택함:** v0.2.0 이슈로

**관계**

- 이슈와 PR: [#208](https://github.com/hhko/Proofmark/issues/208)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q510"></a>
## Q510. red 기록이 지키는 경계

`일부 바뀜` · 2026-12-21 · 0.1.0 · 메인테이너가 정함

> **일부를 바꾼 결정:** [Q522](#q522) 증명됨은 코드에 대한 주장

> **일부를 바꾼 결정:** [Q525](#q525) 판정마다 엔진 stub으로 다시 확인

**질문:** 다른 테스트가 바꾼 상태와 제품 상태를 red 기록의 해시가 지켜야 할까?

**결정:** 해시는 property 자신의 코드만 덮는다. 다른 테스트가 남긴 상태는 떼어 놓고 돌려도 같은 판정인지로 보고, 제품 상태를 판정 기준으로 읽는 property는 경고한다.

**이유:** 테스트 사이의 상태는 실행 순서의 문제이고 결정성(약속 1)이 이미 0.1.0에서 다룬다. 테스트 영향 분석 도구들도 테스트 사이의 공유 객체를 추적하지 않고 격리를 가정하거나 강제한다.

**배경:** #189의 공격 세 바퀴마다 해시를 그대로 두고 판정을 바꾸는 새 모양이 나왔다. 모두 다른 테스트가 공유 상태나 제품 상태를 바꾸는 경우였다. 해시는 바뀐 코드만 알아채므로 red 전부터 있던 오염과 순서 바꾸기는 잡지 못하고, 제품 코드는 설계상 해시 밖이다.

**검토한 안**

- **택함:** 해시는 자기 코드만, 다른 테스트의 상태는 격리 실행, 제품 상태 기준은 경고
- **버림:** 해시가 다른 테스트의 상태까지 계속 덮는다

**관계**

- 참고한 결정: [Q494](#q494)
- 이 결정을 참고한 것: [Q512](#q512), [Q513](#q513), [Q515](#q515), [Q517](#q517), [Q518](#q518)
- 이슈와 PR: [#189](https://github.com/hhko/Proofmark/issues/189), [#211](https://github.com/hhko/Proofmark/issues/211), [#212](https://github.com/hhko/Proofmark/issues/212)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q511"></a>
## Q511. 나눠 돌린 CI의 판정

`지금 유효` · 2026-12-22 · 0.1.0 · 메인테이너가 정함

**질문:** 여러 머신에 나눠 돌린 CI가 증명됨을 받지 못하는 한계를 어떻게 할까?

**결정:** Proofmark가 직접 나누고 합치는 기능을 v0.2.0에서 #208과 함께 만들고, v0.1.0 출시 노트에는 나눠 돌릴 수 있는 단위를 적는다.

**이유:** v0.1.0의 목표 기준에 나눠 돌리는 실행이 없고, 흔한 방법인 다른 실행기로 나누기는 #208과 함께 설계해야 한다.

**배경:** [Q441](#q441)(위임 결정)은 조각을 합치지 않기로 했고, 봉인([Q507](#q507)) 뒤에는 결과를 한 폴더에 모아 판정하던 우회로도 막혔다. 이 한계는 에이전트 보고 끝에만 있었고 이슈나 출시 노트에 없었다.

**검토한 안**

- **택함:** v0.2.0 이슈로 만들고 출시 노트에 적는다
- **버림:** v0.1.0에서 지금 푼다
- **버림:** 출시 노트에만 적는다

**관계**

- 이 결정이 바꾼 것: [Q441](#q441)
- 이슈와 PR: [#213](https://github.com/hhko/Proofmark/issues/213)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q512"></a>
## Q512. 구현이 정하는 합격선

`일부 바뀜` · 2026-12-22 · 0.1.0 · 메인테이너가 정함

> **일부를 바꾼 결정:** [Q532](#q532) 0.1.0의 범위를 다시 얇게

**질문:** 단언의 합격선을 제품의 바뀌는 상태에서 읽는 property를 언제 어떻게 막을까?

**결정:** v0.1.0에서 판정으로 막는다. property 자신의 코드에서 합격선이 제품의 바뀌는 정적 상태에서 오면 증명하지 않고, 제품 메서드가 돌려주는 합격선은 v0.5.0 변이 검사가 맡는다.

**이유:** 합격선은 요구사항, 곧 테스트가 정한다. 구현이 정하면 구현이 언제든 스스로 통과할 수 있다.

**배경:** [Q510](#q510)으로 이 경우를 v0.5.0 경고(#212)로 옮기면서 에이전트가 v0.1.0에 새 구멍이 생기지 않는다고 했지만, 구현이 자기 허용 오차를 느슨하게 바꾸면 틀린 구현이 증명되는 구멍은 v0.1.0에 그대로 남아 있었다.

**검토한 안**

- **택함:** v0.1.0에서 판정으로 막는다
- **버림:** v0.5.0 경고로 두고 출시 노트에 적는다

**관계**

- 참고한 결정: [Q510](#q510)
- 이 결정을 참고한 것: [Q517](#q517)
- 이슈와 PR: [#212](https://github.com/hhko/Proofmark/issues/212)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q513"></a>
## Q513. 해시가 따르는 규칙

`바뀜` · 2026-12-22 · 0.1.0 · 메인테이너가 정함

> **이 결정을 바꾼 결정:** [Q525](#q525) 판정마다 엔진 stub으로 다시 확인

**질문:** 코드 해시에 넣을 코드를 무엇으로 정할까?

**결정:** property의 실행이 돌 수 있는 소스 코드를 모두 넣고, 그 코드가 무엇을 하는지(쓰기, 읽기, 바뀌는지)는 판단하지 않는다.

**이유:** 모를 때 '돌 수 있다'는 안전한 쪽으로, '쓰지 않는다'는 위험한 쪽으로 틀린다. 대가는 구현 뒤 실제 프로젝트 이력으로 잰다.

**배경:** [Q510](#q510) 뒤의 공격에서 필드 초기화 식이 제품의 허용 오차를 느슨하게 바꿔도 해시가 그대로였다. 생성기는 초기화 식이 property가 읽는 상태를 쓸 때만 해시에 넣었는데, 같은 코드를 준비 메서드에 쓰면 늘 넣었다. 실행으로 정한 경계를 영향으로 판단해 왔고, 영향은 소스로 끝까지 가릴 수 없어 바퀴마다 새 모양이 나왔다.

**검토한 안**

- **택함:** 실행 규칙으로 바꾸고 영향 판단 코드를 지운다
- **버림:** 대가를 먼저 재고 정한다

**관계**

- 참고한 결정: [Q494](#q494), [Q510](#q510)
- 이 결정을 참고한 것: [Q514](#q514), [Q515](#q515)
- 이슈와 PR: [#189](https://github.com/hhko/Proofmark/issues/189)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q514"></a>
## Q514. 테스트 데이터 파일

`바뀜` · 2026-12-22 · 0.1.0 · 메인테이너가 정함

> **이 결정을 바꾼 결정:** [Q525](#q525) 판정마다 엔진 stub으로 다시 확인

**질문:** red 뒤에 테스트의 데이터 파일이나 설정 파일을 고쳐도 기록이 낡지 않는 구멍을 언제 어떻게 막을까?

**결정:** v0.1.0에서 테스트 프로젝트가 출력에 복사하는 파일을 프로젝트 단위로 red 기록에 넣는다. 하나라도 바뀌면 그 프로젝트의 기록이 모두 무효가 된다.

**이유:** 어느 property가 어느 파일을 읽는지 소스로 알 수 없으므로 거칠지만 안전한 단위를 쓴다.

**배경:** 해시 규칙을 실행으로 정하면서 코드 밖의 입력을 확인했다. 데이터 파일은 컴파일에 없어 해시가 보지 못하고, #193(v0.6.0)은 그런 red를 구분할 뿐 틀린 증명을 막지 않았다.

**검토한 안**

- **택함:** v0.1.0에서 프로젝트 단위로 막는다
- **버림:** #193에 두고 출시 노트에 적는다

**관계**

- 참고한 결정: [Q513](#q513)
- 이슈와 PR: [#217](https://github.com/hhko/Proofmark/issues/217)

[색인으로](README.md)

<a name="q515"></a>
## Q515. 해시를 구하는 자리

`바뀜` · 2026-12-22 · 0.1.0 · 메인테이너가 정함

> **이 결정을 바꾼 결정:** [Q525](#q525) 판정마다 엔진 stub으로 다시 확인

**질문:** 코드 해시를 소스에서 기능마다 다시 짓는 대신 컴파일된 IL에서 구할까?

**결정:** 코드 해시는 컴파일된 테스트 어셈블리의 IL에서 property가 돌 수 있는 메서드를 따라가 구한다. 기록에 빌드 구성을 적어 같은 구성끼리만 비교한다.

**이유:** C# 기능은 열린 집합이고 IL은 컴파일러가 이미 낮춘 닫힌 기록이다. 남는 구멍은 CLR 디스패치 규칙과 프레임워크 진입점처럼 닫힌 목록으로 옮겨 간다. 빌드 구성, SDK 버전, 제품 시그니처가 바뀌면 기록이 무효가 되는 대가는 ADR 0023이 정한 red 다시 얻기로 푼다.

**배경:** [Q513](#q513) 뒤의 공격에서 실행되는 코드인데 해시가 그대로인 경우가 8개 더 나왔다(확장 블록, 스프레드, 비동기 빌더, 부분 이벤트 등). 생성기는 컴파일러가 숨겨 넣는 호출을 C# 기능마다 손으로 다시 지어, 새 기능이 나올 때마다 구멍이 열렸다. 프로토타입은 IL 닫힘으로 이번 10개 행과 기존 바뀜 232행을 모두 잡았고, 1000개 property에 0.3초가 걸렸다.

**검토한 안**

- **택함:** IL 해시로 바꾼다
- **버림:** 지금 방식에 8개 구멍을 막는다
- **버림:** v0.1.0은 막고 v0.2.0에서 IL로 바꾼다

**관계**

- 참고한 결정: [Q510](#q510), [Q513](#q513)
- 이 결정을 참고한 것: [Q518](#q518), [Q649](#q649)
- 이슈와 PR: [#189](https://github.com/hhko/Proofmark/issues/189)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q516"></a>
## Q516. 실을 수 있는 라이브러리의 원본

`지금 유효` · 2026-12-22 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 테스트 실행이 실을 수 있는 라이브러리를 무엇으로 정할까?

**결정:** 테스트 실행이 실을 수 있는 라이브러리는 컴파일러에 넘긴 참조가 아니라 빌드가 배포한 집합으로 정하고, 엔진이 런타임에 deps.json에서 읽는다. Content로만 복사한 dll은 넣지 않고, deps.json이 없는 실행은 0으로 끝내지 않는다.

**이유:** 컴파일 참조는 대리 지표라 빌드 설정과 경로에 따라 빠진다. deps.json은 런타임이 실제로 쓰는 배포 집합이고 어셈블리를 불러오지 않고 메타데이터만 읽는다. 0이 덮는 범위는 그 집합이며, 집합을 알 수 없는 실행은 0을 주장하지 않는다.

**배경:** macOS CI에서만 Far → Middle → Contract의 Contract가 돌지 않음으로 나오지 않았다. 경로가 심볼릭 링크를 지나면 NuGet이 참조 하나를 떨어뜨려 Contract가 컴파일러에 가지 않았고, 출력 폴더에는 있었다. Windows에서도 DisableTransitiveProjectReferences, PrivateAssets, 런타임만 흐르는 참조로 같은 틀린 0이 났다.

**검토한 안**

- **택함:** 런타임에 deps.json을 읽는다
- **버림:** 빌드 타깃이 배포 집합을 생성기에 넘긴다
  - 이유: 프로젝트 참조로 쓰면 패키지의 빌드 타깃이 돌지 않아 튜토리얼, 벤치마크, 테스트 픽스처에서 구멍이 그대로 남는다
- **버림:** 배포 집합과 Content로 복사한 dll을 센다
  - 이유: 아무도 돌릴 수 없는 dll이 끝없이 2를 만들고, 출력 폴더를 훑으면 지난 빌드의 dll이 판정을 바꾼다

**관계**

- 참고한 결정: [Q491](#q491), [Q508](#q508)
- 이 결정을 참고한 것: [Q518](#q518), [Q522](#q522)
- 이슈와 PR: [#187](https://github.com/hhko/Proofmark/issues/187)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/collab/src/Report.cs`](../../src/collab/src/Report.cs), [`src/collab/tests/Proofmark.Cli.Tests/DeployedLibrariesCommandTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/DeployedLibrariesCommandTests.cs), [`src/engine/gen/PropositionGenerator.cs`](../../src/engine/gen/PropositionGenerator.cs), [`src/engine/src/DeployedLibraries.cs`](../../src/engine/src/DeployedLibraries.cs), [`src/engine/src/Proofmark.csproj`](../../src/engine/src/Proofmark.csproj), [`src/engine/src/PropertyRegistry.cs`](../../src/engine/src/PropertyRegistry.cs), [`src/engine/src/ResultFiles.cs`](../../src/engine/src/ResultFiles.cs)

[색인으로](README.md)

<a name="q517"></a>
## Q517. 증명에 쓰는 실행의 단위

`바뀜` · 2026-12-22 · 0.1.0 · 메인테이너가 정함

> **이 결정을 바꾼 결정:** [Q522](#q522) 증명됨은 코드에 대한 주장

**질문:** 다른 테스트가 남긴 상태에 기대 통과한 property의 증명을 어떻게 막을까?

**결정:** red 기록과 proofmark test의 증명 판정은 property마다 새 프로세스(새 TEMP, 작업 폴더는 테스트 출력 폴더)에서 그 property 하나만 돌려 얻는다. 평소 실행은 통과하고 혼자 실패하면 다른 테스트에 기대 통과했다는 까닭으로 증명하지 않는다. 평소 dotnet test는 바꾸지 않는다.

**이유:** 기대는지를 묻는 대신 같은 프로세스의 앞선 테스트라는 이름 없는 입력을 상수로 고정하면, 그 입력에 대해서는 판정이 정의상 코드, 빌드, seed만의 함수가 된다. 프로세스 밖 입력(시계, 문화권, 파일, 네트워크 등)은 이 결정이 맡지 않는다. crit:det.no-ambient는 엔진 자신의 결정성만 재고 #212는 제품의 합격선만 보므로, 사용자 코드의 주변 입력은 따로 정해야 한다.

**배경:** 다른 테스트에 기대는지를 직접 가리는 일은 일반적으로 결정할 수 없고, 순서를 바꿔 보는 탐지는 놓칠 수 있다. 실험한 여섯 공유 상태(정적 필드, 싱글턴, 환경 변수, 임시 파일, 문화권, 클래스 공유 객체)를 property마다 새 프로세스는 모두 잡았고, ALC는 셋을 놓쳤다. 기대지 않는 property 200개의 판정은 그대로였고, 비용은 8병렬에서 property당 약 0.4초(평소의 28\~35배)였다.

**검토한 안**

- **택함:** property마다 새 프로세스
- **버림:** property마다 새 AssemblyLoadContext
- **버림:** 같은 프로세스에서 두 순서로 비교

**관계**

- 참고한 결정: [Q510](#q510), [Q512](#q512)
- 이 결정을 참고한 것: [Q518](#q518), [Q675](measurement.md#q675), [Q683](#q683)
- 이슈와 PR: [#211](https://github.com/hhko/Proofmark/issues/211)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q518"></a>
## Q518. 주변 입력과 증명의 증거

`일부 바뀜` · 2026-12-22 · 0.1.0 · 메인테이너가 정함

> **일부를 바꾼 결정:** [Q522](#q522) 증명됨은 코드에 대한 주장

**질문:** 사용자 코드가 주변 입력(시계, 환경, 문화권, 기계, 실행 시점 등)에 기대 통과한 property의 증명을 어떻게 막을까?

**결정:** 증명됨은 닫힌 조건 C에서의 증명이다. C(코드와 빌드 해시, seed, 런타임 이미지, 고정한 생성 매개변수)는 기계가 판정 기록에 적고, 다시 볼 때 C가 다르면 증명됨으로 보이지 않는다. 통제할 수 있는 축은 모두 탐지에서 통제로 옮긴다. 통제하지 못하는 축(시계, 스케줄, 네트워크, 해시 seed)은 판정마다 통제하지 않았다고 보이고, 조건을 바꾼 실행은 반증 시험으로만 두어 판정이 달라지면 불안정으로 둔다. README 약속 1은 '같은 seed와 같은 기록 조건이면 어디서든 같은 판정'으로 바꾼다.

**이유:** 본질 문제는 증명됨이 주장하는 입력 범위와 판정이 실제로 읽는 입력 범위가 다르다는 것이다. 간극을 없애는 길은 통제를 넓히거나 주장을 좁히는 것뿐이고, 바꿔 돌려 비교하는 것은 의존을 반증만 할 뿐 없음을 증명하지 못한다. 결정적 가상 기계 없이는 모든 입력을 통제할 수 없으므로, 통제한 것은 통제하고 나머지는 사람이 보는 판정 안에 드러내 주장이 정의상 증거와 같게 한다. 처음 고른 안(문서로 범위 명시)은 독립 판단에서 판정 밖에 한계를 둔 회피로 드러나 메인테이너가 바꿨다.

**배경:** 판정이 주변 입력에 기대는지를 정적으로 가리려던 가설은 실험에서 무너졌다. 목록 정렬이나 문자열 연결만 하는 property도 DateTime.Now를 읽는 property와 같은 OS 호출 집합에 닿았다. 기대는지를 가리는 일은 일반적으로 결정할 수 없다. 대신 프로세스에 정보가 들어오는 길은 다섯 닫힌 부류(생성 매개변수, 프로세스 이미지, 기계와 JIT, 런타임 시점, OS 호출)로 정해진다. 또 crit:det.no-ambient는 엔진 자신의 결정성만 재므로, 사용자 코드의 주변 입력을 맡는 곳이 없었다. 독립 판단은 첫 안을 절반만 돌파로 보았다(고정과 기록은 돌파, 바꿔 비교는 탐지, 문서 범위 명시는 회피).

**검토한 안**

- **택함:** 닫힌 조건 C에서의 증명됨: C를 판정에 기록하고, 통제를 최대로 넓히고, 통제 못 한 축은 판정에 보인다
- **버림:** 경계마다 고정, 기록, 바꿔 비교, 문서로 범위 명시
- **버림:** 닿는 OS 호출로 정적으로 막는다

**관계**

- 참고한 결정: [Q510](#q510), [Q515](#q515), [Q516](#q516), [Q517](#q517)
- 이 결정을 참고한 것: [Q519](#q519), [Q520](#q520), [Q521](#q521), [Q683](#q683), [Q691](#q691)
- 이슈와 PR: [#211](https://github.com/hhko/Proofmark/issues/211)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q519"></a>
## Q519. 기계 갈래 지점을 찾는 법

`바뀜` · 2026-12-23 · 0.1.0 · 메인테이너가 정함

> **이 결정을 바꾼 결정:** [Q522](#q522) 증명됨은 코드에 대한 주장

**질문:** 기계가 다르면 코드 경로가 달라지는 지점을 어떻게 찾을까?

**결정:** 하드웨어를 읽는 근원(IsSupported, Vector\<T>.Count, ProcessorCount, 전역화 모드, FCall과 P/Invoke 말단)에서 런타임 이미지의 BCL IL을 거슬러 올라가 닫힌 지점 집합을 기계로 구한다. 모르는 지점은 갈린다(열거)로 둔다. 사람은 문서 계약상 결과가 같다는 허용 목록만 정하고, 그 가정을 C에 적는다.

**이유:** 목록을 사람이 아니라 런타임 이미지에서 뽑아 닫고, 모르는 것은 안전한 쪽(열거)으로 틀리게 한다. 틀려도 느려질 뿐 틀린 증명됨은 나오지 않는다. 허용 목록이 자라기 전에는 비용이 클 수 있어 실제 코드에서 먼저 잰다.

**배경:** SIMD는 이 머신에서 12개 상태의 곱공간이었고 4수준 열거는 AVX만 있는 갈래의 버그를 놓쳤다. CRT 수학의 FMA 선택처럼 노브로 바뀌지 않는 갈래도 있었다. 사용자 IL을 손으로 만든 API 목록에 대조하는 스캔은 독립 판단에서 회피(빠뜨리면 틀린 증명됨)로 드러났다.

**검토한 안**

- **택함:** 런타임 이미지에서 닫힌 목록, 모르면 열거
- **버림:** 모든 property를 모든 상태로 열거
- **버림:** 사용자 IL을 손 목록에 대조

**관계**

- 참고한 결정: [Q518](#q518)
- 이 결정을 참고한 것: [Q520](#q520), [Q521](#q521)
- 이슈와 PR: [#222](https://github.com/hhko/Proofmark/issues/222)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q520"></a>
## Q520. 프로세서 수

`바뀜` · 2026-12-23 · 0.1.0 · 메인테이너가 정함

> **이 결정을 바꾼 결정:** [Q522](#q522) 증명됨은 코드에 대한 주장

**질문:** 증명 실행의 프로세서 수를 어떻게 다룰까?

**결정:** 프로세서 수 지점에 닿는 property만 1과 2로 열거한다. 앞서 정한 2 고정을 바꾼다.

**이유:** 유한하게 갈리는 지점은 고정하지 않고 열거해야 갈래 하나가 증명 밖으로 빠지지 않는다.

**배경:** 2 고정으로 정한 뒤, 프로세서가 1일 때만 나는 버그(S6)를 2 고정이 놓치는 것이 시제품에서 드러났다. 프로세서 수는 무한 축이 아니라 1과 2 이상으로 갈리는 지점이다.

**검토한 안**

- **택함:** 닿는 property만 {1, 2} 열거
- **버림:** 2 고정과 1 확인 안 함 표시

**관계**

- 참고한 결정: [Q518](#q518), [Q519](#q519)
- 이슈와 PR: [#222](https://github.com/hhko/Proofmark/issues/222)

[색인으로](README.md)

<a name="q521"></a>
## Q521. 증명됨의 기계 범위

`바뀜` · 2026-12-23 · 0.1.0 · 메인테이너가 정함

> **이 결정을 바꾼 결정:** [Q522](#q522) 증명됨은 코드에 대한 주장

**질문:** 한 머신이 다른 머신의 경로를 확인할 수 없을 때 증명됨은 무엇을 주장할까?

**결정:** 증명됨은 C에 적힌 기계 클래스 집합 M에서의 증명이고, M 밖의 값은 지점별로 확인 안 함이라고 보인다. 같은 빌드에 대한 CI 기록의 합집합이 M을 넓히고, 사용자 머신은 실행 중에 자기가 M 안인지 확인할 수 있다.

**이유:** 주장을 증거가 덮는 기계 범위와 정의상 같게 하고, 범위를 넓히는 길(CI)과 받는 쪽이 검사하는 길을 함께 둔다.

**배경:** 없는 ISA, 다른 CRT 수학 구현, 다른 제조사의 경로는 한 머신에서 원리상 열거할 수 없다.

**검토한 안**

- **택함:** 기계 클래스 집합 M과 CI 합집합
- **버림:** 실행한 머신의 클래스만

**관계**

- 참고한 결정: [Q518](#q518), [Q519](#q519)
- 이슈와 PR: [#222](https://github.com/hhko/Proofmark/issues/222)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q522"></a>
## Q522. 증명됨은 코드에 대한 주장

`지금 유효` · 2026-12-23 · 0.1.0 · 메인테이너가 정함

**질문:** 증명됨은 실행 세계를 통제해 얻는 결정성인가, 코드에 대한 주장인가?

**결정:** 증명됨은 property가 돌 수 있는 코드가 생성되지 않은 입력(시계, 환경, 문화권, 가변 정적 상태, 스레드, 기계 의존 API)을 읽지 않는다는 코드에 대한 주장이다. 빌드 뒤 IL 닫힘을 분석해 런타임 이미지에서 기계로 확인한 멤버별 닫힌 허용 목록 밖에 닿으면 통과(증명 아님)와 위치, 고칠 길을 보인다. red와 green의 재실행 감지와 세계를 바꾼 한 번 더 실행을 보조로 둔다.

**이유:** PBT의 전제(property는 생성 입력만의 함수)를 코드에서 확인하므로 축을 열거하지 않고, 모르면 증명하지 않아 빠뜨림이 틀린 증명됨이 아닌 마찰로 끝난다. 손 목록이 빠뜨리고(Coyote) 검사 없는 목록이 썩는(.NET Pure) 선례 때문에 목록은 닫고 기계로 확인한다.

**배경:** 축마다 세계 통제 장치(새 프로세스, 문화권 고정, SIMD와 프로세서 열거, 기계 클래스)를 더했으나 축이 끝없이 나왔다. 참고 오픈소스는 통과를 증명한다고 할 때 범위에 이름을 붙였고(CsCheck 모델, QuickCheck 순수 타입), 세계 통제(DST, Coyote)는 재현만 약속했다. 시제품은 증명 가능 217개를 일곱 조건에서 돌려 뒤집힘 0, 1000개당 0.5초였고, 와일드카드 허용 목록은 위험 오류 2건을 냈다.

**검토한 안**

- **택함:** 코드에 대한 주장과 보조 감지
- **버림:** 읽은 것에 판정 묶기(Go 방식)
- **버림:** 업계처럼 재현만 주장
- **버림:** 세계 통제 유지

**관계**

- 이 결정이 바꾼 것: [Q517](#q517), [Q519](#q519), [Q520](#q520), [Q521](#q521)
- 이 결정이 일부를 바꾼 것: [Q510](#q510), [Q518](#q518)
- 참고한 결정: [Q516](#q516)
- 이 결정을 참고한 것: [Q523](#q523), [Q524](#q524)
- 이슈와 PR: [#222](https://github.com/hhko/Proofmark/issues/222), [#211](https://github.com/hhko/Proofmark/issues/211)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q523"></a>
## Q523. 코드 주장을 v0.1.0에서

`일부 바뀜` · 2026-12-23 · 0.1.0 · 메인테이너가 정함

> **일부를 바꾼 결정:** [Q532](#q532) 0.1.0의 범위를 다시 얇게

**질문:** 코드에 대한 증명 주장을 어느 마일스톤에서 할까?

**결정:** v0.1.0에서 최소 형태를 한다: 빌드 뒤 분석, 멤버별 허용 목록과 항목마다 교란 테스트, 증명됨과 통과(증명 아님)의 분리, 무결성 검사에 걸리면 증명 보류, 고정 스택 스레드.

**이유:** v0.1.0부터 세계를 읽는 코드의 틀린 증명됨을 구조로 막는다. #189의 닫힘을 재사용해 비용이 작다.

**배경:** roadmap은 v0.1.0을 새 설계 0으로 적었고 조사는 선례 없는 새 설계라 0.6.0(red.proof)이 근거와 맞는다고 봤다. 반면 #212에서 틀린 증명됨을 v0.1.0에서 막기로 했고, #189가 이미 도달 코드 닫힘을 구한다.

**검토한 안**

- **택함:** v0.1.0에 최소 형태
- **버림:** v0.1.0은 표시만, 분석은 0.6.0

**관계**

- 참고한 결정: [Q522](#q522)
- 이 결정을 참고한 것: [Q524](#q524)
- 이슈와 PR: [#222](https://github.com/hhko/Proofmark/issues/222), [#211](https://github.com/hhko/Proofmark/issues/211)

[색인으로](README.md)

<a name="q524"></a>
## Q524. 순차 async의 증명

`지금 유효` · 2026-12-23 · 0.1.0 · 메인테이너가 정함

**질문:** async와 Task를 쓰는 코드를 v0.1.0에서 증명 안에 넣을까?

**결정:** 엔진이 property 본문을 자기 단일 스레드 스케줄러에서 사례마다 빈 실행 문맥으로 돌리고, 스케줄러 밖으로 새는 길(Task.Run, 타이머, 실제 I/O, 다른 스레드가 완료하는 작업)은 정적 분석이 막고 런타임 감지가 돕는다. 그 위에서 순차 async는 동기 코드와 같은 주장으로 증명한다.

**이유:** async라는 이유로 막을 근거가 사라지고 주장은 동기 코드와 같다. .NET 서비스 코드의 async 비중이 크다.

**배경:** async 자체는 세계를 읽지 않고, 비결정은 await 대상을 누가 완료하는지와 실제 동시성에서만 들어온다. 시제품에서 순차 사례 8개를 조건 8개로 돌려 뒤집힘 0이었고, 런타임 감지만으로는 타이밍에 따라 놓쳐 정적 층이 필요했다. 실제 저장소 세 곳의 302개 멤버에서 증명 가능 비율이 59%에서 68%로 올랐다.

**검토한 안**

- **택함:** 순차 async 증명
- **버림:** async는 증명 아님 유지

**관계**

- 참고한 결정: [Q522](#q522), [Q523](#q523)
- 이슈와 PR: [#222](https://github.com/hhko/Proofmark/issues/222)

[색인으로](README.md)

<a name="q525"></a>
## Q525. 판정마다 엔진 stub으로 다시 확인

`지금 유효` · 2026-12-23 · 0.1.0 · 메인테이너가 정함

**질문:** red 증거를 커밋한 기록으로 둘까, 판정마다 엔진이 만든 stub으로 다시 확인할까?

**결정:** v0.1.0에서 판정마다 엔진이 제품 IL로 본문을 비운 stub(기본값, 음수 반환)을 만들어 property가 단언으로 거부하는지 다시 확인한다. 커밋한 red 기록과 코드 해시로 증거를 대신하지 않는다.

**이유:** 저장한 기록은 코드, 빌드, 데이터가 바뀔 때마다 낡고 그 낡음을 해시로 열거하면 빠뜨린다. 매번 다시 보면 낡을 기록이 없다.

**배경:** 코드 해시로 기록을 묶은 #189는 독립 공격에서 해시가 그대로인 채 판정이 뒤집히는 길 11개를 냈고 ASP.NET 테스트의 73%에서 범위를 넓혀야 해 기록이 계속 낡았다. 시제품의 엔진 stub은 사람 stub과 66건 중 65건이 같았고 비용은 약 3배였다.

**검토한 안**

- **택함:** 판정마다 엔진 stub
- **버림:** 저장한 red와 코드 해시 유지

**관계**

- 이 결정이 바꾼 것: [Q506](#q506), [Q513](#q513), [Q514](#q514), [Q515](#q515)
- 이 결정이 일부를 바꾼 것: [Q265](#q265), [Q510](#q510)
- 이 결정을 참고한 것: [Q526](#q526), [Q527](#q527), [Q528](#q528), [Q665](repository.md#q665), [Q669](#q669), [Q675](measurement.md#q675), [Q683](#q683)
- 이슈와 PR: [#226](https://github.com/hhko/Proofmark/issues/226), [#189](https://github.com/hhko/Proofmark/issues/189)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`ssot/release-criteria.json`](../../ssot/release-criteria.json)

[색인으로](README.md)

<a name="q526"></a>
## Q526. #189를 병합하지 않음

`지금 유효` · 2026-12-23 · 0.1.0 · 메인테이너가 정함

**질문:** IL 코드 해시를 구현한 #189를 병합할까?

**결정:** 병합하지 않는다. 제품 코드에서 property가 닿는 호출 닫힘을 구하는 읽기 부분만 stub 범위와 [Q522](#q522) 분석, 리포트에 옮겨 쓴다.

**이유:** 해시 접근이 놓침과 과잉 넓힘 양쪽으로 실패하므로 그 위에 쌓지 않고, 재사용할 수 있는 조각만 쓴다.

**배경:** #189 브랜치는 해시 545개 테스트를 통과했지만 공격에서 위험한 길 11개가 재현되었다.

**검토한 안**

- **택함:** 병합하지 않고 필요한 조각만 옮김
- **버림:** 병합하고 구멍을 하나씩 막음

**관계**

- 참고한 결정: [Q525](#q525)
- 이슈와 PR: [#189](https://github.com/hhko/Proofmark/issues/189)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q527"></a>
## Q527. 기존 코드 고침의 기준도 v0.1.0

`일부 바뀜` · 2026-12-23 · 0.1.0 · 메인테이너가 정함

> **일부를 바꾼 결정:** [Q529](#q529) 조항마다 기준을 고름

> **일부를 바꾼 결정:** [Q532](#q532) 0.1.0의 범위를 다시 얇게

**질문:** 기존 코드를 고칠 때 이전 판을 기준으로 거부를 보는 일을 언제 할까?

**결정:** v0.1.0에서 함께 한다.

**이유:** 실제 .NET 작업은 대부분 기존 코드 고침이라 첫 출시에서 약속이 닿아야 한다.

**배경:** 빈 stub은 바뀌지 않은 동작에서도 실패하므로 기존 코드 고침에서는 고친 요구사항을 잡는지 보이지 못한다.

**검토한 안**

- **택함:** v0.1.0에 함께
- **버림:** 0.6.0(#81)

**관계**

- 참고한 결정: [Q525](#q525)
- 이 결정을 참고한 것: [Q528](#q528)
- 이슈와 PR: [#228](https://github.com/hhko/Proofmark/issues/228)

[색인으로](README.md)

<a name="q528"></a>
## Q528. 약속 3은 거부에 대한 사실

`지금 유효` · 2026-12-23 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 약속 3의 증거는 property가 쓰인 순서에 대한 사실인가, property가 어떤 코드를 거부하는가에 대한 사실인가?

**결정:** property가 지금 틀린 코드(엔진 stub과 변이, 고친 조항은 이전 판)를 단언으로 거부하고, 승인 때 거부하던 것을 지금도 모두 거부해야 증거로 인정한다. 구현 전에 썼는지와 요구사항을 옳게 옮겼는지는 주장하지 않고 README에 밝힌다.

**이유:** 순서는 git 상태에서 다시 계산할 수 없어 약속 1과 맞지 않고, 거부는 누가 다시 돌려도 같다. 약화를 해시가 아니라 동작으로 비교하므로 우회 경로와 관계없이 잡는다.

**배경:** 문장은 구현 전 실패를 말하지만 판정은 retrofit도 같게 보아([Q475](#q475)) 순서를 보지 않는다. 막으려는 실패 여섯 가지 가운데 기계가 LLM 없이 결정적으로 볼 수 있는 것은 모두 property가 어떤 프로그램을 거부하는가였다. 엔진 stub만 두면 승인 뒤 느슨하게 고친 property가 빈 구현을 여전히 거부해 약화를 놓친다. 독립 에이전트도 같은 답을 냈다. rattle도 버그를 심어 증명이 실패하는지로 주장의 강도를 본다.

**검토한 안**

- **택함:** 거부와 거부력 보존
- **버림:** 바뀌기 전 코드를 거부만
- **버림:** 구현 전에 실패한 과정 유지

**관계**

- 이 결정이 일부를 바꾼 것: [Q266](#q266), [Q475](#q475)
- 참고한 결정: [Q525](#q525), [Q527](#q527)
- 이 결정을 참고한 것: [Q529](#q529), [Q530](#q530)
- 이슈와 PR: [#225](https://github.com/hhko/Proofmark/issues/225)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`ssot/release-criteria.json`](../../ssot/release-criteria.json)

[색인으로](README.md)

<a name="q529"></a>
## Q529. 조항마다 기준을 고름

`지금 유효` · 2026-12-23 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 기존 코드를 고칠 때 이전 판 전체를 기준으로 삼을까?

**결정:** 요구사항 조항마다 고른다. 잠금 해시가 바뀐 조항의 property는 이전 판을, 그대로인 조항의 property는 빈 stub을 거부해야 한다.

**이유:** 잠금 해시(ADR 0004)로 바뀐 조항을 결정적으로 알 수 있어, 바뀐 동작에만 이전 판과의 구별을 요구한다.

**배경:** 이전 판 전체를 stub으로 쓰자 9건 중 1건만 실패했고 빈 stub은 8건이 실패했다. 대부분의 property가 바뀌지 않은 동작을 지키기 때문이다.

**검토한 안**

- **택함:** 조항마다 기준
- **버림:** 이전 판 전체

**관계**

- 이 결정이 일부를 바꾼 것: [Q527](#q527)
- 참고한 결정: [Q528](#q528)
- 이슈와 PR: [#228](https://github.com/hhko/Proofmark/issues/228)

[색인으로](README.md)

<a name="q530"></a>
## Q530. 약화 탐지를 v0.1.0에

`일부 바뀜` · 2026-12-23 · 0.1.0 · 위임받아 에이전트가 정함

> **일부를 바꾼 결정:** [Q532](#q532) 0.1.0의 범위를 다시 얇게

**질문:** 승인 뒤의 약화를 v0.1.0에서 잡을까?

**결정:** 잡는다. 제품 IL에서 결정적인 최소 변이 묶음을 만들어 승인 판 property(git에서 꺼냄)와 지금 판을 함께 돌리고, 승인 판이 거부한 변이를 지금 판이 모두 거부하는지 본다. guard.weakening을 0.1.0으로 옮기고 규칙은 잰 기준선에 대한 상대 규칙으로 둔다.

**이유:** 약화를 놓치면 약속 3이 막으려는 거짓 green이 남는다. 같은 현재 변이 묶음에 두 판을 돌리면 저장할 것이 승인 커밋뿐이라 낡지 않는다.

**배경:** 해시로 약화를 막던 시제품은 26건 중 25건을 잡았다. 엔진 stub만으로 바꾸면 이 탐지가 사라져 퇴보한다. 승인 때 저장한 변이 ID는 제품 코드가 바뀌면 함께 바뀌어 쓸 수 없다.

**검토한 안**

- **택함:** v0.1.0에서 승인 판과 비교
- **버림:** 0.6.0으로 미루고 README에 못 잡는다고 적음

**관계**

- 참고한 결정: [Q528](#q528)
- 이슈와 PR: [#227](https://github.com/hhko/Proofmark/issues/227)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`ssot/release-criteria.json`](../../ssot/release-criteria.json)

[색인으로](README.md)

<a name="q532"></a>
## Q532. 0.1.0의 범위를 다시 얇게

`일부 바뀜` · 2026-12-24 · 0.1.0 · 메인테이너가 정함

> **일부를 바꾼 결정:** [Q553](#q553) #268, #269, #273도 0.1.0에

**질문:** 0.1.0에서 #227, #228, #222, #211, #212, #194, #195를 빼서 뒤 마일스톤으로 옮길까?

**결정:** 옮긴다. #222, #211, #194, #195는 0.2.0, #212는 0.5.0, #227과 #228은 0.6.0이 맡는다. 남는 구멍은 README와 출시 노트의 한계에 적는다.

**이유:** 골격의 목표는 길이 끝까지 열리는 것이다. 미루기는 해결이 아니므로 0.1.0이 막지 못하는 경우를 밝힌다.

**배경:** 0.1.0의 열린 이슈가 32개였고, 약화 탐지([Q530](#q530))는 에이전트가 묻지 않고 0.6.0에서 당겨 왔다. 0.1.0은 전체 흐름을 얇게 한 번 잇는 마일스톤이다.

**검토한 안**

- **택함:** 7개를 옮기고 한계에 적음
- **버림:** 모두 0.1.0에 둠

**관계**

- 이 결정이 일부를 바꾼 것: [Q512](#q512), [Q523](#q523), [Q527](#q527), [Q530](#q530)
- 이 결정을 참고한 것: [Q663](#q663), [Q665](repository.md#q665)
- 이슈와 PR: [#227](https://github.com/hhko/Proofmark/issues/227), [#228](https://github.com/hhko/Proofmark/issues/228), [#222](https://github.com/hhko/Proofmark/issues/222), [#211](https://github.com/hhko/Proofmark/issues/211), [#212](https://github.com/hhko/Proofmark/issues/212), [#194](https://github.com/hhko/Proofmark/issues/194), [#195](https://github.com/hhko/Proofmark/issues/195)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`ssot/release-criteria.json`](../../ssot/release-criteria.json)

[색인으로](README.md)

<a name="q534"></a>
## Q534. 지금 소스의 빌드인지 결과물로 확인

`지금 유효` · 2026-12-24 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 판정한 바이너리가 지금 소스에서 나왔는지 무엇으로 보장할까?

**결정:** 판정 전에 결과물에서 확인한다. PDB에 든 소스 체크섬을 디스크의 소스와 견주고, 다르거나 확인할 수 없으면 증명됨과 0을 내지 않는다. 지금 빌드하지 않는 인자의 거부([Q492](cli.md#q492))는 까닭을 일찍 알리는 안내로 함께 둔다.

**이유:** 입력을 막는 목록은 닫히지 않는다. 결과물의 확인은 어떤 길로 옛 빌드가 들어와도 같은 곳에서 잡는다.

**배경:** 옛 빌드를 판정하게 하는 인자, MSBuild 속성, 환경 변수를 조사할수록 새 길이 나왔다. 소스의 수정 시각이 산출물보다 오래되면 인자 없이도 증분 빌드가 건너뛰어 고친 코드가 증명됨을 받았다.

**검토한 안**

- **택함:** 결과물의 소스 체크섬으로 확인
- **버림:** 위험한 인자와 속성을 나열해 거부
- **버림:** 판정마다 처음부터 다시 빌드

**관계**

- 이슈와 PR: [#188](https://github.com/hhko/Proofmark/issues/188), [#195](https://github.com/hhko/Proofmark/issues/195)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q536"></a>
## Q536. stub마다 프로세스 하나

`지금 유효` · 2026-12-24 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 틀린 코드 여러 종류를 한 프로세스에서 돌려도 될까?

**결정:** stub 하나에 프로세스 하나를 쓴다.

**이유:** 시간보다 틀린 증명됨을 막는 것이 먼저다. 시간은 다음 프로세스를 미리 세워 두고 앱 사본을 다시 써서 줄인다.

**배경:** 한 프로세스에서 둘을 돌리면 앞 stub이 메모리에 남긴 값을 다음 stub이 읽어 틀린 증명됨이 나왔다.

**검토한 안**

- **택함:** stub마다 프로세스 하나
- **버림:** 한 프로세스에서 모두 돌린다
  - 이유: 앞 stub의 흔적이 다음 stub의 거부로 보일 수 있다

**관계**

- 이 결정을 참고한 것: [Q543](#q543), [Q546](#q546), [Q637](#q637), [Q673](#q673)
- 이슈와 PR: [#226](https://github.com/hhko/Proofmark/issues/226)

[색인으로](README.md)

<a name="q537"></a>
## Q537. 증명됨의 조건

`지금 유효` · 2026-12-24 · 0.1.0 · 위임받아 에이전트가 정함(아직 구현 전이다. #226에서 구현한다)

**질문:** property가 틀린 코드를 얼마나 거부해야 증명됨일까?

**결정:** property마다 stub을 하나 이상 단언으로 거부하고, 같은 요구사항의 property를 합쳐 기본 stub 둘을 모두 거부하며, 테스트가 직접 부르는 제품 메서드마다 빈 값과 다른 답을 확인하면 증명됨이다. 묶음은 이번에 돌린 property만으로 본다.

**이유:** 맞는 property를 떨어뜨리는 규칙은 규칙이 틀린 것이다. 약한 property 하나는 허용하되, 요구사항 전체로는 틀린 코드를 남기지 않는다.

**배경:** property마다 모든 stub을 거부하게 하니 "합계는 음수가 아니다"처럼 맞는 property도 증명되지 않아 예제를 바꿔야 했다.

**검토한 안**

- **택함:** property마다 하나, 요구사항마다 모두
- **버림:** property마다 모든 stub
  - 이유: 맞는 property가 떨어진다

**관계**

- 이 결정을 참고한 것: [Q544](#q544), [Q545](#q545), [Q555](#q555), [Q568](#q568), [Q599](#q599), [Q627](#q627), [Q684](#q684), [Q686](#q686), [Q687](#q687), [Q688](#q688), [Q689](#q689), [Q690](#q690), [Q717](#q717), [Q723](#q723), [Q724](#q724)
- 이슈와 PR: [#226](https://github.com/hhko/Proofmark/issues/226)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/collab/docs/research/libraries/fitspec.md`](../../src/collab/docs/research/libraries/fitspec.md), [`src/collab/docs/research/spec-strength.md`](../../src/collab/docs/research/spec-strength.md), [`src/collab/src/FreshRuns.cs`](../../src/collab/src/FreshRuns.cs), [`src/collab/src/Rejection.cs`](../../src/collab/src/Rejection.cs), [`src/collab/src/Report.cs`](../../src/collab/src/Report.cs), [`src/collab/tests/Proofmark.Cli.Tests/FreshRunVerdictTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/FreshRunVerdictTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/RejectionTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/RejectionTests.cs), [`ssot/release-criteria.json`](../../ssot/release-criteria.json)

[색인으로](README.md)

<a name="q538"></a>
## Q538. stub 실행의 바깥 접근

`지금 유효` · 2026-12-24 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 일부러 틀리게 만든 코드가 DB나 파일에 닿으면 어떻게 할까?

**결정:** 사용자가 허락하지 않은 DB, 네트워크, 다른 프로세스, 원래 있던 파일의 변경은 닿기 전에 막고, 막힌 property는 증명하지 않으며 까닭을 알린다. 허락은 테스트 프로젝트의 속성에 서버와 폴더마다 적고, 모두 여는 설정은 두지 않는다.

**이유:** 경고만 하면 사용자의 데이터가 이미 바뀐 뒤다.

**배경:** stub은 틀린 값을 들고 사용자의 저장 코드를 실제로 부른다.

**검토한 안**

- **택함:** 기본으로 막고 프로젝트가 허락한다
- **버림:** 막지 않고 문서로 경고한다
  - 이유: 데이터를 되돌릴 수 없다

**관계**

- 이 결정을 참고한 것: [Q542](#q542), [Q549](#q549), [Q550](#q550), [Q562](#q562), [Q565](#q565), [Q569](#q569)
- 이슈와 PR: [#236](https://github.com/hhko/Proofmark/issues/236)

[색인으로](README.md)

<a name="q539"></a>
## Q539. 허락한 곳은 사본에서

`지금 유효` · 2026-12-25 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 허락한 DB와 폴더에 앞 실행의 데이터가 남아 증명됨이 틀리면 어떻게 할까?

**결정:** 허락한 폴더, SQLite, PostgreSQL은 stub 실행마다 새 사본을 쓰고 원본은 바꾸지 않는다. 허락은 원래 있던 내용을 읽어도 된다는 뜻이다.

**이유:** 사용자에게 DB를 비우라고 맡기면 잊었을 때 판정이 틀린다.

**배경:** "닿았다"는 표시만 하기로 했으나, 실제 PostgreSQL에서 둘째 명령부터 틀린 증명됨이 나왔다. 처음 정한 것은 메인테이너가 지적해 거두었다.

**검토한 안**

- **택함:** 실행마다 새 사본
- **버림:** 표시만 하고 한계로 적는다
  - 이유: 틀린 증명됨이 남는다
- **버림:** 트랜잭션으로 되돌린다
  - 이유: 동시 연결과 스스로 여는 트랜잭션에서 실패했다

**관계**

- 이 결정을 참고한 것: [Q542](#q542), [Q547](#q547), [Q564](#q564), [Q565](#q565), [Q605](cli.md#q605)
- 이슈와 PR: [#236](https://github.com/hhko/Proofmark/issues/236)

[색인으로](README.md)

<a name="q540"></a>
## Q540. 앱 사본을 다음 명령에도 쓰기

`지금 유효` · 2026-12-25 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 실행 사이에 앱의 사본을 남겨 시간을 줄여도 될까?

**결정:** 사본 하나를 남겨 다시 쓰되, 있어야 할 내용을 명령마다 빌드 결과에서 다시 만들어 해시로 견주고 다른 것은 다시 쓴다. 판정과 거부는 저장하지 않는다.

**이유:** 목록을 저장하지 않으니 사본과 함께 고칠 수 있는 것이 없다. 도는 동안 바뀐 것은 끝난 뒤 다시 견줘 그 실행을 버린다.

**배경:** 새로 쓴 어셈블리를 처음 여는 데 시간이 걸려, 바깥 접근을 막은 뒤 명령이 느려졌다.

**검토한 안**

- **택함:** 내용을 다시 만들어 견주며 다시 쓴다
- **버림:** 저장한 해시 목록으로 확인한다
  - 이유: 사본과 목록을 함께 고치면 모른다
- **버림:** 파일을 미리 열어 둔다
  - 이유: 비용의 까닭을 두고 가린다
- **버림:** 매번 새로 만든다
  - 이유: 큰 프로젝트가 더 느리다

**관계**

- 이 결정을 참고한 것: [Q675](measurement.md#q675)
- 이슈와 PR: [#236](https://github.com/hhko/Proofmark/issues/236), [#226](https://github.com/hhko/Proofmark/issues/226)

[색인으로](README.md)

<a name="q542"></a>
## Q542. 구현이 고쳐 쓰는 파일

`지금 유효` · 2026-12-25 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 테스트가 늘 같은 파일(고정 로그 등)에 쓰면 stub 실행에서 어떻게 할까?

**결정:** 이번 명령의 구현 실행이 쓴 파일은 stub 실행에 빈 자리로 따로 주고 원래 파일은 바꾸지 않는다. 구현이 쓰지 않은, 전부터 있던 파일을 바꾸려 하면 막는다.

**이유:** 구현이 스스로 다시 만드는 파일은 앞 내용에 기대지 않으므로 빈 자리에서 시작해도 된다. 앞 내용이 필요한 property는 거기서 실패해 막힘으로 남는다.

**배경:** 처음에는 그런 경로도 허락을 받게 했다. 메인테이너가 고정 로그 하나 때문에 앱 전체가 증명되지 않는다고 짚어 거두었다.

**검토한 안**

- **택함:** 빈 자리를 따로 준다
- **버림:** 첫 명령부터 허락을 요구한다
  - 이유: 고정 로그 하나가 앱 전체의 증명을 막는다
- **버림:** 그대로 쓰게 한다
  - 이유: 원래 파일에 틀린 값이 남는다

**관계**

- 참고한 결정: [Q538](#q538), [Q539](#q539)
- 이슈와 PR: [#236](https://github.com/hhko/Proofmark/issues/236)

[색인으로](README.md)

<a name="q543"></a>
## Q543. 틀린 본문을 한 번만 끄기

`일부 바뀜` · 2026-12-27 · 0.1.0 · 위임받아 에이전트가 정함(시제품에서 정함. 모든 앱의 시간표와 외부 서버의 요청 횟수를 메인테이너에게 보인 뒤 확정한다(Q554))

> **일부를 바꾼 결정:** [Q577](#q577) 원래, 틀림, 원래의 차례로 견준다

**질문:** stub에서 난 실패가 우연이나 앞 실행의 흔적이 아니라 틀린 본문 때문인지 어떻게 가를까?

**결정:** stub마다 프로세스 하나가 틀린 본문으로 되풀이해 돌고, 한 번만 원래 본문으로 바꿔 다시 돈다. 틀린 본문에서는 실패하고 원래 본문에서는 모두 통과해야 거부로 센다. 되풀이하는 수는 사례의 시간에 따르고, 많이 되풀이한 property는 틀린 본문에서 두 번까지 통과해도 된다.

**이유:** 맞는 답을 틀린 본문보다 먼저 보여 주지 않으면, 앞의 맞는 답과 달라졌다는 것만으로 실패할 수 없다. 두 번을 봐주는 것은 뽑은 값이 틀린 답과 우연히 맞는 property를 위해서다. 계산으로는 약한 property가 두 stub에서 증명될 확률이 가장 클 때 약 50만분의 1이다. 횟수는 가설이고, 시간표를 보인 뒤 확정한다.

**배경:** 동전을 던져 실패하는 property와 앞에서 받은 답을 기억했다가 견주기만 하는 property가 증명됨을 받았다. 두 본문을 무작위로 섞어 되풀이하는 방법은 뒤의 것을 24번에 5번 놓쳤다.

**검토한 안**

- **택함:** 틀린 본문을 먼저 돌리고 한 번만 끈다
- **버림:** 두 본문을 무작위로 섞는다
  - 이유: 맞는 답이 앞에 나와 약한 property가 증명된다
- **버림:** 바꾸지 않은 앱을 따로 한 번 돌린다
  - 이유: 우연히 실패한 것을 가르지 못한다

**관계**

- 참고한 결정: [Q536](#q536)
- 이 결정을 참고한 것: [Q544](#q544), [Q545](#q545), [Q546](#q546), [Q547](#q547), [Q548](#q548), [Q554](#q554), [Q673](#q673)
- 이슈와 PR: [#268](https://github.com/hhko/Proofmark/issues/268), [#275](https://github.com/hhko/Proofmark/issues/275)

[색인으로](README.md)

<a name="q544"></a>
## Q544. 시간을 보는 property

`일부 바뀜` · 2026-12-27 · 0.1.0 · 위임받아 에이전트가 정함(시제품에서 정함. 모든 앱의 시간표와 외부 서버의 요청 횟수를 메인테이너에게 보인 뒤 확정한다(Q554))

> **일부를 바꾼 결정:** [Q615](#q615) 같은 시간을 들여도 실패하면 거부로 센다

**질문:** 걸린 시간만 보고 틀린 코드를 알아챈 것도 거부일까?

**결정:** 답을 돌려주는 메서드를 부르는 property는 답이 틀려서 실패해야 거부로 센다. 답이 없는 메서드는 일을 하지 않은 것을 상태나 시간으로 알아채면 거부로 센다. 먼저 온 몇 번이 실패하는 것은 거부가 아니다. 원래 본문으로 돌 때도 틀린 본문과 같은 부담을 준다.

**이유:** 빈 본문이 빠른 것은 우리가 비웠기 때문이지 제품의 잘못이 아니다. 답이 없는 메서드는 기다리는 것 자체가 할 일일 수 있다. 대신 답과 아주 빠듯한 시간을 한 property에서 함께 보면 증명을 잃을 수 있어, 따로 검사하라고 알린다.

**배경:** 본문을 비우면 제품이 빨라져, 답을 버리고 시간만 보는 property가 증명됨을 받았다. 처음에는 시간을 보는 것을 모두 약하다고 보았다가 "적어도 30밀리초 기다린다"가 증명을 잃을 뻔했다.

**검토한 안**

- **택함:** 답이 있으면 답으로, 없으면 상태나 시간으로
- **버림:** 시간으로 실패한 것도 모두 거부로 센다
  - 이유: 빈 본문이 빠른 것만 본 property가 증명된다
- **버림:** 시간을 보는 property는 모두 증명하지 않는다
  - 이유: 기다림이나 간격을 검사하는 맞는 property를 잃는다

**관계**

- 참고한 결정: [Q537](#q537), [Q543](#q543)
- 이 결정을 참고한 것: [Q580](#q580)
- 이슈와 PR: [#268](https://github.com/hhko/Proofmark/issues/268)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q545"></a>
## Q545. 틀린 코드는 몇 메서드만 비운 프로그램

`일부 바뀜` · 2026-12-27 · 0.1.0 · 위임받아 에이전트가 정함(시제품에서 정함. 모든 앱의 시간표와 외부 서버의 요청 횟수를 메인테이너에게 보인 뒤 확정한다(Q554))

> **일부를 바꾼 결정:** [Q576](#q576) 준비가 틀려서 난 실패

**질문:** 제품이 DB 설정, 마이그레이션, DI 등록 같은 준비도 맡으면 무엇을 비워야 할까?

**결정:** 제품의 몇 메서드만 비운다. 처음에는 property의 본문이 바로 부르는 메서드를 비우고, 단언에 닿지 못하거나 통과한 property에만 정한 차례로 다른 메서드를 비워 본다. 비운 메서드는 누가 불러도 틀린 답을 낸다.

**이유:** 실제로 있을 수 있는 틀린 프로그램을 거부하면 그것이 증거다. 부르는 자리마다 다르게 비우면 그런 프로그램은 없으므로, 준비 때 받아 둔 답과 견주기만 하는 약한 property가 증명된다. 약한 property는 차례를 더 거치는 만큼 느리다.

**배경:** 제품의 메서드를 모두 비우면 준비부터 깨져, 마이그레이션 앱은 property 6개 가운데 4개, DI 앱은 0개만 증명되었다.

**검토한 안**

- **택함:** 몇 메서드만, 정한 차례로 비운다
- **버림:** 모든 메서드를 비운다
  - 이유: 준비가 깨져 맞는 property가 증명되지 않는다
- **버림:** 준비에서 부르면 원래 답, 본문에서 부르면 빈 답
  - 이유: 실제로 있을 수 없는 프로그램이라 약한 property가 증명된다

**관계**

- 참고한 결정: [Q537](#q537), [Q543](#q543)
- 이 결정을 참고한 것: [Q599](#q599)
- 이슈와 PR: [#277](https://github.com/hhko/Proofmark/issues/277)

[색인으로](README.md)

<a name="q546"></a>
## Q546. 틀린 코드마다 새 상태

`일부 바뀜` · 2026-12-27 · 0.1.0 · 위임받아 에이전트가 정함(시제품에서 정함. 모든 앱의 시간표와 외부 서버의 요청 횟수를 메인테이너에게 보인 뒤 확정한다(Q554))

> **일부를 바꾼 결정:** [Q603](#q603) 환경 변수와 현재 폴더도 되돌린다

> **일부를 바꾼 결정:** [Q608](#q608) 늘 막히는 정적 생성자는 런타임에 맡긴다

**질문:** 앞의 틀린 코드가 메모리와 파일에 남긴 것을 다음 틀린 코드가 읽지 않게 하려면?

**결정:** 틀린 코드를 바꿀 때마다 앱의 정적 상태를 처음처럼 다시 만들고, 허락한 폴더와 DB의 사본도 새로 준다. 돈 적이 있는 정적 생성자만 끝난 차례대로 다시 돌린다. 다시 만드는 동안 예외가 난 상태의 결과는 쓰지 않는다.

**이유:** 돈 적 없는 정적 생성자까지 돌리면 앱이 하지 않던 일(서버 접속 등)을 한다. 되돌리지 못하는 상태가 남아도 맞는 본문은 늘 뒤에 돌므로 잃는 것은 증명뿐이다.

**배경:** 한 프로세스에서 틀린 코드를 여럿 돌리면 앞에서 받아 둔 답이 남는다. 프로세스를 매번 새로 띄우면 준비가 느린 앱이 그만큼 느려진다.

**검토한 안**

- **택함:** 돈 적이 있는 것만 차례대로 다시 만든다
- **버림:** 틀린 코드마다 프로세스를 새로 띄운다
  - 이유: 준비가 느린 앱이 몇 배 느려진다
- **버림:** 그대로 이어서 돌린다
  - 이유: 앞의 답이 남아 판정이 틀릴 수 있다

**관계**

- 참고한 결정: [Q536](#q536), [Q543](#q543)
- 이 결정을 참고한 것: [Q577](#q577), [Q593](#q593), [Q596](#q596), [Q601](#q601), [Q673](#q673)
- 이슈와 PR: [#268](https://github.com/hhko/Proofmark/issues/268), [#277](https://github.com/hhko/Proofmark/issues/277)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q547"></a>
## Q547. 사용자의 테스트와 함께 돌기

`일부 바뀜` · 2026-12-27 · 0.1.0 · 위임받아 에이전트가 정함(시제품에서 정함. 모든 앱의 시간표와 외부 서버의 요청 횟수를 메인테이너에게 보인 뒤 확정한다(Q554))

> **일부를 바꾼 결정:** [Q581](#q581) 차례를 지킬 수 없는 호스트는 띄우지 않는다

**질문:** stub 실행을 사용자의 테스트가 끝나기 전에 시작해도 될까?

**결정:** 두 stub 프로세스를 사용자의 테스트와 함께 낮은 우선순위로 띄운다. 제 사본 안의 일은 바로 하고, 포트나 DB나 사본이 아닌 파일처럼 밖에서 보이는 것에 닿기 전에 멈춰 사용자의 테스트가 끝나기를 기다린다. 프로세스를 나열하거나 띄우는 테스트가 있거나 메모리가 모자라면 끝난 뒤에 차례로 돈다.

**이유:** 기다리는 시간을 쓰면 되풀이해도 거의 늘지 않는다. 사용자의 테스트가 보는 것을 바꾸지 않으려면 밖에 닿는 순간에만 멈추면 된다. 대가는 메모리와, 함께 도는 동안 사용자의 테스트가 조금 느려지는 것이다. 숫자는 #275의 시간표로 보인다.

**배경:** 사용자의 테스트가 끝난 뒤에 stub을 차례로 돌리면 EF Core 앱의 명령이 dotnet test만 돌 때의 두세 배 걸렸다. 겹쳐 돌리는 것은 틀린 증명됨이 생길 위험이 커서 쓰지 않기로 했다가, 밖에 닿기 전에 멈추는 방법을 찾아 바꿨다.

**검토한 안**

- **택함:** 함께 띄우고 밖에 닿기 전에 멈춘다
- **버림:** 사용자의 테스트가 끝난 뒤에 시작한다
  - 이유: DB나 준비가 있는 앱이 몇 배 느리다
- **버림:** 지난 명령의 거부를 다시 쓴다
  - 이유: 틀린 코드를 놓칠 수 있다

**관계**

- 참고한 결정: [Q539](#q539), [Q543](#q543)
- 이 결정을 참고한 것: [Q550](#q550)
- 이슈와 PR: [#275](https://github.com/hhko/Proofmark/issues/275)

[색인으로](README.md)

<a name="q548"></a>
## Q548. 끝나지 않거나 프로세스를 죽이는 property

`일부 바뀜` · 2026-12-27 · 0.1.0 · 위임받아 에이전트가 정함(시제품에서 정함. 모든 앱의 시간표와 외부 서버의 요청 횟수를 메인테이너에게 보인 뒤 확정한다(Q554))

> **일부를 바꾼 결정:** [Q600](#q600) 끝나지 않는 사례를 끊는 세 길

> **일부를 바꾼 결정:** [Q602](#q602) 죽은 호스트가 적은 거부

> **일부를 바꾼 결정:** [Q633](#q633) 느린 사례는 원래 코드에서 재어 본 뒤에 끊는다

**질문:** 틀린 답을 받은 코드가 끝없이 돌거나 프로세스를 끝내면 어떻게 할까?

**결정:** 한 사례가 제품을 400만 번 넘게 부르거나, 실제로 돈 시간이 3초를 넘거나, 메모리를 많이 늘리면 그 사례만 끊고 거부로 세지 않는다. 프로세스가 죽으면 그때 돌던 property를 빼고 다시 띄워, 이웃의 판정은 지킨다.

**이유:** 단언이 거부한 것이 아니므로 증거로 세지 않는다. 한도는 모두 가설이고, 구현에서 걸린 시간에 견주는 한도로 바꾸는 일은 #246에서 한다.

**배경:** 틀린 답이 반복의 끝을 알려 주지 않으면 명령이 끝나지 않았고, 끝없는 재귀나 다른 스레드의 예외는 같은 앱의 모든 판정을 잃게 했다.

**검토한 안**

- **택함:** 그 property만 끊거나 빼고 이웃은 지킨다
- **버림:** 앱 전체를 증명하지 않는다
  - 이유: property 하나가 이웃의 판정을 모두 없앤다
- **버림:** 끊긴 것도 거부로 센다
  - 이유: 시간이 걸린 것은 단언이 아니다

**관계**

- 참고한 결정: [Q543](#q543)
- 이 결정을 참고한 것: [Q604](cli.md#q604), [Q653](#q653)
- 이슈와 PR: [#273](https://github.com/hhko/Proofmark/issues/273), [#246](https://github.com/hhko/Proofmark/issues/246)

[색인으로](README.md)

<a name="q549"></a>
## Q549. 같은 프로세스에 띄운 서버

`지금 유효` · 2026-12-27 · 0.1.0 · 위임받아 에이전트가 정함(시제품에서 정함. 모든 앱의 시간표와 외부 서버의 요청 횟수를 메인테이너에게 보인 뒤 확정한다(Q554))

**질문:** 테스트가 스스로 띄운 서버에 닿는 것도 허락을 받아야 할까?

**결정:** 이 컴퓨터 안(loopback)에서 포트 0으로 띄운 서버는 허락 없이 쓴다. 그 서버가 닫힌 뒤 다른 프로그램이 같은 포트를 열면 막는다. 다른 컴퓨터에 보이는 주소로 듣는 것은 허락이 있어야 한다.

**이유:** 포트 0은 운영체제가 빈 포트를 주므로 다른 프로그램에 닿을 수 없다. 고정 포트는 이미 듣고 있는 프로그램일 수 있어, 차례를 기다려 스스로 연 것만 쓴다.

**배경:** ASP.NET Core의 테스트는 대개 서버를 같은 프로세스에 띄운다. 막으면 웹 앱의 property가 하나도 증명되지 않는다.

**검토한 안**

- **택함:** 스스로 띄운 loopback 서버는 그냥 쓴다
- **버림:** 모든 서버에 허락을 요구한다
  - 이유: 웹 앱마다 설정이 필요하다
- **버림:** loopback이면 모두 연다
  - 이유: 이 컴퓨터의 다른 프로그램에 닿는다

**관계**

- 참고한 결정: [Q538](#q538)
- 이 결정을 참고한 것: [Q576](#q576), [Q583](github.md#q583)
- 이슈와 PR: [#279](https://github.com/hhko/Proofmark/issues/279)

[색인으로](README.md)

<a name="q550"></a>
## Q550. 사용자의 시작 훅과 함께

`지금 유효` · 2026-12-27 · 0.1.0 · 위임받아 에이전트가 정함(시제품에서 정함. 모든 앱의 시간표와 외부 서버의 요청 횟수를 메인테이너에게 보인 뒤 확정한다(Q554))

**질문:** 사용자가 DOTNET_STARTUP_HOOKS를 쓰거나 꺼 둔 앱에서는 어떻게 할까?

**결정:** 우리 훅을 사용자의 훅보다 먼저 두고 둘 다 돌린다. 앱이 훅을 꺼 두었으면 stub용 사본에서만 켜고 사용자의 것은 돌리지 않는다. 출력 폴더 밖의 훅을 쓰는 앱은 사용자의 테스트가 끝난 뒤에 돌리고, 끝맺지 못한 property는 그 훅 없이 한 번 더 돌린다. 프로파일러, 진단 포트, 덤프처럼 훅보다 먼저 끼어드는 것은 stub 실행에 넘기지 않는다.

**이유:** 막는 일이 먼저 자리 잡아야 사용자의 훅이 하는 일도 막는다. 밖의 훅은 우리가 살피지 못한 코드라 사용자의 테스트와 함께 돌리지 않는다.

**배경:** 바깥을 막는 일을 시작 훅으로 넣는다. 사용자의 훅이 있으면 덮어쓰거나 앱을 통째로 증명하지 않는 것이 전의 동작이었다.

**검토한 안**

- **택함:** 함께 돌리고, 밖의 훅은 나중에
- **버림:** 훅을 쓰는 앱은 증명하지 않는다
  - 이유: 모니터링 도구가 있는 환경에서 아무것도 증명되지 않는다

**관계**

- 참고한 결정: [Q538](#q538), [Q547](#q547)
- 이슈와 PR: [#275](https://github.com/hhko/Proofmark/issues/275), [#236](https://github.com/hhko/Proofmark/issues/236)

[색인으로](README.md)

<a name="q553"></a>
## Q553. #268, #269, #273도 0.1.0에

`지금 유효` · 2026-12-26 · 0.1.0 · 메인테이너가 정함

**질문:** 우연한 증명(#268), 바뀌었다 돌아온 파일(#269), 이웃의 판정을 지우는 property(#273)를 0.1.0에 넣을까?

**결정:** 넣는다. 출시 시간보다 마일스톤의 목표를 이루는 것이 먼저다.

**이유:** 셋 다 새 "증명됨"이 스스로 만드는 틀린 판정이다. 남기고 출시하면 약속 3이 서지 않는다.

**배경:** 에이전트는 #268의 방법을 아직 찾지 못해, 넣으면 출시가 늦어질 수 있다고 알렸다.

**관계**

- 이 결정이 일부를 바꾼 것: [Q532](#q532)
- 이 결정을 참고한 것: [Q567](#q567)
- 이슈와 PR: [#268](https://github.com/hhko/Proofmark/issues/268), [#269](https://github.com/hhko/Proofmark/issues/269), [#273](https://github.com/hhko/Proofmark/issues/273)

[색인으로](README.md)

<a name="q554"></a>
## Q554. 속도를 푼 뒤에 병합한다

`지금 유효` · 2026-12-26 · 0.1.0 · 메인테이너가 정함(무엇을 보인 뒤 확정하는지는 에이전트가 제안함)

**질문:** 새 "증명됨"을 느린 채로 먼저 병합할까?

**결정:** 속도 문제를 푼 뒤에 병합한다. 방법과 되풀이 횟수는 모든 앱의 시간표와 외부 서버의 요청 횟수를 메인테이너에게 보인 뒤 확정하고, DB와 파일을 쓰는 앱은 따로 보인다. 그때까지 외부 서버에 닿은 앱에는 새 방법을 쓰지 않는다. 병합하기 전에 알려진 틀린 증명을 없애고 PostgreSQL, Linux, macOS에서도 돌려 본다.

**이유:** 느려서 쓰지 않으면 판정이 맞아도 소용이 없다. 성능은 제품의 대중화에 바로 닿는다.

**배경:** 바깥 접근을 막는 일과 우연을 거르는 일이 겹쳐 명령이 몇 배 느려졌다. 에이전트의 보고에는 DB 앱이 빨라지지 않는다는 것과 서버에 요청이 되풀이될 수 있다는 것이 빠져 있었다.

**관계**

- 참고한 결정: [Q531](engine.md#q531), [Q543](#q543)
- 이슈와 PR: [#275](https://github.com/hhko/Proofmark/issues/275), [#226](https://github.com/hhko/Proofmark/issues/226), [#239](https://github.com/hhko/Proofmark/issues/239)

[색인으로](README.md)

<a name="q555"></a>
## Q555. stub이 돌려주는 값

`일부 바뀜` · 2026-12-24 · 0.1.0 · 위임받아 에이전트가 정함

> **일부를 바꾼 결정:** [Q717](#q717) 만들 수 있으면 빈 물건, 끝까지 null이면 거부가 아니다

**질문:** 본문을 비운 메서드가 무엇을 돌려줄까?

**결정:** 기본 stub은 형식에 맞는 빈 값(0, false, 빈 문자열, 빈 목록, 필드가 기본값인 객체)을 돌려준다. 둘째 stub은 부호 있는 수에 -1을, 나머지에 같은 빈 값을 돌려준다. 인터페이스와 추상 형식만 null이다.

**이유:** 단언까지 가야 거부할 수 있다. null이 남는 형식은 #281에서 줄인다.

**배경:** 처음에는 참조 형식에 null을 돌려주어, 객체나 목록을 쓰는 맞는 property가 단언에 닿기 전에 예외로 끝나 증명되지 않았다.

**검토한 안**

- **택함:** 형식에 맞는 빈 값
- **버림:** 참조 형식은 null
  - 이유: 맞는 property가 단언 전에 예외로 끝난다

**관계**

- 참고한 결정: [Q537](#q537)
- 이 결정을 참고한 것: [Q613](#q613), [Q624](#q624), [Q647](#q647)
- 이슈와 PR: [#226](https://github.com/hhko/Proofmark/issues/226), [#281](https://github.com/hhko/Proofmark/issues/281)

[색인으로](README.md)

<a name="q556"></a>
## Q556. stub 결과의 형식

`지금 유효` · 2026-12-26 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** stub 실행의 결과를 엔진이 CLI에 어떻게 넘길까?

**결정:** 프로세스마다 파일 하나에 결과를 한 줄씩 이어 쓴다. 파일이 줄 중간에서 끝났으면 앞의 온전한 줄도 세지 않고, 읽지 못하는 줄이 있으면 그 파일을 믿지 않으며, 까닭을 알린다. 보통 실행의 결과 파일은 그대로 둔다. 엔진과 CLI의 판이 달라 형식이 다르면 알리고 stub을 돌리지 않는다.

**이유:** 쓰다가 죽으면 잘린 줄이 어느 property의 것인지 모른다. 빠진 결과를 거부로 잘못 세지 않으려면 통째로 버리는 쪽이 안전하다.

**배경:** property와 stub마다 파일을 하나씩 만들자 property가 많은 앱에서 파일을 만들고 여는 시간이 컸다.

**검토한 안**

- **택함:** 프로세스마다 파일 하나, 의심스러우면 통째로 버린다
- **버림:** property와 stub마다 파일 하나
  - 이유: 파일을 만들고 여는 시간이 크다
- **버림:** 잘린 줄만 버린다
  - 이유: 그 줄의 property를 몰라 결과가 없는 까닭을 알릴 수 없다

**관계**

- 이 결정을 참고한 것: [Q579](cli.md#q579), [Q602](#q602)
- 이슈와 PR: [#226](https://github.com/hhko/Proofmark/issues/226), [#239](https://github.com/hhko/Proofmark/issues/239)

[색인으로](README.md)

<a name="q562"></a>
## Q562. 그대로 두어도 되는 한계

`지금 유효` · 2026-12-27 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 찾은 한계 가운데 무엇을 고치지 않고 두어도 될까?

**결정:** 틀린 증명이 나오지 않고, 사용자의 테스트가 이미 하는 것 말고는 바깥을 바꾸지 않으며, 잃는 증명은 까닭을 알리는 것만 둔다. 하나라도 어기면 이슈로 만든다.

**이유:** 틀린 "증명됨"은 사용자가 알아챌 수 없지만, 잃은 증명은 까닭을 보고 고칠 수 있다.

**배경:** 한계를 조사 없이 적어 두는 일이 되풀이되어 위험 장부를 두었다. 장부에 받아들였다고 적은 것이 스무 줄 가까운데 기준이 적혀 있지 않았다.

**검토한 안**

- **택함:** 세 가지를 모두 지키는 것만 둔다
- **버림:** 드문 것은 둔다
  - 이유: 드물다는 짐작이 틀렸을 때 사용자가 먼저 안다

**관계**

- 참고한 결정: [Q538](#q538)
- 이슈와 PR: [#236](https://github.com/hhko/Proofmark/issues/236), [#275](https://github.com/hhko/Proofmark/issues/275)

[색인으로](README.md)

<a name="q564"></a>
## Q564. 가리지 못하는 앱은 원래 파일을 잠근다

`지금 유효` · 2026-12-25 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 우리가 고쳐 쓰지 못하는 코드로 파일을 읽는 앱에서는 어떻게 할까?

**결정:** Windows 데스크톱 앱과 `XmlUrlResolver`를 쓰는 앱에서는 stub이 도는 동안 원래 파일을 잠그고, README에 적는다. 잠그지 않는 방법은 #270에서 찾는다.

**이유:** 작은 앱에서 다른 프로그램이 그 파일을 약 5초 읽지 못한다. 틀린 증명보다는 잠깐의 불편이 낫다.

**배경:** stub 실행은 파일을 읽는 자리를 사본으로 돌려놓는데, 그런 코드는 .NET의 다른 부분에 있어 돌려놓지 못한다. 잠금을 빼자 틀린 증명됨이 다시 나왔다.

**검토한 안**

- **택함:** 그런 앱만 잠근다
- **버림:** 잠그지 않는다
  - 이유: 틀린 증명됨이 다시 나온다
- **버림:** 그런 앱은 증명하지 않는다
  - 이유: 맞는 property까지 잃는다

**관계**

- 참고한 결정: [Q539](#q539)
- 이슈와 PR: [#270](https://github.com/hhko/Proofmark/issues/270), [#236](https://github.com/hhko/Proofmark/issues/236)

[색인으로](README.md)

<a name="q565"></a>
## Q565. 서버 DB는 PostgreSQL부터

`지금 유효` · 2026-12-24 · 0.1.0 · 메인테이너가 정함(시험할 DB는 메인테이너가 고르고, 지원 범위는 에이전트가 정함)

**질문:** DB를 쓰는 테스트를 어떤 DB로 시험하고 지원할까?

**결정:** SQLite와 PostgreSQL을 실제로 돌려 시험하고 0.1.0에서 지원한다. PostgreSQL은 컨테이너로 돌린다. SQL Server를 비롯한 다른 서버는 막고 까닭을 알리며, 테스트가 스스로 띄운 서버를 쓰는 방법을 #267에서 찾는다.

**배경:** 허락한 DB의 시제품을 가짜 연결로만 시험해, 실제 DB에서는 여전히 막힐 수 있었다. 메인테이너가 SQLite를 직접 시험하고, SQL Server보다 PostgreSQL을 컨테이너로 시험하자고 했다.

**검토한 안**

- **택함:** SQLite와 PostgreSQL
- **버림:** SQLite와 SQL Server
  - 이유: 메인테이너가 PostgreSQL을 골랐다

**관계**

- 참고한 결정: [Q538](#q538), [Q539](#q539)
- 이슈와 PR: [#236](https://github.com/hhko/Proofmark/issues/236), [#267](https://github.com/hhko/Proofmark/issues/267)

[색인으로](README.md)

<a name="q567"></a>
## Q567. 남긴 파일 때문에 틀리는 증명도 0.1.0에서

`지금 유효` · 2026-12-24 · 0.1.0 · 메인테이너가 정함

**질문:** 테스트가 남긴 파일 때문에 틀리게 나오는 증명됨을 언제 풀까?

**결정:** 0.1.0에서 푼다. 0.6.0으로 미루지 않는다.

**이유:** 새 "증명됨"이 스스로 만드는 틀린 판정이다. 남기고 출시하면 약속 3이 서지 않는다.

**배경:** 프로세스를 새로 띄워도 디스크에 쓴 파일은 다음 실행까지 남아 약한 property가 증명됨을 받을 수 있었다. 에이전트가 알리지 않고 0.6.0으로 미룬 것을 메인테이너가 짚었다.

**관계**

- 참고한 결정: [Q553](#q553)
- 이슈와 PR: [#237](https://github.com/hhko/Proofmark/issues/237), [#226](https://github.com/hhko/Proofmark/issues/226)

[색인으로](README.md)

<a name="q568"></a>
## Q568. 무엇을 제품으로 보는가

`지금 유효` · 2026-12-24 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** stub으로 바꿀 프로젝트를 어떻게 고를까?

**결정:** 테스트 프로젝트가 참조하고 테스트 프레임워크를 참조하지 않는 프로젝트를 제품으로 본다. 패키지와 테스트 코드는 바꾸지 않는다.

**이유:** 사용자가 적지 않아도 되고 빌드 기록에서 읽을 수 있다. 테스트 프레임워크를 참조하지 않는 도우미 프로젝트는 제품으로 잘못 보므로, 사용자가 표시하는 방법은 #280에서 더한다.

**배경:** stub은 제품의 메서드만 비워야 한다. 테스트의 도우미까지 비우면 맞는 property가 도우미 때문에 실패한다.

**검토한 안**

- **택함:** 참조하는 프로젝트에서 스스로 고른다
- **버림:** 사용자가 제품을 적게 한다
  - 이유: 적지 않은 제품은 바뀌지 않아 말없이 증명되지 않는다
- **버림:** 이름으로 고른다
  - 이유: 이름은 약속이 아니다

**관계**

- 참고한 결정: [Q537](#q537)
- 이 결정을 참고한 것: [Q691](#q691)
- 이슈와 PR: [#226](https://github.com/hhko/Proofmark/issues/226), [#280](https://github.com/hhko/Proofmark/issues/280)

[색인으로](README.md)

<a name="q569"></a>
## Q569. 출력 폴더 밖에서 불러온 어셈블리

`지금 유효` · 2026-12-25 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 테스트가 플러그인처럼 출력 폴더 밖에서 불러온 어셈블리는 stub 실행에서 어떻게 할까?

**결정:** 구현 실행이 경로로 불러온 것만 감싼 사본으로 두고, 그 옆에 놓인 제품도 stub으로 바꾼다. 메모리의 바이트로 불러오는 것은 막고, 경로로 부르라고 알린다.

**이유:** 구현 실행이 정말 불러온 것은 사용자가 이미 돌린 코드다. 바이트는 어디서 왔는지 알 수 없어 감쌀 수 없다.

**배경:** 밖에서 불러오는 것을 모두 막자 맞는 property가 증명을 잃었다. 막지 않으면 감싸지 않은 코드가 사용자의 파일과 DB에 닿는다.

**검토한 안**

- **택함:** 불러온 것만 감싼 사본으로 둔다
- **버림:** 모두 막는다
  - 이유: 플러그인을 쓰는 맞는 property가 증명을 잃는다
- **버림:** 막지 않는다
  - 이유: 감싸지 않은 코드가 바깥을 바꿀 수 있다

**관계**

- 참고한 결정: [Q538](#q538)
- 이 결정을 참고한 것: [Q580](#q580)
- 이슈와 PR: [#236](https://github.com/hhko/Proofmark/issues/236)

[색인으로](README.md)

<a name="q576"></a>
## Q576. 준비가 틀려서 난 실패

`지금 유효` · 2026-12-28 · 0.1.0 · 위임받아 에이전트가 정함(구현 전. 모든 앱의 시간표를 보인 뒤 Q577과 함께 확정한다)

**질문:** 틀린 코드가 준비 단계를 망가뜨려 난 실패를 거부로 셀까?

**결정:** 세지 않는다. 준비는 원래 코드로 하고, 테스트가 도는 동안 부른 제품 코드만 틀리게 해도 실패해야 거부로 센다. 도는 동안 제품을 부르지 않고 준비가 받아 둔 답만 보는 property는 준비까지 틀리게 한 상태와 견준다.

**이유:** 완료 조건을 느슨하게 하면 등록이 빠진 것만 알아채는 테스트가 증명됨을 받는다. 조건을 지키고 판정의 규칙을 고친다.

**배경:** 웹 주소가 200을 답하는지만 보는 property가 증명됐다. 틀린 코드가 주소를 등록하지 않아 난 실패였고, 답이 틀린 것은 알아채지 못한다. #279의 완료 조건은 이런 property가 증명되지 않는다고 적고 있다.

**검토한 안**

- **택함:** 조건을 지키고 규칙을 고친다
- **버림:** 세고 리포트에 밝힌다
  - 이유: 약한 테스트가 증명됨을 받는다

**관계**

- 이 결정이 일부를 바꾼 것: [Q545](#q545)
- 참고한 결정: [Q549](#q549)
- 이 결정을 참고한 것: [Q594](#q594)
- 이슈와 PR: [#275](https://github.com/hhko/Proofmark/issues/275), [#279](https://github.com/hhko/Proofmark/issues/279)

[색인으로](README.md)

<a name="q577"></a>
## Q577. 원래, 틀림, 원래의 차례로 견준다

`일부 바뀜` · 2026-12-28 · 0.1.0 · 위임받아 에이전트가 정함(구현 전. 모든 앱의 시간표와 외부 서버의 요청 횟수를 보인 뒤 확정한다(Q554))

> **일부를 바꾼 결정:** [Q601](#q601) 첫 실행에서 거부한 것은 바로 견준다

**질문:** 앞 테스트가 남긴 흔적이나 부른 횟수 때문에 난 실패를 어떻게 거를까?

**결정:** 한 property를 이어서 원래 코드, 틀린 코드, 원래 코드의 차례로 돌려, 틀린 때만 실패해야 거부로 센다. 그렇게 가르지 못하면 앱의 상태를 새로 만들어 그 property 혼자 돌린다. 되풀이하는 수와 차례는 미리 정해 두고 무작위로 바꾸지 않는다.

**이유:** 바로 앞과 바로 뒤에 원래 코드로 통과했으면, 그 사이의 실패는 남은 흔적이나 횟수로 설명되지 않는다. 틀린 답을 먼저 보고 기억하는 모양은 틀린 코드의 되풀이를 앞에 두어 전처럼 막는다.

**배경:** 앞 테스트가 되돌리지 못한 정적 필드나 파일만 보는 property와, 몇 번째 호출부터 늘 실패하는 property가 증명됐다. 틀린 코드를 먼저 돌리고 한 번만 끄는 방법([Q543](#q543))은 이 둘을 가르지 못한다.

**검토한 안**

- **택함:** 번갈아 돌리고, 남으면 혼자 돌린다
- **버림:** 모든 property를 처음부터 혼자 돌린다
  - 이유: 상태를 property의 수만큼 다시 만들어 느리다
- **버림:** 되풀이하는 수를 늘린다
  - 이유: 흔적은 되풀이해도 그대로 남는다

**관계**

- 이 결정이 일부를 바꾼 것: [Q543](#q543)
- 참고한 결정: [Q546](#q546)
- 이 결정을 참고한 것: [Q578](#q578), [Q582](#q582), [Q585](#q585), [Q586](#q586), [Q587](cli.md#q587), [Q588](github.md#q588), [Q589](cli.md#q589), [Q590](cli.md#q590), [Q596](#q596), [Q597](#q597), [Q635](#q635)
- 이슈와 PR: [#268](https://github.com/hhko/Proofmark/issues/268), [#275](https://github.com/hhko/Proofmark/issues/275)

[색인으로](README.md)

<a name="q578"></a>
## Q578. 여러 번 불리는 property

`지금 유효` · 2026-12-28 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 재시도, 반복, 인자가 있는 테스트 클래스처럼 한 property가 여러 번 불리면 어떻게 견줄까?

**결정:** 불린 때마다 따로 견준다. 모든 때에 원래 코드에서 통과하고, 한 번이라도 틀린 코드에서 늘 실패한 때가 있어야 거부로 센다. 구현 실행보다 적게 불린 stub 실행의 결과는 세지 않는다.

**배경:** 시제품은 여러 번 불리는 property를 견주지 못해 맞는 것이 증명을 잃었다. 인자가 다른 인스턴스의 결과가 섞여 약한 것이 증명될 수도 있었다.

**검토한 안**

- **택함:** 불린 때마다 따로 견준다
- **버림:** 마지막 결과만 본다
  - 이유: 한 인자에서만 늘 실패하는 약한 property가 증명된다

**관계**

- 참고한 결정: [Q577](#q577)
- 이슈와 PR: [#268](https://github.com/hhko/Proofmark/issues/268), [#275](https://github.com/hhko/Proofmark/issues/275)

[색인으로](README.md)

<a name="q580"></a>
## Q580. property마다 볼 수 있는 것을 미리 읽는다

`지금 유효` · 2026-12-28 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** property가 시간이나 난수나 남의 상태를 볼 수 있는지를 어떻게 알까?

**결정:** CLI가 테스트 어셈블리의 코드를 읽어, property마다 바로 부르는 제품 메서드와 볼 수 있는 것(시간, 달라지는 값, 함께 쓰는 상태)을 계획 파일에 적어 stub 호스트에 준다. 파일이나 프로세스의 시각을 읽거나 네이티브 코드를 쓰면 시간을 볼 수 있는 것으로 본다. 알아보지 못한 property는 모두 볼 수 있다고 여긴다.

**이유:** 볼 수 없는 것이 확인된 property만 빠른 길로 견준다. 모르면 조심스럽게 다루어, 틀리더라도 느려질 뿐 증명은 틀리지 않는다.

**배경:** 특성에 ID를 직접 적은 property와 경로로 불러온 플러그인의 property를 시제품이 알아보지 못해, 걸린 시간만 보는 약한 property가 증명됐다.

**관계**

- 참고한 결정: [Q544](#q544), [Q569](#q569)
- 이슈와 PR: [#268](https://github.com/hhko/Proofmark/issues/268), [#275](https://github.com/hhko/Proofmark/issues/275)

[색인으로](README.md)

<a name="q581"></a>
## Q581. 차례를 지킬 수 없는 호스트는 띄우지 않는다

`지금 유효` · 2026-12-28 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 함께 띄운 stub 호스트가 제때 준비되지 않거나 사본을 열지 못하면 어떻게 할까?

**결정:** 차례를 지킬 수 없는 호스트는 띄우지 않고 까닭을 알린다. 호스트마다 제 사본과 임시 폴더와 결과 폴더를 쓰고, 남겨 둔 사본을 열 수 없으면 새 사본으로 돈다. 감시가 보지 못하는 방식으로 파일을 읽을 수 있는 앱은 사용자의 테스트가 끝난 뒤 혼자 돌고, 그동안 원본을 잠근다.

**이유:** 차례 없이 돌면 사용자의 테스트와 부딪히거나 구현이 남긴 것을 읽어 틀린 판정이 날 수 있다.

**배경:** 시제품은 1분 안에 준비되지 않은 호스트를 차례 없이 시작했고, 둘째 사본을 열지 못하면 그 stub을 말없이 뺐다.

**관계**

- 이 결정이 일부를 바꾼 것: [Q547](#q547)
- 이슈와 PR: [#275](https://github.com/hhko/Proofmark/issues/275)

[색인으로](README.md)

<a name="q582"></a>
## Q582. 약한 property의 시험 기준

`지금 유효` · 2026-12-28 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 새 판정이 약한 property를 거른다는 것을 어떤 기준으로 시험할까?

**결정:** 늘 같은 결과가 나는 약한 property는 두 stub 모두에서 거부로 세지 않아야 한다. 걸린 시간만 보는 모양은 까닭이 `only-time`이어야 한다. 전에 받아들여 저장한 파일과 답을 견주는 property는 맞는 것으로 본다. 모양은 구현을 모르는 에이전트가 고른다.

**배경:** 시제품을 만든 쪽이 고른 약한 모양에는, 다른 에이전트가 찾은 두 모양(앞 테스트의 흔적, 몇 번째부터의 실패)이 없었다.

**관계**

- 참고한 결정: [Q577](#q577), [Q579](cli.md#q579)
- 이슈와 PR: [#268](https://github.com/hhko/Proofmark/issues/268), [#275](https://github.com/hhko/Proofmark/issues/275)

[색인으로](README.md)

<a name="q584"></a>
## Q584. 손으로 쓴 stub을 돌리는 시험 틀

`지금 유효` · 2026-12-28 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 시험 프로세스 안에서 손으로 쓴 stub을 돌리는 시험을 새 방식에 어떻게 맞출까?

**결정:** 계획 파일이 없는 stub 실행은 전처럼 첫 실패에서 멈추고 같은 사례를 한 번 더 돌린다. 그 결과는 견주지 않은 것으로 적고, 시험 틀이 믿겠다고 표시한 때만 거부로 센다.

**이유:** 모두 옮기면 기록의 모양과 봉인처럼 그 시험이 보던 것까지 함께 바뀐다. 표시가 없으면 세지 않으므로 제품의 판정은 느슨해지지 않는다.

**배경:** 시험 약 85개가 이 방식에 기댄다. 새 방식은 제품에 스위치를 넣은 사본이 있어야 돌아, 시험 프로세스 안에서는 쓸 수 없다.

**관계**

- 참고한 결정: [Q579](cli.md#q579)
- 이슈와 PR: [#275](https://github.com/hhko/Proofmark/issues/275)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q585"></a>
## Q585. 느리고 매번 달라지는 property의 되풀이

`일부 바뀜` · 2026-12-28 · 0.1.0 · 위임받아 에이전트가 정함(수는 가설이다. 모든 앱의 시간표를 보인 뒤 Q577과 함께 확정한다)

> **일부를 바꾼 결정:** [Q683](#q683) 우연한 증명은 값이 언제 정해지는지로 갈라 막는다

**질문:** 난수나 시각처럼 매번 달라지는 값에 기대는 느린 property는 적어도 몇 번 되풀이해 견줄까?

**결정:** 적어도 7번이다. 달라지는 값을 보지 않는 느린 property는 3번 그대로다.

**이유:** 느린 property는 되풀이를 줄여 시간을 아끼는데, 결과가 우연에 달린 것까지 줄이면 틀린 증명됨이 는다. 그만큼 느려지는 것은 시간 표에서 보인다.

**배경:** 3번이면 가끔만 실패하는 약한 property가 stub 하나에서 우연히 증명될 확률이 많아야 6%다. 7번이면 많아야 0.4%다. 계산한 값이고, 약한 property는 stub 둘을 모두 지나야 한다.

**검토한 안**

- **택함:** 적어도 7번 되풀이한다
- **버림:** 3번으로 둔다
  - 이유: 우연히 증명될 확률이 stub 하나에서 6%까지 남는다
- **버림:** 20번으로 올린다
  - 이유: 한 번에 1초 걸리는 property 하나에 40초 넘게 더 든다

**관계**

- 참고한 결정: [Q577](#q577)
- 이슈와 PR: [#268](https://github.com/hhko/Proofmark/issues/268)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q586"></a>
## Q586. 다른 테스트가 도중에 멈춘 때의 실패

`지금 유효` · 2026-12-28 · 0.1.0 · 위임받아 에이전트가 정함(구현 전. Q577과 함께 확정한다)

**질문:** 다른 테스트나 준비 코드가 틀린 코드에서만 예외로 멈춘 때, 그 사이에 난 property의 실패를 거부로 셀까?

**결정:** 세지 않는다. 견주지 못한 것(`not-compared`)으로 적는다.

**이유:** 맞는 property가 증명을 잃을 수 있지만 틀린 증명보다 낫다. stub 실행에서 property가 아닌 테스트를 돌리지 않게 되면(#276) 이 규칙이 걸릴 일도 없어진다.

**배경:** 프로그램 전체를 틀린 코드로 돌려 견줄 때는 다른 테스트도 함께 돈다. 그 테스트가 도중에 멈추면 치우지 못한 것이 남고, 그 때문에 실패한 약한 property가 증명될 수 있다.

**검토한 안**

- **택함:** 세지 않는다
- **버림:** 센다
  - 이유: 치우지 못한 것 때문에 실패한 약한 property가 증명된다

**관계**

- 참고한 결정: [Q577](#q577), [Q579](cli.md#q579)
- 이 결정을 참고한 것: [Q590](cli.md#q590), [Q656](#q656)
- 이슈와 PR: [#268](https://github.com/hhko/Proofmark/issues/268), [#276](https://github.com/hhko/Proofmark/issues/276), [#303](https://github.com/hhko/Proofmark/issues/303)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q593"></a>
## Q593. 엔진이 다시 돌린 준비 코드가 막혔을 때

`지금 유효` · 2026-12-28 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 엔진이 앱의 준비 코드를 스스로 다시 돌리다가 바깥에 닿는 일이 막히면, 누구의 것으로 볼까?

**결정:** 아무 property의 것도 아닌 것으로 적는다. 그때 돌던 property의 증명은 그대로다.

**이유:** 그 접속은 property가 시킨 일이 아니라 엔진이 되풀이한 일이다. 준비가 정말 접속해야 하는 property는 원래 코드에서도 실패하므로 틀리게 증명되지 않는다.

**배경:** 틀린 코드를 바꾸면 패키지가 담아 둔 답을 비우고 모듈 초기화를 다시 부른다. 거기서 서버에 접속하려다 막힌 일이 그때 차례이던 property의 탓이 되어, 맞는 property가 증명을 잃었다.

**검토한 안**

- **택함:** 아무 property의 것도 아니다
- **버림:** 그때 돌던 property의 것이다
  - 이유: 맞는 property가 증명을 잃는다
- **버림:** 준비 코드를 다시 부르지 않는다
  - 이유: 앞의 틀린 코드가 남긴 답이 섞인다

**관계**

- 참고한 결정: [Q546](#q546)
- 이 결정을 참고한 것: [Q607](#q607), [Q608](#q608)
- 이슈와 PR: [#236](https://github.com/hhko/Proofmark/issues/236), [#303](https://github.com/hhko/Proofmark/issues/303)

[색인으로](README.md)

<a name="q594"></a>
## Q594. 이름 찾기와 새 프로세스 API를 막는 기준

`지금 유효` · 2026-12-28 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** stub 실행에서 다른 컴퓨터의 이름을 묻는 일과 .NET 11에 새로 생긴 프로세스 API를 어디까지 막을까?

**결정:** 보내기 전에 막는다. 이 컴퓨터의 이름과 주소, 허락한 서버의 이름만 물을 수 있고, DNS 레코드를 묻는 일은 늘 허락이 필요하다. `Process`와 `SafeProcessHandle`의 새 메서드는 띄우기와 끄기로 나눠 막고, 모르는 정적 메서드도 막는다.

**이유:** 틀린 값으로 만든 이름을 물으면 그 값이 바깥의 DNS 서버에 간다. .NET 10과 11의 공개 API 차이를 모두 읽어 바깥에 닿는 것을 목록에 더했다. 이벤트로 나중에 끊는 장치는 이 컴퓨터의 주소를 묻는 앱까지 죽여서 쓰지 않는다.

**배경:** 막는 목록이 .NET 10의 API로 만들어져 있어, 시험 앱의 stub 실행이 진짜로 프로그램을 띄웠다. 이름을 묻는 일은 접속이 아니어서 아예 막지 않았다.

**검토한 안**

- **택함:** 보내기 전에 막고, 이 컴퓨터와 허락한 이름만 남긴다
- **버림:** 이름 찾기는 막지 않는다
  - 이유: 틀린 값이 바깥에 나간다
- **버림:** 프레임워크의 이벤트를 듣고 끊는다
  - 이유: 이 컴퓨터의 주소를 묻는 맞는 앱도 죽는다

**관계**

- 참고한 결정: [Q576](#q576)
- 이슈와 PR: [#236](https://github.com/hhko/Proofmark/issues/236)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q596"></a>
## Q596. 틀린 프로그램을 버릴 때의 정리

`지금 유효` · 2026-12-28 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 제품의 닫는 메서드까지 틀리게 만든 프로그램을 버리고 다음 것을 돌릴 때, 앞의 것이 쥔 파일과 포트는 누가 놓을까?

**결정:** 닫는 메서드(`Dispose`, `Close`, `Stop`, `Shutdown`과 그 Async, 종료자)는 사례 밖에서 늘 원래 코드로 돌린다. 사례 안에서는 다른 것을 모두 해 본 마지막 단계에서만 틀리게 만든다. 프로그램을 버릴 때는 프로세스 끝에 맡긴 정리도 원래 코드로 부른다. 그래도 원래 코드로 다시 돌지 못한 property는 메모리를 한 번 치우고 다시 본다.

**이유:** 사례 밖의 정리는 property가 답을 보는 자리가 아니라서, 온전히 두어도 약한 property가 증명되지 않는다. 닫는 일 자체를 보는 property는 사례 안에서 그것을 부르므로 마지막 단계에서 증명된다.

**배경:** 틀린 프로그램 여럿을 한 프로세스에서 차례로 돌린다. 테스트가 끝날 때 파일을 닫는 앱에서는 닫는 메서드까지 비어 있어 다음 프로그램이 그 파일을 열지 못했고, 맞는 property가 증명을 잃었다.

**검토한 안**

- **택함:** 사례 밖의 닫는 메서드와 끝의 정리만 원래 코드로 돌린다
- **버림:** 정리 코드가 부르는 것을 모두 원래 코드로 돌린다
  - 이유: 정리 코드가 저장한 맞는 값과 견주는 약한 property가 증명된다
- **버림:** 프로그램마다 새 프로세스를 띄운다
  - 이유: 앱을 띄우는 시간이 단계의 수만큼 든다

**관계**

- 참고한 결정: [Q546](#q546), [Q577](#q577)
- 이슈와 PR: [#273](https://github.com/hhko/Proofmark/issues/273), [#277](https://github.com/hhko/Proofmark/issues/277)

[색인으로](README.md)

<a name="q597"></a>
## Q597. 판정하는 동안 테스트 도구가 프로세스를 끝내려 할 때

`지금 유효` · 2026-12-28 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 판정이 끝나기 전에 테스트 도구가 프로세스를 끝내려 하면 어떻게 할까?

**결정:** 부른 쪽만 예외로 돌려보내고 판정을 마저 한다. 어느 property의 실패로도 세지 않는다. 판정이 끝나면 엔진이 프로세스를 끝낸다. 앱이 스스로 끝내려 할 때도 끝내기 전에 판정부터 한다.

**이유:** 판정은 테스트 도구의 눈에 "아직 살아 있는 스레드"로 보인다. 끝내려는 것은 도구가 끝나지 않는 앱을 막으려는 것이고, 그 일은 CLI가 이미 한다(진행이 없으면 끊는다).

**배경:** xUnit의 실행기는 테스트가 끝나고 11초 뒤에도 프로세스가 살아 있으면 강제로 끝낸다. 판정이 그보다 오래 걸리는 xUnit 앱은 나머지 증명을 모두 잃었다. NUnit과 TUnit은 취소할 때만 그런다.

**검토한 안**

- **택함:** 부른 쪽을 돌려보내고 판정을 마친다
- **버림:** xUnit의 설정으로 기다리는 시간을 늘린다
  - 이유: 도구마다 설정을 알아야 하고, 사용자의 설정 파일을 바꾼 것과 같아진다
- **버림:** 부른 스레드를 판정이 끝날 때까지 붙잡는다
  - 이유: 앱을 다시 돌 때마다 하나씩 생겨 스레드가 수백 개 묶인다

**관계**

- 참고한 결정: [Q577](#q577), [Q587](cli.md#q587)
- 이슈와 PR: [#273](https://github.com/hhko/Proofmark/issues/273), [#275](https://github.com/hhko/Proofmark/issues/275)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q599"></a>
## Q599. 두 번 해도 같은 property의 증명

`지금 유효` · 2026-12-28 · 0.1.0 · 위임받아 에이전트가 정함(메인테이너가 0.1.0에 넣을지 한계로 적을지 의견을 물었고, 권고를 말한 뒤 위임받은 대로 정했다.)

**질문:** "두 번 정렬해도 같다"나 "빠른 계산과 느린 계산이 같다"처럼 맞는 property가 어떤 틀린 코드도 거부하지 못한다. 한계로 적고 출시할까?

**결정:** 0.1.0에서 증명되게 한다. 다른 틀린 코드를 모두 통과한 property에만 두 가지를 더 돌린다: 원래 답을 조금 바꾼 코드와, 직접 부르는 메서드를 하나씩만 비운 코드. 요구사항이 기본 stub 둘을 모두 거부해야 하는 조건은 그대로라서, 이런 property 하나만으로 요구사항이 증명되지는 않는다.

**이유:** 떨어지는 까닭이 property가 아니라 우리가 만든 틀린 코드에 있다. 뺀 까닭은 그 뒤에 만든 차단 장치로 사라졌다. 출시한 뒤에 고치면 같은 코드의 판정이 버전 사이에서 바뀐다.

**배경:** 기본 stub과 넓힌 stub(1, 받은 값 그대로)은 모두 두 번 해도 결과가 같은 코드라, 테스트를 어떻게 써도 거부할 수 없다. 12월 24일의 표에서는 원래 답을 조금 바꾼 코드가 이런 property 둘을 모두 거부했고 새로 통과한 헛된 property는 없었다. 그때는 원래 제품 코드가 틀린 값으로 돌아 바깥을 망칠 수 있어 뺐다.

**검토한 안**

- **택함:** 0.1.0에서 틀린 코드를 더 만든다
- **버림:** README에 한계와 피하는 방법만 적는다
  - 이유: 맞는 테스트를 쓴 사용자가 첫 실행에서 통과하지 못한다
- **버림:** 같은 메서드를 부를 때마다 다른 답을 준다
  - 이유: 같은 호출을 자신과 견주는 헛된 property도 증명된다

**관계**

- 참고한 결정: [Q537](#q537), [Q545](#q545)
- 이 결정을 참고한 것: [Q627](#q627), [Q647](#q647), [Q684](#q684)
- 이슈와 PR: [#282](https://github.com/hhko/Proofmark/issues/282), [#226](https://github.com/hhko/Proofmark/issues/226)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q600"></a>
## Q600. 끝나지 않는 사례를 끊는 세 길

`지금 유효` · 2026-12-28 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 틀린 코드에서 끝나지 않는 사례를 어떻게 끊을까? 런타임의 강제 종료만으로는 Linux에서 막혀 기다리는 사례를 끊지 못하고, 앞의 비동기 테스트가 예외로 끝난 뒤에는 Windows에서도 끊지 못한다.

**결정:** 한도를 넘으면 그 property가 제품을 부르는 다음 자리에서 예외로 끝낸다. 0.1초 뒤에도 돌면 막혀 기다리는 스레드를 깨우고, 0.1초를 더 기다려도 돌면 런타임의 강제 종료를 쓴다. 비동기 본문이 예외로 끝나면 새 스택에서 이어 간다. 그래도 끊지 못하면 호스트를 끝내고, 그 property만 까닭을 `endless`로 적는다.

**이유:** 끝나지 않는 반복은 대개 제품의 답이 바뀌기를 기다리므로 제품을 부른다. 앞의 두 길은 보통의 예외라 어느 운영체제에서나 같다. 강제 종료는 나머지에만 쓴다. 기다리는 시간은 가설이다.

**배경:** CI가 Linux와 macOS에서 돌고서야 드러났다. 이 컴퓨터에서 재 보니 .NET의 강제 종료는 Linux에서 막혀 기다리는 스레드에 듣지 않고, 아무것도 부르지 않는 반복을 끊다가 런타임이 죽기도 한다. 예외를 잡은 자리(catch) 안에서는 Windows에서도 듣지 않는데, 비동기 테스트가 예외로 끝나면 테스트 프레임워크가 바로 그 자리 안에서 다음 테스트를 돌린다.

**검토한 안**

- **택함:** 세 길을 차례로 쓴다
- **버림:** 런타임의 강제 종료만 쓴다
  - 이유: Linux에서 막혀 기다리는 사례를 끊지 못하고 호스트가 죽는다
- **버림:** 호스트를 끝내고 그것만 빼고 다시 띄운다
  - 이유: 끝나지 않는 property마다 앱을 처음부터 다시 돌려야 한다

**관계**

- 이 결정이 일부를 바꾼 것: [Q548](#q548)
- 이 결정을 참고한 것: [Q633](#q633)
- 이슈와 PR: [#246](https://github.com/hhko/Proofmark/issues/246), [#273](https://github.com/hhko/Proofmark/issues/273)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q601"></a>
## Q601. 첫 실행에서 거부한 것은 바로 견준다

`지금 유효` · 2026-12-28 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 원래 코드와 견주는 일을 언제, 어떤 상태에서 할까? 모든 틀린 코드를 시험한 뒤에 한꺼번에 견주면, 이웃 하나가 뒤의 틀린 코드까지 갔을 때 나머지도 모두 새로 만든 상태에서 견주게 된다.

**결정:** 앱의 첫 실행에서 거부한 property는 앱이 떠난 상태에서 바로 견주고, 갈리면 그 자리에서 결과를 적는다. 갈리지 않은 것은 뒤의 것들과 함께 새 상태에서 한 번 더 견주고, 그래도 안 되면 하나씩 혼자 돌린다.

**이유:** 맞는 property의 판정이 이웃에 달리지 않는다. 바로 적으므로 뒤에 호스트가 죽어도 남는다. 앱을 한 번 더 도는 비용은 두 종류의 property가 함께 있는 앱에만 든다.

**배경:** 정적 필드의 신호로 서로를 기다리는 맞는 테스트 둘은, 하나씩 돌리는 새 상태에서는 원래 코드로도 끝나지 않는다. 앱이 떠난 상태에는 앞의 신호가 남아 있어 끝난다. 판정 순서를 바꾼 뒤로 이웃에 따라 이 둘이 증명을 잃었고 CI가 찾았다.

**검토한 안**

- **택함:** 첫 실행의 것부터 바로 견준다
- **버림:** 모두 시험한 뒤 한꺼번에 견준다
  - 이유: 이웃 때문에 맞는 property가 증명을 잃는다
- **버림:** 막힌 동안 차례를 넘겨 둘을 함께 돌린다
  - 이유: 견주는 사례에 이웃의 일이 섞인다. 새 상태에서도 서로 기다려야 하는 모양을 풀 때 다시 본다

**관계**

- 이 결정이 일부를 바꾼 것: [Q577](#q577)
- 참고한 결정: [Q546](#q546)
- 이 결정을 참고한 것: [Q602](#q602)
- 이슈와 PR: [#275](https://github.com/hhko/Proofmark/issues/275), [#303](https://github.com/hhko/Proofmark/issues/303)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q602"></a>
## Q602. 죽은 호스트가 적은 거부

`지금 유효` · 2026-12-28 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** stub 호스트가 도중에 죽으면 그때까지 적은 결과를 쓸까?

**결정:** 원래 코드와 견주기를 마치고 적은 거부는 세고, 그 property는 다시 돌리지 않는다. 나머지는 다시 띄운 호스트에서 처음부터 돌린다. 죽을 때 엔진이 끊던 property가 있으면 그것만 빼고 `endless`로 적는다.

**이유:** 거부는 원래, 틀림, 원래의 차례를 모두 마쳐야 적히므로 그 뒤에 호스트가 어떻게 끝났는지와 상관없다. 도는 동안 실행 파일이 바뀐 호스트의 결과는 지금처럼 모두 버린다.

**배경:** 전에는 죽은 호스트의 결과를 모두 버리고, 그때 돌던 것이 여럿이면 누가 죽였는지 가리려고 하나씩 다시 돌렸다. 끝나지 않는 property 하나가 앱 전체를 여러 번 더 돌렸다.

**검토한 안**

- **택함:** 견주기를 마친 거부만 센다
- **버림:** 모두 버린다
  - 이유: 이미 가린 것을 다시 돌린다
- **버림:** 통과까지 모두 센다
  - 이유: 틀린 코드를 다 시험하기 전의 통과는 아무것도 뜻하지 않는다

**관계**

- 이 결정이 일부를 바꾼 것: [Q548](#q548)
- 참고한 결정: [Q556](#q556), [Q601](#q601)
- 이 결정을 참고한 것: [Q653](#q653)
- 이슈와 PR: [#273](https://github.com/hhko/Proofmark/issues/273), [#246](https://github.com/hhko/Proofmark/issues/246)

[색인으로](README.md)

<a name="q603"></a>
## Q603. 환경 변수와 현재 폴더도 되돌린다

`지금 유효` · 2026-12-28 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 틀린 코드를 바꿀 때 앱의 상태를 어디까지 처음처럼 만들까?

**결정:** 환경 변수와 현재 폴더도 되돌린다. 앱이 시작하기 전이 아니라 첫 property가 시작할 때의 값으로 되돌린다. 임시 폴더를 가리키는 변수는 엔진이 새 폴더로 바꾼다.

**이유:** 앱의 시작점이나 어셈블리의 준비가 정한 값은, 그것을 다시 돌리지 않고 바로 부르는 property에도 있어야 한다.

**배경:** 첫 답을 환경 변수에 담아 두는 테스트에는 앞의 틀린 코드가 준 답이 남아, 뒤의 틀린 코드에서 다른 결과가 나왔다. 정적 필드와 앱 설정은 되돌리면서 환경 변수는 빠뜨렸다.

**검토한 안**

- **택함:** 첫 property가 시작할 때로 되돌린다
- **버림:** 앱이 시작하기 전으로 되돌린다
  - 이유: 시작점이 정한 값을 잃는다
- **버림:** 되돌리지 않는다
  - 이유: 앞의 틀린 코드가 뒤의 판정을 바꾼다

**관계**

- 이 결정이 일부를 바꾼 것: [Q546](#q546)
- 이슈와 PR: [#303](https://github.com/hhko/Proofmark/issues/303)

[색인으로](README.md)

<a name="q606"></a>
## Q606. 탐색 모드의 seed를 세션에서 정한다

`일부 바뀜` · 2026-12-28 · 0.1.0 · 위임받아 에이전트가 정함

> **일부를 바꾼 결정:** [Q689](#q689) 탐색 모드의 판정은 첫 실행이 적은 seed로 한다

**질문:** 실행마다 새 seed로 도는 property(탐색 모드)를 stub 실행에서는 어느 seed로 돌릴까?

**결정:** `proofmark test` 안에서는 세션의 이름, property ID, 그 프로세스에서 몇 번째 실행인지로 seed를 정한다. 구현 실행과 stub 실행이 같은 사례를 돈다. `dotnet test`만 돌리면 지금처럼 무작위로 고른다.

**이유:** 세션의 이름은 명령마다 무작위라 새 사례를 찾는 것은 그대로이고, 두 프로세스가 서로 묻지 않아도 된다. 테스트 도구가 실패한 테스트를 새 프로세스에서 다시 돌려도 같은 사례를 돌므로, 다시 돌려 실패를 통과로 바꾸지 못한다.

**배경:** stub 실행은 사용자의 테스트와 나란히 돌기 시작하므로, 구현 실행이 고른 seed를 그때는 알 수 없다. 새 판정으로 옮기면서 저마다 무작위로 고르게 두었더니, 구현이 통과한 사례가 아닌 다른 사례로 틀린 코드를 보았고 리포트에 적힌 seed로 판정을 되풀이할 수도 없었다.

**검토한 안**

- **택함:** 세션의 이름에서 정한다
- **버림:** 구현 실행이 고른 seed를 stub 실행에 넘긴다
  - 이유: stub 실행이 사용자의 테스트가 끝날 때까지 기다려야 해서, 나란히 도는 이득을 잃는다
- **버림:** 저마다 무작위로 고른다
  - 이유: 구현 실행과 다른 사례로 판정하고, 되풀이할 수 없다

**관계**

- 참고한 결정: [Q108](engine.md#q108)
- 이슈와 PR: [#226](https://github.com/hhko/Proofmark/issues/226), [#275](https://github.com/hhko/Proofmark/issues/275)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/collab/src/FreshRuns.cs`](../../src/collab/src/FreshRuns.cs), [`src/collab/tests/Proofmark.Cli.Tests/FreshRunSeedTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/FreshRunSeedTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/RejectionCommandTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/RejectionCommandTests.cs)

[색인으로](README.md)

<a name="q607"></a>
## Q607. 까닭이 여럿이면 그 property를 끝낸 것을 말한다

`지금 유효` · 2026-12-28 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 한 property가 틀린 코드를 거부하지 못한 까닭이 여럿이면 어느 것을 말할까?

**결정:** 그 property를 끝낸 것을 말한다. 스스로 하려다 막힌 일이 먼저고, 그다음이 그것을 끝낸 예외를 낳은 막힌 일이다. 다른 데서 막힌 준비와 없는 옛 파일은 원래 코드에서도 통과하지 못할 때만 까닭으로 쓴다. 부르는 메서드 하나만 틀린 데서 통과한 것은, 모두 틀린 데서 단언 전에 던진 예외를 덮지 않는다.

**이유:** 까닭은 사용자가 무엇을 고칠지 정하는 말이다. 틀린 까닭을 들으면 상관없는 폴더를 허락하거나 맞는 단언을 고치게 된다.

**배경:** 틀린 코드를 차례로 여러 가지 시험하므로 한 property에 까닭이 여럿 생긴다. 한 클래스의 정적 생성자가 막히자 같은 앱의 상관없는 property 넷이 모두 그 파일 때문이라는 말을 들었고, 틀린 답에 예외로 끝난 property는 통과했다는 말을 들었다.

**검토한 안**

- **택함:** 그 property를 끝낸 것 하나를 말한다
- **버림:** 본 것을 모두 적는다
  - 이유: 어느 것을 고쳐야 하는지 사용자가 가려야 하고 상관없는 것이 섞인다
- **버림:** 막힌 일이 하나라도 있으면 그것을 말한다
  - 이유: 같은 앱의 다른 클래스가 막힌 일까지 까닭이 된다

**관계**

- 참고한 결정: [Q579](cli.md#q579), [Q593](#q593), [Q605](cli.md#q605)
- 이 결정을 참고한 것: [Q608](#q608)
- 이슈와 PR: [#226](https://github.com/hhko/Proofmark/issues/226), [#237](https://github.com/hhko/Proofmark/issues/237)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q608"></a>
## Q608. 늘 막히는 정적 생성자는 런타임에 맡긴다

`지금 유효` · 2026-12-29 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** stub 실행에서 정적 생성자가 막히면 그 형식을 쓰지 않는 property는 어떻게 할까?

**결정:** 바꾸지 않은 제품에서도 같은 일이 막히는지, 앱을 새로 불러온 자리에서 확인한다. 그렇다면 예외를 .NET에 그대로 넘겨 그 형식을 쓰는 property만 증명을 잃는다. 틀린 코드 때문에만 막혔거나 다른 예외였으면, 지금처럼 그 상태의 결과를 버리고 다른 틀린 코드로 다시 시험한다.

**이유:** 진짜 프로그램이 하는 대로여서 따로 지어낸 규칙이 없다. 확인하는 시간은 막힌 정적 생성자가 있는 앱에만 든다.

**배경:** .NET은 정적 생성자가 한 번 실패한 형식을 프로세스가 끝날 때까지 쓰지 못하게 한다. 틀린 코드를 바꿔 가며 시험하려고 그 예외를 삼켰는데, 그러면 채우지 못한 필드가 보여서 그 상태의 결과를 모두 버려야 했다. 그래서 한 테스트가 쓰는 형식이 서버에 접속하려다 막히면, 그 뒤에 도는 상관없는 맞는 property까지 증명을 잃었다.

**검토한 안**

- **택함:** 늘 막히는 것이면 예외를 그대로 넘긴다
- **버림:** 그 상태의 결과를 모두 버린다
  - 이유: 상관없는 맞는 property가 증명을 잃는다
- **버림:** 막힌 형식을 적어 호스트를 다시 띄운다
  - 이유: 막힐 때마다 앱을 한 번 더 돌린다
- **버림:** 채우지 못한 필드가 보이는 채로 판정한다
  - 이유: 접속에 성공하면 답을 보지 않는 약한 property가 증명된다

**관계**

- 이 결정이 일부를 바꾼 것: [Q546](#q546)
- 참고한 결정: [Q593](#q593), [Q607](#q607)
- 이슈와 PR: [#226](https://github.com/hhko/Proofmark/issues/226), [#236](https://github.com/hhko/Proofmark/issues/236)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q612"></a>
## Q612. 시간 표는 GitHub의 컴퓨터에서 잰다

`지금 유효` · 2026-12-29 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 방법마다 걸리는 시간을 어느 컴퓨터에서 잴까?

**결정:** GitHub가 빌려주는 컴퓨터에서 잰다. 앱과 방법마다 여러 번 재고, 코어를 줄인 것도 잰다. 쓰는 중인 컴퓨터의 값은 표에 넣지 않는다.

**이유:** 다른 일이 끼지 않고, 여러 대에서 나란히 잴 수 있고, 사용자의 CI가 도는 곳과 같은 종류다.

**배경:** 메인테이너가 쓰는 컴퓨터에서 재면 같은 앱이 19초에서 53초까지 흔들렸고, 표를 만드는 도구가 도중에 멈췄다. 조용할 때를 기다리면 언제 끝날지 알 수 없다.

**검토한 안**

- **택함:** GitHub의 컴퓨터에서 잰다
- **버림:** 이 컴퓨터가 조용할 때 잰다
  - 이유: 끝나는 때를 셀 수 없고, 재는 동안 다른 일이 모두 멈춘다
- **버림:** 흔들린 값을 여러 번 재어 가운데를 쓴다
  - 이유: 다른 프로그램의 영향이 한쪽 방법에 몰리면 가운데값도 틀린다

**관계**

- 참고한 결정: [Q609](github.md#q609)
- 이 결정을 참고한 것: [Q616](#q616), [Q619](github.md#q619)
- 이슈와 PR: [#275](https://github.com/hhko/Proofmark/issues/275), [#239](https://github.com/hhko/Proofmark/issues/239)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q613"></a>
## Q613. 나중에 불리는 람다도 틀리게 만든다

`일부 바뀜` · 2026-12-29 · 0.1.0 · 위임받아 에이전트가 정함

> **일부를 바꾼 결정:** [Q694](#q694) 생성자에만 있는 규칙도 첫 마일스톤에서 증명한다

**질문:** 제품 코드 가운데 무엇을 틀리게 만들까?

**결정:** 사용자가 쓴 메서드와 속성에 더해, 생성자와 정적 생성자와 최상위 문 안에 쓴 람다와 지역 함수, `file` 형식의 멤버도 틀리게 한다. 생성기가 표시를 단 접근자, 네이티브 코드만 부르는 메서드(`UnmanagedCallersOnly`), 인자 수가 정해지지 않은 메서드(`__arglist`)는 원래 코드로 둔다. 생성기가 형식 전체에 표시를 단 것은 0.2.0에서 푼다.

**이유:** 생성자와 최상위 문은 테스트가 만든 상태를 지키려고 그대로 두지만, 그 안의 람다는 나중에 따로 불리는 사용자의 코드다. 다른 메서드 안의 람다는 그 메서드가 틀리므로 따로 바꿀 까닭이 없다.

**배경:** 다른 에이전트가 틀린 코드를 만드는 부품을 검토해, 틀리게 하지 않는 자리와 틀리게 하면 안 되는 자리를 찾았다. 최소 API의 처리기처럼 생성자나 최상위 문 안의 람다에만 규칙이 있으면, 그것을 보는 맞는 property가 증명되지 않았다.

**검토한 안**

- **택함:** 생성자, 정적 생성자, 최상위 문 안의 람다와 지역 함수만 더한다
- **버림:** 모든 람다를 틀리게 한다
  - 이유: 감싼 메서드만 틀린 코드에서 두 자리가 함께 틀려, 어느 것을 거부했는지 흐려진다
- **버림:** 지금대로 둔다
  - 이유: 규칙이 처리기에만 있는 웹 앱의 맞는 property가 증명되지 않는다

**관계**

- 참고한 결정: [Q555](#q555)
- 이 결정을 참고한 것: [Q624](#q624), [Q692](#q692)
- 이슈와 PR: [#308](https://github.com/hhko/Proofmark/issues/308), [#279](https://github.com/hhko/Proofmark/issues/279)
- 인용한 파일: [`src/collab/src/ClosedCode.Order.cs`](../../src/collab/src/ClosedCode.Order.cs), [`src/collab/tests/Proofmark.Cli.Tests/ClosedCodeOrderTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/ClosedCodeOrderTests.cs)

[색인으로](README.md)

<a name="q614"></a>
## Q614. 막힌 서버는 사본을 만들 수 있을 때만 허락하라고 한다

`지금 유효` · 2026-12-29 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 틀린 코드가 서버에 붙으려다 막혔을 때, 허락하는 설정을 까닭에 함께 적을까?

**결정:** PostgreSQL, 폴더, 정해진 포트에서 듣는 것, 이름 찾기처럼 허락하면 나아지는 것에만 적는다. 다른 서버에 곧장 잇는 것에는 적지 않는다.

**이유:** 허락해도 나아지지 않는 설정을 알려 주면 사용자가 설정만 바꾸고 같은 까닭을 다시 본다.

**배경:** PostgreSQL과 폴더는 허락하면 사본을 만들어 틀린 코드가 사본에만 쓴다. 보통의 서버는 사본을 만들 수 없어, 허락해도 틀린 코드의 요청은 그 서버에 보내지 않는다.

**검토한 안**

- **택함:** 나아지는 것에만 적는다
- **버림:** 모든 서버에 적는다
  - 이유: 허락해도 그대로 막힌다
- **버림:** 허락하면 그 서버에 보낸다
  - 이유: 틀린 제품 코드의 요청이 진짜 서버에 간다

**관계**

- 참고한 결정: [Q579](cli.md#q579), [Q605](cli.md#q605)
- 이 결정을 참고한 것: [Q620](#q620), [Q622](#q622)
- 이슈와 PR: [#236](https://github.com/hhko/Proofmark/issues/236)

[색인으로](README.md)

<a name="q615"></a>
## Q615. 같은 시간을 들여도 실패하면 거부로 센다

`지금 유효` · 2026-12-29 · 0.1.0 · 위임받아 에이전트가 정함(두 표를 메인테이너에게 보인 뒤 방법과 함께 확정한다(Q609))

**질문:** 답도 주고 일도 하는 메서드를 부르고 그 일만 보는 property는 어떻게 가를까?

**결정:** 일을 하지 않는 틀린 코드에서 실패했는데 답만 바꾼 코드에서는 통과했으면, 원래만큼 프로세서를 쓰고 원래만큼 시간을 들이는 틀린 코드로 한 번 더 돌린다. 그래도 단언이 실패하면 거부로 센다.

**이유:** 걸린 시간을 원래와 같게 하면, 그때의 실패는 빨라서가 아니라 일이 빠져서 난 것이다. 프로세서를 쓴 시간을 보는 약한 property도 있으므로, 쉬면서 시간만 맞추는 것으로는 모자란다.

**배경:** `TryAdd`나 이어 부르는 `Add`처럼 답을 주면서 상태도 바꾸는 메서드가 흔하다. 상태만 보는 맞는 property가 걸린 시간만 보는 property로 몰려 증명되지 않았다.

**검토한 안**

- **택함:** 같은 시간을 들이는 틀린 코드로 한 번 더 돌린다
- **버림:** 답을 돌려주는 메서드의 일은 보지 않는다([Q544](#q544) 그대로)
  - 이유: 흔한 모양의 맞는 property가 증명되지 않는다
- **버림:** 상태가 달라졌는지를 도구가 살핀다
  - 이유: 객체, 파일, 데이터베이스의 상태를 빠짐없이 견줄 방법이 없다

**관계**

- 이 결정이 일부를 바꾼 것: [Q544](#q544)
- 이 결정을 참고한 것: [Q625](#q625)
- 이슈와 PR: [#226](https://github.com/hhko/Proofmark/issues/226)

[색인으로](README.md)

<a name="q616"></a>
## Q616. 두 표에 따라 새 방식으로 계속 만든다

`지금 유효` · 2026-12-29 · 0.1.0 · 위임받아 에이전트가 정함(메인테이너가 방식을 정하기 전까지의 권고다. 두 표를 보이며 알렸다)

**질문:** 시간 표와 요청 수 표가 나온 지금, 어느 방식으로 계속 만들까?

**결정:** 사용자의 테스트 옆에서 함께 준비하고 돌리는 새 방식으로 계속 만들고, 허락한 서버에 닿은 앱도 같은 방식으로 한다. 방식에 달린 부품은 고친 코드로 다시 잰 표를 메인테이너가 보고 정한 뒤에만 병합한다.

**이유:** 코어 4개에서 테스트만 돌릴 때보다 더 드는 시간의 가운데 값이 Windows에서 3.7초에서 1.1초로, Linux에서 2.2초에서 0.9초로 줄었다. 원래 서버와 원본 데이터베이스로 더 가는 요청은 없다. 임시 파일과 웹 서버를 쓰는 맞는 property를 새로 증명하고, 약한 것을 증명한 일은 두 방식 모두 없다. 대신 메모리를 88MB에서 222MB쯤으로 더 쓰고, Kestrel을 띄우는 앱은 조금 느려진다.

**배경:** 두 표를 보이기 전에는 방식을 확정하지 않기로 했다([Q609](github.md#q609)). GitHub의 컴퓨터에서 앱 23개를 다섯 번씩 재고, 앱 여섯에서 서버와 데이터베이스로 간 요청을 세었다.

**검토한 안**

- **택함:** 새 방식: 사용자의 테스트 옆에서 함께 준비하고 돌린다
- **버림:** 지금 방식: 사용자의 테스트가 끝난 뒤에 돌린다(PR #274)
  - 이유: 더 드는 시간이 세 배쯤이고, 임시 파일과 웹 서버를 쓰는 맞는 property를 증명하지 못한다
- **버림:** 허락한 서버에 닿은 앱만 지금 방식으로 둔다
  - 이유: 원래 서버로 더 가는 요청이 없으므로 두 방식을 함께 둘 까닭이 없다

**관계**

- 참고한 결정: [Q609](github.md#q609), [Q612](#q612)
- 이 결정을 참고한 것: [Q636](#q636)
- 이슈와 PR: [#275](https://github.com/hhko/Proofmark/issues/275), [#239](https://github.com/hhko/Proofmark/issues/239), [#226](https://github.com/hhko/Proofmark/issues/226)

[색인으로](README.md)

<a name="q620"></a>
## Q620. 바깥에 닿는 호출의 표는 하나다

`지금 유효` · 2026-12-29 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 리플렉션, 식 트리, `dynamic`으로 바깥에 닿는 호출은 어떻게 막을까?

**결정:** 직접 부르는 것과 같은 표 하나로 가린다. 바꾸거나 여는 .NET 멤버를 리플렉션으로 부르면 제 파일이어도 막는다. 대리자와 식 트리처럼 인자를 볼 수 없는 길로 부르면 읽는 것도 막는다.

**이유:** 표가 둘이면 어긋난다. 막지 못하면 사용자의 진짜 파일이나 서버가 바뀌고, 까닭 없이 막으면 드문 테스트가 증명을 잃을 뿐이라 확실하지 않으면 막는다. 그 대가로 Visual Basic의 늦은 묶기는 사용자의 메서드여도 막힌다.

**배경:** 직접 부르는 호출의 표와 리플렉션의 표를 손으로 따로 적어 두었다. .NET 전체를 훑어 보니 빠진 오버로드가 19개였고, 리플렉션으로 막지 못하는 길도 남아 있었다.

**검토한 안**

- **택함:** 표 하나로 가리고, 리플렉션은 값과 상관없이 막는다
- **버림:** 리플렉션의 값까지 보고 제 파일이면 지나가게 한다
  - 이유: 값을 놓치면 사용자의 파일이 바뀐다
- **버림:** 리플렉션은 막지 않고 한계로 적는다
  - 이유: 사용자의 파일과 서버가 바뀔 수 있다

**관계**

- 참고한 결정: [Q614](#q614)
- 이 결정을 참고한 것: [Q623](#q623), [Q634](#q634), [Q644](#q644)
- 이슈와 PR: [#236](https://github.com/hhko/Proofmark/issues/236), [#315](https://github.com/hhko/Proofmark/issues/315)

[색인으로](README.md)

<a name="q621"></a>
## Q621. 사용자 코드는 늘 제 경로를 본다

`지금 유효` · 2026-12-29 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 파일을 사본으로 보낼 때 사용자 코드에 사본의 경로가 보여도 될까?

**결정:** 보이지 않게 한다. .NET이 자리라고 이름 지은 인자(`path`, `fileName`, `uri` 등)만 사본의 것으로 바꾸고, 돌려받는 경로와 예외의 글자는 원래 것으로 되돌린다.

**이유:** 모든 글자 인자를 경로로 보면 파일과 관계없는 JSON의 글자까지 바뀌고, 글자마다 디스크를 보느라 0.15\~0.4ms가 더 든다. 현재 폴더가 사본에만 있을 때의 `Path.GetRelativePath`처럼 드문 셋은 원래와 다르게 답하고, 그 property는 증명을 잃을 수 있다.

**배경:** stub 실행은 사용자의 파일을 건드리지 않으려고 파일을 사본으로 보낸다. 돌려받은 경로를 그대로 두었더니 사본의 경로가 답과 예외에 섞여, 경로를 견주는 맞는 property가 떨어졌다.

**검토한 안**

- **택함:** 자리라고 이름 지은 인자만 바꾸고, 돌려받는 것은 되돌린다
- **버림:** 모든 글자 인자를 경로로 본다
  - 이유: 파일과 관계없는 글자가 바뀌고 느려진다
- **버림:** 사본의 경로가 보이는 것을 한계로 적는다
  - 이유: 경로를 견주는 맞는 테스트가 증명을 잃는다

**관계**

- 이슈와 PR: [#236](https://github.com/hhko/Proofmark/issues/236)

[색인으로](README.md)

<a name="q622"></a>
## Q622. 명령이 받는 설정만 권한다

`지금 유효` · 2026-12-29 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 막힌 일에 권한 설정을 명령이 거절하는 일을 어떻게 없앨까?

**결정:** 받는 규칙과 권하는 규칙을 한 코드로 둔다. 이 컴퓨터의 이름과 주소는 포트까지 있어야 받고 권한다. 모든 주소에서 듣는 `0.0.0.0:<포트>`와 `[::]:<포트>`는 받는다.

**이유:** 권한 대로 적었는데 거절하면 사용자가 할 수 있는 일이 없다. 포트 없이 이 컴퓨터를 허락하면 그 안의 모든 데이터베이스와 서비스를 허락하는 것이 된다.

**배경:** 리포트가 권한 설정을 그대로 적으면 `proofmark test`가 거절하는 경우가 시험에서 18가지 나왔다.

**검토한 안**

- **택함:** 한 규칙을 함께 쓴다
- **버림:** 거절하는 쪽을 느슨하게 한다
  - 이유: 이 컴퓨터의 모든 서비스나 다른 프로그램의 폴더를 허락하게 된다
- **버림:** 설정을 권하지 않는다
  - 이유: 허락하면 증명되는 테스트에 길을 알려 주지 못한다

**관계**

- 참고한 결정: [Q614](#q614)
- 이 결정을 참고한 것: [Q644](#q644)
- 이슈와 PR: [#236](https://github.com/hhko/Proofmark/issues/236)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q623"></a>
## Q623. 보낸 폴더 안에는 기호 링크를 만들지 못한다

`지금 유효` · 2026-12-29 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 사본으로 보낸 폴더에서 기호 링크를 만들거나, 남의 파일을 연 핸들로 바꾸는 것은 어떻게 할까?

**결정:** 둘 다 막고 까닭을 말한다. 보내지 않은 폴더의 새 이름에 만드는 링크는 그대로 두고, 호스트가 끝날 때 지운다.

**이유:** 막으면 링크를 만드는 드문 테스트가 증명을 잃을 뿐이고, 막지 않으면 사용자의 파일이 바뀐다.

**배경:** 링크와 핸들은 이름이 아니라 가리키는 곳을 바꾼다. 사본 안의 링크가 사용자의 진짜 파일을 가리키면, 사본을 고치는 줄 알고 진짜 파일을 고칠 수 있다.

**검토한 안**

- **택함:** 막는다
- **버림:** 링크가 가리키는 곳까지 사본으로 만든다
  - 이유: 가리키는 곳이 폴더 밖이면 어디까지 베껴야 하는지 알 수 없다
- **버림:** 그대로 둔다
  - 이유: 사용자의 파일이 바뀔 수 있다

**관계**

- 참고한 결정: [Q620](#q620)
- 이 결정을 참고한 것: [Q630](#q630), [Q639](#q639)
- 이슈와 PR: [#236](https://github.com/hhko/Proofmark/issues/236)

[색인으로](README.md)

<a name="q624"></a>
## Q624. 쓸 수 있는 빈 값으로 틀리게 한다

`일부 바뀜` · 2026-12-29 · 0.1.0 · 위임받아 에이전트가 정함

> **일부를 바꾼 결정:** [Q646](#q646) 기다림을 맡은 멤버는 이미 끝난 틀린 답을 준다

**질문:** 구조체 열거자, `out` 인자, 제품이 만든 await 도구는 무엇으로 틀리게 할까?

**결정:** 열거자와 키, 값의 모음은 빈 모음의 것을 주고, `out` 인자에는 null 대신 빈 값을 준다. await가 부르는 멤버는 원래대로 두고 `GetResult`의 값만 틀리게 한다. COM 생성기가 만든 형식은 원래대로 둔다.

**이유:** 틀린 코드가 쓸 수 있는 값을 주어야 단언이 틀림을 가려낸다. `Task<T>`에서 상속한 제품의 클래스는 빈 답이 끝나지 않는 작업으로 남는다. 드물고, 증명을 잃는 쪽이라 받아들인다.

**배경:** 첫 조각은 이 모양들에 기본값을 주었다. 그러면 단언에 닿기 전에 예외가 나거나 기다림이 끝나지 않아, 맞는 property가 증명을 잃는다. 검토에서 찾았다.

**검토한 안**

- **택함:** 쓸 수 있는 빈 값을 준다
- **버림:** 기본값을 그대로 준다
  - 이유: 단언 전에 예외로 끝나 증명을 잃는다
- **버림:** 그런 메서드는 원래 코드로 둔다
  - 이유: 그 메서드만 부르는 맞는 property를 증명하지 못한다

**관계**

- 참고한 결정: [Q555](#q555), [Q613](#q613)
- 이 결정을 참고한 것: [Q647](#q647)
- 이슈와 PR: [#313](https://github.com/hhko/Proofmark/issues/313)

[색인으로](README.md)

<a name="q625"></a>
## Q625. 제품의 Task는 두 실행에서 똑같이 감싼다

`지금 유효` · 2026-12-29 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 견주는 실행에서는 제품이 준 `Task`를 그대로 돌려줄까?

**결정:** 두 실행에서 똑같이 감싸고, 감싼 것을 원래 `Task`에 가깝게 만든다. 상태, 모든 예외와 그 순서, 취소된 토큰을 그대로 전하고, 같은 `Task`에는 같은 것을 준다.

**이유:** 재어 보니 그러면 답을 보지 않는 약한 property가 증명되었다. 틀린 실행에 더한 짐은 견주는 실행에도 똑같이 더해야 한다. 제품이 시작하지 않은 `Task`를 돌려주고 테스트가 시작하는 드문 property는 증명을 잃으며, README에 적는다.

**배경:** 틀린 실행은 답만 바꾸려고 제품의 `Task`를 감싼다. 감싼 것이 원래와 조금 달라서 맞는 property가 견주는 실행에서 떨어지기도 한다. 견주는 실행에서만 원래 것을 주면 그 손해가 없어진다고 보았다.

**검토한 안**

- **택함:** 두 실행에서 똑같이 감싸고 원래에 가깝게 만든다
- **버림:** 견주는 실행에서만 원래 것을 준다
  - 이유: 답을 보지 않는 약한 property가 증명된다

**관계**

- 참고한 결정: [Q615](#q615)
- 이슈와 PR: [#268](https://github.com/hhko/Proofmark/issues/268)

[색인으로](README.md)

<a name="q627"></a>
## Q627. 덧붙는 틀린 코드는 필요한 property에서만 센다

`지금 유효` · 2026-12-29 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** "두 번 해도 같다" 같은 property에만 더 돌리는 틀린 코드를 리포트에서 어떻게 셀까?

**결정:** 기본 틀린 코드 둘 가운데 하나라도 거부한 property는 지금처럼 둘로 센다. 하나도 거부하지 못한 property만 덧붙는 것을 차례로 돌리고, 처음 거부하면 멈춘다. 센 수는 돌린 만큼이고, 통과한 것의 이름을 차례대로 적는다. 요구사항이 기본 둘을 모두 거부해야 하는 조건은 덧붙는 것으로 채우지 못한다.

**이유:** 이미 거부한 property까지 더 돌리면 모든 앱이 느려진다. 언제 돌렸는지에 따라 수가 달라지지 않아야 같은 코드에 같은 리포트가 나온다.

**배경:** #282는 다른 틀린 코드를 모두 통과한 property에만 틀린 코드를 더 돌린다([Q599](#q599)). 시험을 쓰려면 리포트의 수를 먼저 정해야 했다.

**검토한 안**

- **택함:** 거부하지 못한 property만 더 돌리고 돌린 만큼 센다
- **버림:** 모든 property에 모두 돌려 같은 수로 센다
  - 이유: 그런 property가 없는 앱까지 느려진다

**관계**

- 참고한 결정: [Q537](#q537), [Q599](#q599)
- 이 결정을 참고한 것: [Q686](#q686), [Q717](#q717)
- 이슈와 PR: [#282](https://github.com/hhko/Proofmark/issues/282), [#226](https://github.com/hhko/Proofmark/issues/226)

[색인으로](README.md)

<a name="q630"></a>
## Q630. 링크를 보거나 지우는 것은 링크 자신의 일로 본다

`지금 유효` · 2026-12-29 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** stub 실행에서 기호 링크를 지우거나 살펴보는 코드는 무엇을 보고 막거나 보낼까?

**결정:** 링크가 가리키는 파일이 아니라 링크 자신을 본다. 이 실행이 만든 링크는 지우고, 남의 링크는 막는다. 링크를 옮기는 것은 아직 가리키던 파일의 사본을 옮기므로 #317에서 고친다.

**이유:** .NET의 `File.Delete`와 `ResolveLinkTarget`은 링크 자신에게 한다. 감싼 코드도 같아야 사용자의 코드가 stub 실행에서 다르게 돌지 않는다.

**배경:** 가리키던 파일이 사본으로 가 있으면, 링크를 지울 때 링크가 아니라 그 사본이 지워졌다. 이 컴퓨터는 링크를 만들 권한이 없어 시험을 늘 건너뛰었고, GitHub에서 처음 돌린 날 드러났다.

**검토한 안**

- **택함:** 링크 자신을 본다
- **버림:** 가리키는 파일을 본다
  - 이유: 링크가 남고 엉뚱한 사본이 지워진다
- **버림:** 링크를 다루는 코드를 모두 막는다
  - 이유: 링크를 만들고 지우는 맞는 테스트가 증명되지 않는다

**관계**

- 참고한 결정: [Q623](#q623)
- 이 결정을 참고한 것: [Q639](#q639)
- 이슈와 PR: [#236](https://github.com/hhko/Proofmark/issues/236), [#317](https://github.com/hhko/Proofmark/issues/317)

[색인으로](README.md)

<a name="q632"></a>
## Q632. 드문 파일 목록 호출을 한계로 두지 않는다

`지금 유효` · 2026-12-29 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** `FileSystemEnumerable<T>`로 읽은 목록이 원본 폴더의 것인 문제를 한계로 둘까?

**결정:** 두지 않는다. 0.1.0에서 목록을 맞게 보이거나, 까닭을 말하며 막는다(#317).

**이유:** 코드만 읽고 받아들인 한계였다. 맞는 테스트가 까닭도 모르고 증명을 잃는 것은 README에 적을 한계가 아니라 고칠 버그다.

**배경:** 같은 날 아침에는 드문 호출이라 한계로 받아들였다. 단위 시험을 돌려 보니, 파일을 보낸 폴더의 목록을 이것으로 읽는 맞는 테스트가 증명을 잃을 수 있었다.

**검토한 안**

- **택함:** 0.1.0에서 고친다
- **버림:** 한계로 README에 적는다
  - 이유: 사용자는 왜 증명되지 않는지 알 수 없다

**관계**

- 이슈와 PR: [#317](https://github.com/hhko/Proofmark/issues/317)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q633"></a>
## Q633. 느린 사례는 원래 코드에서 재어 본 뒤에 끊는다

`일부 바뀜` · 2026-12-29 · 0.1.0 · 위임받아 에이전트가 정함

> **일부를 바꾼 결정:** [Q635](#q635) 통과만 하며 오래 걸리는 것은 30초에서 멈춘다

> **일부를 바꾼 결정:** [Q648](#q648) 제 한도를 둘 수 있는 테스트만 12초까지 기다린다

**질문:** 3초를 넘긴 사례가 끝나지 않는 것인지 느린 것인지 어떻게 가릴까?

**결정:** 끊은 property를 원래 코드에서 한 번 돌려 시간을 잰다(최대 30초). 끝나면 같은 틀린 코드에서 그 시간의 세 배까지 다시 기다리고, 원래 코드에서도 끝나지 않거나 실패하면 그것을 까닭으로 적는다. .NET이 코드를 컴파일하는 시간과 우리가 파일을 베끼는 시간은 한도에 넣지 않는다. 시간을 재거나 시간 한도를 넘기는 테스트는 처음부터 12초를 기다리고, 리포트에는 10초까지 기다린다고 적는다.

**이유:** 느린지는 그 property가 원래 코드에서 걸린 시간에 견주어야 안다. 한도만 늘리면 끝나지 않는 사례마다 그만큼 더 든다. 세 배, 12초, 30초는 가설이고 #246에서 잰다.

**배경:** 한도가 3초여서 처음 한 번만 느린 맞는 테스트가 증명을 잃었다. EF Core를 처음 쓰는 데 이 컴퓨터에서 11.4초가 걸렸다. 틀린 코드에서 스스로 5초까지 기다린 뒤 단언하는 테스트는 늘 끝나지 않는 것으로 적혔다.

**검토한 안**

- **택함:** 원래 코드에서 재고 다시 해 본다
- **버림:** 한도를 10초로 늘린다
  - 이유: 끝나지 않는 사례마다 7초씩 더 들고, 10초보다 느린 것은 그대로다
- **버림:** 처음 사례에는 한도를 두지 않는다
  - 이유: 처음부터 끝나지 않는 사례에서 멈춘다
- **버림:** 한계로 README에 적는다
  - 이유: 같은 테스트가 컴퓨터의 빠르기에 따라 증명을 잃는다

**관계**

- 이 결정이 일부를 바꾼 것: [Q548](#q548)
- 참고한 결정: [Q600](#q600)
- 이슈와 PR: [#246](https://github.com/hhko/Proofmark/issues/246)

[색인으로](README.md)

<a name="q634"></a>
## Q634. 리플렉션으로 여는 파일은 넘긴 설정을 보고 막는다

`지금 유효` · 2026-12-29 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 리플렉션으로 `StreamReader`를 만드는 호출을 stub 실행에서 막을까?

**결정:** 함께 넘긴 `FileStreamOptions`가 쓰거나 비우거나 닫을 때 지우는 것이면 막고, 읽기만 하면 막지 않는다. 사본으로 넘긴 파일의 숨은 스트림은 막지 않고 사본에 쓴다.

**이유:** 진짜 파일을 바꿀 수 있는 호출만 막아야 한다. 무엇을 할지는 넘긴 설정에 적혀 있어 부르기 전에 볼 수 있다.

**배경:** #322의 호출을 막는 첫 코드가, 읽기만 하는 맞는 테스트 다섯 개의 증명을 빼앗았다. 커밋하기 전에 시험이 잡았다.

**검토한 안**

- **택함:** 넘긴 설정을 본다
- **버림:** 리플렉션으로 만드는 것을 모두 막는다
  - 이유: 파일을 읽기만 하는 맞는 테스트가 증명되지 않는다
- **버림:** 막지 않는다
  - 이유: 비우는 설정이면 진짜 파일이 비워진다

**관계**

- 참고한 결정: [Q620](#q620)
- 이슈와 PR: [#322](https://github.com/hhko/Proofmark/issues/322), [#236](https://github.com/hhko/Proofmark/issues/236)

[색인으로](README.md)

<a name="q635"></a>
## Q635. 통과만 하며 오래 걸리는 것은 30초에서 멈춘다

`지금 유효` · 2026-12-29 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 스스로 몇 초씩 기다리는 약한 테스트가 명령을 몇 분씩 늘리지 않게 하려면 어떻게 할까?

**결정:** 틀린 코드에서 통과한 사례들이 모두 30초를 넘게 쓰면 멈추고, 그 사례를 원래 코드에서 한 번 재어 본다. 원래 코드가 훨씬 빠르면(셋의 하나보다 짧으면) 거기서 끝내고, 몇 사례를 보았는지와 함께 통과했다고 적는다. 원래 코드에서도 느리면 처음부터 끝까지 본다. 느린 실패를 되풀이하는 데는 10초쯤만 쓰되, 적어도 세 번(답이 실행마다 다를 수 있으면 일곱 번)은 한다. 제 한도까지 기다려 본 사례는 다시 그만큼 기다리지 않는다.

**이유:** 맞는 테스트를 기다려 주는 규칙은 약한 것과 끝나지 않는 것에도 그만큼 든다. 본래 느린 것과 틀린 코드에서만 느린 것은 원래 코드에 견주어야 갈린다. 30초와 10초는 가설이고 #246에서 잰다.

**배경:** [Q633](#q633)대로 스스로 5초를 기다리는 테스트를 더 기다려 주자, 그렇게 기다리고도 통과하는 약한 테스트 하나가 사례 100개에서 1,000초를 쓸 수 있었다. 끝나지 않는 테스트 하나에 드는 시간도 12초에서 54초로 늘었다. 커밋하기 전에 시험이 잡았다.

**검토한 안**

- **택함:** 30초에서 멈추고 원래 코드에 견준다
- **버림:** 30초를 넘으면 늘 멈춘다
  - 이유: 본래 느리고 뒤의 사례에서야 떨어지는 맞는 테스트가 증명을 잃는다
- **버림:** 한도를 두지 않는다
  - 이유: 약한 테스트 하나가 명령을 몇 분씩 늘린다
- **버림:** 기다리는 시간을 3초로 되돌린다
  - 이유: 스스로 5초를 기다린 뒤 단언하는 맞는 테스트가 증명을 잃는다

**관계**

- 이 결정이 일부를 바꾼 것: [Q633](#q633)
- 참고한 결정: [Q577](#q577)
- 이 결정을 참고한 것: [Q648](#q648)
- 이슈와 PR: [#246](https://github.com/hhko/Proofmark/issues/246)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q636"></a>
## Q636. 판정은 새 방식(PR #294)으로 한다

`지금 유효` · 2026-12-29 · 0.1.0 · 메인테이너가 정함

**질문:** 다시 잰 두 표를 보고, "증명됨"을 판정하는 방식을 새 방식으로 정하고 나머지 조각을 꺼 둔 채 하나씩 병합할까?

**결정:** 새 방식(PR #294)으로 진행한다. 판정하는 조각도 꺼 둔 채 하나씩 병합한다. 켜는 것은 마지막 PR이고, 마지막 코드로 두 표를 다시 재어 보인 뒤 따로 승인받는다.

**이유:** 맞는 테스트를 더 많이 증명하면서 더 빠르다. 메모리는 90MB쯤에서 230MB쯤으로 늘고, Kestrel 웹 앱은 느려진다. 알고 있는 틀린 증명됨 넷은 켜기 전에 고친다.

**배경:** 지금 방식(PR #274)은 사용자의 테스트가 끝난 뒤에 틀린 코드마다 앱을 처음부터 다시 돌린다. 새 방식은 테스트가 도는 동안 앱을 미리 띄우고, 한 앱 안에서 틀린 코드와 원래 코드를 번갈아 돌린다. GitHub의 컴퓨터 네 가지에서 앱 23개를 다섯 번씩 쟀다. 지금 방식은 맞는 property 26개를 증명하지 못했고 새 방식은 모두 증명했다. dotnet test 뒤에 더 드는 시간의 가운데 값은 4.8초에서 1.8초(Windows, 코어 4개), 3.2초에서 0.9초(Linux, 코어 4개)로 줄었다. 진짜 서버와 DB에 가는 요청은 늘지 않았다.

**검토한 안**

- **택함:** 새 방식(PR #294)
- **버림:** 지금 방식(PR #274)
  - 이유: 맞는 property를 놓치고 더 느리다. 걸린 시간만 보는 약한 property 12개를 잘못 증명한다

**관계**

- 참고한 결정: [Q609](github.md#q609), [Q616](#q616)
- 이 결정을 참고한 것: [Q637](#q637), [Q658](#q658)
- 이슈와 PR: [#275](https://github.com/hhko/Proofmark/issues/275), [#236](https://github.com/hhko/Proofmark/issues/236)

[색인으로](README.md)

<a name="q637"></a>
## Q637. 웹 앱은 명령을 기계어로 컴파일하고, 코어가 적으면 프로세스를 하나로 줄인다

`지금 유효` · 2026-12-29 · 0.1.0 · 위임받아 에이전트가 정함(메인테이너가 결정을 맡겼다. 메인 에이전트가 정했다.)

**질문:** 새 방식이 웹 앱에서도 지금 방식보다 느리지 않게 하려면 무엇을 바꿀까?

**결정:** `proofmark` 명령을 OS마다 기계어로 미리 컴파일해 배포한다(Native AOT). 코어가 둘 이하인 컴퓨터에서는 틀린 코드 둘을 프로세스 하나에서 차례로 돌리고, 그보다 많으면 지금처럼 둘을 함께 돌린다. Native AOT가 되지 않으면 ReadyToRun으로 배포한다. 네 컴퓨터에서 웹 앱이 지금 방식보다 느린 동안에는 새 방식을 켜지 않는다.

**이유:** ReadyToRun은 명령이 실행 중에 컴파일하는 메서드를 4,085개에서 4,043개로밖에 줄이지 못했다. .NET의 모음 형식에 우리 값을 담은 코드는 미리 컴파일되지 않기 때문이다. 프로세스를 하나로 줄이면 CPU와 메모리는 줄지만, 코어가 넷이면 함께 돌던 일이 차례로 돌아 웹 앱이 4\~22% 느려진다. Native AOT는 아직 시험하지 않았다. 12월 30일에 네 대에서 잰다.

**배경:** 새 방식은 다른 앱을 26\~38% 빠르게 하지만 웹 앱만 느렸다. 표지를 달아 재니 CPU의 절반은 틀린 코드를 돌리는 두 프로세스가, 셋 가운데 하나는 명령 자체가 썼고, 명령의 CPU는 대부분 컴파일이었다. 후보를 GitHub의 컴퓨터 네 대에서 지금 방식과 나란히 다섯 번씩 쟀다(실행 52540277507). 메모리 안에서 서버를 띄우는 웹 앱 둘은 네 대 모두에서 지금보다 8\~24% 빨라진다. 진짜 포트를 여는 앱은 아직 7\~34% 느리다.

**검토한 안**

- **택함:** 명령을 기계어로 컴파일하고, 코어가 적을 때만 프로세스를 하나로
- **버림:** 프로세스를 늘 하나로
  - 이유: 코어가 넷인 컴퓨터에서 웹 앱과 DB 앱이 느려진다
- **버림:** ReadyToRun만
  - 이유: 컴파일이 거의 줄지 않는다
- **버림:** 진짜 포트를 여는 문을 일찍 연다
  - 이유: 사용자의 테스트가 방금 놓은 포트를 가져갈 수 있다(#275의 완료 조건)
- **버림:** 웹 앱을 예외로 둔다
  - 이유: 메인테이너가 웹 앱도 풀라고 했다

**관계**

- 참고한 결정: [Q536](#q536), [Q636](#q636)
- 이슈와 PR: [#275](https://github.com/hhko/Proofmark/issues/275)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q638"></a>
## Q638. 깊은 재귀: 답을 바꾸는 일을 따로 떼고, 스택을 키운다

`지금 유효` · 2026-12-29 · 0.1.0 · 위임받아 에이전트가 정함(메인테이너가 결정을 맡겼다. 메인 에이전트가 정했다.)

**질문:** 틀린 코드를 만드느라 제품 메서드의 스택이 커져 깊은 재귀가 넘칠 수 있는데 어떻게 풀까?

**결정:** 답을 바꾸고 `ref` 인자를 되돌리는 일을 다른 메서드로 옮긴다. 그래도 남는 만큼은 stub 호스트의 스택을 키워 메운다. 감싼 형식의 private인 안쪽 형식이 internal로 보이는 것은 받아들인다.

**이유:** 일을 옮기면 스택이 원래의 두 배 안으로 들어온다. 꼬리 부름으로 바꾸는 길은 큰 구조체에서 여전히 3.7배였고, 엔진을 부르는 자리까지 옮기는 길은 부르는 시간이 늘었다.

**배경:** 한 메서드에 원래 코드와 틀린 코드가 함께 있어 스택이 가운데 값으로 두 배, 큰 구조체를 `ref`로 받는 재귀에서는 7\~11배까지 커진다. 원래 코드로 통과하던 깊은 재귀가 stub 실행에서만 넘친다.

**검토한 안**

- **택함:** 답을 바꾸는 일을 옮기고 스택을 키운다
- **버림:** 꼬리 부름으로 바꾼다
  - 이유: 최악이 3.7배로 남는다
- **버림:** 스택만 키운다
  - 이유: 스레드가 많은 앱의 메모리가 는다
- **버림:** 한계로 적는다
  - 이유: 맞는 테스트가 까닭 없이 증명을 잃는다

**관계**

- 이 결정을 참고한 것: [Q650](#q650)
- 이슈와 PR: [#316](https://github.com/hhko/Proofmark/issues/316)

[색인으로](README.md)

<a name="q639"></a>
## Q639. stub 실행에서 기호 링크는 링크로 옮긴다

`지금 유효` · 2026-12-29 · 0.1.0 · 위임받아 에이전트가 정함(메인테이너가 결정을 맡겼다. 메인 에이전트가 정했다.)

**질문:** stub 실행에서 기호 링크를 옮기거나 바꾸는 부름을 어떻게 다룰까?

**결정:** 링크를 옮기면 가리키는 파일이 아니라 링크를 옮긴다. 사본으로 보낸 폴더나 허락한 폴더 안으로 옮기는 것과 `File.Replace`에 링크가 끼는 것은 까닭을 대고 막는다. 링크를 거쳐 본 옛 파일도 바로 본 것과 같이 적는다.

**이유:** 진짜 파일이 바뀌는 것을 막는 일이 먼저다. 막힌 모양은 드물고, 맞는 테스트가 증명을 잃을 뿐이라 README의 한계에 적는다.

**배경:** 운영체제마다 답이 다르다. Windows의 `File.Replace`는 진짜 파일을 옮기고 깨진 링크를 남긴다. macOS에서 끝에 `/`가 붙은 이름은 링크가 아니라 폴더를 옮긴다.

**검토한 안**

- **택함:** 링크로 옮기고, 어긋나는 모양은 막는다
- **버림:** 링크가 가리키는 것을 따라 옮긴다
  - 이유: 사용자의 진짜 파일이 사라진다
- **버림:** 링크를 모두 막는다
  - 이유: 제 폴더 안에서만 링크를 쓰는 맞는 테스트가 증명을 잃는다

**관계**

- 참고한 결정: [Q623](#q623), [Q630](#q630)
- 이슈와 PR: [#317](https://github.com/hhko/Proofmark/issues/317)

[색인으로](README.md)

<a name="q640"></a>
## Q640. 등록은 생성기가, 다시 보기는 분석기가 한다

`지금 유효` · 2026-12-29 · 0.1.0 · 위임받아 에이전트가 정함(메인테이너가 결정을 맡겼다. 메인 에이전트가 정했다.)

**질문:** 다른 소스 생성기가 만든 멤버를 쓰는 property를 어떻게 등록할까?

**결정:** 우리 생성기는 사용자가 쓴 소스만 보고 등록하고, 분석기가 모든 생성기의 출력까지 든 코드로 다시 본다. 둘은 같은 판정 함수를 쓴다. 등록하지 못한 property는 분석기의 규칙 PMG013이 까닭을 대고 빌드를 멈춘다.

**이유:** 생성기에서 바로 오류를 내면 오타까지 우리 규칙의 오류로 보인다. 생성된 파일을 경로로 가려 봐주면 위조할 수 있다([Q394](#q394)).

**배경:** 생성기는 다른 생성기의 출력을 볼 수 없다. 그래서 `[GeneratedRegex]`나 `JsonSerializerContext`의 멤버를 쓴 본문이 등록되지 않았고, 그 까닭을 알 수 없었다.

**검토한 안**

- **택함:** 생성기가 등록하고 분석기가 다시 본다
- **버림:** 다른 생성기를 우리 안에서 돌린다
  - 이유: 남의 생성기를 두 번 돌리고 순서도 알 수 없다
- **버림:** 규칙을 모두 분석기로 옮긴다
  - 이유: 편집기에서 늦게 보이고 등록과 어긋날 수 있다

**관계**

- 참고한 결정: [Q394](#q394), [Q442](#q442)
- 이 결정을 참고한 것: [Q641](#q641), [Q642](#q642), [Q649](#q649)
- 이슈와 PR: [#205](https://github.com/hhko/Proofmark/issues/205)

[색인으로](README.md)

<a name="q641"></a>
## Q641. 생성된 코드는 이름만 알리고 판정은 바꾸지 않는다

`지금 유효` · 2026-12-29 · 0.1.0 · 위임받아 에이전트가 정함(메인테이너가 결정을 맡겼다. 메인 에이전트가 정했다.)

**질문:** 다른 생성기의 출력이 바뀌어 property의 뜻이 달라질 수 있는 것을 어떻게 알릴까?

**결정:** 리포트의 `generated`가 property의 본문이 닿는 생성된 코드의 이름과 그 출력이 바뀌었는지를 댄다. 해시와 판정과 리포트의 형식 번호는 바꾸지 않는다.

**이유:** 생성된 코드를 모두 해시에 넣으면 패키지를 올릴 때마다 증명이 낡는다. 새 판정은 명령마다 틀린 코드를 다시 돌리므로 낡은 기록이 증명이 되지 않는다. 이름이 나오지 않는 경우는 #330에 남긴다.

**배경:** 해시는 사용자가 쓴 코드에서 낸다. 생성기의 버전이 바뀌면 본문은 그대로인데 뜻이 달라질 수 있다.

**검토한 안**

- **택함:** 이름을 알리기만 한다
- **버림:** 프로젝트 전체를 해시에 넣는다
  - 이유: 상관없는 변경에도 증명이 낡는다
- **버림:** 아무것도 알리지 않는다
  - 이유: 사용자가 다시 볼 까닭을 알 수 없다

**관계**

- 참고한 결정: [Q640](#q640)
- 이슈와 PR: [#205](https://github.com/hhko/Proofmark/issues/205), [#330](https://github.com/hhko/Proofmark/issues/330)

[색인으로](README.md)

<a name="q642"></a>
## Q642. Visual Studio의 테스트 실행에서도 분석기를 돌린다

`지금 유효` · 2026-12-29 · 0.1.0 · 위임받아 에이전트가 정함(메인테이너가 결정을 맡겼다. 메인 에이전트가 정했다.)

**질문:** Visual Studio가 테스트를 실행하려고 하는 빌드는 분석기를 건너뛰는데, 우리 규칙은 어떻게 할까?

**결정:** 엔진을 쓰는 테스트 프로젝트에서는 그 빌드에서도 분석기를 돌린다(`OptimizeImplicitlyTriggeredBuild=false`). 사용자가 스스로 정한 값은 바꾸지 않는다. 이 고침의 시험은 이번 한 번만 구현한 에이전트가 썼다.

**이유:** 빌드가 property 10개에서 0.01\~0.09초, 200개에서 0.18\~0.34초 느려진다. 실패를 잃는 것보다 작다.

**배경:** 규칙을 분석기로 옮기면([Q640](#q640)) 분석기를 건너뛰는 빌드에서 등록되지 않은 property가 까닭 없이 통과한다. 올리기 직전에 찾았다.

**검토한 안**

- **택함:** 분석기를 돌린다
- **버림:** 한계로 적는다
  - 이유: Visual Studio만 쓰는 사용자가 실패를 놓친다

**관계**

- 참고한 결정: [Q640](#q640)
- 이슈와 PR: [#205](https://github.com/hhko/Proofmark/issues/205)

[색인으로](README.md)

<a name="q644"></a>
## Q644. `dynamic` 부름은 값을 보고 가른다

`지금 유효` · 2026-12-29 · 0.1.0 · 위임받아 에이전트가 정함(메인테이너가 결정을 맡겼다. 메인 에이전트가 정했다.)

**질문:** `dynamic`으로 부른 .NET 멤버가 파일에 닿는지 어떻게 가릴까?

**결정:** 멤버의 목록으로 가르지 않는다. 부를 때마다 경로일 수 있는 인자를 값으로 보고, 적고, 사본으로 보낸다. 설정에 적을 수 없는 이름(`;`, 앞뒤 빈칸, Unix의 `\`)의 폴더에는 설정을 권하지 않는다.

**이유:** 목록으로 가르면 .NET이 더하는 멤버를 놓치고, 앞 실행이 남긴 파일을 읽어도 알 수 없다.

**배경:** `dynamic`은 돌 때 멤버가 정해져 컴파일한 코드만 보고는 알 수 없다. 모두 막으면 파일과 상관없는 맞는 테스트가 증명을 잃는다.

**검토한 안**

- **택함:** 부를 때 값을 본다
- **버림:** 멤버의 목록으로 가른다
  - 이유: 새 멤버를 놓친다
- **버림:** 모두 막는다
  - 이유: 맞는 테스트가 증명을 잃는다

**관계**

- 참고한 결정: [Q620](#q620), [Q622](#q622)
- 이슈와 PR: [#315](https://github.com/hhko/Proofmark/issues/315)

[색인으로](README.md)

<a name="q645"></a>
## Q645. 판정하는 조각은 단위 시험과 같은 바이트로 확인한다

`지금 유효` · 2026-12-29 · 0.1.0 · 위임받아 에이전트가 정함(메인테이너가 결정을 맡겼다. 메인 에이전트가 정했다.)

**질문:** 아직 켜지 않은 판정 코드를 main에 넣을 때 무엇으로 확인할까?

**결정:** 조각마다 그것만으로 도는 단위 시험을 붙이고, 파일이 전체 시험을 통과한 나무의 것과 바이트까지 같은지 본다. 앱을 통째로 돌리는 시험은 켜는 PR과 함께 넣는다. 보통의 실행이 그 코드를 부르지 않는 것은 조각마다 확인한다.

**이유:** 전체 시험은 `stub-switch`에서 GitHub의 컴퓨터로 계속 돌고 있다. 같은 바이트면 그 결과가 조각에도 맞는다.

**배경:** 앱을 통째로 돌리는 판정 시험은 모든 조각이 있어야 돈다. 조각만 있는 main에서는 돌릴 수 없다.

**검토한 안**

- **택함:** 단위 시험과 같은 바이트
- **버림:** 켜는 PR에 모두 모은다
  - 이유: PR이 다시 커진다([Q609](github.md#q609))
- **버림:** 시험 없이 넣는다
  - 이유: 깨져도 알 수 없다

**관계**

- 참고한 결정: [Q609](github.md#q609), [Q618](github.md#q618)
- 이슈와 PR: [#226](https://github.com/hhko/Proofmark/issues/226), [#275](https://github.com/hhko/Proofmark/issues/275)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q646"></a>
## Q646. 기다림을 맡은 멤버는 이미 끝난 틀린 답을 준다

`지금 유효` · 2026-12-30 · 0.1.0 · 위임받아 에이전트가 정함(메인테이너가 결정을 맡겼다. 메인 에이전트가 정했다.)

**질문:** 제품이 만든 것을 `await`할 때, 틀린 코드의 `GetAwaiter`와 `IsCompleted`는 무엇을 주어야 할까?

**결정:** `GetAwaiter`와 await 도구를 돌려주는 메서드는 이미 끝났고 값만 틀린 도구를 준다. awaiter의 `IsCompleted`는 늘 참이고, 작업의 원천의 `GetStatus`는 늘 끝났다고 답한다. 이름만 같은 메서드는 서명을 보고 보통 메서드처럼 틀리게 한다.

**이유:** 기다림이 끝나고 값만 틀려야 단언이 틀림을 가려낸다. 원래대로 둔 멤버는 빈 객체를 만나면 깨지고, 그 메서드만 보는 맞는 property를 증명하지 못한다. `IsCompleted`가 참인지만 보는 property는 거부하지 못하지만 드물다.

**배경:** [Q624](#q624)는 await가 부르는 멤버를 원래대로 두었다. 검토가 두 모양을 찾았다. 제품 메서드가 돌려준 빈 객체를 기다리면 예외가 나고, 다른 메서드가 끝내 주는 기다림은 끝나지 않는다.

**검토한 안**

- **택함:** 이미 끝난 틀린 답을 준다
- **버림:** 원래대로 둔다
  - 이유: 빈 객체와 만나면 단언 전에 예외로 끝난다
- **버림:** 완료 조건을 좁히고 이슈로 남긴다
  - 이유: 조건을 결과에 맞춰 바꾸는 것이다

**관계**

- 이 결정이 일부를 바꾼 것: [Q624](#q624)
- 이 결정을 참고한 것: [Q657](github.md#q657)
- 이슈와 PR: [#313](https://github.com/hhko/Proofmark/issues/313)

[색인으로](README.md)

<a name="q647"></a>
## Q647. `out`으로 받은 빈 물건은 돌려준 값과 같게 다룬다

`지금 유효` · 2026-12-30 · 0.1.0 · 위임받아 에이전트가 정함(메인테이너가 결정을 맡겼다. 메인 에이전트가 정했다.)

**질문:** 못 찾았을 때 `out`이 null인지만 보는 property가, 틀린 코드의 빈 물건을 거부해 증명되어도 될까?

**결정:** 그대로 둔다. 돌려주는 값도 같다([Q555](#q555)). 빈 답만 본 메서드는 #226의 규칙이 가른다. 실행 어디에서도 비지 않은 답을 보지 못한 메서드는 이름을 대고, 그것을 부르는 property는 증명하지 않는다.

**이유:** 틀린 답을 거부한 것은 사실이다. `out`에 null을 주면, 있는 것을 찾는 맞는 property가 단언 전에 예외로 끝난다.

**배경:** 검토가 찾았다. `bool TryFind(string name, out Order? order)`에서 늘 거짓과 null만 주는 구현도 그 property를 통과한다.

**검토한 안**

- **택함:** 그대로 두고 #226의 규칙이 가른다
- **버림:** `out`에는 null을 준다
  - 이유: 있는 것을 찾는 맞는 property를 잃는다
- **버림:** 거짓을 줄 때만 null을 준다
  - 이유: `bool`이 무엇을 뜻하는지 도구가 알 수 없다

**관계**

- 참고한 결정: [Q555](#q555), [Q599](#q599), [Q624](#q624)
- 이슈와 PR: [#226](https://github.com/hhko/Proofmark/issues/226), [#313](https://github.com/hhko/Proofmark/issues/313)

[색인으로](README.md)

<a name="q648"></a>
## Q648. 제 한도를 둘 수 있는 테스트만 12초까지 기다린다

`지금 유효` · 2026-12-30 · 0.1.0 · 위임받아 에이전트가 정함(메인테이너가 결정을 맡겼다. 메인 에이전트가 정했다.)

**질문:** 스스로 그만둘 수 없는 테스트가 틀린 코드에서 멈추면 얼마나 기다려 줄까?

**결정:** 테스트 코드가 시계를 읽거나, 기다리는 부름에 시간의 길이를 넘길 때만 12초까지 기다린다. 나머지는 3초에 끊는다. 앱이 뜰 때 한 번 도는 모듈 초기화의 코드는 세지 않는다. 어느 쪽인지 애매하면 기다린다.

**이유:** 한도가 없으면 더 기다려도 단언에 닿지 못한다. 한도가 있으면 그때까지 기다려야 맞는 property가 거부할 수 있다.

**배경:** [Q633](#q633)은 스레드나 작업을 쓰기만 해도 시간을 아는 테스트로 보아 12초를 기다렸다. 한도 없이 신호를 기다리는 테스트는 기다려도 끝나지 않는데 9초가 더 든다.

**검토한 안**

- **택함:** 시간의 길이를 넘기는 부름을 본다
- **버림:** 시간을 알 수 있으면 모두 기다린다
  - 이유: 끝나지 않는 테스트마다 9초가 더 든다
- **버림:** 모두 3초에 끊는다
  - 이유: 제 한도까지 기다린 뒤 단언하는 맞는 property를 잃는다

**관계**

- 이 결정이 일부를 바꾼 것: [Q633](#q633)
- 참고한 결정: [Q635](#q635)
- 이슈와 PR: [#246](https://github.com/hhko/Proofmark/issues/246)

[색인으로](README.md)

<a name="q649"></a>
## Q649. 형식을 모르는 값을 이름 없이 쓰면 테스트 프로젝트 전체를 해시에 넣는다

`일부 바뀜` · 2026-12-30 · 0.1.0 · 위임받아 에이전트가 정함(메인테이너가 결정을 맡겼다. 메인 에이전트가 정했다.)

> **일부를 바꾼 결정:** [Q652](#q652) 도구가 `obj/`에 쓴 소스는 `using`만 전체 요약에 넣는다

**질문:** 생성기가 형식을 알 수 없는 값에 사용자의 연산자가 쓰이면, 그 연산자가 바뀐 것을 어떻게 알아야 할까?

**결정:** 이름 없이 쓴 곳(연산자, 인덱서, `new(...)`, `foreach`처럼 문법이 사용자의 코드를 부르는 자리)이 하나라도 있으면 테스트 프로젝트의 선언 전체를 요약해 코드 해시에 더한다. 이름으로 쓴 것은 지금처럼 그 이름의 선언만 넣는다. 암시적 변환은 인자를 넘기는 모든 자리에 있을 수 있어, 프로젝트의 변환 연산자만 넣는다.

**이유:** 문법마다 부르는 멤버를 표에 하나씩 더하는 방법은 문법이 늘 때마다 구멍이 남는다([Q515](#q515)). 형식을 모르는 값에만 걸리므로, 형식을 적으면 기록이 덜 낡는다.

**배경:** PR #291의 검토가 틀린 "증명됨"을 찾았다. 생성된 코드가 준 값에 쓴 `operator +`를 약하게 고쳐도 옛 red 기록이 그대로 맞았다.

**검토한 안**

- **택함:** 전체를 요약해 더한다
- **버림:** 문법마다 부르는 멤버를 찾는다
  - 이유: 문법이 늘 때마다 구멍이 남는다
- **버림:** 등록하지 않고 빌드를 멈춘다
  - 이유: 생성된 코드를 `var`로 받는 흔한 테스트가 막힌다

**관계**

- 참고한 결정: [Q515](#q515), [Q640](#q640)
- 이슈와 PR: [#205](https://github.com/hhko/Proofmark/issues/205)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q650"></a>
## Q650. 엔진에 묻는 자리는 빌드에 맞춘다

`지금 유효` · 2026-12-30 · 0.1.0 · 위임받아 에이전트가 정함(메인테이너가 결정을 맡겼다. 메인 에이전트가 정했다.)

**질문:** 고쳐 쓴 메서드에서 엔진에 묻는 일을 어디에 두어야 스택과 시간이 함께 줄까?

**결정:** 최적화한 빌드에서는 작은 메서드로 빼고, Debug 빌드에서는 메서드 안에 둔다. 할 일은 인자로 넘기지 않고 스레드마다 둔 자리에 맡긴다.

**이유:** 두 빌드가 서로 다른 까닭으로 느려져, 한 가지로는 둘을 다 줄이지 못한다.

**배경:** 답을 바꾸는 일을 밖으로 옮기며([Q638](#q638)) 재었다. 묻는 일까지 밖에 두면 Debug의 부름이 느려진다. 안에 두면 .NET이 최적화한 재귀를 이어 붙이지 못해 층이 두 배로 는다.

**검토한 안**

- **택함:** 빌드에 맞춰 나눈다
- **버림:** 늘 작은 메서드에 둔다
  - 이유: Debug에서 부를 때마다 더 든다
- **버림:** 늘 메서드 안에 둔다
  - 이유: 최적화한 재귀의 층이 두 배로 는다

**관계**

- 참고한 결정: [Q638](#q638)
- 이슈와 PR: [#316](https://github.com/hhko/Proofmark/issues/316)

[색인으로](README.md)

<a name="q652"></a>
## Q652. 도구가 `obj/`에 쓴 소스는 `using`만 전체 요약에 넣는다

`지금 유효` · 2026-12-30 · 0.1.0 · 위임받아 에이전트가 정함(메인테이너가 결정을 맡겼다. 메인 에이전트가 정했다.)

**질문:** 테스트 프로젝트 전체를 해시에 넣을 때([Q649](#q649)), 컴퓨터마다 다르게 만들어지는 소스까지 넣어야 할까?

**결정:** 경로에 `obj/` 폴더가 있고 머리에 `<auto-generated`가 있는 파일은 `using`만 요약에 넣는다. 이름으로 짚은 것은 지금처럼 그 파일의 선언도 넣는다. 사용자가 그 머리말을 손으로 단 파일은 `obj/` 밖에 있으므로 모두 넣는다.

**이유:** `using`이 바뀌면 확장 메서드가 오는 곳이 바뀔 수 있어 그것은 넣는다. gRPC처럼 `obj/`에 만든 코드의 연산자가 바뀌는 것은 놓치는데, 다른 생성기의 출력이 바뀌는 것과 같은 한계다(#330).

**배경:** xUnit v3는 진입점 소스를 `obj/`에 쓰는데, 네임스페이스의 끝이 프로젝트마다 다르다. 커밋 해시를 적는 버전 도구도 있다. 그대로 넣으면 개발자가 남긴 red 기록이 CI에서 늘 낡는다.

**검토한 안**

- **택함:** `using`만 넣는다
- **버림:** 모두 넣는다
  - 이유: 컴퓨터마다 해시가 달라져 기록이 늘 낡는다
- **버림:** `obj/`의 파일은 보지 않는다
  - 이유: `using`이 바뀌어 다른 확장 메서드가 불려도 모른다

**관계**

- 이 결정이 일부를 바꾼 것: [Q649](#q649)
- 이슈와 PR: [#205](https://github.com/hhko/Proofmark/issues/205)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q653"></a>
## Q653. Windows 밖에서는 끝나지 않는 사례를 강제로 끊지 않는다

`지금 유효` · 2026-12-30 · 0.1.0 · 위임받아 에이전트가 정함(메인테이너가 결정을 맡겼다. 메인 에이전트가 정했다.)

**질문:** 끝나지 않는 사례를 끊다가 프로세스 전체를 멈추게 하지 않으려면 무엇을 버려야 할까?

**결정:** Linux와 macOS에서는 스레드를 깨우기만 하고 강제로 끊지 않는다. 깨워도 끝나지 않으면 그 프로세스를 끝내고, 나머지 property는 새 프로세스에서 돌린다. Windows에서는 지금처럼 강제로 끊는다.

**이유:** 멈춘 프로세스는 1분 뒤에야 CLI가 끝내고, 그 안의 property가 모두 증명을 잃는다. 프로세스를 끝내고 새로 띄우면 시간만 더 든다.

**배경:** Linux에서 판정하는 프로세스가 1,296번에 다섯 번 통째로 멈췄다. .NET만 쓴 프로그램에서도, 기다리는 스레드를 강제로 끊으면 .NET이 기다림을 맡기는 잠금 하나가 잡힌 채 남아 모든 기다림이 멈췄다. 깨우기만 하면 54,395번 되풀이해도 멈추지 않았다.

**검토한 안**

- **택함:** Windows 밖에서는 강제로 끊지 않는다
- **버림:** 기다리는 스레드만 강제로 끊지 않는다
  - 이유: 확인한 뒤 끊기 전에 기다리기 시작할 수 있고, 1,296번에 여덟 번 멈췄다
- **버림:** 지금처럼 강제로 끊는다
  - 이유: 드물게 프로세스 전체가 멈춘다

**관계**

- 참고한 결정: [Q548](#q548), [Q602](#q602)
- 이 결정을 참고한 것: [Q656](#q656)
- 이슈와 PR: [#246](https://github.com/hhko/Proofmark/issues/246)

[색인으로](README.md)

<a name="q656"></a>
## Q656. 깨우는 예외에서는 엔진의 알림이 아무것도 기다리지 않는다

`지금 유효` · 2026-12-30 · 0.1.0 · 위임받아 에이전트가 정함(메인테이너가 결정을 맡겼다. 메인 에이전트가 정했다.)

**질문:** 끝나지 않는 사례를 깨울 때 프로세스 전체가 멈추지 않으려면 엔진의 예외 알림이 무엇을 하지 말아야 할까?

**결정:** .NET이 예외를 던질 때마다 부르는 엔진의 알림은, 깨우는 예외(`ThreadInterruptedException`)이면 곧바로 돌아온다. 그래서 그 예외가 어느 property의 것인지는 적지 않는다.

**이유:** 주인을 적지 않으면, 앱의 배경 스레드가 이 예외로 끝날 때 그때 돌던 property가 모두 증명을 잃는다(#246). 그래도 프로세스가 통째로 멈춰 모두 잃는 것보다 적게 잃는다.

**배경:** Windows 밖의 .NET은 깨운 스레드에서 기다림을 맡은 잠금을 쥔 채 그 예외를 던진다. 알림이 그때 다른 잠금을 기다리면 프로세스의 모든 기다림이 멈춘다. 바쁜 Linux에서 5,760번에 56번 멈췄고, 고친 뒤에는 한 번도 멈추지 않았다.

**검토한 안**

- **택함:** 깨우는 예외는 적지 않고 돌아온다
- **버림:** 알림이 잠금 없이 적게 고친다
  - 이유: .NET의 표(`ConditionalWeakTable`) 안에도 잠금이 있어 다 없애지 못한다
- **버림:** 깨우지 않고 바로 프로세스를 끝낸다
  - 이유: 기다리는 사례 하나 때문에 호스트를 늘 다시 띄워 느려진다

**관계**

- 참고한 결정: [Q586](#q586), [Q653](#q653)
- 이슈와 PR: [#246](https://github.com/hhko/Proofmark/issues/246)

[색인으로](README.md)

<a name="q658"></a>
## Q658. 새 판정은 테스트의 종류별로 나눠 켠다

`일부 바뀜` · 2026-12-30 · 0.1.0 · 위임받아 에이전트가 정함(메인테이너가 결정을 맡겼다. 메인 에이전트가 정했다.)

> **일부를 바꾼 결정:** [Q663](#q663) 걸어 다니는 골격을 테스트의 종류로 셋으로 나눈다

**질문:** 부품을 병합해도 이슈가 닫히지 않는다면, 새 판정을 어떤 단위로 켜야 할까?

**결정:** 계산만 하는 테스트, 파일과 DB를 쓰는 테스트, 서버와 웹을 쓰는 테스트의 순서로 켠다. 아직 켜지 않은 종류는 증명하지 않고 까닭을 알린다. 켤 때마다 그 종류의 시간 표를 보이고 승인받는다. 0.1.0은 모두 켠 뒤에 낸다.

**이유:** 켠 종류는 main의 실제 명령으로 확인하고 이슈를 닫을 수 있다. 범위는 줄지 않고 순서만 바뀐다.

**배경:** 마지막 PR 하나가 한꺼번에 켜는 계획이었다. 열린 이슈 48개 가운데 36개가 그 PR을 기다리고, #294는 50,859줄이 되었다.

**검토한 안**

- **택함:** 종류별로 나눠 켠다
- **버림:** 마지막 PR 하나로 켠다
  - 이유: 그때까지 이슈를 닫을 수 없고, 문제가 마지막에 몰려 나온다
- **버림:** 0.1.0의 범위를 줄인다
  - 이유: 메인테이너가 시간 제약 없이 완료하라고 했다

**관계**

- 참고한 결정: [Q609](github.md#q609), [Q618](github.md#q618), [Q636](#q636)
- 이슈와 PR: [#275](https://github.com/hhko/Proofmark/issues/275)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q663"></a>
## Q663. 걸어 다니는 골격을 테스트의 종류로 셋으로 나눈다

`지금 유효` · 2026-12-30 · 0.1.0 · 메인테이너가 정함(메인테이너가 정했다. 이슈는 메인 에이전트가 나눴다.)

**질문:** 목표에 필요한 일만 남기면 0.1.0은 무엇을 증명해야 할까?

**결정:** 0.1.0은 계산만 하는 테스트를 증명한다. 파일과 DB를 쓰는 테스트, 서버와 웹을 쓰는 테스트는 뒤의 두 마일스톤으로 옮긴다. "두 번 해도 같다"(#282)도 옮긴다. 0.1.0은 아직 다루지 않는 테스트를 틀린 코드로 돌리지 않고, 까닭과 함께 증명하지 않는다.

**이유:** 메인테이너가 목표 자체가 너무 큰 것은 아닌지 물었고, 나누자는 권고를 받아들였다. DB와 웹 앱을 0.1.0에 넣자고 한 앞의 답은 순서가 바뀐다.

**배경:** 0.1.0의 목표는 요구사항 하나가 증명되는 길인데 파일, DB, 서버, 웹과 드문 호출까지 넣어 이슈가 줄지 않았다. 열린 48개 가운데 18개는 없어도 목표를 이룬다.

**검토한 안**

- **택함:** 셋으로 나눈다
- **버림:** 모두 0.1.0에 둔다
  - 이유: 일이 줄지 않고, 요구사항 하나의 길도 열리지 않는다
- **버림:** 파일과 웹을 다루지 않는다
  - 이유: 실제 프로젝트에서 쓸 수 없다

**관계**

- 이 결정이 일부를 바꾼 것: [Q658](#q658)
- 참고한 결정: [Q532](#q532), [Q661](repository.md#q661)
- 이 결정을 참고한 것: [Q664](release.md#q664), [Q665](repository.md#q665), [Q666](#q666), [Q669](#q669), [Q684](#q684), [Q685](mission.md#q685), [Q694](#q694), [Q701](#q701), [Q704](mission.md#q704)
- 이슈와 PR: [#45](https://github.com/hhko/Proofmark/issues/45), [#236](https://github.com/hhko/Proofmark/issues/236), [#279](https://github.com/hhko/Proofmark/issues/279), [#282](https://github.com/hhko/Proofmark/issues/282)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`ssot/release-criteria.json`](../../ssot/release-criteria.json)

[색인으로](README.md)

<a name="q666"></a>
## Q666. 아직 다루지 않는 property는 남은 작업(2)으로 알린다

`지금 유효` · 2026-12-30 · 0.1.0 · 위임받아 에이전트가 정함(메인테이너가 메모를 전했다. 메인 에이전트가 정했다.)

**질문:** 파일, DB, 서버, 웹을 쓰는 property가 있으면 `proofmark test`는 무엇으로 끝나야 할까?

**결정:** 종료 코드 2(남은 작업)로 끝난다. 실패(1)나 통과(0)로 바꾸지 않는다. 리포트는 "이 판이 아직 다루지 않는다"는 까닭을 틀린 코드를 거부하지 못한 property와 나눠 보이고, README에 이 범위와 CI에서 2를 다루는 법을 적는다.

**이유:** 0은 증명하지 않은 것을 증명된 것으로 보이게 하고, 1은 틀린 것이 없는데 틀렸다고 말한다. 2는 지금도 증명되지 않은 property가 있을 때의 코드다.

**배경:** 걸어 다니는 골격이 계산만 하는 property로 좁아져, 맞게 쓴 DB property도 뒤의 두 마일스톤까지 증명되지 않는다.

**검토한 안**

- **택함:** 2로 끝내고 까닭을 나눈다
- **버림:** 0으로 끝내고 경고만 한다
  - 이유: 증명되지 않은 것이 통과로 보인다
- **버림:** 1로 끝낸다
  - 이유: 사용자의 테스트가 틀린 것으로 보인다

**관계**

- 참고한 결정: [Q507](#q507), [Q663](#q663)
- 이 결정을 참고한 것: [Q669](#q669), [Q701](#q701)
- 이슈와 PR: [#45](https://github.com/hhko/Proofmark/issues/45)
- 인용한 파일: [`src/collab/src/FreshRuns.cs`](../../src/collab/src/FreshRuns.cs), [`src/collab/src/JudgedBuilds.cs`](../../src/collab/src/JudgedBuilds.cs), [`src/collab/src/Rejection.cs`](../../src/collab/src/Rejection.cs), [`src/collab/tests/Proofmark.Cli.Tests/RejectionReportTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/RejectionReportTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/RejectionTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/RejectionTests.cs)

[색인으로](README.md)

<a name="q669"></a>
## Q669. 틀린 코드의 프로세스에서는 테스트 프레임워크를 시작하지 않는다

`지금 유효` · 2026-12-30 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 계산만 하는 property를 틀린 코드로 다시 돌리는 데 테스트 프레임워크가 필요할까?

**결정:** 필요 없다. 앱의 Main을 부르지 않고, 계산만 한다고 확인한 property의 메서드만 새 인스턴스로 부른 뒤 끝낸다. 원래 코드의 첫 실행은 지금처럼 프레임워크로 한다.

**이유:** 시제품(2026-12-30, Windows)에서 네 도구의 property 178개가 맞는 구현에서 통과하고 틀린 구현에서 단언으로 실패했다. 준비 코드와 보통 테스트의 파일은 생기지 않았다. 프로세스 하나에 0.6\~1.1초에서 0.2\~0.3초로 줄었다.

**배경:** 본문이 계산뿐이어도 준비 코드, 픽스처, 특성, 보통 테스트가 파일을 쓰면 틀린 코드가 사용자의 파일을 바꾼다. 이런 코드는 모두 프레임워크가 부르고, 분석으로 하나씩 막으면 빠지는 것이 생긴다.

**검토한 안**

- **택함:** 프레임워크를 시작하지 않고 메서드만 부른다
- **버림:** 준비 코드와 픽스처도 분석한다
  - 이유: 도구마다 부르는 길이 달라 빠뜨리면 틀린 코드가 파일을 바꾼다
- **버림:** 낮은 권한으로 파일을 막는다
  - 이유: Linux와 macOS에서 확인하지 못했고, 계산만 하는 테스트에는 필요 없다

**관계**

- 참고한 결정: [Q525](#q525), [Q663](#q663), [Q666](#q666)
- 이 결정을 참고한 것: [Q670](#q670), [Q674](#q674)
- 이슈와 PR: [#345](https://github.com/hhko/Proofmark/issues/345)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/collab/src/FreshHost.cs`](../../src/collab/src/FreshHost.cs), [`src/collab/src/FreshRuns.cs`](../../src/collab/src/FreshRuns.cs), [`src/collab/tests/Proofmark.Cli.Tests/ClosedCodeAttackTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/ClosedCodeAttackTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/ClosedCodeDangerTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/ClosedCodeDangerTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/FreshRunCleanupTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/FreshRunCleanupTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/FreshRunVerdictTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/FreshRunVerdictTests.cs)

[색인으로](README.md)

<a name="q670"></a>
## Q670. 준비 코드가 있는 클래스의 property만 뺀다

`지금 유효` · 2026-12-30 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 어셈블리에 준비 코드가 하나 있으면 그 안의 property를 모두 빼야 할까?

**결정:** 아니다. 제 클래스나 기반 클래스에 준비 코드가 있거나, 제 메서드에 모르는 특성이 있는 property만 뺀다. 빠진 것은 까닭과 함께 남은 작업으로 알린다. 어셈블리의 준비가 있어야 통과하는 property는 원래 코드로 바로 불렀을 때 실패하므로 증명하지 않는다.

**이유:** 준비가 필요한 property가 증명되지 않는 것은 시제품에서 보지 않았다. 켜기 전에 시험으로 확인한다. 준비 코드가 계산뿐인 property를 돌리는 일은 뒤로 미룬다.

**배경:** 어셈블리의 준비 코드는 흔하다. 하나 때문에 모두 빼면 실제 프로젝트가 통째로 증명되지 않는다. 프레임워크를 시작하지 않으므로 그 코드는 돌지 않는다.

**검토한 안**

- **택함:** 클래스마다 본다
- **버림:** 어셈블리마다 본다
  - 이유: 준비 코드 하나가 모든 property의 증명을 막는다
- **버림:** 준비 코드를 우리가 차례로 부른다
  - 이유: 도구마다 차례와 뜻이 달라 흉내가 틀리면 판정이 틀린다

**관계**

- 참고한 결정: [Q669](#q669)
- 이 결정을 참고한 것: [Q674](#q674), [Q683](#q683)
- 이슈와 PR: [#345](https://github.com/hhko/Proofmark/issues/345)
- 인용한 파일: [`src/collab/src/ClosedCode.cs`](../../src/collab/src/ClosedCode.cs), [`src/collab/src/FreshRuns.cs`](../../src/collab/src/FreshRuns.cs), [`src/collab/tests/Proofmark.Cli.Tests/ClosedCodeScopeTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/ClosedCodeScopeTests.cs)

[색인으로](README.md)

<a name="q673"></a>
## Q673. 계산만 하는 property는 틀린 코드마다 새 프로세스에서 부른다

`일부 바뀜` · 2026-12-30 · 0.1.0 · 위임받아 에이전트가 정함(검토가 문제 둘을 더 찾은 뒤 메인 에이전트가 방법을 다시 묻고, 구현 에이전트가 시제품으로 견줬다.)

> **일부를 바꾼 결정:** [Q687](#q687) 끊긴 실행은 거부로 세지 않을 뿐이고 property를 빼지 않는다

**질문:** 계산만 하는 property에, 한 프로세스에서 틀린 코드와 원래 코드를 바꾸고 되돌리는 일이 필요한가?

**결정:** 필요 없다. 틀린 코드마다 제품 DLL의 사본을 만들고, 새 프로세스에서 테스트 프레임워크 없이 property의 메서드만 부른다. 끝나지 않거나 메모리를 다 쓰면 프로세스를 끝내고, 그 property는 증명하지 않는다. 한 프로세스에서 바꾸는 방식(PR #344)은 파일과 DB를 다루는 다음 마일스톤에서 다시 본다.

**이유:** Windows에서 시제품으로 견줬다. 끝나지 않는 재귀, 메모리를 늘리는 것의 이웃, 틀린 값을 기다리는 정적 생성자, 받아 둔 답에서 새 방식만 맞게 갈랐고, 준비에서 받아 둔 제품의 답만 보는 property는 새 방식만 증명하는데, 그 답이 틀리면 정말 거부한다. 두 방식이 모두 틀리는 모양은 남아 있다. property 200개짜리 앱은 `dotnet test` 뒤에 0.9초가 더 들었다. 작은 앱 넷은 7\~9초로 지금 방식보다 느린데, 프로세스 21개 가운데 19개가 하나씩 다시 확인하는 것이다. 정적 생성자가 20초 걸리는 앱은 305초가 걸려, 전체 시간의 한도가 필요하다.

**배경:** 한 프로세스에서 끊고 되돌리는 코드에서 문제가 되풀이해 나왔다. 엔진이 재귀를 예외로 끊으면 본문이 그것을 잡아 약한 property가 증명됐고, 오래 걸리는 맞는 정적 생성자를 끊어 증명을 잃었다. 새 프로세스에는 끊고 되돌리는 코드가 없어 이런 문제가 나오지 않는다.

**검토한 안**

- **택함:** 틀린 코드마다 새 프로세스를 띄운다
- **버림:** 한 프로세스에서 바꾸고 되돌린다
  - 이유: 제품 코드 약 2,300줄을 지켜야 하고, 고칠 때마다 새 문제가 나왔다
- **버림:** 한 프로세스 방식의 문제를 하나씩 막는다
  - 이유: 엔진이 본문 안에서 예외를 던지는 한 본문이 그것을 잡을 수 있다

**관계**

- 참고한 결정: [Q536](#q536), [Q543](#q543), [Q546](#q546), [Q609](github.md#q609)
- 이 결정을 참고한 것: [Q675](measurement.md#q675), [Q689](#q689)
- 이슈와 PR: [#343](https://github.com/hhko/Proofmark/issues/343), [#345](https://github.com/hhko/Proofmark/issues/345), [#246](https://github.com/hhko/Proofmark/issues/246)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q674"></a>
## Q674. 순서와 시간이 보이는 property는 첫 마일스톤에서 고르지 않는다

`일부 바뀜` · 2026-12-30 · 0.1.0 · 위임받아 에이전트가 정함(구현 에이전트가 두 방법을 시제품으로 재고 깨는 모양을 찾은 뒤, 메인 에이전트가 막기를 그만두고 고르는 범위를 좁혔다.)

> **일부를 바꾼 결정:** [Q692](#q692) 생성자가 띄운 일은 막지 않고, 때가 되면 취소되는 토큰만 막는다

**질문:** 답이 아니라 순서나 시간만 보는 약한 property가 증명되는 것을 어떻게 막을까?

**결정:** 처음부터 고르지 않는다. 테스트 코드가 작업을 얻는 부름은 그 자리에서 곧장 기다리거나 그대로 돌려줘야 한다. 시계를 보거나 스레드를 띄우는 것, 부르는 제품의 생성자나 정적 생성자가 일을 띄워 두는 것도 고르지 않는다. 메서드 하나만 틀리게 한 코드의 거부는 증명으로 세지 않는다.

**이유:** Windows의 시제품에서 고르기를 쟀다. 떠올린 약한 모양 47개가 모두 걸렸고, 흔한 앱 넷의 맞는 property 178개에서 순서 규칙이 더 뺀 것은 없다. 빠지는 맞는 모양은 `var t = 제품(a)`로 받아 두고 나중에 기다리는 것, `Task.WhenAll`, 제품이 끝났다고 할 때까지 도는 반복, 제품의 재귀다.

**배경:** 틀린 코드는 바로 끝나므로 순서와 시간이 달라지고, "아직 끝나지 않았다"만 단언해도 거부된다. 함께 도는 것이 없으면 순서를 볼 수 없다. 메서드 하나만 틀리게 하면 제품이 띄워 둔 원래 일이 함께 돌아 다시 보인다.

**검토한 안**

- **택함:** 순서와 시간이 보이는 것은 까닭을 알리고 고르지 않는다
- **버림:** 늦게 끝나는 틀린 코드로 한 번 더 돌린다
  - 이유: 동기 제품과 다른 스레드의 경주, 두 작업이 끝나는 순서를 막지 못하고, 스레드를 막고 기다리는 맞는 것이 교착됐다
- **버림:** 원래 본문을 돌리고 답만 바꿔 다시 본다
  - 이유: 부작용만 단언하는 맞는 property를 잃고 코드가 100줄쯤 더 든다

**관계**

- 참고한 결정: [Q669](#q669), [Q670](#q670)
- 이 결정을 참고한 것: [Q683](#q683), [Q686](#q686), [Q688](#q688)
- 이슈와 PR: [#350](https://github.com/hhko/Proofmark/issues/350), [#345](https://github.com/hhko/Proofmark/issues/345), [#268](https://github.com/hhko/Proofmark/issues/268)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/collab/src/ClosedCode.Order.cs`](../../src/collab/src/ClosedCode.Order.cs), [`src/collab/src/FreshRuns.cs`](../../src/collab/src/FreshRuns.cs), [`src/collab/src/PlannedProperty.cs`](../../src/collab/src/PlannedProperty.cs), [`src/collab/tests/Proofmark.Cli.Tests/ClosedCodeAttackTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/ClosedCodeAttackTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/ClosedCodeOrderTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/ClosedCodeOrderTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/ClosedCodeReachTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/ClosedCodeReachTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/FreshRunVerdictTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/FreshRunVerdictTests.cs)

[색인으로](README.md)

<a name="q683"></a>
## Q683. 우연한 증명은 값이 언제 정해지는지로 갈라 막는다

`지금 유효` · 2026-12-31 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 실행할 때마다 달라지는 값에 기대는 약한 property가 우연히 증명되는 것을 어떻게 막을까?

**결정:** 값이 언제 정해지는지로 가른다. 부를 때마다 새로 정해지는 값(난수, 새 GUID)에 닿는 property는 원래 코드와 틀린 코드를 번갈아 20번 돌린다. 원래 코드가 모두 통과하고 틀린 코드가 모두 단언으로 실패할 때만 거부로 센다. 프로세스마다 하나로 정해지는 값(글의 해시, 그 차례로 늘어서는 컬렉션, 정적 필드에 담아 둔 난수)이 답에 드러날 수 있으면 고르지 않고 까닭을 알린다. 어느 것도 읽지 않는 property는 되풀이하지 않는다.

**이유:** GitHub에서 판정을 백만 번씩 쟀다. 8번 되풀이는 Windows에서 43번, Ubuntu에서 28번 틀리게 증명했고, 20번은 한 번도 없었다. 맞는 property 다섯은 증명을 잃지 않았고, 20번은 하나에 0.2밀리초가 안 들었다. 프로세스마다 하나인 값은 되풀이로 드러나지 않는다. 정적 필드에 난수를 담은 약한 property 둘은 20번으로도 240번 가운데 60번과 58번 증명됐다. 이 규칙으로 우리 앱의 맞는 property 686개는 하나도 빠지지 않고, 널리 쓰는 라이브러리 29개에서는 고를 수 있는 공개 메서드의 1.0\~1.4%가 빠진다.

**배경:** 절반의 확률로 실패하는 약한 property를 200번 재니 구현에서 통과한 91번 가운데 16번이 증명됐다. 7번 되풀이하면 많아야 0.4%라는 셈([Q585](#q585))은 재어 보지 않은 것이었다. 새 프로세스에서 7번 되풀이해도 약한 property 둘이 한 번씩 증명됐다.

**검토한 안**

- **택함:** 값이 언제 정해지는지로 갈라, 되풀이하거나 고르지 않는다
- **버림:** 달라지는 값에 닿는 property는 모두 고르지 않는다
  - 이유: 새 GUID를 만드는 흔한 코드가 증명을 잃는다
- **버림:** 모든 property를 20번 되풀이한다
  - 이유: 달라지는 값이 없는 앱도 네 배 느려지고, 프로세스마다 하나인 값은 그래도 막지 못한다
- **버림:** 새 프로세스에서 7번 되풀이한다
  - 이유: 재어 보니 틀린 증명이 나왔다

**관계**

- 이 결정이 일부를 바꾼 것: [Q585](#q585)
- 참고한 결정: [Q517](#q517), [Q518](#q518), [Q525](#q525), [Q665](repository.md#q665), [Q670](#q670), [Q674](#q674)
- 이슈와 PR: [#268](https://github.com/hhko/Proofmark/issues/268), [#362](https://github.com/hhko/Proofmark/issues/362)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q684"></a>
## Q684. 두 테스트로 나눠 쓴 정렬도 첫 마일스톤에서 증명한다

`일부 바뀜` · 2026-12-31 · 0.1.0 · 메인테이너가 정함(마일스톤은 메인테이너가 정했고, 제자리 정렬까지 풀 코드의 모양은 맡아 정했다)

> **일부를 바꾼 결정:** [Q686](#q686) 더하는 틀린 코드는 받은 값에서 셈한 엉뚱한 답으로 한다

**질문:** 빈 목록에서도 참인 맞는 property를 어느 마일스톤에서 증명할까?

**결정:** 첫 마일스톤에서다. 기본 틀린 코드를 모두 통과한 property에만 코드 하나를 더 돌린다: 목록을 돌려주는 메서드는 받은 것을 그대로 돌려주고, 제자리에서 고치는 메서드는 받은 목록을 지운다. 원소 하나를 돌려주는 코드와 "두 번 해도 같다"는 v0.1.1에 둔다. 요구사항이 기본 틀린 코드를 모두 거부해야 하는 조건은 그대로다.

**이유:** 이 도구가 내놓는 것은 증명이다. 정렬은 처음 써 보는 예제로 흔한데, 완전한 요구사항을 쓴 사람이 "증명 아님"을 보면 판정을 믿기 어렵다. 없어도 네 사례는 보일 수 있어 [Q665](repository.md#q665)의 첫 원칙으로는 받지 않을 일이지만, 메인테이너가 목표의 뜻을 넓혔다. 늘어나는 일은 이슈 하나와 PR 하나이고, 지금 속도로 4\~8시간으로 어림한다.

**배경:** "오름차순이다"와 "원소가 그대로다"를 함께 쓰면 정렬의 완전한 요구사항이다. 그런데 목록을 돌려주는 메서드의 기본 틀린 코드는 빈 목록이고, 빈 목록은 늘 오름차순이다. 둘을 한 테스트에 쓰면 증명되고, 나눠 쓰면 앞의 것이 증명되지 않는다. 제자리에서 정렬하는 메서드는 거꾸로다: 아무것도 하지 않는 코드가 원소를 그대로 두어 뒤의 것이 증명되지 않는다.

**검토한 안**

- **택함:** 나눠 쓴 정렬까지 v0.1.0에서 증명한다
- **버림:** 예제만 v0.1.0에 넣고 코드는 v0.1.1에서 더한다
  - 이유: 새 PR이 없다. 나눠 쓴 정렬은 까닭과 함께 증명을 잃고, 고치는 법을 README에 적는다
- **버림:** 원소 하나를 돌려주는 코드와 "두 번 해도 같다"까지 함께 넣는다
  - 이유: 정렬에 필요하지 않은 일이 는다

**관계**

- 참고한 결정: [Q537](#q537), [Q599](#q599), [Q663](#q663), [Q665](repository.md#q665)
- 이 결정을 참고한 것: [Q694](#q694), [Q714](#q714)
- 이슈와 PR: [#368](https://github.com/hhko/Proofmark/issues/368), [#366](https://github.com/hhko/Proofmark/issues/366)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`ssot/release-criteria.json`](../../ssot/release-criteria.json)

[색인으로](README.md)

<a name="q686"></a>
## Q686. 더하는 틀린 코드는 받은 값에서 셈한 엉뚱한 답으로 한다

`일부 바뀜` · 2026-12-31 · 0.1.0 · 위임받아 에이전트가 정함

> **일부를 바꾼 결정:** [Q714](#q714) 엉뚱한 답은 제품의 객체를 만들지도 바꾸지도 않는다

**질문:** 기본 틀린 코드를 모두 통과한 property에 더할 틀린 코드는 어떤 모양이어야 할까?

**결정:** 받은 값의 내용에서 셈한 엉뚱한 답을 내는 코드이고, 사례마다 다른 코드를 쓴다. 한 코드에서는 같은 메서드가 같은 값을 받으면 언제 어디서나 같은 답을 내고, 메서드가 다르면 답도 다르다. 떨어진 사례를 그 코드로 처음부터 다시 돌려도 단언으로 떨어질 때만 거부로 센다. 답이 없는 메서드는 받은 목록과 자기 상태를 엉뚱하게 바꾸고, 답이 있는 메서드는 받은 것을 건드리지 않는다. 제품에 있는 형식의 값만 새로 만들고, .NET과 다른 패키지의 형식은 그 형식의 규칙을 지키는 값만 쓴다. 이 코드의 거부는 property마다 하나 이상 거부해야 하는 조건만 채운다. 원소 하나를 돌려주는 코드(#366)와 조금 바꾼 답(#282)은 따로 만들지 않고, 이 코드로 풀리는지 켠 뒤에 재어 닫는다.

**이유:** 시제품으로 seed 20개에서 쟀다. 맞는 property 121개 가운데 기본 둘로 증명되는 것은 38개, 받은 것을 그대로 돌려주는 코드를 더하면 63개, 엉뚱한 답을 더하면 119개다. 남는 둘은 답을 보지 않는 것이다. 결과를 제대로 보지 않는 62개에서 새로 거부된 것은 둘이고, 둘 다 구현하지 않은 메서드를 부르는 것이라 빈 값이 아닌 답을 한 번은 내야 한다는 조건이 막는다. 메서드마다 답이 같으면 느린 계산과 빠른 계산을 견주는 맞는 것이 통과한다. 코드 하나를 고정하면 넣을 값이 몇 가지뿐인 맞는 것 여섯이 코드 64개 가운데 17\~57개에서만 거부된다. 사례마다 코드를 바꾸면 앞 사례의 답을 담아 두고 견주는 약한 것 둘이 떨어지는데, 그 사례만 처음부터 다시 돌리면 떨어지지 않아 거부로 세지 않는다. 답이 있는 메서드가 받은 목록까지 바꾸게 했을 때는 "같은 것을 두 번 불러도 같다" 같은 약한 것 넷이 거부로 세어져 뺐다.

**배경:** 정렬을 둘로 나눠 써도 증명하려고([Q684](#q684)) 받은 것을 그대로 돌려주는 코드와 받은 목록을 지우는 코드를 더하기로 했었다. 그것으로는 정렬 밖의 흔한 모양이 남는다: 개수나 길이만 보는 것, 두 번 해도 같은 것, 순서를 바꿔도 같은 것.

**검토한 안**

- **택함:** 받은 값에서 셈한 엉뚱한 답, 사례마다 다른 코드
- **버림:** 받은 값에서 셈한 엉뚱한 답, 코드 하나
  - 이유: 넣을 값이 몇 가지뿐인 맞는 property가 우연히 통과한다
- **버림:** 받은 것을 그대로 돌려주거나 지운다([Q684](#q684)에 적은 것)
  - 이유: 정렬만 풀리고 흔한 다른 모양이 남는다
- **버림:** 모양마다 틀린 코드를 하나씩 더한다(원소 하나, 조금 바꾼 답)
  - 이유: 돌리는 횟수가 그만큼 늘고, 새 모양이 나올 때마다 다시 더해야 한다
- **버림:** 답이 있는 메서드도 받은 것을 바꾼다
  - 이유: 약한 property가 거부로 세어진다

**관계**

- 이 결정이 일부를 바꾼 것: [Q684](#q684)
- 참고한 결정: [Q537](#q537), [Q627](#q627), [Q674](#q674), [Q676](mission.md#q676)
- 이 결정을 참고한 것: [Q706](#q706)
- 이슈와 PR: [#368](https://github.com/hhko/Proofmark/issues/368), [#366](https://github.com/hhko/Proofmark/issues/366), [#282](https://github.com/hhko/Proofmark/issues/282)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`ssot/release-criteria.json`](../../ssot/release-criteria.json)

[색인으로](README.md)

<a name="q687"></a>
## Q687. 끊긴 실행은 거부로 세지 않을 뿐이고 property를 빼지 않는다

`지금 유효` · 2026-12-31 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 틀린 코드 하나에서 끝나지 않거나 메모리를 다 써서 끊긴 property는 언제나 증명되지 않아야 할까?

**결정:** 아니다. 끊긴 실행은 거부로 세지 않고 까닭을 리포트에 적는다. 다른 틀린 코드를 단언으로 거부했고, 같은 요구사항의 property가 합쳐 기본 틀린 코드를 모두 거부했으면 증명됨이다.

**이유:** 끊겼다는 것은 그 틀린 코드에 대한 답을 얻지 못했다는 뜻이고, 단언이 약하다는 뜻이 아니다. 하나도 거부하지 못했으면 지금 규칙으로도 증명되지 않으므로 틀린 증명은 늘지 않는다.

**배경:** [Q673](#q673)은 끊긴 property를 증명하지 않는다고 적었는데, 증명됨의 조건([Q537](#q537))은 틀린 코드를 하나 이상 거부하면 그 property의 증거가 있다고 본다. 시험을 쓰다가 두 말이 어긋나는 것을 찾았다.

**검토한 안**

- **택함:** 끊긴 실행만 세지 않는다
- **버림:** 한 번이라도 끊기면 그 property는 증명하지 않는다
  - 이유: -1을 받으면 끝나지 않는 반복문이 든 맞는 property가, 빈 값은 거부했는데도 증명을 잃는다

**관계**

- 이 결정이 일부를 바꾼 것: [Q673](#q673)
- 참고한 결정: [Q537](#q537), [Q579](cli.md#q579)
- 이 결정을 참고한 것: [Q690](#q690)
- 이슈와 PR: [#226](https://github.com/hhko/Proofmark/issues/226), [#246](https://github.com/hhko/Proofmark/issues/246)

[색인으로](README.md)

<a name="q688"></a>
## Q688. 예외로 끝난 사례는 지나가고 단언으로 떨어지는 사례를 찾는다

`지금 유효` · 2026-12-31 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 틀린 코드에서 사례 하나가 단언이 아닌 예외로 끝나면 거기서 멈춰도 될까?

**결정:** 멈추지 않는다. 그 사례는 거부로 세지 않고 지나가며, 그 property가 원래 코드에서 검사하는 사례의 수까지 단언으로 떨어지는 사례를 찾는다. 메모리의 한도에 닿은 사례는 지나가지 않고 거기서 끝난다. 하나도 없으면 까닭은 `threw`다. 원래 코드에서는 지금처럼 첫 실패에서 끝난다.

**이유:** 기본 seed는 property의 ID에서 셈하는 고정된 값이라, 처음 떨어진 사례에서 멈추면 이름만 바꿔도 판정이 바뀔 수 있다. 사례 앱에서 seed 20개로 재니 seed에 따라 답이 갈리는 property가 멈출 때 2개, 지나갈 때 0개였고 증명의 수는 같았다. 대가는 시간이다. property 200개가 백 번 모두 예외로 끝나는 앱을 다시 돌릴 때 판정이 Windows에서 12.6에서 111ms로, Ubuntu에서 19.2에서 240ms로 는다(GitHub 4코어, 프로세스 하나). 그런 앱이 얼마나 흔한지는 아직 재지 않았다.

**배경:** 증명됨의 조건([Q537](#q537))은 단언이 아닌 실패를 거부로 세지 않는다고만 적었다. 그래서 두 시제품이 다르게 다뤘다: 하나는 그 사례에서 멈추고 하나는 지나갔다.

**검토한 안**

- **택함:** 지나가고 찾는다
- **버림:** 처음 떨어진 사례에서 멈춘다
  - 이유: 판정이 사례의 차례에 달린다
- **버림:** 예외도 거부로 센다
  - 이유: 약한 property가 틀린 코드의 예외만으로 증명된다

**관계**

- 참고한 결정: [Q537](#q537), [Q579](cli.md#q579), [Q674](#q674)
- 이슈와 PR: [#226](https://github.com/hhko/Proofmark/issues/226), [#246](https://github.com/hhko/Proofmark/issues/246), [#368](https://github.com/hhko/Proofmark/issues/368)

[색인으로](README.md)

<a name="q689"></a>
## Q689. 탐색 모드의 판정은 첫 실행이 적은 seed로 한다

`지금 유효` · 2026-12-31 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 실행마다 새 seed로 도는 property(탐색 모드)를 새 프로세스에서 틀린 코드로 부를 때 어느 seed로 돌릴까?

**결정:** 사용자의 테스트 실행이 결과 파일에 적은 seed를 새 프로세스에 넘긴다. 한 세션에서 여러 번 돌았으면 리포트에 실리는 실행의 seed다. seed나 사례 수를 코드에 직접 정한 property는 적힌 대로 돈다.

**이유:** 원래 코드가 통과한 바로 그 사례로 틀린 코드를 보아야 거부가 그 property의 것이고, 리포트에 적힌 seed로 판정을 되풀이할 수 있다. 엔진이 이미 적는 값이라 seed를 셈하는 규칙을 따로 두지 않아도 된다.

**배경:** [Q606](#q606)은 틀린 코드의 실행이 사용자의 테스트와 나란히 돌던 때에 정한 것이라 두 프로세스가 묻지 않고 같은 seed를 셈하게 했다. 지금은 테스트가 끝난 뒤에 새 프로세스를 띄우므로([Q673](#q673)) 첫 실행의 seed를 이미 안다. 넘기지 않으면 새 프로세스마다 다른 무작위 사례를 돈다.

**검토한 안**

- **택함:** 첫 실행이 적은 seed를 넘긴다
- **버림:** [Q606](#q606)처럼 세션의 이름에서 셈한다
  - 이유: 같은 셈을 엔진과 CLI 두 곳에 두어야 하고, 첫 실행의 seed도 그 셈으로 바꿔야 한다
- **버림:** 탐색 모드인 property는 고르지 않는다
  - 이유: 맞는 property가 증명을 잃는다

**관계**

- 이 결정이 일부를 바꾼 것: [Q606](#q606)
- 참고한 결정: [Q537](#q537), [Q673](#q673)
- 이슈와 PR: [#226](https://github.com/hhko/Proofmark/issues/226)

[색인으로](README.md)

<a name="q690"></a>
## Q690. 스택의 바닥에 닿은 실행은 거부로 세지 않는다

`지금 유효` · 2026-12-31 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 틀린 코드에서 스택의 바닥에 닿은 실행을 property가 단언으로 바꿔 떨어지면 거부로 셀까?

**결정:** 세지 않고 까닭을 `crashed`로 적는다. property의 본문이 그 예외를 잡아 단언으로 떨어져도 그렇다. 원래 코드에서 스스로 그 예외를 만났다 잡는 맞는 property는 그대로 판정한다.

**이유:** 스택의 바닥에 닿은 것은 메모리의 한도에 닿은 것처럼 틀린 코드의 답을 얻지 못한 것이다. 답이 아니라 끝나지 않는 것을 알아챈 단언을 거부로 세면 약한 property가 증명된다.

**배경:** [Q687](#q687)은 끝나지 않는 실행과 메모리의 한도만 정했다. 끝없는 재귀를 잡아 단언으로 바꾸는 약한 property를 두 시제품이 다르게 판정했다: 하나는 증명하고 하나는 증명하지 않았다.

**검토한 안**

- **택함:** 거부로 세지 않고 까닭을 적는다
- **버림:** 단언으로 떨어졌으니 거부로 센다
  - 이유: 틀린 답을 보지 않는 약한 property가 증명된다

**관계**

- 참고한 결정: [Q537](#q537), [Q687](#q687)
- 이 결정을 참고한 것: [Q692](#q692)
- 이슈와 PR: [#226](https://github.com/hhko/Proofmark/issues/226), [#246](https://github.com/hhko/Proofmark/issues/246)

[색인으로](README.md)

<a name="q691"></a>
## Q691. 어느 프로젝트를 틀리게 했는지 앱마다 알린다

`지금 유효` · 2026-12-31 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 제품인데 Proofmark를 참조해서 틀리게 하지 않은 프로젝트를 사용자가 어떻게 알게 할까?

**결정:** 틀린 코드로 부른 테스트 앱마다, 어느 프로젝트를 틀리게 했고 어느 것을 그대로 두었는지 까닭과 함께 표준 오류에 한 줄로 적는다. 그대로 둔 프로젝트를 부르는 property도 고른다.

**이유:** 생성기를 모아 둔 테스트 프로젝트와 그런 제품을 참조만으로 가릴 수 없다. 증명됨은 틀리게 한 코드에 대한 말이므로, 무엇을 틀리게 했는지 볼 수 있어야 한다.

**배경:** [Q568](#q568)은 테스트 프레임워크를 참조하는 프로젝트를 제품에서 뺀다. 공격해 보니 제품이 Proofmark를 참조하면, 빈 답에서도 참인 약한 property가 이웃 제품의 틀린 답 덕에 증명됐다.

**검토한 안**

- **택함:** 앱마다 한 줄로 범위를 적는다
- **버림:** 그대로 둔 프로젝트를 직접 부르는 property를 고르지 않는다
  - 이유: 생성기 모음을 쓰는 흔한 property가 모두 증명을 잃는다
- **버림:** 직접 부를 때만 경고한다
  - 이유: 생성기 모음을 둔 앱마다 경고가 나온다

**관계**

- 참고한 결정: [Q518](#q518), [Q568](#q568)
- 이슈와 PR: [#226](https://github.com/hhko/Proofmark/issues/226), [#345](https://github.com/hhko/Proofmark/issues/345)

[색인으로](README.md)

<a name="q692"></a>
## Q692. 생성자가 띄운 일은 막지 않고, 때가 되면 취소되는 토큰만 막는다

`지금 유효` · 2026-12-31 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 제품의 생성자가 일을 띄워 두면 그 제품을 부르는 property를 모두 고르지 않아야 할까?

**결정:** 아니다. 부르는 제품의 생성자나 정적 생성자가 시간을 정해 취소되는 토큰을 만드는 때(시간을 받는 `CancellationTokenSource` 생성자, `CancelAfter`)만 고르지 않는다. 생성자가 스레드나 작업이나 타이머를 띄우는 제품은 고른다.

**이유:** 토큰은 제품의 코드가 아니라 .NET의 타이머가 취소하므로 틀린 코드에서도 때가 지나면 바뀐다. 타이머나 작업을 띄우고 시각을 적는 제품은 흔해서, 모두 빼면 맞는 property를 잃는다.

**배경:** [Q674](#q674)는 생성자가 일을 띄워 두는 제품을 모두 뺐다. 새 프로세스에서 불러 보니 생성자가 띄운 제품의 일도 함께 틀려져 바른 거부였다. 저절로 취소되는 토큰을 보는 약한 property는 틀린 코드 둘을 모두 거부한 것으로 나왔다.

**검토한 안**

- **택함:** 때가 되면 취소되는 토큰을 만드는 생성자만 막는다
- **버림:** 생성자가 일을 띄우는 제품을 모두 뺀다
  - 이유: 재어 보니 바른 거부였고, 배경 일을 두는 흔한 제품을 잃는다
- **버림:** 생성자를 보지 않는다
  - 이유: 저절로 취소되는 토큰을 보는 약한 property가 증명된다

**관계**

- 이 결정이 일부를 바꾼 것: [Q674](#q674)
- 참고한 결정: [Q613](#q613), [Q690](#q690)
- 이슈와 PR: [#226](https://github.com/hhko/Proofmark/issues/226), [#345](https://github.com/hhko/Proofmark/issues/345)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q694"></a>
## Q694. 생성자에만 있는 규칙도 첫 마일스톤에서 증명한다

`지금 유효` · 2026-12-31 · 0.1.0 · 메인테이너가 정함(방법은 에이전트가 시제품으로 정함)

**질문:** 생성자에만 있는 규칙을 보는 맞는 property를 언제 증명할까?

**결정:** v0.1.0에서 증명한다. 기본 틀린 코드 가운데 거부하지 못한 것이 있는 property만, 그 코드에서 생성자의 본문까지 비워 한 번 더 돌린다. 단언으로 떨어지면 그 틀린 코드를 거부한 것으로 센다.

**이유:** 공개 저장소 101개의 테스트에서 예외를 확인하는 단언 1,761개 가운데 141개(8%)가 이 모양이고, 저장소 27개에 하나 이상 있다. 시제품에서 맞는 12개가 모두 증명됐고, 약한 6개는 하나도 증명되지 않았다. 처음부터 생성자를 비우면 자동 속성의 값으로 기댓값을 셈하는 맞는 property를 잃으므로, 거부하지 못한 것에만 더 돌린다. 늘어나는 일은 이슈 하나이고 PR은 0\~1개로 어림했다.

**배경:** 틀린 코드는 테스트가 만든 상태를 지키려고 생성자를 그대로 두었다([Q613](#q613)). 그래서 `new Money(-1)`이 예외를 내는지 보는 맞는 property가 틀린 코드에서도 통과했고, 사용자가 고칠 길이 없었다.

**검토한 안**

- **택함:** v0.1.0에서, 거부하지 못한 것에만 생성자까지 비워 한 번 더 돌린다
- **버림:** README에 한계로 적고 v0.1.1에서 증명한다
  - 이유: 값 객체를 쓰는 앱의 흔한 규칙이 증명을 잃는다
- **버림:** 기본 틀린 코드에서 늘 생성자를 비운다
  - 이유: 자동 속성의 값으로 기댓값을 셈하는 맞는 property가 증명을 잃는다

**관계**

- 이 결정이 일부를 바꾼 것: [Q613](#q613)
- 참고한 결정: [Q663](#q663), [Q665](repository.md#q665), [Q684](#q684)
- 이슈와 PR: [#375](https://github.com/hhko/Proofmark/issues/375), [#226](https://github.com/hhko/Proofmark/issues/226)
- 인용한 파일: [`ssot/release-criteria.json`](../../ssot/release-criteria.json)

[색인으로](README.md)

<a name="q701"></a>
## Q701. 계산만 하는 .NET은 한계로 적지 않고 연다

`지금 유효` · 2026-12-31 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** .resx의 글이나 IPAddress를 쓰는 맞는 property를 v0.1.0에서 증명할까?

**결정:** 증명한다. .resx의 글, IPAddress, 메일 주소, 웹의 글자 변환, 색과 좌표, Claims, XML처럼 계산만 하는 멤버를 이름으로 허락한다. 같은 형식이라도 파일이나 네트워크에 닿는 멤버는 그대로 막는다. 실행 중에 코드를 만드는 Expression.Compile과 Validator는 열지 않고 까닭을 README에 적는다.

**이유:** 흔한 모양 25가지를 돌려 보니 17가지가 빠졌다. 오류 메시지를 .resx에 둔 제품은 그 메시지가 나오지 않는 property까지 모두 빠진다. 고르는 코드가 예외를 던지는 길까지 따라가기 때문이다. 이름을 더하는 일이라 PR이 늘지 않는다.

**배경:** 드문 모양으로 보고 README의 한계에 적기로 했는데, 메인테이너가 그런 테스트는 어떻게 되는지 물었다.

**검토한 안**

- **택함:** v0.1.0에서 연다
- **버림:** README에 적고 뒤로 미룬다
  - 이유: 맞는 명세가 까닭만 남기고 증명되지 않는다
- **버림:** 네임스페이스째 연다
  - 이유: 파일이나 네트워크에 닿는 멤버까지 열린다

**관계**

- 참고한 결정: [Q663](#q663), [Q666](#q666)
- 이 결정을 참고한 것: [Q705](#q705), [Q707](#q707)
- 이슈와 PR: [#226](https://github.com/hhko/Proofmark/issues/226), [#345](https://github.com/hhko/Proofmark/issues/345)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q705"></a>
## Q705. .NET의 공개 멤버는 전수 표로 한 번에 나누고 v0.1.3에 둔다

`지금 유효` · 2026-12-31 · 0.1.0 · 위임받아 에이전트가 정함(방법은 메인테이너가 제안했고, 마일스톤은 센 수를 보고 에이전트가 정했다)

**질문:** 계산만 하는 .NET 멤버를 하나씩 더하는 대신 전수를 한 번에 정의할까?

**결정:** 정의한다. 도구가 .NET의 공개 멤버를 모두 IL로 따라가 계산만, 밖에 닿음, 사람이 정함으로 나누고, 나누지 않은 멤버가 있으면 시험이 떨어지게 한다. 일은 v0.1.3의 #394에서 한다. v0.1.0에서는 이름으로 더한 #374까지만 한다.

**이유:** .NET 11의 공개 멤버 54,592개 가운데 30,051개는 어디에도 닿지 않았고 #374 뒤에도 그 가운데 13,405개를 막는다. 그러나 공개 저장소의 계산만 하는 테스트 8,391개에서 .NET 멤버 때문에 막히는 것은 #374 뒤에 88개이고, 기계가 사람의 판단 없이 바로 열 수 있는 것은 5개다. v0.1.0의 목표는 이것 없이도 이룬다.

**배경:** 막힌 테스트를 만날 때마다 이름을 더하다가, 로거와 .resx와 IPAddress가 같은 까닭으로 막힌 것을 보고 메인테이너가 전수로 정의할 수 있지 않은지 물었다.

**검토한 안**

- **택함:** 전수 표를 v0.1.3에서 만든다
- **버림:** v0.1.0에서 만든다
  - 이유: PR이 하나쯤 늘고 바로 열리는 테스트는 8,391개 가운데 5개다
- **버림:** 지금처럼 이름을 하나씩 더한다
  - 이유: 막힌 테스트를 만난 뒤에야 빠진 것을 안다

**관계**

- 참고한 결정: [Q701](#q701), [Q704](mission.md#q704)
- 이 결정을 참고한 것: [Q707](#q707), [Q713](mission.md#q713)
- 이슈와 PR: [#394](https://github.com/hhko/Proofmark/issues/394), [#226](https://github.com/hhko/Proofmark/issues/226)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`ssot/release-criteria.json`](../../ssot/release-criteria.json)

[색인으로](README.md)

<a name="q706"></a>
## Q706. 엉뚱한 답을 내는 메서드는 원래 제 필드에 쓰던 것만 상태도 바꾼다

`일부 바뀜` · 2026-12-31 · 0.1.0 · 위임받아 에이전트가 정함

> **일부를 바꾼 결정:** [Q714](#q714) 엉뚱한 답은 제품의 객체를 만들지도 바꾸지도 않는다

**질문:** 답이 있으면서 자기 상태도 바꾸는 메서드의 엉뚱한 판은 상태를 어떻게 할까?

**결정:** 원래 본문이 제 필드에 쓰는 메서드만 자기 상태도 엉뚱하게 바꾼다. 그런 메서드가 쓰는 필드는 그 형식의 어떤 엉뚱한 답을 셈할 때도 빼서, 같은 객체에 같은 것을 두 번 물으면 답이 같다. 순서만 다른 두 집합이나 사전은 같은 값으로 본다.

**이유:** 상태를 그대로 두면 "꺼내도 수량은 음수가 아니다"처럼 맞는 property가 증명을 잃는다. 모든 메서드의 상태를 바꾸거나 두 번 물은 답이 달라지면, 두 번 물어 견주기만 하는 약한 property가 증명된다. 셈한 값을 담아 두는 필드와 진짜 상태는 모양으로 가를 수 없어, 꺼낸 뒤 남은 수를 메서드로 물어 부등호로 견주는 맞는 property는 까닭과 함께 증명을 잃는다.

**배경:** [Q686](#q686)은 답이 있는 메서드가 받은 것을 건드리지 않는다고만 했고, 자기 상태는 정하지 않았다.

**검토한 안**

- **택함:** 원래 제 필드에 쓰는 메서드만 바꾼다
- **버림:** 자기 상태를 건드리지 않는다
  - 이유: 상태를 바꾸는 메서드의 맞는 property가 증명을 잃는다
- **버림:** 늘 바꾼다
  - 이유: 두 번 물어 견주기만 하는 약한 property가 증명된다

**관계**

- 참고한 결정: [Q686](#q686)
- 이슈와 PR: [#368](https://github.com/hhko/Proofmark/issues/368)

[색인으로](README.md)

<a name="q707"></a>
## Q707. .NET의 새 버전은 표로, 읽을 수 없는 코드는 선언으로 넓힌다

`지금 유효` · 2026-12-31 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** .NET 12와 새 오픈소스가 나와도 계산만 하는 코드의 목록을 고치지 않고 넓히려면 어떻게 할까?

**결정:** 셋으로 나눈다. .NET의 멤버는 버전마다 도구로 표를 만들고, 표에 없는 멤버는 막고 까닭을 알린다. 패키지는 지금처럼 IL을 따라가 스스로 판단하고 표를 만들지 않는다. IL로 알 수 없는 것은 사용자가 설정 파일로 선언한다. 여는 선언에는 까닭이 있어야 하고, 밖에 닿는다고 아는 멤버는 열 수 없으며, 선언에 기댄 증명은 리포트에 나온다. v0.1.3에서 한다.

**이유:** 이미 있던 멤버의 구현도 버전마다 바뀌므로 표 하나를 이어 쓸 수 없다. 패키지마다 표를 만들면 끝이 없고, 지금도 IL로 판단한다. 틀린 선언은 약한 property를 증명하거나 판정하는 동안 사용자의 파일을 바꿀 수 있어 여는 쪽만 제한한다.

**배경:** 메인테이너가 .NET 12와 오픈소스로 계속 늘어날 것이므로 밖에서 넓힐 수 있게 설계하고 시험하자고 했다. .NET 10.0.2에서 11.0.0으로 오며 공개 멤버가 50,522개에서 54,592개로 늘었고, 135개는 어디에도 닿지 않다가 밖에 닿게 됐다.

**검토한 안**

- **택함:** 버전마다 표, 패키지는 IL, 나머지는 선언
- **버림:** 목록을 계속 코드에 이름으로 더한다
  - 이유: 새 버전마다 막힌 테스트를 만난 뒤에야 안다
- **버림:** 무엇이든 선언으로 열 수 있게 한다
  - 이유: 파일을 지우는 코드도 판정하는 동안 돈다

**관계**

- 참고한 결정: [Q701](#q701), [Q705](#q705)
- 이 결정을 참고한 것: [Q713](mission.md#q713)
- 이슈와 PR: [#394](https://github.com/hhko/Proofmark/issues/394), [#395](https://github.com/hhko/Proofmark/issues/395)
- 인용한 파일: [`ssot/release-criteria.json`](../../ssot/release-criteria.json)

[색인으로](README.md)

<a name="q714"></a>
## Q714. 엉뚱한 답은 제품의 객체를 만들지도 바꾸지도 않는다

`지금 유효` · 2027-01-01 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 받은 값에서 셈한 엉뚱한 답이 제품의 객체도 만들고 바꿔야 할까?

**결정:** 엉뚱한 답은 수, 글, bool, enum, 날짜, 튜플과 .NET의 기본 모음, 이미 끝난 작업으로만 만든다. 원소가 제품의 형식이면 받은 값 안의 객체를 골라 쓴다. 만들 수 없으면 기본 stub의 빈 답을 낸다. 답이 없는 메서드는 받은 배열과 .NET 목록만 바꾼다. 같은 값인지는 밖에서 보이는 내용으로 정하고, 제품의 객체는 자동 속성과 공개 필드만 본다.

**이유:** 틀린 답은 틀린 본문이 실제로 돌려줄 수 있는 값이어야 한다. 모양마다 막으면 새 모양이 나올 때마다 다시 막아야 한다. 나눠 쓴 정렬을 증명하는 데는 제품의 객체가 필요 없다. 대신 제품의 객체나 상태를 보고 기본 stub 둘을 모두 통과하는 맞는 property는 까닭과 함께 증명을 잃고, v0.1.1에서 다시 본다.

**배경:** 공격 시험에서 약한 property를 거부로 센 모양이 스무 가지쯤 나왔다. 대부분은 생성자를 거치지 않고 제품의 객체를 만들거나 그 안을 바꿔서 생겼다. 어느 본문도 만들 수 없는 객체라, 약한 property도 그것을 거부한다.

**검토한 안**

- **택함:** 제품의 객체는 만들지도 바꾸지도 않는다
- **버림:** 모양마다 막는다
  - 이유: 새 모양이 나올 때마다 잘못된 거부가 다시 생긴다
- **버림:** 생성자가 허락하는 값으로만 만든다
  - 이유: 비공개 생성자, 만드는 메서드, 물려받은 모음에서 다시 어긋난다

**관계**

- 이 결정이 일부를 바꾼 것: [Q686](#q686), [Q706](#q706)
- 참고한 결정: [Q684](#q684)
- 이 결정을 참고한 것: [Q720](#q720)
- 이슈와 PR: [#368](https://github.com/hhko/Proofmark/issues/368), [#366](https://github.com/hhko/Proofmark/issues/366)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q717"></a>
## Q717. 만들 수 있으면 빈 물건, 끝까지 null이면 거부가 아니다

`지금 유효` · 2027-01-01 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 틀린 본문이 객체를 돌려줄 때 null 대신 무엇을 줄까?

**결정:** 인터페이스, 추상 클래스, 대리자, 만들 수 있는 패키지와 .NET의 클래스에는 멤버가 모두 그 stub의 답을 내는 빈 물건을 준다. 형식 인자는 부를 때의 형식에 같은 규칙을 쓴다. 끝까지 만들지 못해 null을 준 실행은 떨어져도 거부로 세지 않고, 리포트가 `no-answer`와 형식의 이름을 적는다.

**이유:** 빈 물건을 주자 증명된 약한 property가 38개에서 2개로 줄고, 거부한 맞는 property는 54개에서 83개로 늘었다. 남은 null을 거부로 세지 않으면 맞는 property 4개를 잃고 약한 것 13개를 막는다. 틀린 증명을 막는 쪽을 골랐다.

**배경:** null을 주면 "null이 아니다"만 보는 약한 property가 그 틀린 코드를 거부해 증명됐다. 답의 모양 54가지로 재니 그런 것이 38개였다. 반대로 답의 멤버를 읽는 맞는 property는 단언 전에 예외로 끝나 증명되지 않았다.

**검토한 안**

- **택함:** 빈 물건을 주고, 남은 null은 거부로 세지 않는다
- **버림:** 남은 null도 거부로 센다
  - 이유: null이 아닌지만 보는 약한 property 13개가 증명된다
- **버림:** null을 그대로 준다
  - 이유: 약한 property 38개가 증명된다

**관계**

- 이 결정이 일부를 바꾼 것: [Q555](#q555)
- 참고한 결정: [Q537](#q537), [Q627](#q627)
- 이 결정을 참고한 것: [Q723](#q723)
- 이슈와 PR: [#226](https://github.com/hhko/Proofmark/issues/226), [#281](https://github.com/hhko/Proofmark/issues/281)
- 인용한 파일: [`src/collab/src/FreshRuns.cs`](../../src/collab/src/FreshRuns.cs), [`src/collab/src/WrongCode.cs`](../../src/collab/src/WrongCode.cs)

[색인으로](README.md)

<a name="q720"></a>
## Q720. 제품의 객체를 만들지 않는 대가를 v0.1.0에서 받아들인다

`지금 유효` · 2027-01-01 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 엉뚱한 답이 제품의 객체를 만들지 않아([Q714](#q714)) 맞는 property 일부가 증명되지 않는다. v0.1.0에서 받아들일까?

**결정:** 받아들이고 README와 출시 노트에 적는다. 밖에서 부를 수 있는 생성자로 객체를 만드는 안은 v0.1.1에서 한다.

**이유:** 생성자로 만드는 시제품은 맞는 property 83개 가운데 거부한 것을 67개에서 77개로 늘렸지만, 공격해 보지 않았다. 까닭과 함께 증명을 잃는 것은 지금 고칠 문제가 아니고, 틀린 증명은 지금 고칠 문제다.

**배경:** 오픈 소스의 계산만 하는 시험 2,048개 가운데 제품의 객체나 상태를 단언하는 것은 25.4%이고, 이 규칙으로 증명을 잃을 수 있는 것은 2.9%다. 예로 쓴 시험을 센 것이라 property에서는 더 클 수 있다.

**검토한 안**

- **택함:** 받아들이고 두 글에 적는다
- **버림:** 생성자로 만드는 안을 v0.1.0에 넣는다
  - 이유: 공격하지 않은 코드 235줄이 더 들어온다

**관계**

- 참고한 결정: [Q665](repository.md#q665), [Q714](#q714)
- 이슈와 PR: [#368](https://github.com/hhko/Proofmark/issues/368), [#409](https://github.com/hhko/Proofmark/issues/409)

[색인으로](README.md)

<a name="q723"></a>
## Q723. 거부를 증거로 세는 규칙을 모양마다 고치지 않고 다시 정한다

`지금 유효` · 2027-01-01 · 0.1.0 · 메인테이너가 정함

**질문:** 틀린 증명을 찾을 때마다 하나씩 막으면 새 모양이 끝없이 나온다. 어떻게 할까?

**결정:** 모양을 하나씩 막는 일을 멈추고, 실제 코드가 낼 수 있는 틀린 답을 거부했을 때만 증거로 세는 규칙을 찾는다. 모아 둔 사례에서 틀린 증명이 0이고, 지금 증명되는 맞는 테스트를 하나도 잃지 않아야 바꾼다. 결과를 보고 이 기준을 낮추지 않는다.

**이유:** 모르는 모양이 "증명됨"이 아니라 "증명 못 함"으로 틀리면 공격에 끝이 생긴다. 맞는 테스트까지 잃으면 그것도 회피다. 규칙은 아직 가설이고, 사례에 대 본 표를 보인 뒤 정한다.

**배경:** 지금은 틀린 코드에서 단언이 떨어지면 일단 증거로 세고, 잘못된 경우를 찾을 때마다 뺀다. #412, #414, #418은 모두 실제 코드가 낼 수 없는 답을 거부한 것까지 센 일이다.

**검토한 안**

- **택함:** 인정하는 답만 세는 규칙을 찾고, 맞는 것을 잃지 않을 때 바꾼다
- **버림:** 흔한 모양만 막고 드문 것은 한계로 적는다
  - 이유: 사용자는 "증명됨"을 믿고 코드를 읽지 않는다. 에이전트는 드문 모양도 만든다
- **버림:** 약점을 남긴 시험판을 먼저 낸다
  - 이유: 틀린 증명이 그대로 남는다
- **버림:** 모양을 찾을 때마다 막는다
  - 이유: 끝이 없다

**관계**

- 참고한 결정: [Q500](repository.md#q500), [Q537](#q537), [Q665](repository.md#q665), [Q717](#q717)
- 이 결정을 참고한 것: [Q724](#q724), [Q725](measurement.md#q725), [Q726](#q726)
- 이슈와 PR: [#226](https://github.com/hhko/Proofmark/issues/226), [#412](https://github.com/hhko/Proofmark/issues/412), [#414](https://github.com/hhko/Proofmark/issues/414), [#418](https://github.com/hhko/Proofmark/issues/418)
- 인용한 파일: [`ssot/reference-ideas.json`](../../ssot/reference-ideas.json)

[색인으로](README.md)

<a name="q724"></a>
## Q724. 판정 방식보다 "증명됨"의 정의를 먼저 정한다

`지금 유효` · 2027-01-02 · 0.1.0 · 메인테이너가 정함

**질문:** "증명됨"은 무엇을 약속하는 말이고, 무엇을 약속하지 않는가?

**결정:** 판정 방식을 고르기 전에 "증명됨"의 대상, 제외하는 것, 전제를 글로 정한다. 근거는 논문, 참조 저장소, 우리가 잰 값에서 얻는다. 잰 값은 몇 개 중 몇 개인지와 95% 상한을 함께 적고, 0개를 보장이라고 말하지 않는다. [Q723](#q723)의 기준은 낮추지 않는다. 정의의 문장은 잰 값을 보인 뒤 따로 승인받는다.

**이유:** 무엇을 약속하는지 정해야 무엇이 틀린 증명인지 정해진다. 이 정의가 다른 도구와 다른 우리의 강점이 된다.

**배경:** 정의 없이 판정 방식만 여럿 만들어 쟀고 어느 것도 기준을 채우지 못했다. 코드와 단언이 같은데 이름표가 다른 사례가 있어, 요구사항 없이는 충분한 테스트를 가를 수 없었다.

**검토한 안**

- **택함:** 정의를 먼저 정하고 그것으로 방식을 고른다
- **버림:** 방식을 더 만들어 재고 가장 나은 것을 고른다
  - 이유: 무엇을 약속하는지 모른 채 고르게 된다

**관계**

- 참고한 결정: [Q537](#q537), [Q723](#q723)
- 이 결정을 참고한 것: [Q725](measurement.md#q725), [Q726](#q726)
- 이슈와 PR: [#226](https://github.com/hhko/Proofmark/issues/226)

[색인으로](README.md)

<a name="q726"></a>
## Q726. 요구사항 말고는 승인을 요구하지 않고 질문은 많아야 하나로 한다

`지금 유효` · 2027-01-03 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** "증명됨"의 정의를 고르기 전에, 요구사항 하나에 사람이 몇 개까지 승인하거나 답하게 할까?

**결정:** 요구사항은 지금처럼 사람이 승인한다. 그 밖에 증명에 꼭 필요한 승인은 0개다. 틀린 예의 승인은 원하는 요구사항에만 골라 쓴다. 사람에게 묻는 질문은 요구사항마다 많아야 1개이고, 한 번 답하면 그 요구사항의 글이 바뀔 때까지 다시 묻지 않는다. 한도를 넘어 묻지 않은 수는 결과에 적는다. 이 한도를 지키려고 틀린 증명 0개라는 기준을 낮추지 않는다.

**이유:** 요구사항이 100개면 예 600\~800개를 읽어야 해서, 다 읽지 않고도 믿게 한다는 비전과 어긋난다. 실제 버그에서 쓴 예 76개 가운데 그 버그를 드러낸 것은 없었다. 질문의 수 1은 가설이다. 사람이 답하는 시간을 잰 적이 없으므로 처음 쟀을 때 다시 본다.

**배경:** 시험하던 정의는 사람이 승인한 틀린 예를 테스트가 거부해야 증명됨이라고 했다. 요구사항 40개에 예가 255개였고 실제 버그 10개에는 76개였다. 메인테이너가 사용자의 일이 늘어난다고 짚고, 정의를 승인하기 전에 몇 개까지 승인할 만한지 정해 두라고 했다.

**검토한 안**

- **택함:** 요구사항 말고 꼭 필요한 승인은 없고 질문은 요구사항마다 많아야 1개
- **버림:** 요구사항의 조각마다 틀린 예를 하나 이상 승인한다
  - 이유: 요구사항마다 6\~8개를 읽어야 하고, 많으면 읽지 않고 승인하기 쉽다
- **버림:** 한도를 두지 않고 정의를 고른 뒤에 정한다
  - 이유: 결과를 본 뒤에 한도를 맞추게 된다

**관계**

- 참고한 결정: [Q665](repository.md#q665), [Q723](#q723), [Q724](#q724), [Q725](measurement.md#q725)
- 이슈와 PR: [#226](https://github.com/hhko/Proofmark/issues/226)

[색인으로](README.md)
