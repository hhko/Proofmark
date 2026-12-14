---
amends: []
scope: product
evidence: `feature:platform`
---

# 마일스톤마다 NuGet과 GitHub 릴리스로 내기

## 배경

마일스톤은 버전 하나에 대응하고, 출시는 main의 `v<버전>` 태그로 정의되어 있다(`release check`). 그런데 태그를 단 뒤 무엇이 어떻게 공개되는지는 정하지 않았다. 메인테이너는 마일스톤을 닫을 때마다 nuget.org와 GitHub 릴리스에 명시적으로 내고, 릴리스 노트는 영문을 기본으로 한국어를 따로 두되 서로 링크로 오가게 하기를 원했다(Q278~Q285).

조사(2026-12-14)에서 확인한 사실이 결정을 좁힌다. nuget.org에 올린 버전은 지울 수 없고 unlist만 된다. nuget.org는 `PackageReleaseNotes`를 Markdown 없이 일반 텍스트로 보이고, 줄바꿈과 http(s) URL만 살리며, 35,000자까지 받는다. 신뢰 게시(Trusted Publishing)는 GitHub OIDC로 1시간짜리 키를 받아, 저장소에 API 키를 두지 않는다. 새로 만드는 API 키는 최대 30일만 유효하다. GitHub 릴리스는 태그 고정 링크(`blob/<태그>/<경로>`)로 그 시점의 파일을 가리킬 수 있다. MinVer는 가장 가까운 태그에서 버전을 계산하고, 얕게 받은 저장소에서는 태그를 찾지 못해 조용히 `0.0.0-alpha`로 넘어간다.

## 결정

- **명시적인 두 행동으로만 낸다.** 메인테이너가 main의 커밋에 `v<버전>` 태그를 push하면 릴리스 워크플로가 돈다. 워크플로는 태그가 main의 역사에 있는지, 그 마일스톤의 `release check`가 남은 일 0인지, 릴리스 노트와 패키지 버전이 맞는지 확인한다. 게시는 GitHub environment `release`에서 메인테이너가 승인해야 한다.
- **NuGet은 신뢰 게시로 올린다.** 정책은 이 저장소, `release.yml`, environment `release`에 묶는다. 저장소에 API 키를 두지 않는다.
- **버전은 태그에서 계산한다(MinVer).** 라이브러리와 CLI 도구가 같은 태그에서 같은 버전을 받는다. 태그 없는 빌드는 출시판이 아님이 버전에 드러난다. 워크플로는 전체 이력을 받고, 만든 패키지의 버전이 태그와 다르면 멈춘다.
- **0.x 마일스톤도 하이픈 없는 정식 번호로 낸다.** 태그 `v<major>.<minor>.<patch>`, 같은 NuGet 버전, 마일스톤 `<major>.<minor>`가 하나로 이어진다. GitHub 릴리스도 prerelease로 표시하지 않는다. 0.x가 API 변경을 허용한다는 것은 SemVer와 README가 이미 말한다.
- **릴리스 노트는 버전마다 두 파일이다.** `releases/<버전>.md`(영문, 기본)와 `releases/<버전>.ko.md`(한국어). 각 파일의 첫 줄은 상대 언어 파일을 태그 고정 절대 링크로 가리킨다. 두 파일은 마일스톤을 닫는 PR에서 쓰므로, 태그가 가리키는 커밋에 이미 들어 있다.
- **라이브러리 패키지는 `Proofmark` 하나다.** 엔진(`lib/net11.0`)과 소스 생성기·분석기(`analyzers/dotnet/cs`)를 한 패키지에 담고, 생성기 프로젝트와 테스트 프로젝트는 `IsPackable=false`로 따로 내지 않는다. 엔진과 생성기가 같은 버전으로만 함께 설치되므로, 생성기가 만든 property ID와 엔진이 서로 다른 버전에서 어긋날 수 없다. CLI는 `PackAsTool`로 따로 낸다(`ADR draft-engine-entry`의 패키지).
- **세 곳이 같은 영문 파일을 쓴다.** GitHub 릴리스 본문과 NuGet의 `PackageReleaseNotes`에 영문 파일을 그대로 넣는다. 그래서 노트는 일반 텍스트로 읽혀도 되는 형식(제목, 목록, 절대 URL)만 쓰고, 표, 이미지, 상대 링크는 쓰지 않는다. GitHub 릴리스에는 `.nupkg`와 `.snupkg`를 붙이고, 초안으로 만든 뒤 NuGet 게시가 끝나면 공개한다.

명세(워크플로 단계, 노트 형식 검사, MSBuild 속성)는 `.github/workflows/release.yml`, `Directory.Build.props`, `docs/how-we-work.md`가 소유한다.

## 기각한 안

- **수동 실행(`workflow_dispatch`)으로만 배포:** 출시가 태그라는 정의와 따로 놀고, 태그 없이도 게시할 수 있게 된다.
- **태그 push만으로 승인 없이 게시:** 지울 수 없는 게시 직전에 검사 결과를 보고 멈출 기회가 없다.
- **API 키를 secret으로:** 30일마다 갱신해야 하고, 새는 키가 생긴다.
- **패키지 없이 워크플로가 태그에서 `-p:Version`을 넘김:** 로컬 빌드와 CI 빌드의 버전이 다른 원본을 갖는다. Nerdbank.GitVersioning(`version.json`이 원본)과 GitVersion(브랜치 설정이 원본)은 버전의 원본이 태그가 아니어서, 출시가 태그라는 정의와 둘이 된다.
- **0.x에 `-preview` 접미사:** 버전 번호가 마일스톤 태그와 달라진다. GitHub만 prerelease로 표시하면 정식 출시 전까지 최신 릴리스가 없다.
- **`docs/releases/`에 노트:** 한 버전의 출시 기록(지표 스냅숏 `releases/<버전>.json`과 노트)이 두 폴더로 나뉜다.
- **NuGet에는 요약과 링크만, 또는 Markdown을 텍스트로 변환:** 요약만 두면 세 곳의 노트가 달라지고, 변환은 도구를 하나 더 만든다.
- **생성기를 `Proofmark.Generators` 패키지로 따로:** 사용자가 둘을 함께 설치하고 버전을 맞춰야 한다. 버전이 어긋나면 생성기가 만든 코드와 엔진의 API가 맞지 않는다.
- **노트를 태그 뒤 별도 커밋으로:** 태그 고정 링크가 가리킬 파일이 태그 시점에 없다.

## 결과

- 첫 게시 전에 메인테이너가 세 가지를 설정한다. nuget.org의 신뢰 게시 정책, GitHub environment `release`(필수 검토자), 저장소 변수 `NUGET_USER`(nuget.org 프로필 이름). 이 설정은 `ssot/github.json` 밖에 있다.
- 첫 버전을 OIDC로 올릴 수 있는지는 확인하지 못했다. 첫 게시가 거부되면 그 한 번만 짧은 수명의 API 키로 올린다.
- `release check`는 동결 중이라 노트를 보지 않는다. 노트 검사는 릴리스 워크플로가 맡는다.
- 열린 원격 브랜치가 있으면 `release check`가 남은 일로 보이므로, 릴리스는 열린 PR이 없을 때 한다.
