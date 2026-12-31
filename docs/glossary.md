<!-- 생성됨: ssot/glossary.json → dotnet tasks.cs -- glossary render. 직접 편집하지 마세요. -->
# 용어집

Proofmark에서 쓰는 말의 정의입니다. 사용 금지어는 `dotnet tasks.cs -- glossary check`가 검사합니다.

## Acceptance

`acceptance` · repo

ADR 초안이 번호를 받아 동결되는 일. 결정이 현실에서 처음 확인되는 사건에서 일어난다. 저장소 결정은 처음 강제하는 커밋에서, 제품 결정은 증거 항목의 마일스톤을 닫을 때다. 증거 항목은 함께 설계하는 설계 묶음이거나, 머리말 evidence가 가리키는 기준이나 기능이다. 마일스톤을 닫는 압력이나 논의가 끝났다는 선언은 수락의 근거가 아니다.

_관련_: ADR, Ordinal, Milestone

## ADR

`adr` · repo

결정 기록(Architecture Decision Record). 결정의 이유(배경, 기각한 안, 결과)만 담고, 지금 지킬 규칙은 그것을 강제하는 곳이 소유한다. 병합한 뒤 의미를 바꾸려면 새 ADR로 대체하거나 보완한다.

_관련_: Ordinal

## Agent

`agent` · collab

Collaboration layer의 계약을 따라 property와 구현을 작성하는 바깥의 LLM 코딩 도구(Claude Code 등). 패키지의 일부가 아니다.

_쓰지 않는 말_: bot, assistant

_관련_: Collaboration layer

## Approval

`approval` · collab

골격에서는 메인테이너가 PR로 병합해 main에 들어온 요구사항을 승인한 것으로 본다. 승인 뒤의 변경은 hash 잠금이 잡는다. property 목록의 승인과 잠금은 approval 설계 묶음이 정한다.

_관련_: Requirement, Maintainer

## Approved version

`approved-version` · collab

승인 때의 property. git의 승인 커밋에서 꺼내 지금 판과 같은 변이 묶음에 돌린다.

_관련_: Approval, Rejection set

## Collaboration layer

`collaboration-layer` · collab

Engine 위에서 요구사항, Property, TDD 단계를 잇고 에이전트의 산출물을 판정하는 계층. LLM을 호출하지 않는다.

_쓰지 않는 말_: AI layer, integration layer

_관련_: Engine, Agent, Requirement

## Customer

`customer` · repo

Proofmark가 가치를 주려는 사람이나 에이전트의 유형(dev, pair, agent, reviewer).

_관련_: Milestone

## Definition version

`definition-version` · repo

출시 기준의 정의, 측정 장비, 기준선 중 하나라도 바뀌면 올리는 번호(definitionVersion). 의미가 같아도 오를 수 있어 리비전과 구분한다.

_관련_: Release criterion, Revision

## Engine

`engine` · engine

Property를 실행하는 독립 PBT 라이브러리. 값 생성, 축소, 재현을 담당하며 협업 레이어 없이도 쓸 수 있다.

_쓰지 않는 말_: core, runtime

_관련_: Property, Collaboration layer

## Engine stub

`engine-stub` · engine, collab

엔진이 판정마다 제품 IL에서 메서드 본문을 바꿔 만든 틀린 코드. 기본 stub은 빈 값이나 음수를 돌려주고, 그것을 모두 통과한 property에만 받은 값에서 셈한 엉뚱한 답을 내는 stub을 더 쓴다. 같은 빌드에서는 늘 같다.

_관련_: Red, Rejection set

## Example

`example` · repo

기능을 함께 쓰는 실제 프로젝트 모양의 앱. examples/에 두고 마일스톤마다 자란다. 단계별 설명은 튜토리얼이 맡는다.

_관련_: Tutorial

## Experiment

`experiment` · engine, collab

반증할 수 있는 가설 하나를 정해진 기한 안에 실행해 판정하는 버리는 활동. 코드는 버려도 가설, 반증 조건, 판정은 남는다.

_쓰지 않는 말_: spike, PoC

_관련_: Requirement

## False green

`false-green` · collab

테스트가 통과했는데 요구사항이 지켜지지 않은 상태. 두 층이 있다. 예시 테스트는 통과했지만 코드가 틀린 층(어떤 PBT든 property로 찾는다)과, property가 통과했지만 아무것도 증명하지 않는 층(Proofmark의 관문이 막는다).

_관련_: Vacuous property, Red

## Gate

`gate` · collab

CLI가 '증명됨'을 주기 전에 요구하는 조건. 지금은 Red record 하나다. 검사 0회로 거부된 property는 엔진의 실패이고 관문이 아니다.

_관련_: Verdict, Red record

## Identifier

`identifier` · repo

항목을 가리키는, 만든 뒤 바꾸지 않는 이름. 이름표일 뿐 설명이 아니므로 바뀌는 정보(날짜, 상태, 범주)는 필드에 둔다. 문서에서는 유형별 정식 표기를 백틱 안에 쓴다.

_쓰지 않는 말_: 실험 번호

_관련_: Item, Ordinal

## Item

`item` · repo

저장소에서 식별자로 부르는 단위(ADR, 실험, 출시 기준, 마일스톤 등). 어떤 유형이 있는지는 ssot/item-types.json이 정한다.

_관련_: Item type, Identifier

## Item type

`item-type` · repo

항목의 유형. 유형마다 부류(추가 전용 기록, 생애주기가 있는 기록, 살아 있는 정의), 식별자 규칙, 산문 표기, 원본 위치를 ssot/item-types.json에 적는다. 파일의 분류(layout.json의 kind)와는 다른 말이다.

_쓰지 않는 말_: item kind

_관련_: Item

## Maintainer

`maintainer` · repo

이 저장소에서 무엇을 만들지 정하고, ADR을 수락하고, PR을 병합하고, GitHub 저장소 설정을 바꾸는 사람. 코딩 에이전트는 메인테이너가 아니다. 한국어 문서에서는 '메인테이너'로 쓴다.

_쓰지 않는 말_: 저장소 소유자

_관련_: Agent

## Milestone

`milestone` · repo

미션의 증거를 늘리는, 출시할 수 있는 수직 증분 하나(0.1.0, pre-0.1.0 등). 기간이 아니라 출시 기준으로 닫고 버전 하나에 대응한다. 순서는 roadmap.json의 배열 순서이고, 기능이 어느 마일스톤에 드는지는 feature-matrix.json의 연결에서 따라 나온다. Scrum의 증분(Increment)에 해당한다.

_쓰지 않는 말_: sprint, 스프린트

_관련_: Release criterion, Customer

## Mission

`mission` · repo

비전을 이루려고 Proofmark가 하는 일. 세 가지 약속이 이를 지키는 방법이고, 출시 기준으로 잰다. 원문은 README가 소유한다.

_관련_: Vision, Release criterion

## Ordinal

`ordinal` · repo

순서를 나타내는 표시용 번호. ADR 번호만 식별자를 겸하며, 범주의 수락 사건에서 받는다(ssot/item-types.json의 adr.scopes).

_관련_: Identifier, ADR

## Outcome

`outcome` · engine

한 실행에서 property 하나에 일어난 일. 통과, 실패, 검사 0회로 거부, 취소 가운데 하나이고 엔진이 결과 파일에 적는다. 끝나지 않은 실행은 시작했다고만 적혀 있다. 증거로 믿을 만한지는 말하지 않는다.

_관련_: Verdict, Property

## Property

`property` · engine, collab

모든 생성 입력에 대해 참이어야 하는, 실행할 수 있는 주장. 코드에서는 `[Proposition]` 특성으로 표시한다. 한국어 문서에서도 이 개념은 property라고만 부른다.

_쓰지 않는 말_: PBT test, 명제

_관련_: Requirement, Engine

## Property code

`property-code` · engine, collab

`[Proposition]` 본문과 거기서 닿는 테스트 프로젝트의 코드. 제품 코드는 들지 않는다.

_관련_: Property, Red record

## Red

`red` · engine, collab

property가 틀린 코드(골격에서는 엔진 stub)에서 단언으로 실패한 상태. 판정마다 다시 얻는다. 준비 코드의 예외나 구현이 없어서 던진 예외(NotImplementedException)는 red가 아니다.

_관련_: Property, Engine stub, Rejection set, False green

## Red record

`red-record` · collab

red를 보인 사실을 남기는 파일. 반증한 재현 토큰과 Property code의 해시를 담아 테스트 프로젝트에 커밋하고, Property code가 바뀌면 무효가 된다.

_관련_: Red, Property code, Verdict

## Rejection set

`rejection-set` · collab

property가 단언으로 거부한 틀린 코드(엔진 stub과 변이)의 집합. 지금 판의 거부 집합이 승인 판의 거부 집합을 모두 담아야 약화가 아니다.

_관련_: Engine stub, Approved version, Verdict

## Release criterion

`criterion` · repo

출시 판정에 쓰는 정량 질문 하나. 정의, 장비, 문턱값, 상태, 변경 이력을 ssot/release-criteria.json에 둔다. 지우지 않고 retired로 둔다.

_관련_: Milestone, Definition version

## Requirement

`requirement` · collab

사람이 승인한, 시스템이 지켜야 할 행동 하나. EARS 문장 하나로 쓰고 이름과 개정 번호로 식별한다. 하나 이상의 Property로 증명된다.

_쓰지 않는 말_: user story, feature request

_관련_: Property

## Revision

`revision` · repo

요구사항의 의미가 바뀔 때 사람이 올리는 번호(req~이름~리비전). 측정 장비만 바뀌어도 오르는 정의 버전과 다르다.

_관련_: Requirement, Definition version

## Tutorial

`tutorial` · repo

Proofmark를 배우는 단위. 글과 그 코드를 tutorials/<ID>/에 함께 둔다. 마일스톤의 목표를 한 이야기로 잇는 마일스톤 튜토리얼과, 기능 하나를 익히는 기능 튜토리얼이 있다.

_관련_: Example, Milestone

## Vacuous property

`vacuous-property` · engine, collab

구현이 무엇이든 참이거나 아무것도 검사하지 않는 property. 전제 조건이 모든 입력을 걸러 검사가 한 번도 돌지 않는 property가 그 예다. 약속 2가 거부한다.

_관련_: Property, False green

## Verdict

`verdict` · collab

Outcome과 그 판정의 거부 결과를 보고 내리는 판정. 구현에서 통과하고, 틀린 코드를 하나 이상 단언으로 거부하고, 같은 요구사항의 property와 함께 기본 stub을 모두 거부했을 때만 '증명됨'이다. 한 세션에 Outcome이 여럿이면 가장 나쁜 것을 본다. 리포트와 종료 코드가 이것을 전한다. '증명됨'과 종료 코드 0은 proofmark test가 제가 열고 봉인한 세션을 판정할 때만 나온다. 봉인한 세션을 report로 다시 판정하면 '증명됨'을 내지 않는다.

_관련_: Outcome, Red, False green

## Vision

`vision` · repo

Proofmark가 가려는 세상. 목표의 맨 위에 있고 미션을 품는다. 직접 재지 않고 미션의 기준을 거쳐 잰다. 원문은 README가 소유한다.

_관련_: Mission
