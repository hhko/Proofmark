# `Choices.cs`와 Hypothesis 비교

리뷰어: 별도 에이전트(Claude Opus 5.5, general-purpose 서브에이전트). 이 코드를 쓰지 않았고 고치지도 않았다
원본: reference/copyleft/hypothesis 커밋 46ae1a2f1120ee3da33953e6a55c119bf274a366
비교한 날: 2026-12-15 (재검토)
비교한 원본 파일: `hypothesis/src/hypothesis/internal/conjecture/data.py`, `choice.py`, `providers.py`, `utils.py`, `engine.py`(상수만)

HEAD는 `git rev-parse HEAD`로 확인했고 고정 커밋과 같다. 원본 저장소의 Python 경로는 `hypothesis-python/`이 아니라 `hypothesis/`다. 원본은 읽기만 했다.

## 축별 비교

| 축 | 우리 코드 | 원본 | 판정 |
|---|---|---|---|
| 구조 | 값 타입 `Choice(Value, Max)`, `Span(Start, End, Depth)`, 기록 `ChoiceRecord`(갈래별 사전), 난수 `SplitMix64`, 출처 `ChoiceSource`(갈래별 `LaneState`, `Choose`/`StartSpan`/`EndSpan`) (`Choices.cs:9-183`) | `ConjectureData` 한 클래스가 재생(`prefix`), 제공자(`provider`), 관찰자, 구간 기록(`SpanRecord`의 trail 정수열 + `SpanProperty` 재생 계산), 상태(`Status`)를 함께 가진다 (`data.py:352-588`, `698-808`). 선택은 타입과 제약을 가진 `ChoiceNode`다. 갈래 개념이 없다 | 아이디어만 같음 |
| 구조(재생) | 기록이 모자라면 버림, 값이 상한을 넘으면 상한으로 클램프 (`Choices.cs:146-151`) | 기록이 모자라면 `max_choices`로 overrun (`data.py:680-696`, `905-906`). 타입이나 제약에 맞지 않는 값은 클램프가 아니라 가장 단순한 선택(index 0)으로 바꾼다 (`data.py:1225-1251`) | 아이디어만 같음 (재생 규칙이 다르다) |
| 구조(구간 깊이) | 열린 구간 스택, 닫을 때 남은 스택 크기를 깊이로 (`Choices.cs:158-170`) | `depth`를 -1에서 시작해 시작 때 올리고 (`data.py:1424-1437`), 깊이는 trail을 다시 훑어 시작 시점 스택 길이로 계산 (`data.py:451-461`) | 아이디어만 같음 (값은 같고 계산 방식이 다르다) |
| 식별자 | `Span`, `Start`/`End`/`Depth`, `StartSpan`/`EndSpan`, `DiscardReason.Overrun` | `Span`과 그 속성 `start`/`end`/`depth` (`data.py:175-252`), `start_span`/`stop_span` (`data.py:1424`, `1439`), `Status.OVERRUN`과 `mark_overrun` (`data.py:124-128`, `1544`) | 아이디어만 같음 (아래 결론 참고) |
| 식별자(그 밖) | `Choice`, `ChoiceRecord`, `ChoiceSource`, `Choose`, `Lane`, `MainLane`, `Budget`, `Replay`, `DiscardedCaseException`, `Unsatisfied` | `ChoiceNode`, `ConjectureData`, `for_choices`, `prefix`, `max_choices`, `max_length`, `Status.INVALID`. 대응하는 이름이 없다 | 닮지 않음 |
| 주석 | 한국어 요약 주석. 갈래, SplitMix64 이유, 클램프 규칙을 설명 (`Choices.cs:8-176`) | 영어 docstring. `Span` 설명은 메모리 절약 구조를 길게 다룬다 (`data.py:176-201`). 같은 뜻의 짧은 사실 하나("바깥이 깊이 0", `Choices.cs:11`과 `data.py:250`)만 겹친다. 번역으로 읽히는 문장은 없다 | 닮지 않음 |
| 상수 | `DefaultBudget = 8192` (`Choices.cs:93`) | `BUFFER_SIZE = 8 * 1024` (`engine.py:106`). 값이 같다. 단위는 다르다: 원본은 선택 크기의 합(`choice_size`)에 대한 한도이고 선택 개수 한도(`max_choices`)는 따로다 (`data.py:901-906`, `947-952`) | 아이디어만 같음 (값 일치, 아래 결론 참고) |
| 상수(난수) | SplitMix64의 `0x9E3779B97F4A7C15`, `0xBF58476D1CE4E5B9`, `0x94D049BB133111EB`, 시프트 30/27/31 (`Choices.cs:63-67`), 갈래 섞기 `0xD1B54A32D192ED03` (`Choices.cs:177`), 거절 표본 `(0 - n) % n` (`Choices.cs:75`) | 원본 소스 전체에 이 값들이 없다(grep). 원본은 Python `random`을 쓰고, 바이트열 제공자는 비트 길이 거절 표본을 쓴다 (`providers.py:1163-1189`) | 닮지 않음 (SplitMix64는 Steele·Lea·Flood 2014의 공개 알고리즘, 거절 표본은 널리 알려진 관용구) |
| 순서 | `Choose`: 예산 검사 → 새로 뽑기/재생 분기 → 기록 추가 (`Choices.cs:137-154`) | `_draw`: overrun 검사 → 재생/제공자 분기 → NaN 정리 → 관찰자, 크기 검사, 노드 추가 (`data.py:885-965`) | 아이디어만 같음 (검사 → 값 얻기 → 기록은 이 설계에서 피할 수 없는 순서다) |

## 결론

표현이 닮아 다시 써야 할 곳은 없다. 타입 분해, 재생 규칙(클램프 대 index 0), 갈래, 난수원, 구간 깊이 계산이 모두 원본과 다르고, 주석에 번역으로 읽히는 문장이 없다.

가장 가까운 곳은 다음 세 가지다. 저작권상으로는 짧은 기능적 이름과 숫자 하나라 표현으로 보지 않는다.

- `Span(Start, End, Depth)`와 `StartSpan`/`EndSpan` (`Choices.cs:12`, `158-170`): 원본의 `Span`과 `start`/`end`/`depth`, `start_span`과 같은 이름 조합이다. "span"이 ECOOP 2020 논문의 용어인지는 확인하지 못했다(설계 노트는 "구간 기록"이라고만 쓴다). 구간을 뜻하는 흔한 영어 단어이고, 필드 셋은 구간의 정의에서 바로 나온다.
- `DiscardReason.Overrun` (`Choices.cs:18`): 원본 `Status.OVERRUN`과 같은 낱말이다.
- `DefaultBudget = 8192` (`Choices.cs:93`): 원본 `BUFFER_SIZE`와 같은 값이다. 단위는 다르다.

실험 문서(`src/engine/experiments/archive/choice-sequence-shrink/README.md` 137행)는 이 세 가지를 이미 짚고 "제품 구현에서는 이름을 새로 정하고, 상한은 측정 근거로 다시 정한다"고 적었다. 제품 코드는 셋을 그대로 두었다. 저작권상 다시 쓸 의무는 아니지만 그 약속과 어긋나므로 다음을 권한다. `Span`은 다른 이름(예: `DrawRange`)으로 바꾸거나 남기는 이유를 적는다. `Overrun`은 `Exhausted`나 `BudgetExceeded`처럼 뜻을 드러내는 이름으로 바꾼다. `8192`는 축소 벤치마크로 잰 값으로 바꾸거나, 그때까지 원본과 값이 같다는 사실을 가설 주석에 적는다.

## 재검토(2026-12-15)

커밋 `4ca8ea8` 이후의 변경(`git diff 4ca8ea8 -- src/engine/src/Choices.cs`)을 다시 보았다. 위 표는 첫 검토 때의 이름으로 적혀 있다.

- 이름 바꾸기: `Span` → `DrawRange` (`Choices.cs:12`), `Spans()`/`SpanTable` → `Ranges()`/`RangeTable` (`Choices.cs:43`, `50`), `StartSpan`/`EndSpan` → `OpenRange`/`CloseRange` (`Choices.cs:159-171`), `DiscardReason.Overrun` → `Exhausted` (`Choices.cs:18`). 두 파일에 `Span`, `Overrun`, `StartSpan`, `EndSpan`이 남아 있지 않다(grep). 원본의 `Span`/`start_span`/`stop_span`, `Status.OVERRUN`/`mark_overrun`과 겹치던 낱말이 없어졌다. 필드 `Start`/`End`/`Depth`는 구간의 정의에서 나오는 이름이라 그대로 두어도 된다. 판정: 식별자 축은 "닮지 않음"으로 바뀐다.
- `DefaultBudget = 8192` (`Choices.cs:94`): 값은 그대로이고, 주석(`Choices.cs:92-93`)이 원본의 버퍼 크기와 값이 같다는 것과 다시 정할 예정임을 밝힌다. 첫 검토에서 권한 두 방법 가운데 하나를 따랐다. 값 하나는 표현이 아니므로 판정은 "아이디어만 같음"으로 둔다. 측정으로 다시 정할 일은 남아 있다.
- 그 밖의 구조, 재생 규칙, 순서, 상수는 바뀌지 않았다.

재검토 결론: 표현이 닮은 곳은 없다. 첫 검토의 세 가지 메모 가운데 이름 둘은 해결되었고, `8192`는 주석으로 드러냈으며 측정으로 다시 정할 일만 남았다.

## 재검토(2026-12-20)

리뷰어: 별도 에이전트(Claude Opus 5.5). 이 코드를 쓰지 않았고 고치지도 않았다
비교한 우리 코드: 커밋 3dba26565eab2f4d62ddfff2d73df7c726496489
원본: reference/copyleft/hypothesis 커밋 29d9e1d8226a72a41db70cf5950b17f2626d9bf2 (앞 절의 46ae1a2f에서 옮겨졌다. `git rev-parse HEAD`로 확인)

**바뀐 것:** `git diff d88b93e HEAD -- src/engine/src/Choices.cs`.

- 064b800: 구간마다 낸 값의 형식을 적는 `Kinds`와 `CloseRange`의 `kind` 인자, 축소의 재료를 내는 `Trial(lane)` (`Choices.cs:101`, `166-190`)
- b81fbb3: 주석 속 ADR 번호 (`Choices.cs:32`)
- 3dba265: `DefaultBudget`의 주석 (`Choices.cs:92-93`). 값은 그대로다

**비교한 것:** `Choices.cs` 전체를 새 커밋의 `data.py`(구간 기록, `_draw`, `_pop_choice`, `start_span`/`stop_span`), `choice.py`(크기와 순번), `engine.py`(상수)와 다시 견주었다. 원본은 그사이 접두어 뒤를 채우는 방식과 `Hole`을 더했고, 우리 쪽에는 대응하는 것이 없다.

| 곳 | 우리 코드 | 원본 | 판정 |
|---|---|---|---|
| 구간의 종류 | 닫을 때 값의 .NET 형식을 구간 목록과 나란한 목록에 더한다. 닫힌 순서다 (`Choices.cs:101`, `170-176`) | 열 때 전략이 정한 정수 `label`을 trail에 넣고, 속성은 trail을 다시 훑어 계산한다. 시작 순서다 (`data.py:365-409`, `297-353`) | 아이디어만 같음 (같은 종류의 구간을 묶는다는 것만 같다) |
| 축소의 재료 | 값 배열과 `Region` 배열을 새로 만들어 낸다 (`Choices.cs:179-190`) | `ConjectureResult`가 노드, 구간, 상태, 원인, 관측값을 함께 가진다 (`data.py:665-694`) | 닮지 않음 |
| 재생 | 모자라면 버리고, 상한을 넘으면 상한으로 줄인다 (`Choices.cs:149-153`) | 형식이나 제약이 맞지 않으면 순번 0의 선택이나 새 선택으로 바꾼다 (`data.py:1206-1240`, `1304-1351`) | 아이디어만 같음 (재생 규칙이 다르다) |
| 사례의 한도 | 선택의 개수 8192 (`Choices.cs:94`, `141`) | 선택 크기의 합 `8 * 1024` (`engine.py:113`, `data.py:742`, `1008-1024`). 정수 하나의 크기는 1에 비트 길이를 8로 나눈 몫을 더한 값이다 (`choice.py:737-744`) | 아이디어만 같음 (아래) |

**8192라는 숫자:** 그대로 두어도 된다. 2의 거듭제곱 하나는 표현이 아니고, 원본의 식(`8 * 1024`), 이름, 설명 주석은 옮겨 오지 않았다. 재는 것도 다르다. 원본에서는 큰 정수 하나가 여러 단위를 쓰지만 우리는 언제나 하나로 센다. 다만 이 값이 독립적으로 나왔다는 근거는 없다. 실험 코드에서부터 같은 값이었고, 주석에 적힌 측정(1024와 65536도 결과가 같다)은 이 값을 고를 근거가 되지 못했다. 주석이 값이 같다는 사실과 다시 정할 이슈(#156)를 함께 밝히므로 첫 검토가 권한 조건은 채워져 있다.

**결론:** 표현이 닮아 다시 써야 할 곳은 없다. SplitMix64의 상수와 갈래 섞기 상수는 새 커밋의 `internal/conjecture/`, `strategies/`, `lowlevel/`에도 없다(grep).

**확인하지 못한 것:** #156의 내용과 Q482 측정의 원시 결과는 보지 않았다.
