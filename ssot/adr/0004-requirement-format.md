---
scope: product
---

<!-- 생성: refs render. 직접 고치지 마세요 -->
> 초안 `ADR draft-product-identifiers`이 이 결정을 바꾸려 합니다(수락 전).
<!-- /생성 -->

# 요구사항 형식: Markdown + EARS 한 문장 + 이름 기반 ID와 revision + hash 잠금

요구사항은 `*.req.md`에 쓰고, 요구사항 하나에 EARS 문장 정확히 하나(Kiro의 `THE SYSTEM SHALL` 변형 허용)와 `Domain:`(입력 정의역), `Examples:`, `Status:`, `Needs:` 필드를 둔다. ID는 OpenFastTrace 호환 `req~<이름>~<revision>`이다. 일련번호(`FR-001`)는 브랜치끼리 충돌하고, 위치 번호(`3.1`)는 순서를 바꾸면 깨지기 때문이다. 의미가 바뀌면 사람이 revision을 올리고, 본문을 정규화한 content hash를 lock 파일에 남겨 "본문은 바뀌었는데 revision이 그대로인" 경우를 CI가 잡는다. property는 `[Covers("req~...~2")]`로 참조하고 Roslyn analyzer가 없는 ID, revision 불일치, property 없는 요구사항, 요구사항 없는 property(`[Derived]` 예외)를 진단한다. 근거: `src/collab/docs/research/llm-collaboration-catalog.md`와 3라운드 조사(EARS RE'09, OpenFastTrace, Doorstop fingerprint, StrictDoc, ISO/IEC/IEEE 29148 singular).

## Considered Options

- Gherkin(Reqnroll 호환): 예제 중심이라 "for any" property와 맞지 않는다.
- C# attribute만: 요구사항 원문이 코드 밖에 남지 않아 사람 승인이 어렵다.
- OpenFastTrace 직접 사용: GPL-3.0이라 링크하지 않는다. 형식만 호환시켜 외부 CLI로 교차 검증할 수 있게 둔다.
