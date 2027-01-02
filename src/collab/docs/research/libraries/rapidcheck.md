permissive (BSD-2-Clause, `reference/permissive/rapidcheck`, 커밋 2c3c4365aca21ef4e612768fdc95b1ce8b39a651)

# RapidCheck: 저장한 반례가 아직 실패하는지 확인하고 아니면 오류로 말하기

> 스냅숏(2027-01-02, 커밋 d1ba3cb 기준). 조사 당시의 기록이며 규칙의 원천이 아닙니다. 낡아도 고치지 않고, 다시 조사하면 새로 씁니다. 현재 규칙은 `AGENTS.md`와 `ssot/`에 있습니다.

- 근거: 고정 커밋의 소스와 문서를 읽은 결과. 빌드하거나 실행하지 않았다. 경로는 저장소 기준이다.
- 읽은 파일: `src/detail/Testing.cpp`, `src/detail/PropertyContext.cpp`, `src/detail/Assertions.cpp`, `include/rapidcheck/detail/Property.hpp`, `include/rapidcheck/detail/TestParams.h`(기본값), `include/rapidcheck/gen/Create.hpp`, `include/rapidcheck/fn/Common.h`, `doc/distribution.md`, `doc/debugging.md`, `doc/state.md`(1~137줄).

## 읽은 것

### 1. 조금만 확인하는 테스트

- 재는 기능은 없다. 입력에 꼬리표를 달아 비율을 보여 줄 뿐이고 판정은 바꾸지 않는다(`doc/distribution.md:3-46`).
- 확인을 하나도 하지 않은 property도 예외만 없으면 통과다(`include/rapidcheck/detail/Property.hpp:44-51`).

### 2. 틀린 답을 무엇으로 만드나

- 찾지 못했다. 무작위 함수를 만드는 생성기는 없다(`include/`, `doc/`에서 `std::function`을 찾음). 늘 같은 값을 주는 함수만 있다(`include/rapidcheck/fn/Common.h:9-13`).
- 상태가 있는 것은 실제 제품을 돌리지 않고 본(model)만으로 올바른 명령 차례를 만든다(`doc/state.md:28`). 줄일 때도 앞선 조건을 다시 본다(`:77`).

### 3. 흔들리는 테스트

- **저장한 반례를 다시 돌릴 때는 정말 실패하는지 본다.** 실패하지 않으면 "되살린 결과가 실패가 아니다"라는 오류다. 길을 따라갈 수 없으면 다른 오류다(`src/detail/Testing.cpp:164-180`).
- **처음 찾을 때는 보지 않는다.** 가장 작은 반례를 한 번 더 돌려 그 설명을 쓰지만, 이번에도 실패했는지는 확인하지 않고 실패로 낸다(`src/detail/Testing.cpp:139-149`). 흔들리는 테스트라면 통과한 실행의 설명이 실패로 실릴 수 있다(코드에서 따진 것).

### 4. 끝나지 않음, 비동기

- 찾지 못했다. `include/`, `src/`, `doc/`에서 `timeout`을 찾아 나온 것이 없다.

### 5. 빈 값과 도는 구조

- 재귀 생성기는 늦게 부르기만 한다(`include/rapidcheck/gen/Create.hpp:15-20`). `recurs`, `cycl`로 찾았으나 도는 객체를 다루는 것은 없다.

### 6. 빨리

- **버린 것이 잇따르면 크기를 조금씩 키운다.** 작은 값만 나와 조건을 못 맞추는 자리에서 벗어나려는 것으로 보인다(`src/detail/Testing.cpp:45-46`, `:61-74`).

## Proofmark에 주는 것

| 배운 것 | 쓸 자리(이슈) | 쓸지 |
|---|---|---|
| 되살린 반례가 실패하지 않으면 오류로 말한다 | 흔들림(#268) | 쓴다. 통과로 넘기지도, 실패로 세지도 않는다 |
| 길을 못 따라간 것과 실패가 사라진 것을 가른다 | #268 | 쓴다. 앞은 생성기가 바뀐 것이고 뒤는 코드가 고쳐졌거나 흔들리는 것이다 |
| 마지막 실행의 결과를 보지 않는 것 | #268 | 따르지 않는다. 알리는 값은 실패한 그 실행의 것이어야 한다 |
| 아무것도 확인하지 않아도 통과 | 조금만 확인하는 테스트(#226) | 따르지 않는다 |
| 잇따라 버리면 크기를 키우기 | 빨리(v0.1.4) | 보류. 우리에게서 버림이 문제인지 먼저 재야 한다 |

새로 쓸 생각은 적다. 질문 2, 4, 5에는 답이 없다.

## 확인하지 못한 것

- 줄이기와 생성기의 속, 시험(`test/`), 시험 틀 연결(`extras/`)은 읽지 않았다.
- 상류는 보지 않았다.
