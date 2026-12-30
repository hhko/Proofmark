<!-- 생성됨: ssot/interview/ → dotnet tasks.cs -- interview render. 직접 편집하지 마세요. -->
# 출시와 패키지

결정 35개입니다. [색인으로](README.md)

<a name="q5"></a>
## Q5. 패키지 라이선스로 Apache-2.0 선택

`바뀜` · 2026-12-08 · 메인테이너가 정함

**질문:** 패키지 라이선스를 무엇으로 할까?

**결정:** Apache-2.0으로 정했고, 뒤에 메인테이너의 번호 없는 지시로 MIT로 바뀌었다.

**이유:** 특허 사용권이 포함되고, 옮겨 올 코드의 라이선스와 NOTICE 체계가 그대로 맞는다.

**배경:** 공개할 패키지의 라이선스를 정해야 했다. 코드를 옮겨 올 후보인 CsCheck와 fsharp-hedgehog는 Apache-2.0이었고, 메인테이너는 MIT와 BSD의 차이도 확인한 뒤 답했다.

**검토한 안**

- **택함:** Apache-2.0으로 한다.
  - 이유: 특허 사용권이 있고 옮겨 올 Apache-2.0 코드와 조건이 같다.
- **버림:** MIT로 한다.
  - 이유: .NET 생태계에 익숙하지만 특허 사용권이 없고, 옮겨 온 Apache-2.0 파일은 원래 조건으로 남아 라이선스가 섞인다.
- **버림:** BSD로 한다.
  - 이유: MIT와 실질적인 차이가 거의 없으면서 .NET에서 덜 쓰인다.

[색인으로](README.md)

<a name="q6"></a>
## Q6. 대상은 net11.0 하나와 C# 15

`바뀜` · 2026-12-08 · 메인테이너가 정함

> **이 결정을 바꾼 결정:** [Q105](diagnostics.md#q105) 컴파일러 구성 요소만 netstandard2.0

**질문:** 대상 플랫폼을 무엇으로 할까?

**결정:** net11.0 하나와 C# 15, AOT·트리밍 호환으로 하고, 컴파일러가 불러오는 구성 요소는 뒤에 [Q105](diagnostics.md#q105)가 예외로 두었다.

**이유:** 처음에 정한 기준과 같고 하위 호환 부담이 없다. AOT 호환은 CsCheck가 이미 달성해 기준선으로 삼을 수 있다.

**배경:** 엔진을 새로 만들기로 하면서 지원할 런타임과 언어 버전을 정해야 했다. 메인테이너가 처음에 제시한 기준은 .NET 11과 C# 15였다.

**검토한 안**

- **택함:** net11.0 하나만 대상으로 하고 C# 15로 고정하며, 리플렉션 대신 소스 생성기를 써서 AOT와 트리밍 호환을 지킨다.
  - 이유: 이전 버전과의 호환 부담 없이 설계할 수 있다.

[색인으로](README.md)

<a name="q7"></a>
## Q7. 패키지와 저장소 이름은 Proofmark

`지금 유효` · 2026-12-08 · 메인테이너가 정함

**질문:** 패키지 이름을 무엇으로 할까?

**결정:** 권고한 이름 대신 Proofmark로 한다.

**이유:** 결정적인 시험을 통과한 것에만 증거를 남긴다는 미션의 구조가 이름에 드러난다. 다른 생태계의 같은 이름과 혼동될 위험은 확인한 상태에서 골랐다.

**배경:** 미션의 핵심 강점이 정해진 뒤 그에 맞는 이름을 골랐다. 첫 후보는 채택되지 않아 다시 추천했고, 이후 사용 현황을 확인하니 npm과 PyPI에서 이웃한 LLM 출력 품질 분야의 도구가 proofmark를 쓰고 있었다.

**검토한 안**

- **택함:** Proofmark로 한다.
  - 이유: 시험(proof)을 통과한 것에만 추적 가능한 증거(mark)를 남긴다는 미션을 담고 NuGet에서 비어 있다.
- **버림:** Proofstamp로 한다.
  - 이유: 확인한 레지스트리에서 모두 비어 있지만 어감과 기억하기 쉬운 정도가 Proofmark보다 못하다고 보았다.
- **버림:** Warrant, Proofline, Holds 가운데 하나로 한다.
  - 이유: 첫 추천이었으나 메인테이너가 다른 이름을 요청했다.
- **버림:** Plumbline으로 한다.
  - 이유: 결정성은 나타내지만 요구사항과 증거의 뜻이 약하다.
- **버림:** Attestor로 한다.
  - 이유: 공급망 보안 분야의 attestation과 어감이 겹친다.
- **버림:** Groundtruth로 한다.

[색인으로](README.md)

<a name="q20"></a>
## Q20. 저작권자는 The Proofmark Authors

`지금 유효` · 2026-12-08 · 메인테이너가 정함

**질문:** 저작권자를 누구로 적을까?

**결정:** The Proofmark Authors로 적는다.

**이유:** 기여자 목록을 따로 관리하지 않아도 git 기록에 남는 관례를 따른다.

**배경:** LICENSE와 NOTICE에 적을 저작권자를 정해야 했다.

**검토한 안**

- **택함:** The Proofmark Authors로 적는다.
  - 이유: 오픈소스에서 쓰는 관례이고 기여자는 git 기록에 남는다.
- **버림:** 개인 이름으로 적는다.

[색인으로](README.md)

<a name="q25"></a>
## Q25. 출시 기준을 release check로 검사

`지금 유효` · 2026-12-08 · 메인테이너가 정함

**질문:** 출시 기준을 기계로 검사할까?

**결정:** 기준을 ssot/release-criteria.json에 두고 release check로 검사한다.

**배경:** 1.0 출시 기준 초안 20개를 로드맵 문서의 표로 썼다. 표로만 두면 기준을 지켰는지 사람이 확인해야 하므로 기계로 검사할지를 물었다.

**검토한 안**

- **택함:** 기준을 ssot/release-criteria.json으로 옮기고 release check가 검증 명령을 돌려 판정하며, 문서의 표는 그 파일에서 생성한다.
  - 이유: 다른 원본 데이터와 같은 방식으로 관리하고 판정을 명령으로 낼 수 있다.
- **택함:** 검증 명령이 생기는 0.1 착수 전까지는 로드맵의 표를 원본으로 둔다.
  - 이유: 그 전에는 돌릴 검증 명령이 없다.

**관계**

- 이 결정을 참고한 것: [Q37](repository.md#q37)

[색인으로](README.md)

<a name="q111"></a>
## Q111. NuGet 패키지는 하나로

`지금 유효` · 2026-12-09 · 메인테이너가 정함

**질문:** 패키지를 어떻게 나눌까?

**결정:** Proofmark 패키지 하나에 런타임과 생성기, 분석기를 함께 넣는다.

**이유:** 나누면 생성기를 빠뜨리는 실수가 생기기 때문이다.

**배경:** 런타임 라이브러리는 net11.0, 소스 생성기와 분석기는 netstandard2.0으로 나뉘게 되어 NuGet 패키지를 몇 개로 낼지 정해야 했다.

**검토한 안**

- **택함:** Proofmark 패키지 하나에 런타임과 소스 생성기, 분석기를 함께 넣는다.
  - 이유: 패키지 하나만 참조하면 property ID 생성이 따라온다.
- **버림:** 런타임과 생성기를 패키지 둘로 나눈다.
  - 이유: 사용자가 생성기를 빠뜨리는 실수가 생긴다.

**관계**

- ADR: [`ADR 0025`](../../ssot/adr/0025-engine-entry.md)
- 커밋: [`1894719`](https://github.com/hhko/Proofmark/commit/1894719)

[색인으로](README.md)

<a name="q213"></a>
## Q213. 출시 태그는 main의 커밋에만

`지금 유효` · 2026-12-10 · 0.1.0 · 메인테이너가 정함

**질문:** 출시 태그를 어떤 커밋에 달 수 있게 할까?

**결정:** main의 역사에 있는 커밋에만 단다.

**이유:** 출시를 main의 태그로 표시한다는 정의를 검사가 지키게 하려는 것이다.

**배경:** release check는 출시 태그가 있는지만 보고, 그 태그가 main 위의 커밋에 걸렸는지는 보지 않았다. 브랜치에서 태그를 걸면 출시는 main의 태그라는 정의가 깨진다.

**검토한 안**

- **택함:** 출시 태그가 가리키는 커밋이 origin/main의 역사에 있는지 검사한다
  - 이유: 실험 보존 태그에 이미 쓰는 검사를 출시 태그에도 쓸 수 있다

[색인으로](README.md)

<a name="q234"></a>
## Q234. NuGet 패키지를 라이브러리와 도구로 분리

`지금 유효` · 2026-12-10 · 0.1.0 · 메인테이너가 정함

**질문:** 패키지를 몇 개로 낼까?

**결정:** 라이브러리와 CLI 도구의 둘로 낸다.

**이유:** CLI를 dotnet tool로 내려면 라이브러리와 다른 패키지여야 한다.

**배경:** 진입점 ADR 초안은 패키지를 하나로 낸다고 했지만, dotnet tool은 PackAsTool로 만든 별도 패키지가 필요하다.

**검토한 안**

- **택함:** 라이브러리 Proofmark와 dotnet tool 패키지의 둘로 내고, 소스 생성기와 분석기는 라이브러리 패키지 안에 둔다
  - 이유: dotnet tool의 패키지 형식을 지킬 수 있다
- **버림:** 패키지 하나로 낸다
  - 이유: dotnet tool은 별도 패키지가 필요하다

[색인으로](README.md)

<a name="q236"></a>
## Q236. AOT 경고와 llms.txt를 0.1부터 확인

`지금 유효` · 2026-12-10 · 0.1.0 · 메인테이너가 정함

**질문:** AOT 경고 검사와 llms.txt를 언제부터 둘까?

**결정:** 0.1부터 둔다.

**이유:** 0.1에 들어가는 기능을 확인하는 기준이 같은 마일스톤에 없었다.

**배경:** AOT 호환은 0.1의 기능인데 이를 재는 기준은 0.9에 있었다. llms.txt도 0.1부터 패키지에 넣기로 했지만 확인하는 기준이 없었다.

**검토한 안**

- **택함:** 0.1부터 AOT와 트리밍 경고를 빌드 오류로 두고, llms.txt가 공개 API와 맞는지와 패키지에 들어 있는지를 기준에 넣으며, NativeAOT 실행은 0.9에서 본다
  - 이유: 빌드 설정만으로 일찍 확인할 수 있어 도구 코드를 바꾸지 않는다

[색인으로](README.md)

<a name="q278"></a>
## Q278. 태그 push로 시작하고 게시 전 승인

`지금 유효` · 2026-12-14 · 0.1.0 · 메인테이너가 정함

**질문:** 배포를 무엇으로 시작하고 어디서 승인할까?

**결정:** v로 시작하는 태그의 push로 시작하고, 게시 직전에 환경 승인을 받는다.

**이유:** NuGet에 올린 버전은 지울 수 없다. 태그와 승인 두 번의 명시적인 행동을 두면 검사 결과를 보고 게시할 수 있다.

**배경:** 메인테이너는 마일스톤을 마칠 때마다 NuGet과 GitHub에 함께 배포하기를 원했다. NuGet에 올린 버전은 지울 수 없어 실수의 비용이 크므로, 배포를 무엇으로 시작하고 어디서 확인할지 정해야 했다.

**검토한 안**

- **택함:** main에 v\* 태그를 push하면 워크플로가 검사와 패키지 생성을 하고, 게시 직전에 GitHub environment의 승인을 받는다.
  - 이유: 태그와 승인이 모두 명시적인 행동이고, 지울 수 없는 게시 직전에 검사 결과를 볼 수 있다.
- **버림:** 수동 실행(workflow_dispatch)으로만 배포한다.
- **버림:** 태그 push로 시작하고 승인 단계는 두지 않는다.

**관계**

- 참고한 결정: [Q271](github.md#q271)
- 이슈와 PR: [PR #26](https://github.com/hhko/Proofmark/pull/26)
- ADR: [`ADR 0021`](../../ssot/adr/0021-release-publishing.md)
- 인용한 파일: [`ssot/adr/0021-release-publishing.md`](../../ssot/adr/0021-release-publishing.md)

[색인으로](README.md)

<a name="q279"></a>
## Q279. NuGet 인증은 신뢰 게시로

`지금 유효` · 2026-12-14 · 0.1.0 · 메인테이너가 정함

**질문:** NuGet에 어떻게 인증할까?

**결정:** 신뢰 게시(OIDC)를 쓰고 API 키를 두지 않는다.

**이유:** 비밀 키를 보관하거나 주기적으로 갱신할 필요가 없다.

**배경:** NuGet에 배포하려면 워크플로가 인증할 방법이 필요했다. 조사해 보니 GitHub OIDC로 1시간짜리 키를 받는 신뢰 게시가 있었고, 새로 만드는 API 키는 최대 30일만 유효했다.

**검토한 안**

- **택함:** 신뢰 게시(OIDC)를 쓰고, 정책을 저장소와 release.yml과 environment release에 묶는다.
  - 이유: 저장소에 비밀 키를 두지 않는다.
- **버림:** API 키를 저장소의 secret으로 둔다.
  - 이유: 최대 30일마다 갱신해야 한다.

**관계**

- 이슈와 PR: [PR #26](https://github.com/hhko/Proofmark/pull/26)
- ADR: [`ADR 0021`](../../ssot/adr/0021-release-publishing.md)

[색인으로](README.md)

<a name="q280"></a>
## Q280. 버전은 MinVer로 태그에서 계산

`지금 유효` · 2026-12-14 · 0.1.0 · 메인테이너가 정함

**질문:** 패키지 버전을 어디서 얻을까?

**결정:** MinVer로 태그에서 얻는다.

**이유:** 출시를 이미 main의 태그로 정의했으므로 태그가 곧 버전이라는 모델과 맞는다. 빌드할 때만 쓰는 의존성이라 배포 패키지에는 들어가지 않는다.

**배경:** 라이브러리와 CLI 도구 패키지는 같은 태그에서 같은 버전을 받아야 했다. 메인테이너는 배포를 준비하면서 MinVer 같은 버전 관리 패키지도 함께 검토해 달라고 했다.

**검토한 안**

- **택함:** MinVer로 v\* 태그에서 버전을 계산하고, 계산한 버전이 태그와 다르면 CI를 실패시킨다.
  - 이유: 태그 하나가 원본이 되고, 태그 없는 빌드는 버전에서 출시판이 아님이 드러난다.
- **버림:** 패키지 없이 릴리스 워크플로가 태그의 버전을 빌드에 넘긴다.
- **버림:** Nerdbank.GitVersioning으로 version.json에서 버전을 정한다.

**관계**

- 이슈와 PR: [PR #26](https://github.com/hhko/Proofmark/pull/26)
- ADR: [`ADR 0021`](../../ssot/adr/0021-release-publishing.md)

[색인으로](README.md)

<a name="q281"></a>
## Q281. 0.x도 하이픈 없는 정식 번호로

`지금 유효` · 2026-12-14 · 0.1.0 · 메인테이너가 정함

**질문:** 0.x 출시에 사전 출시 표시를 붙일까?

**결정:** 붙이지 않고 하이픈 없는 정식 번호를 쓴다.

**이유:** SemVer에서 0.x는 이미 API가 바뀔 수 있음을 뜻한다. 정식 번호를 쓰면 태그와 패키지와 마일스톤의 번호가 일치한다.

**배경:** 1.0 전의 마일스톤을 NuGet과 GitHub에 배포하면서 사전 출시 표시를 붙일지 정해야 했다. NuGet은 하이픈이 없는 버전을 정식으로 취급하고, GitHub에서 prerelease로 표시한 릴리스는 "최신" 표시를 받을 수 없다.

**검토한 안**

- **택함:** 0.1.0처럼 하이픈 없는 번호로 내고 NuGet과 GitHub 모두 정식 릴리스로 둔다.
  - 이유: 태그, NuGet 버전, 마일스톤 번호가 하나로 이어진다.
- **버림:** 0.1.0-preview처럼 접미사를 붙인다.
  - 이유: 버전 번호가 마일스톤 태그와 달라진다.
- **버림:** NuGet은 정식으로 내고 GitHub만 prerelease로 표시한다.
  - 이유: 1.0 전까지 최신 릴리스가 없게 된다.

**관계**

- 이 결정을 참고한 것: [Q667](#q667)
- 이슈와 PR: [PR #26](https://github.com/hhko/Proofmark/pull/26)
- ADR: [`ADR 0021`](../../ssot/adr/0021-release-publishing.md)

[색인으로](README.md)

<a name="q282"></a>
## Q282. 두 언어 출시 노트의 위치와 링크

`지금 유효` · 2026-12-14 · 0.1.0 · 메인테이너가 정함

**질문:** 출시 노트를 어디에 어떤 언어로 둘까?

**결정:** releases/`<버전>`.md(영어)와 .ko.md(한국어)로 두고 서로 절대 링크로 잇는다.

**이유:** 출시 기록이 한 폴더에 모인다. NuGet은 상대 경로를 링크로 만들지 않으므로, 절대 링크를 써야 GitHub, NuGet, 저장소 어디서나 같은 문서로 간다.

**배경:** 메인테이너는 출시 노트를 영어와 한국어 별도 파일로 쓰고, 영어를 기본으로 하며, 서로 링크로 오갈 수 있기를 원했다. 로드맵은 출시 기록을 releases/ 폴더의 JSON 파일에 두기로 이미 정했다.

**검토한 안**

- **택함:** releases/\<버전>.md(영어)와 releases/\<버전>.ko.md(한국어)에 두고, 첫 줄에 태그를 고정한 절대 링크로 서로 잇는다.
  - 이유: 한 버전의 지표 기록과 노트가 한 폴더에 모인다.
- **버림:** docs/releases/에 둔다.

**관계**

- 이슈와 PR: [PR #26](https://github.com/hhko/Proofmark/pull/26)
- ADR: [`ADR 0021`](../../ssot/adr/0021-release-publishing.md)

[색인으로](README.md)

<a name="q283"></a>
## Q283. NuGet 노트에는 영문 파일을 그대로

`지금 유효` · 2026-12-14 · 0.1.0 · 메인테이너가 정함

**질문:** NuGet 패키지의 출시 노트에 무엇을 넣을까?

**결정:** 영어 파일을 그대로 넣고, 일반 텍스트로도 읽히는 형식으로 쓴다.

**이유:** 같은 노트를 변환 없이 NuGet에 넣을 수 있다. 표, 이미지, 상대 링크만 피하면 GitHub와 NuGet 양쪽에서 읽힌다.

**배경:** 메인테이너는 NuGet 패키지에도 같은 출시 노트를 넣기를 원했다. 그런데 nuget.org는 출시 노트의 Markdown을 렌더링하지 않고, 줄바꿈과 URL 링크만 살린 일반 텍스트로 보여 준다.

**검토한 안**

- **택함:** 영문 파일 전체를 그대로 넣고, 노트에는 제목, 목록, 절대 URL만 쓴다.
  - 이유: 같은 노트가 NuGet에도 들어가고 변환 도구가 필요 없다.
- **버림:** 요약 한 줄과 두 언어 파일의 링크만 넣는다.
- **버림:** Markdown을 일반 텍스트로 바꾸는 단계를 둔다.

**관계**

- 이슈와 PR: [PR #26](https://github.com/hhko/Proofmark/pull/26)
- ADR: [`ADR 0021`](../../ssot/adr/0021-release-publishing.md)

[색인으로](README.md)

<a name="q284"></a>
## Q284. GitHub 릴리스 본문과 첨부 파일

`지금 유효` · 2026-12-14 · 0.1.0 · 메인테이너가 정함

**질문:** GitHub 릴리스의 본문은 무엇으로 할까?

**결정:** 영어 파일을 본문으로 쓰고 패키지를 첨부한다.

**이유:** 영어를 기본으로 하고 한국어는 링크로 잇는다는 요청과 맞는다. 초안에 파일을 첨부한 뒤 게시하는 것은 immutable 릴리스에서 권장하는 순서다.

**배경:** 마일스톤마다 GitHub 릴리스도 함께 내기로 하면서, 본문에 무엇을 넣고 어떤 파일을 첨부할지 정해야 했다. 출시 노트는 영어가 기본이고 한국어는 링크로 이어지는 구조였다.

**검토한 안**

- **택함:** 영문 노트 파일을 본문으로 쓰고 .nupkg와 .snupkg를 첨부하며, 초안으로 만든 뒤 첨부를 마치고 게시한다.
  - 이유: 저장소, GitHub, NuGet의 본문이 같은 파일 하나에서 나온다.
- **버림:** 본문에 영문과 한국어를 모두 넣는다.

**관계**

- 이슈와 PR: [PR #26](https://github.com/hhko/Proofmark/pull/26)
- ADR: [`ADR 0021`](../../ssot/adr/0021-release-publishing.md)

[색인으로](README.md)

<a name="q285"></a>
## Q285. 출시 노트는 마일스톤 닫는 PR에서

`지금 유효` · 2026-12-14 · 0.1.0 · 메인테이너가 정함

**질문:** 출시 노트를 언제 쓰고 빠지면 어떻게 할까?

**결정:** 마일스톤을 닫는 PR에서 두 언어로 쓰고, 없으면 워크플로가 실패한다.

**이유:** 노트가 태그된 커밋에 들어 있어야 태그를 고정한 링크가 작동한다. 검사는 동결의 영향을 받지 않는 워크플로가 맡을 수 있다.

**배경:** 출시 노트를 언제 쓰고, 빠뜨리면 무엇이 막을지 정해야 했다. release check는 tools/에 있어 거버넌스 동결 중에는 노트 검사를 더할 수 없었지만, 릴리스 워크플로는 동결 범위 밖에 있었다.

**검토한 안**

- **택함:** 마일스톤을 닫는 PR에 두 언어의 노트를 넣고, 파일이나 서로 잇는 링크가 없으면 릴리스 워크플로가 게시 전에 실패한다.
  - 이유: 태그가 가리키는 커밋에 노트가 이미 있어 태그 고정 링크가 바로 작동한다.
- **버림:** 태그를 단 뒤 별도 커밋으로 노트를 쓴다.

**관계**

- 참고한 결정: [Q272](repository.md#q272)
- 이슈와 PR: [PR #26](https://github.com/hhko/Proofmark/pull/26)
- ADR: [`ADR 0021`](../../ssot/adr/0021-release-publishing.md)
- 인용한 파일: [`ssot/adr/0021-release-publishing.md`](../../ssot/adr/0021-release-publishing.md)

[색인으로](README.md)

<a name="q296"></a>
## Q296. 소스 생성기를 패키지 하나에 넣기

`지금 유효` · 2026-12-14 · 0.1.0 · 메인테이너가 정함

**질문:** 소스 생성기를 별도 패키지로 나눌까?

**결정:** 나누지 않고 패키지 하나에 함께 넣는다.

**이유:** 생성기가 빠지면 핵심 기능이 동작하지 않으므로 빠뜨릴 수 없게 한다.

**배경:** property ID는 소스 생성기가 만든다. 소스 생성기는 netstandard2.0 프로젝트라서 net11.0인 엔진과 프로젝트가 나뉜다. NuGet 패키지도 나눌지 정해야 했다.

**검토한 안**

- **택함:** NuGet 패키지는 Proofmark 하나로 내고 생성기를 그 안의 analyzers/dotnet/cs에 넣는다.
  - 이유: 사용자와 에이전트가 생성기를 빠뜨릴 수 없고 버전도 늘 같다.
- **버림:** Proofmark와 Proofmark.Generators 두 패키지로 나눈다.
  - 이유: 생성기를 빼고 쓰면 property ID가 없어 회귀 기억과 red 기록이 동작하지 않는다.

**관계**

- 이 결정을 참고한 것: [Q320](#q320)
- 이슈와 PR: [#42](https://github.com/hhko/Proofmark/issues/42), [PR #65](https://github.com/hhko/Proofmark/pull/65)

[색인으로](README.md)

<a name="q320"></a>
## Q320. 패키지 하나 결정을 적을 곳

`지금 유효` · 2026-12-15 · 0.1.0 · 메인테이너가 정함

**질문:** 라이브러리를 패키지 하나로 낸다는 결정을 어디에 적을까?

**결정:** 출시 방식을 정한 ADR에 적는다.

**이유:** 되돌리기 어려운 결정은 기록이 필요하고, 이미 있는 초안의 범위에 들어간다.

**배경:** 소스 생성기를 넣은 패키지 하나로 내기로 했지만, 되돌리기 어려운 이 결정이 저장소 어디에도 기록되지 않았다.

**검토한 안**

- **택함:** 같은 마일스톤에 수락할 ADR draft-release-publishing의 결정에 한 줄로 넣는다.
  - 이유: 패키지 구성은 출시 절차의 범위이고, 이 초안은 아직 수락 전이라 고칠 수 있다.

**관계**

- 참고한 결정: [Q296](#q296)

[색인으로](README.md)

<a name="q327"></a>
## Q327. 프로젝트 소개 문장과 패키지 저자

`지금 유효` · 2026-12-15 · 0.1.0 · 메인테이너가 정함

**질문:** GitHub About과 NuGet 설명, 패키지 저자를 무엇으로 할까?

**결정:** ssot/github.json의 한 문장을 About과 NuGet이 함께 쓰고 저자는 hhko로 한다.

**이유:** 누가 쓴 코드인지로 범위를 좁히지 않으면서 비전과 미션을 한 문장에 담는다.

**배경:** GitHub About은 범위를 AI가 쓴 코드로 좁혔고, NuGet 설명은 세 약속 가운데 하나만 말해 README의 비전, 미션과 어긋났다. 메인테이너가 두 설명을 일관되게 하고 저자 정보도 GitHub 계정에 맞추자고 했다.

**검토한 안**

- **버림:** 비전과 미션을 모두 풀어 쓴 긴 한 문장을 About과 NuGet에 함께 쓴다.
  - 이유: 메인테이너가 더 간결한 표현을 요청했다.
- **택함:** Property-based testing for .NET that proves each requirement with deterministic evidence, so you can trust code you haven't read.
  - 이유: 결정적 증거라는 말을 남기고 한 줄 안에 비전과 미션을 담는다. 메인테이너가 뒤에 requirement 앞에 approved를 더했다.
- **버림:** Deterministic property-based testing for .NET: prove every requirement, trust code you didn't read.
  - 이유: 가장 짧지만 증거라는 말이 빠지고 표어처럼 읽힌다.
- **버림:** Property-based testing for .NET that proves requirements deterministically, so you can trust code without reading it all.

**관계**

- 이슈와 PR: [PR #65](https://github.com/hhko/Proofmark/pull/65)
- 담은 파일: [`ssot/github.json`](../../ssot/github.json)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q332"></a>
## Q332. release check를 SemVer 태그에 맞추기

`바뀜` · 2026-12-15 · 0.1.0 · 메인테이너가 정함

> **이 결정을 바꾼 결정:** [Q333](#q333) 마일스톤 ID를 출시 버전과 같게

**질문:** release check가 어떤 태그를 마일스톤의 출시로 볼까?

**결정:** v0.1.`<patch>` 형식의 태그로 본다.

**이유:** 이미 정한 출시 결정을 그대로 두고, 그 결정을 따르지 못한 검사를 고친다.

**배경:** release check는 마일스톤 0.1의 태그를 v0.1로 찾고, 출시 워크플로는 v0.1.0 형식을 요구했다. 어느 태그를 달아도 한쪽이 실패해 0.1을 닫을 수 없었다.

**검토한 안**

- **택함:** release check가 v0.1.\<patch> 형식의 태그 가운데 main에 있는 것을 찾게 고친다.
  - 이유: 출시 ADR 초안의 태그 규칙과 맞고, 패치 출시도 같은 마일스톤으로 센다.
- **버림:** v0.1과 v0.1.0 두 태그를 함께 단다.
  - 이유: 워크플로가 한 번 실패하고 같은 커밋에 이름이 둘이 된다.
- **버림:** 워크플로와 버전을 v0.1에 맞춘다.
  - 이유: MinVer는 SemVer 태그만 읽으므로 버전의 원본이 둘이 되고, ADR 초안이 이미 기각한 방식이다.

**관계**

- 참고한 결정: [Q329](repository.md#q329), [Q330](measurement.md#q330), [Q331](repository.md#q331)
- 이슈와 PR: [#58](https://github.com/hhko/Proofmark/issues/58), [PR #68](https://github.com/hhko/Proofmark/pull/68)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q333"></a>
## Q333. 마일스톤 ID를 출시 버전과 같게

`지금 유효` · 2026-12-15 · 0.1.0 · 메인테이너가 정함

**질문:** 마일스톤 ID를 출시 버전과 같게 할까?

**결정:** 같게 하고(0.1.0), 출시 태그는 정확히 `v<마일스톤>`으로 한다.

**이유:** 태그와 측정 기록이 아직 없어 이름을 바꾸는 비용이 가장 작은 때다.

**배경:** 태그 이름의 불일치를 고친 뒤, 메인테이너가 마일스톤 이름도 0.1.0으로 바꾸는 편이 낫지 않은지 물었다. 에이전트는 처음에 0.1 유지를 권했으나, 메인테이너가 근거를 다시 따지게 해 장단점을 새로 비교하고 다시 물었다.

**검토한 안**

- **택함:** 마일스톤 ID를 0.1.0처럼 버전과 같게 하고, 출시 태그는 정확히 v\<마일스톤>으로 하며, 패치가 필요해지면 서비스 마일스톤을 만든다.
  - 이유: 마일스톤이 버전 하나에 대응한다는 용어집의 정의와 맞고, 마일스톤, 태그, 패키지가 한 이름을 쓴다.
- **버림:** 마일스톤 ID를 0.1로 두고 태그와의 관계를 마일스톤 설명에 적는다.
  - 이유: 태그에서 패치를 떼면 마일스톤이라는 규칙을 세 곳이 각자 지켜야 한다.

**관계**

- 이 결정이 바꾼 것: [Q332](#q332)
- 이슈와 PR: [#58](https://github.com/hhko/Proofmark/issues/58), [PR #68](https://github.com/hhko/Proofmark/pull/68)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`ssot/release-criteria.json`](../../ssot/release-criteria.json)

[색인으로](README.md)

<a name="q334"></a>
## Q334. 닫힌 사전 마일스톤에 새 태그 더하기

`지금 유효` · 2026-12-15 · 0.1.0 · 메인테이너가 정함

**질문:** 닫힌 사전 마일스톤의 ID를 바꾼 뒤 새 이름의 태그를 더 달까?

**결정:** 같은 커밋에 vpre-0.1.0 태그를 더 단다.

**이유:** push한 기록을 지우지 않으면서 바뀐 ID로도 검사가 통과하게 한다.

**배경:** 닫힌 마일스톤 pre-0.1의 ID를 pre-0.1.0으로 바꾸면서, 이미 push한 태그 vpre-0.1과 이름이 어긋났다. 그대로 두면 그 마일스톤의 release check가 태그가 없다고 나온다.

**검토한 안**

- **택함:** 기존 태그가 가리키는 커밋에 주석 태그 vpre-0.1.0을 더 달고, 기존 태그는 push한 기록이므로 남긴다.
  - 이유: 두 태그가 같은 커밋을 가리키고 검사도 통과한다.
- **버림:** 새 태그 없이 닫힌 마일스톤은 옛 이름의 태그를 가진다고 holdout에 적는다.
  - 이유: 그 마일스톤의 release check가 계속 태그가 없다고 나온다.

[색인으로](README.md)

<a name="q360"></a>
## Q360. 간접 참조 프로젝트에도 빌드 설정 전달

`지금 유효` · 2026-12-16 · 0.1.0 · 메인테이너가 정함

**질문:** 패키지를 간접 참조하는 프로젝트에도 빌드 설정을 전할까?

**결정:** buildTransitive/에도 targets를 넣어 전한다.

**이유:** 생성기는 전이 참조에도 붙으므로, 설정이 함께 전달되지 않으면 사용자 빌드가 깨진다.

**배경:** 다른 패키지를 거쳐 Proofmark를 받는 프로젝트에는 소스 생성기는 붙지만 `build/`의 targets는 붙지 않는다. 그러면 interceptor 설정이 빠져 CS9137 오류로 빌드가 실패한다.

**검토한 안**

- **택함:** targets를 `build/`와 `buildTransitive/` 양쪽에 둔다.
  - 이유: 간접 참조 프로젝트도 설정을 받아 빌드가 깨지지 않으며, 구성 바인더 패키지도 같은 방식을 쓴다.

**관계**

- 이슈와 PR: [PR #72](https://github.com/hhko/Proofmark/pull/72)
- 인용한 파일: [`src/engine/tests/Proofmark.Tests/PackageTests.cs`](../../src/engine/tests/Proofmark.Tests/PackageTests.cs)

[색인으로](README.md)

<a name="q385"></a>
## Q385. CLI 패키지의 이름과 내는 시점

`지금 유효` · 2026-12-17 · 0.1.0 · 메인테이너가 정함

**질문:** CLI 패키지를 언제 어떤 이름으로 만들까?

**결정:** 하위 이슈(#78)로 만들고, 패키지는 Proofmark.Cli, 명령은 proofmark로 한다.

**이유:** 튜토리얼이 `dotnet proofmark`를 쓰므로 v0.1.0에 함께 나가야 한다.

**배경:** 튜토리얼은 `dotnet proofmark`를 쓰는데, 출시 결정은 라이브러리와 CLI가 같은 버전을 받는다고만 정했다. CLI 패키지의 ID와 언제 낼지는 정해지지 않았다.

**검토한 안**

- **택함:** #51에서는 CLI를 패키지로 만들지 않고, 출시 이슈(#44)의 하위 이슈에서 `Proofmark.Cli` 패키지와 `proofmark` 명령을 정해 v0.1.0에 함께 낸다.
  - 이유: 이름은 둘 다 `Proofmark` 접두사를 쓴다는 진입점 초안을 따른다.

**관계**

- 이슈와 PR: [PR #79](https://github.com/hhko/Proofmark/pull/79)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q455"></a>
## Q455. InterceptorsNamespaces 설정은 그대로

`지금 유효` · 2026-12-20 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** InterceptorsNamespaces를 사용자가 설정해야 하는 문제를 고칠까?

**결정:** 패키지가 자동으로 넣으므로 고치지 않는다.

**이유:** 패키지 사용자에게는 자동으로 들어가고, 엔진의 소스를 함께 빌드할 때만 생기는 문제이기 때문이다.

**배경:** 튜토리얼을 첫 엔진으로 써 볼 때 엔진을 패키지가 아닌 프로젝트로 참조해, 빌드 속성 `InterceptorsNamespaces`를 손으로 넣어야 했다. 처음 쓰는 사람이 막히는 곳인지 정해야 했다.

**검토한 안**

- **택함:** 고치지 않는다.
  - 이유: 패키지를 참조하면 `Proofmark.targets`가 이 속성을 넣는다.

**관계**

- 이슈와 PR: [#39](https://github.com/hhko/Proofmark/issues/39), [PR #121](https://github.com/hhko/Proofmark/pull/121)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`ssot/adr/0024-generator-api.md`](../../ssot/adr/0024-generator-api.md)

[색인으로](README.md)

<a name="q465"></a>
## Q465. 측정 기록과 출시 노트의 일괄 병합

`거둠` · 2026-12-20 · 0.1.0 · 메인테이너가 정함

**질문:** 측정 기록과 출시 노트를 함께 커밋하고 병합할까?

**결정:** 거뒀다. 노트의 본문을 보이지 않고 물은 질문이라, 두 승인을 나눠 다시 묻기로 했다.

**이유:** 되돌릴 수 없는 출시 노트를 본문도 보이지 않은 채 다른 승인과 묶어 물은 질문이라 거뒀다.

**배경:** 첫 출시까지 PR 병합 몇 건과 측정 기록, 출시 노트가 남아 있었다. 측정 기록은 메인테이너가 지시한 커밋에서만 남기는 규칙이라, 에이전트는 멈추지 않고 진행하려고 미리 승인을 물었다.

**검토한 안**

- **버림:** 출시 기준 9개가 모두 `pass`이면 측정 기록과 출시 노트를 한 PR로 커밋하고, CI가 통과하면 병합까지 한다.
  - 이유: 본문을 보이지 않은 출시 노트까지 병합되고, NuGet에 게시한 뒤에는 그 노트를 고칠 수 없다.

**관계**

- 이 결정을 참고한 것: [Q469](#q469)
- 이슈와 PR: [#138](https://github.com/hhko/Proofmark/issues/138)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q467"></a>
## Q467. 공개 API 전체를 git으로 추적

`지금 유효` · 2026-12-20 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 출시마다 공개 API의 변화를 어떻게 추적할까?

**결정:** 컴파일한 어셈블리의 공개 API 전체를 커밋하고 태그끼리 비교한다.

**이유:** 첫 출시부터 공개 API가 사용자와의 약속이 되고, 첫 목록이 앞으로의 비교 기준이 되기 때문이다.

**배경:** 메인테이너는 첫 출시 전에, 공개 API 목록을 소스에서 뽑아 git으로 관리하고 이를 바탕으로 출시 노트를 쓰자고 제안했다. 이미 커밋하던 `llms.txt`는 에이전트용 요약이라 숨은 공개 진입점을 싣지 않아, 그것을 없애도 변화가 보이지 않았다.

**검토한 안**

- **택함:** 컴파일한 어셈블리의 공개 API 전체를 파일로 커밋하고, 출시 태그끼리 비교한다.
  - 이유: 숨은 진입점의 삭제까지 잡고, 첫 출시의 목록이 뒤의 모든 비교의 기준이 된다.
- **버림:** 이미 커밋하는 `llms.txt`로 변화를 추적한다.
  - 이유: 숨은 공개 진입점을 싣지 않아 그 변화를 놓친다.
- **버림:** .NET SDK의 패키지 호환성 검사로 대신한다.
  - 이유: 기본값 변경을 놓치고, 기준이 될 패키지는 0.2.0부터 생긴다.

**관계**

- 이슈와 PR: [#137](https://github.com/hhko/Proofmark/issues/137)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`src/engine/build/Proofmark.LlmsTxt.csproj`](../../src/engine/build/Proofmark.LlmsTxt.csproj), [`src/engine/build/PublicApi.cs`](../../src/engine/build/PublicApi.cs), [`src/engine/build/PublicApi.targets`](../../src/engine/build/PublicApi.targets), [`src/engine/src/Proofmark.csproj`](../../src/engine/src/Proofmark.csproj), [`src/engine/tests/Proofmark.Tests/PackageTests.cs`](../../src/engine/tests/Proofmark.Tests/PackageTests.cs), [`src/engine/tests/Proofmark.Tests/PublicApiTests.cs`](../../src/engine/tests/Proofmark.Tests/PublicApiTests.cs)

[색인으로](README.md)

<a name="q469"></a>
## Q469. 출시 노트 병합에 승인 요구

`지금 유효` · 2026-12-20 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 본문을 보지 않은 출시 노트가 병합되는 일을 어떻게 막을까?

**결정:** 출시 노트의 병합에 메인테이너의 승인을 서버가 요구한다.

**이유:** 출시 노트는 NuGet 패키지에 그대로 들어가고, 게시한 뒤에는 고칠 수 없기 때문이다.

**배경:** 에이전트가 출시 노트의 본문을 보이지 않은 채 측정 기록과 묶어 병합까지 승인을 물었다([Q465](#q465)). 메인테이너는 이 일을 회고에 남기라고 했고, 승인 없는 노트의 병합을 막는 장치도 없었다.

**검토한 안**

- **택함:** `releases/`의 주인을 메인테이너로 두어, 승인 없는 병합을 서버가 막게 한다.
  - 이유: 에이전트가 실수해도 승인 없이는 노트가 병합되지 않는다.

**관계**

- 참고한 결정: [Q465](#q465)
- 이 결정을 참고한 것: [Q470](github.md#q470)
- 이슈와 PR: [#138](https://github.com/hhko/Proofmark/issues/138)
- 인용한 파일: [`docs/how-we-work.md`](../../docs/how-we-work.md)

[색인으로](README.md)

<a name="q476"></a>
## Q476. 패키지의 소개글

`지금 유효` · 2026-12-20 · 0.1.0 · 메인테이너가 정함

**질문:** 두 패키지에 nuget.org에서 보일 README를 넣을까?

**결정:** 패키지마다 짧은 영어 README를 넣고, 본문 전체를 보인 뒤 승인을 받는다.

**배경:** nuget.org의 패키지 페이지는 README를 본문으로 보여 주는데 두 패키지에는 없었다. 게시한 버전은 고칠 수 없어 게시하기 전에만 넣을 수 있다.

**관계**

- 이슈와 PR: [#146](https://github.com/hhko/Proofmark/issues/146)
- 인용한 파일: [`src/collab/tests/Proofmark.Cli.Tests/PackageReadmeTests.cs`](../../src/collab/tests/Proofmark.Cli.Tests/PackageReadmeTests.cs)

[색인으로](README.md)

<a name="q479"></a>
## Q479. 출시 노트 자동화의 때

`지금 유효` · 2026-12-20 · 0.1.0 · 위임받아 에이전트가 정함

**질문:** 출시 노트의 자동화를 언제 만들까?

**결정:** v0.1.0은 에이전트가 쓴 노트로 내고, API 차이 생성과 대조 검사는 다음 버전의 노트를 쓰기 전에 만든다.

**관계**

- 이슈와 PR: [#153](https://github.com/hhko/Proofmark/issues/153)

[색인으로](README.md)

<a name="q481"></a>
## Q481. "증명됨"이 검사한 입력에서만 성립한다는 것을 어디에 적을까?

`지금 유효` · 2026-12-20 · 0.1.0 · 위임받아 에이전트가 정함(메인테이너가 짚음)

**결정:** 출시 노트의 알려진 한계 맨 앞과 두 패키지의 소개글에 적는다. 바뀐 글은 다시 승인받는다.

**관계**

- 이슈와 PR: [#155](https://github.com/hhko/Proofmark/issues/155), [#146](https://github.com/hhko/Proofmark/issues/146)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q488"></a>
## Q488. 출시 파일을 버전마다 폴더에 두기

`지금 유효` · 2026-12-20 · 0.1.0 · 메인테이너가 정함

**질문:** 한 버전의 출시 파일을 어디에 둘까?

**결정:** 버전마다 `releases/<버전>/` 폴더를 둔다. 바뀔 수 있고 노트를 쓸 때 모르는 출시일은 이름에 넣지 않는다. 참조 검사를 고치는 것은 `tools/` 동결의 예외다.

**배경:** 출시 파일이 `releases/` 바로 아래에 버전 이름으로 놓여, 버전이 늘면 섞이고 파일을 더할 자리가 없었다. 메인테이너가 날짜와 버전을 함께 적은 폴더를 제안했다.

**검토한 안**

- **택함:** 버전만 적은 폴더
  - 이유: 워크플로가 태그의 버전만으로 파일을 찾는다
- **버림:** 날짜와 버전을 적은 폴더
  - 이유: 노트를 쓸 때 출시일을 모르고 바뀔 수 있다

**관계**

- 이 결정을 참고한 것: [Q498](repository.md#q498)
- 이슈와 PR: [#186](https://github.com/hhko/Proofmark/issues/186)
- ADR: [`ADR 0008`](../../ssot/adr/0008-item-identifiers.md), [`ADR 0021`](../../ssot/adr/0021-release-publishing.md)
- 인용한 파일: [`docs/governance-holdout.md`](../../docs/governance-holdout.md), [`docs/how-we-work.md`](../../docs/how-we-work.md), [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md), [`ssot/adr/0021-release-publishing.md`](../../ssot/adr/0021-release-publishing.md), [`tools/RepoTools.Tests/RuleTests.cs`](../../tools/RepoTools.Tests/RuleTests.cs)

[색인으로](README.md)

<a name="q664"></a>
## Q664. 나눈 마일스톤의 번호는 0.1.1과 0.1.2다

`지금 유효` · 2026-12-30 · 0.1.0 · 위임받아 에이전트가 정함(메인테이너가 번호를 물었다. 메인 에이전트가 정했다.)

**질문:** 셋으로 나눈 마일스톤에 어떤 번호를 줄까?

**결정:** 계산만 하는 테스트는 0.1.0, 파일과 DB는 0.1.1, 서버와 웹은 0.1.2다. 0.2.0부터의 번호는 그대로 둔다.

**이유:** 세 출시는 같은 증명의 길을 넓힌다. 뒤의 번호를 밀지 않으므로 기준과 이슈의 번호가 낡지 않는다.

**배경:** 마일스톤 하나가 출시 하나이고, 번호는 세 자리다.

**검토한 안**

- **택함:** 0.1.1과 0.1.2
- **버림:** 0.2.0과 0.3.0에 끼운다
  - 이유: 뒤의 마일스톤과 기준의 번호를 모두 바꿔야 한다
- **버림:** 0.2.0에 합친다
  - 이유: 독립 PBT의 목표와 섞인다

**관계**

- 참고한 결정: [Q663](evidence.md#q663)
- 이 결정을 참고한 것: [Q667](#q667)
- 이슈와 PR: [#45](https://github.com/hhko/Proofmark/issues/45)
- 인용한 파일: [`docs/retrospectives/walking-skeleton.md`](../../docs/retrospectives/walking-skeleton.md)

[색인으로](README.md)

<a name="q667"></a>
## Q667. 번호의 세 자리는 사용자에게 바뀌는 것으로 고른다

`지금 유효` · 2026-12-30 · 0.1.0 · 위임받아 에이전트가 정함(메인테이너가 세 자리의 원칙을 정하자고 했다. 내용은 메인 에이전트가 정했다.)

**질문:** 마일스톤을 만들거나 나눌 때 어느 자리를 올려야 할까?

**결정:** 사용자의 코드를 고쳐야 하면 major, 새 목표를 이루면 minor, 목표가 그대로이고 코드를 고치지 않아도 되면 patch를 올린다. v1.0.0 전에는 코드를 고쳐야 하는 변경은 minor에서 내고, 같은 목표를 더 넓은 범위에 적용하는 것은 patch에서 낸다. 급한 버그 수정은 다음 patch 번호를 쓰고, 그 번호를 계획한 마일스톤을 하나씩 뒤로 민다.

**이유:** v1.0.0부터는 SemVer를 그대로 따른다. 그 전에는 SemVer가 자리의 뜻을 정하지 않으므로, 사용자가 번호만 보고 코드를 고칠 일이 있는지 알게 한다.

**배경:** 번호가 세 자리라는 것만 정해져 있어 나눈 마일스톤의 번호를 고를 근거가 없었다. 0.1.1은 출시 뒤 버그 수정의 예이기도 했다.

**검토한 안**

- **택함:** 사용자에게 바뀌는 것으로 고른다
- **버림:** 기능이 늘면 늘 minor를 올린다
  - 이유: 같은 목표를 나눌 때마다 뒤의 마일스톤 번호가 모두 밀린다
- **버림:** 급한 수정에 네 번째 자리를 쓴다
  - 이유: 도구와 SemVer가 세 자리만 받는다

**관계**

- 참고한 결정: [Q281](#q281), [Q664](#q664)
- 이슈와 PR: [#340](https://github.com/hhko/Proofmark/issues/340)
- 인용한 파일: [`docs/how-we-work.md`](../../docs/how-we-work.md)

[색인으로](README.md)
