<!-- 생성됨: ssot/glossary.json → dotnet tasks.cs -- glossary render. 직접 편집하지 마세요. -->
# 용어집

Proofmark에서 쓰는 말의 정의입니다. 사용 금지어는 `dotnet tasks.cs -- glossary check`가 검사합니다.

## Agent

`agent` · collab

Collaboration layer의 계약을 따라 property와 구현을 작성하는 바깥의 LLM 코딩 도구(Claude Code 등). 패키지의 일부가 아니다.

_쓰지 않는 말_: bot, assistant

_관련_: Collaboration layer

## Collaboration layer

`collaboration-layer` · collab

Engine 위에서 요구사항, Property, TDD 단계를 잇고 에이전트의 산출물을 판정하는 계층. LLM을 호출하지 않는다.

_쓰지 않는 말_: AI layer, integration layer

_관련_: Engine, Agent, Requirement

## Engine

`engine` · engine

Property를 실행하는 독립 PBT 라이브러리. 값 생성, 축소, 재현을 담당하며 협업 레이어 없이도 쓸 수 있다.

_쓰지 않는 말_: core, runtime

_관련_: Property, Collaboration layer

## Experiment

`experiment` · engine, collab

반증할 수 있는 가설 하나를 정해진 기한 안에 실행해 판정하는 버리는 활동. 코드는 버려도 가설, 반증 조건, 판정은 남는다.

_쓰지 않는 말_: spike, PoC

_관련_: Requirement

## Property

`property` · engine, collab

모든 생성 입력에 대해 성립해야 하는 실행 가능한 명제.

_쓰지 않는 말_: PBT test

_관련_: Requirement, Engine

## Requirement

`requirement` · collab

사람이 승인한, 시스템이 지켜야 할 행동 하나. EARS 문장 하나로 쓰고 이름과 개정 번호로 식별한다. 하나 이상의 Property로 증명된다.

_쓰지 않는 말_: user story, feature request

_관련_: Property
