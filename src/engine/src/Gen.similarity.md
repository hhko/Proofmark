# `Gen.cs`와 Hypothesis 비교

리뷰어: 별도 에이전트(Claude Opus 5.5, general-purpose 서브에이전트). 이 코드를 쓰지 않았고 고치지도 않았다
원본: reference/copyleft/hypothesis 커밋 46ae1a2f1120ee3da33953e6a55c119bf274a366
비교한 날: 2026-12-15 (재검토)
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

## 재검토(2026-12-15)

커밋 `4ca8ea8` 이후의 변경(`git diff 4ca8ea8 -- src/engine/src/Gen.cs`)을 다시 보았다. `Drawer.Draw`는 `OpenRange`/`CloseRange`로 이름만 바뀌었다(`Gen.cs:80-82`). 새로 생긴 것은 정수를 새로 뽑을 때 경계 쪽으로 기울이는 `Offset`, `Magnitude`, `NegativeSide`와 상수 셋이다(`Gen.cs:168-223`). 원본에서 더 읽은 곳: `hypothesis/src/hypothesis/strategies/_internal/numbers.py`의 `IntegersStrategy`, `providers.py`의 정수 분포, 상수 풀, 실수의 특이값 목록.

| 축 | 우리 코드 | 원본 | 판정 |
|---|---|---|---|
| 구조 | 기울이기는 새로 뽑을 때만 쓰는 표본 함수(`Choose`의 `sample` 인자)라 기록과 축소가 보는 매핑을 바꾸지 않는다. `Magnitude`는 한쪽 크기(0..bound) 하나에 대해 세 갈래 혼합이다: 10%는 경계 넷 중 고르게, 20%는 0..16에서 고르게, 나머지는 범위 전체에서 고르게 (`Gen.cs:197-210`). `NegativeSide`는 10%에서 부호를 반반으로 (`Gen.cs:216-223`) | 범위가 127보다 넓으면 `IntegersStrategy`가 `start`, `start + 1`, `end - 1`, `end`에 무게를 붙인 `weights`를 `draw_integer`의 제약으로 넘긴다 (`numbers.py:71-88`). 이 무게는 선택의 제약에 들어가 기록된다. 제공자는 5% 확률로 큰 상수 풀(2의 거듭제곱, 10의 거듭제곱, 계승, 소수 곱과 그 ±1, 절댓값 5만 이상)에서 고르고 (`providers.py:140-161`, `777-824`, `849-858`), 나머지는 안쪽 고른 분포와 바깥 로그 스튜던트 t 분포를 이은 연속 분포의 역CDF로 뽑는다 (`providers.py:81-85`, `888-955`). 부호를 따로 고르지 않는다 | 아이디어만 같음 |
| 식별자 | `Offset`, `Magnitude`, `NegativeSide`, `BoundaryPercent`, `SmallPercent`, `SmallBound`, `roll` | `weights`, `Sampler`, `_maybe_draw_constant`, `GLOBAL_CONSTANTS`, `INTEGERS_DISTRIBUTION`, `PiecewiseDistribution`, `weird_floats` | 닮지 않음 |
| 주석 | "고르게만 뽑으면 범위의 양 끝, 그 바로 안쪽, 가장 단순한 값 가까이가 거의 나오지 않는데, 버그는 자주 거기서 드러난다" (`Gen.cs:193-195`) | `numbers.py:72`의 한 줄 주석이 경계와 경계 바로 옆을 더 자주 나오게 한다고 쓴다. 뜻이 겹치지만 원본은 짧은 지시문이고 우리는 이유를 세 갈래로 설명하는 다른 문장이다. 번역으로 읽히지 않는다 | 아이디어만 같음 |
| 상수 | `BoundaryPercent = 10`, `SmallPercent = 20`, `SmallBound = 16` (`Gen.cs:186-190`). 경계 넷은 고르게(각 2.5%), 문턱 없이 늘 쓴다 | 경계 무게 2/128, 1/128, 1/128, 2/128(합 약 4.7%, 고르지 않음), 폭 127 문턱, 상수 풀 5%, 안쪽 고른 분포 반폭 256, 실수 특이값 5%. 10, 20, 16과 맞는 값이 없다. 16은 상수 풀의 `range(16, 66)`에 나오지만 2의 지수 시작점이라 쓰임이 다르다 | 닮지 않음 |
| 순서 | `Magnitude`: 주사위 → 경계 → 작은 값 → 고른 값. `NegativeSide`: 반반 갈래 → 비례 갈래 | 전략이 무게를 정하고 → 제공자가 상수 풀 → 무게 표본 → 분포 순으로 고른다 (`providers.py:839-886`). "특별한 값 먼저, 아니면 일반 분포"라는 순서는 겹치지만 혼합 분포를 쓰면 피하기 어려운 순서다 | 아이디어만 같음 |

가장 가까운 곳은 경계 집합이다. 한쪽 범위에서 우리의 {0, 1, `bound - 1`, `bound`}는 {`min`, `min + 1`, `max - 1`, `max`}가 되어 원본 `IntegersStrategy`의 네 값과 같은 집합이다. 이 집합은 소프트웨어 테스트의 경계값 분석이 교과서적으로 드는 "최솟값, 바로 위, 바로 아래, 최댓값"이라 원본에서 온 표현으로 보지 않는다. 원본과 달리 우리 쪽은 무게가 고르고, 폭 문턱이 없고, 기록에 남지 않으며, 부호가 있는 범위에서는 각 쪽마다 따로 적용된다(음수 쪽은 -1, -2, `min + 1`, `min`).

재검토 결론: 표현이 닮아 다시 써야 할 곳은 없다. 새 정수 표본은 경계와 작은 값을 자주 뽑는다는 아이디어를 원본과 공유하지만 구조(표본 함수 혼합 대 제약의 무게, 상수 풀, 연속 분포), 이름, 상수, 주석 문장이 다르다. 권고(의무 아님): `Magnitude` 주석에 경계 집합의 출처로 경계값 분석을 적어 두면 다음 검토가 쉬워진다.

## 재검토(2026-12-17)

커밋 `17d3fec`의 `Gen.cs` 변경(`git show 17d3fec -- src/engine/src/Gen.cs`)을 보았다. `Drawer`에 `shown` 목록과 `depth` 계수기가 생겼고(`Gen.cs:68-77`), `Draw`가 생성기 호출 앞뒤로 `depth`를 올리고 `finally`에서 내린 뒤, 바깥 `Draw`(`depth == 0`)일 때만 값을 `ValueText.Of`로 글자로 만들어 `shown`에 더한다(`Gen.cs:81-99`). 같은 커밋의 `ValueText.cs`(고정 문화권, 열거형은 `[a, b]`, `ToString` 예외 문구, 짝 없는 서로게이트를 U+FFFD로)도 함께 읽었다. 고정 커밋은 `git -C reference/copyleft/hypothesis rev-parse HEAD`로 다시 확인했다(46ae1a2f). 원본에서 더 읽은 곳: `data.py`의 `ConjectureData.draw`(`1292-1393`), `start_span`/`stop_span`(`1424-1450`), 깊이 초기값(`770`, `808`), `strategies/_internal/core.py`의 `DataObject.draw`(`2443-2466`), `control.py`의 `note`/`should_note`(`254-275`), `internal/reflection.py`의 `nicerepr`/`repr_call`(`306-335`), `core.py`의 반례 출력(`1098-1173`). <!-- glossary-ignore: 원본 파일 이름 인용 -->

| 축 | 우리 코드 | 원본 | 판정 |
|---|---|---|---|
| 구조 | `Drawer`가 자기 계수기 `depth`를 두고, 바깥 호출의 값만 문자열 목록에 쌓는다. 목록은 사례마다 새로 만들어 넘기고(`Prop.cs:273-274`), 실패하면 그대로 메시지와 결과 파일에 쓴다. 기록은 모든 사례에서 한다 | 깊이는 구간 기록의 일부다. `ConjectureData.depth`는 -1에서 시작해 생성자의 `start_span(TOP_LABEL)`로 0이 되고 `start_span`/`stop_span`이 올리고 내린다. `draw`는 생성 **전에** `at_top_level = self.depth == 0`을 정하고, 맨 위에서는 시간 측정, 예외 노트, 관측용 인자를 다룬다. 출력은 다른 층이다: 인자는 `core.py`가 `repr_call`과 `RepresentationPrinter`로 `test(x=..., )` 꼴로, `st.data()`의 값은 `DataObject.draw`가 자기 `count`로 `Draw n: 값`을 `note`로 남긴다. 그것도 `should_note()`가 참인 마지막 재실행(또는 verbose)에서만이다. 값 자체는 깊이와 관계없이 `record_value_for_span`으로 구간마다 남긴다 | 아이디어만 같음 (중첩 호출 깊이로 "본문이 바로 뽑은 값"을 가리는 것은 공유하지만, 계수기의 주인, 판정 시점, 기록 대상, 출력 층이 다르다) | <!-- glossary-ignore: 원본 파일 이름 인용 -->
| 식별자 | `shown`, `depth`, `ValueText.Of`, `Show`, `Clean`, 메시지 머리 `Counterexample:` | `depth`, `at_top_level`, `max_depth`, `draw_times`, `_observability_args`, `count`, `note`, `should_note`, `nicerepr`, `repr_call`, `RepresentationPrinter`, 머리 `Falsifying example:`, `Draw n:` | 아이디어만 같음 (`depth`가 겹치지만 중첩 깊이를 부르는 일반 낱말이다) |
| 주석 | 한국어 문서 주석 하나: "본문이 바로 뽑은 값(바깥 Draw)을 뽑은 순서대로 글자로 담는다. 실패 메시지와 리포트의 반례다" (`Gen.cs:71`). `ValueText` 머리 주석은 문화권 고정, 열거형, 서로게이트를 설명한다 | `draw`의 주석은 시간 측정을 일찍 시작하는 이유(이슈 2108), 값 구멍 역변환, GC 시간 빼기를 쓴다. `start_span`의 주석은 `max_depth` 갱신을 tracemalloc 때문에 비교문으로 바꾼 사연이다. 반례 표시에 관한 주석은 없다 | 닮지 않음 |
| 상수 | 없다(깊이 기준 0만). `ValueText`는 `"null"`, `"true"`/`"false"`, `", "`, U+FFFD를 쓴다 | 깊이 초기값 -1, 맨 위 판정 0, `MAX_DEPTH = 100`, `generate:unlabeled_` 접두어. 출력은 Python `repr`과 `pretty` 규칙을 따른다 | 닮지 않음 (0은 "맨 바깥"을 뜻하는 유일한 자연값이다. 우리는 맨 위 구간이 없어 0에서 시작하고 원본은 -1에서 시작해 맨 위 구간으로 0이 된다) |
| 순서 | 구간 열기 → 깊이 올림 → 생성 → `finally` 깊이 내림 → 구간 닫기 → 바깥이면 글자로 만들어 더함 → 반환 | 맨 위 판정과 시간 측정 시작 → 검증 → 빈 전략, 깊이 한도 → 라벨 → 역변환 → 구간 시작(깊이 올림) → 생성(맨 위면 시간 측정과 예외 노트) → 관측 인자 → 구간 값 기록 → `finally` 구간 닫기(깊이 내림). 출력은 바깥 층에서 `draw`가 돌아온 뒤 | 닮지 않음 |

가장 가까운 곳은 "깊이가 0이면 본문이 바로 부른 `draw`"라는 판정이다. 원본도 `self.depth == 0`으로 맨 위를 가린다. 다만 원본은 그 판정을 출력에 쓰지 않고(출력은 `repr_call`과 `DataObject.draw`의 몫) 시간 측정과 관측에 쓰며, 깊이는 구간 기록이 소유한다. 우리는 구간 기록(`ChoiceSource`)과 별개인 `Drawer`의 계수기를 생성 뒤에 보고, 그 판정을 반례 글자 목록에만 쓴다. 재진입 호출에서 바깥만 고르는 깊이 계수기는 재귀 출력, 로깅 들여쓰기 등에서 흔한 관용 표현이라 원본에서 온 표현으로 보지 않는다. 커밋 본문도 이 변경이 반례 표시를 위한 것이고 원본의 설계에서 오지 않았다고 적는다.

재검토 결론: 표현이 닮아 다시 써야 할 곳은 없다. "가깝다"로 판정한 축이 없다. 맨 위 값만 보고한다는 아이디어는 원본과 같지만 계수기의 주인과 시작값, 판정 시점, 기록 방식(문자열 목록 대 구간마다 값과 마지막 재실행의 노트), 출력 형식, 이름, 주석이 다르다. 권고(의무 아님): 없음.

## 재검토(2026-12-20)

리뷰어: 별도 에이전트(Claude Opus 5.5). 이 코드를 쓰지 않았고 고치지도 않았다
비교한 우리 코드: 커밋 3dba26565eab2f4d62ddfff2d73df7c726496489
원본: reference/copyleft/hypothesis 커밋 29d9e1d8226a72a41db70cf5950b17f2626d9bf2 (앞 절의 46ae1a2f에서 옮겨졌다. `git rev-parse HEAD`로 확인)

**바뀐 것:** `git diff 72a9e7a HEAD -- src/engine/src/Gen.cs`.

- 064b800: 구간을 닫을 때 값의 형식을 넘긴다
- 5599091: 생성기에서 빠져나간 예외를 예외 거르개로 적는다 (`Gen.cs:107-111`, `124-134`)
- e2f43ca: 생성기가 던져도 `finally`에서 구간을 닫고, 그 구간에는 형식을 적지 않는다 (`Gen.cs:101-116`)
- 748299b, 15e0d6c: `StackTraceHidden`
- 42c9ea8: 공개 API의 영어 요약. 한국어 설명은 `remarks`로 옮겼다
- 3dba265: `BoundaryPercent`의 주석 (`Gen.cs:248`). 값은 그대로다

**비교한 것:** `Gen.cs` 전체를 새 커밋의 원본과 다시 견주었다. `data.py`(`draw`), `lowlevel/lowlevel.py`(`many`, 앞 절의 `utils.py`에서 옮겨졌다), `utils.py`(계속 확률), `providers.py`(정수 분포), `internal/escalation.py`(스택 다듬기), `strategies/_internal/`의 `strategies.py`, `numbers.py`, `collections.py`, `misc.py`, `_internal/core.py`다. 영어 요약은 이번에 처음 생겼으므로 대응하는 원본 docstring과 하나씩 견주었다. <!-- glossary-ignore: 원본 파일 이름 인용 -->

| 곳 | 우리 코드 | 원본 | 판정 |
|---|---|---|---|
| `Draw`의 구간 닫기 | `finally`에서 깊이를 내리고 구간을 닫는다. 성공했을 때만 형식을 정하고, 던졌으면 null을 넘긴다 (`Gen.cs:95-120`) | `finally`에서 `stop_span`을 부르고, 생성이 돌아왔을 때만 구간에 값을 기록한다 (`data.py:1475-1514`) | 아이디어만 같음 (아래) |
| 빠져나간 예외 | 늘 false인 거르개로 예외 객체를 적어 두고, 본문이 던진 예외와 같은 객체인지 본다 (`Gen.cs:128-134`) | 예외에 어느 전략에서 생겼는지 노트를 붙여 다시 던진다 (`data.py:1483-1506`). 같은 실패인지는 예외 형식과 위치로 본다 (`escalation.py:126-181`) | 닮지 않음 |
| 스택에서 엔진 감추기 | .NET 표준 특성 `StackTraceHidden`을 메서드와 람다에 단다 | 파일 위치로 앞쪽 프레임을 잘라 내고 (`escalation.py:91-122`), pytest용 지역 변수를 둔다 (`src/hypothesis/core.py:1500`, `2168`) | 닮지 않음 | <!-- glossary-ignore: 원본 파일 이름 인용 -->
| 영어 요약 | "Creates a generator of/that ..." 한 문장에 범위와 축소 방향을 함께 쓴다 (`Gen.cs:144-201`) | "Return(s) a strategy which generates ..."로 시작하고, 축소는 "Examples from this strategy ..." 문단에서 따로 설명한다 (`numbers.py`의 `integers`, `misc.py`의 `just`, `strategies.py`의 `one_of`, `filter`, `_internal/core.py`의 `booleans`, `sampled_from`, `lists`, `composite`) | 아이디어만 같음 (아래) | <!-- glossary-ignore: 원본 파일 이름 인용 -->
| 리스트 | 계속 확률 80% 고정, 최소와 최대에서는 묻지 않는다 (`Gen.cs:207-229`) | 평균 크기에서 확률을 풀고, 최소와 최대가 다르면 경계에서도 강제된 불리언을 뽑는다 (`lowlevel.py:53-310`, `utils.py:280-315`) | 아이디어만 같음 |
| 정수의 경계 | 10%에서 경계 넷을 고르게, 20%에서 0..16 (`Gen.cs:249-273`) | 폭이 127을 넘을 때 네 경계에 2/128, 1/128, 1/128, 2/128 (`numbers.py:71-88`), 5%는 상수 풀 (`providers.py:815-862`) | 아이디어만 같음 (2026-12-15 재검토와 같다) |

가장 가까운 곳은 둘이다.

- `Draw`의 새 모양은 앞 절보다 원본에 가까워졌다. 둘 다 `finally`에서 구간을 닫고, 실패한 구간에는 낸 값의 정보를 남기지 않는다. 예외가 지나가도 짝을 맞추는 코드는 `try`/`finally`로 거의 하나로 정해지고, 커밋 본문은 우리 버그(#115)를 출처로 든다. 적는 정보(형식 대 값), 예외를 다루는 방식, 앞뒤의 일(검증, 시간 측정, 구멍 채우기는 우리에게 없다)이 다르다.
- 영어 요약은 같은 사실(정수는 0 쪽, 불리언은 false 쪽, 고르기는 앞에 적은 쪽으로 줄어든다)을 말하므로 "shrinks toward" 같은 낱말이 겹친다. 이 낱말은 이 분야의 일반 용어이고, 문장의 짜임과 담은 내용(양 끝 포함, 원소 수, 사례를 버리는 조건)은 우리 API에서 나온다. 옮겨 쓴 것으로 읽히는 문장은 없다.

**결론:** 표현이 닮아 다시 써야 할 곳은 없다.

**확인하지 못한 것:** 원본의 문서 폴더(`docs/`)와 견주지 않았다. 영어 요약을 옮겨 싣는 `llms.txt`와 `README.md`도 이 기록의 범위 밖이다.
