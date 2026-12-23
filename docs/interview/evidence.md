<!-- 생성됨: ssot/interview/ → dotnet tasks.cs -- interview render. 직접 편집하지 마세요. -->
# 증거와 판정

결정 48개입니다. [색인으로](README.md)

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

`지금 유효` · 2026-12-14 · 0.1.0 · 메인테이너가 정함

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

`지금 유효` · 2026-12-14 · 0.1.0 · 메인테이너가 정함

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

- 이슈와 PR: [PR #79](https://github.com/hhko/Proofmark/pull/79)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/collab/src/Proofmark.Cli.csproj`](../../src/collab/src/Proofmark.Cli.csproj), [`src/engine/gen/HiddenEntryAnalyzer.cs`](../../src/engine/gen/HiddenEntryAnalyzer.cs), [`src/engine/src/Proofmark.csproj`](../../src/engine/src/Proofmark.csproj), [`src/engine/src/ResultFormat.cs`](../../src/engine/src/ResultFormat.cs), [`src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs`](../../src/engine/tests/Proofmark.Tests/GeneratorDiagnosticTests.cs), [`src/engine/tests/Proofmark.Tests/PackageTests.cs`](../../src/engine/tests/Proofmark.Tests/PackageTests.cs), [`src/engine/tests/Proofmark.Tests/PropTests.cs`](../../src/engine/tests/Proofmark.Tests/PropTests.cs)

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

- 이슈와 PR: [#89](https://github.com/hhko/Proofmark/issues/89), [PR #95](https://github.com/hhko/Proofmark/pull/95)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/collab/tests/Proofmark.Cli.Tests/CoversTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/CoversTests.cs)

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
- 인용한 파일: [`.github/workflows/ci.yml`](../../.github/workflows/ci.yml), [`docs/governance-holdout.md`](../../docs/governance-holdout.md), [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/collab/src/Program.cs`](../../src/collab/src/Program.cs), [`src/collab/src/Report.cs`](../../src/collab/src/Report.cs), [`src/collab/src/TestCommand.cs`](../../src/collab/src/TestCommand.cs), [`src/collab/tests/Proofmark.Cli.Tests/CoversTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/CoversTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/ExitCodeTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/ExitCodeTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/Harness.cs`](../../src/collab/tests/Proofmark.Cli.Tests/Harness.cs), [`src/collab/tests/Proofmark.Cli.Tests/PackageReadmeTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/PackageReadmeTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/SessionTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/SessionTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/TestCommandTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/TestCommandTests.cs), [`src/engine/benchmarks/determinism/Hosts.cs`](../../src/engine/benchmarks/determinism/Hosts.cs), [`src/engine/benchmarks/determinism/Measurement.cs`](../../src/engine/benchmarks/determinism/Measurement.cs), [`src/engine/tests/verdict/CleanRunTests.cs`](../../src/engine/tests/verdict/CleanRunTests.cs), [`ssot/release-criteria.json`](../../ssot/release-criteria.json), [`tools/RepoTools.Tests/RuleCases.cs`](../../tools/RepoTools.Tests/RuleCases.cs), [`tools/RepoTools.Tests/TutorialTests.cs`](../../tools/RepoTools.Tests/TutorialTests.cs), [`tools/RepoTools/Tutorials/TutorialCommands.cs`](../../tools/RepoTools/Tutorials/TutorialCommands.cs), [`tools/RepoTools/Tutorials/Tutorials.cs`](../../tools/RepoTools/Tutorials/Tutorials.cs)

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

`지금 유효` · 2026-12-20 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 무효가 된 뒤 stub으로 되돌려 다시 얻은 red를 무엇으로 기록할까?

**결정:** 구현이 이미 있으므로 retrofit을 표시하게 안내하고, `proofmark test --record`도 `--retrofit`을 받는다.

**이유:** 리뷰어가 증거를 잘못 읽지 않게 언제 얻은 실패인지 사실대로 남긴다. 판정은 같다.

**배경:** 무효가 된 기록의 안내를 그대로 따르면, 구현한 뒤 stub으로 되돌려 얻은 실패가 구현 전에 얻은 것처럼 기록되었다.

**관계**

- 이슈와 PR: [#143](https://github.com/hhko/Proofmark/issues/143)
- ADR: [`ADR 0023`](../../ssot/adr/0023-evidence-record.md)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/collab/src/Program.cs`](../../src/collab/src/Program.cs), [`src/collab/src/Report.cs`](../../src/collab/src/Report.cs), [`src/collab/src/TestCommand.cs`](../../src/collab/src/TestCommand.cs), [`src/collab/tests/Proofmark.Cli.Tests/OutdatedRedTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/OutdatedRedTests.cs), [`src/collab/tests/Proofmark.Cli.Tests/TestCommandTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/TestCommandTests.cs)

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

- 이슈와 PR: [#189](https://github.com/hhko/Proofmark/issues/189)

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
- 이슈와 PR: [#187](https://github.com/hhko/Proofmark/issues/187)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/collab/src/Report.cs`](../../src/collab/src/Report.cs), [`src/collab/tests/Proofmark.Cli.Tests/DeployedLibrariesCommandTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/DeployedLibrariesCommandTests.cs), [`src/engine/gen/PropositionGenerator.cs`](../../src/engine/gen/PropositionGenerator.cs), [`src/engine/src/DeployedLibraries.cs`](../../src/engine/src/DeployedLibraries.cs), [`src/engine/src/Proofmark.csproj`](../../src/engine/src/Proofmark.csproj), [`src/engine/src/PropertyRegistry.cs`](../../src/engine/src/PropertyRegistry.cs), [`src/engine/src/ResultFiles.cs`](../../src/engine/src/ResultFiles.cs)

[색인으로](README.md)
