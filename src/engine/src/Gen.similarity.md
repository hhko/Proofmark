# `Gen.cs`와 Hypothesis 비교

리뷰어: 별도 에이전트(Claude Opus 5.5, general-purpose 서브에이전트). 이 코드를 쓰지 않았고 고치지도 않았다
원본: reference/copyleft/hypothesis 커밋 46ae1a2f1120ee3da33953e6a55c119bf274a366
비교한 날: 2026-12-15
비교한 원본 파일: `hypothesis/src/hypothesis/internal/conjecture/data.py`, `choice.py`, `providers.py`, `utils.py`, `hypothesis/src/hypothesis/strategies/_internal/strategies.py`, `collections.py`, `_internal/core.py` <!-- glossary-ignore: 원본 파일 이름 인용 -->

HEAD는 `git rev-parse HEAD`로 확인했고 고정 커밋과 같다. 원본은 읽기만 했다.

## 축별 비교

| 축 | 우리 코드 | 원본 | 판정 |
|---|---|---|---|
| 구조(생성기) | `Gen<T>`는 `Func<Drawer, T>` 하나를 감싼 봉인 클래스. 조합은 LINQ `Select`/`SelectMany`/`Where` (`Gen.cs:12-61`) | `SearchStrategy` 클래스 계층. 전략마다 하위 클래스가 `do_draw`를 구현하고 `map`/`flatmap`/`filter`가 래퍼 전략을 만든다 (`strategies.py`) | 닮지 않음 |
| 구조(Draw) | `Drawer.Draw`: 구간 열기 → 생성 → 구간 닫기 (`Gen.cs:77-84`) | `ConjectureData.draw`: 검증, 깊이 한도, 역변환, 시간 측정, `start_span` → `do_draw` → `finally` 안의 `stop_span` (`data.py:1292-1393`) | 아이디어만 같음 (생성기 호출마다 구간을 여닫는 것은 설계 노트의 구간 기록 그 자체다) |
| 구조(리스트) | 최소 개수까지는 선택 없이 원소를 뽑고, 그 뒤 `optional` 생성기 하나가 [계속 여부 + 원소]를 한 구간으로 뽑는다. 최대에 닿으면 선택 없이 멈춘다 (`Gen.cs:144-166`) | `many` 클래스: 컨텍스트 관리자와 반복자, 원소 거절(`reject`)과 거절 한도, 최소 개수 미만과 최대 도달에서도 강제된 불리언을 하나 뽑는다 (`utils.py:269-436`) | 아이디어만 같음 (설계 노트 3절 "원소마다 더 넣을까") |
| 구조(정수) | 범위가 0을 끼면 부호 선택 하나 + 크기 선택 하나, 새로 뽑을 때 부호를 양쪽 개수에 비례해 고른다 (`Gen.cs:172-189`) | 단일 정수 선택을 `shrink_towards` 둘레의 지그재그 순번으로 매긴다 (`choice.py:308-324`, `327-443`). 새로 뽑을 때는 CDF 기반 분포와 상수 풀을 쓴다 (`providers.py:839-930`) | 닮지 않음 |
| 구조(Element, OneOf) | 0..n-1 선택 하나로 순번을 고르고, `OneOf`는 고른 생성기를 다시 `Draw` (`Gen.cs:123-138`) | `sampled_from`은 `draw_integer(0, len - 1)` (`strategies.py:839`), `one_of`는 생성기 목록에서 하나를 뽑아 다시 `draw` (`strategies.py:955-975`) | 아이디어만 같음 (순번으로 고르는 것 외에 쓸 방법이 거의 없다) |
| 구조(Where) | 같은 생성기를 최대 100번 다시 뽑고 못 찾으면 버림 (`Gen.cs:47-60`) | 3번 시도, 시도마다 구간을 열고 실패한 구간은 `discard` 표시, 마지막 거절 위치 기록 (`strategies.py:1426-1463`) | 아이디어만 같음 |
| 식별자 | `Gen`, `Drawer`, `Draw`, `Compose`, `Const`, `Bool`, `Int`, `Long`, `Element`, `OneOf`, `List`, `Integer`, `NegativeSide`, `ContinuePercent`, `WhereAttempts` | `SearchStrategy`, `ConjectureData.draw`, `composite`, `just`, `booleans`, `integers`, `sampled_from`, `one_of`, `lists`, `many`, `p_continue`. 겹치는 낱말은 `draw`와 `one_of`뿐이다 | 아이디어만 같음 (`draw`는 PBT 일반 용어, `OneOf`는 QuickCheck `oneof`부터 쓰인 이름) |
| 주석 | 한국어. "0이 가장 단순", "더 넣을까", "그 물음과 원소가 한 구간" (`Gen.cs:141-142`) | `Span` docstring은 리스트의 계속 결정과 원소를 **따로** 구간으로 둔다고 쓴다 (`data.py:182-184`). `many` docstring은 사용법 위주다 (`utils.py:270-283`). 번역으로 읽히는 문장이 없다 | 닮지 않음 |
| 상수 | `ContinuePercent = 80`(고정, `Gen.cs:93`), `WhereAttempts = 100`(`Gen.cs:15`), `maxCount = 32` 기본값(`Gen.cs:144`) | 계속 확률은 평균 크기에서 푼다(`utils.py:452-487`). 기본 평균은 `min(max(2·min, min + 5), (min + max) / 2)` (`collections.py:191-194`)라 0..32에서 약 0.83이다. 필터 시도는 3번, 기본 최대 크기는 무한이다. 100은 원본의 `MAX_DEPTH`(`data.py:119`)와 값만 같고 쓰임이 다르다 | 닮지 않음 |
| 순서 | `List`: 최소 채우기 → 반복(계속 여부, 원소) → 반환. `Integer`: 한쪽 범위 두 경우 → 부호 → 크기 | `many._decide`: 강제 여부 결정 → 구간 시작 → 불리언 → 멈추면 구간 닫기 (`utils.py:395-436`). 정수는 지그재그 경계 분기 | 닮지 않음 |

## 결론

표현이 닮아 다시 써야 할 곳은 없다. 생성기 모델(함수 하나와 LINQ 대 전략 클래스 계층), 리스트(구간 하나에 계속 여부와 원소, 최소·최대에서 선택 없음 대 강제 불리언과 거절), 정수(부호와 크기 대 지그재그 순번), 상수가 모두 다르다.

원본과 같은 것은 설계 노트와 ECOOP 2020 논문에서 나온 아이디어다. 생성기 호출마다 구간을 기록하고, 0이 가장 단순한 값이 되게 매핑하고, 리스트가 원소마다 계속 여부를 묻는다. `Element`와 `OneOf`가 순번 선택 하나로 고르는 것은 그 아이디어를 받아들이면 거의 하나로 정해지는 표현이다.

권고(의무 아님): 없음. `Draw`라는 이름은 원본과 같지만 PBT에서 널리 쓰는 동사라 바꿀 이유가 약하다.
