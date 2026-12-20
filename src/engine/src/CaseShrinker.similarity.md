# `CaseShrinker.cs`와 Hypothesis 비교

리뷰어: 별도 에이전트(Claude Opus 5.5, general-purpose 서브에이전트). 이 코드를 쓰지 않았고 고치지도 않았다
원본: reference/copyleft/hypothesis 커밋 29d9e1d8226a72a41db70cf5950b17f2626d9bf2
비교한 날: 2026-12-19
비교한 원본 파일: `hypothesis/src/hypothesis/internal/conjecture/shrinker.py`, `shrinking/common.py`, `shrinking/integer.py`, `shrinking/ordering.py`, `junkdrawer.py`(`find_integer`), `engine.py`(상수와 결과 캐시), `data.py`(`Span`), `internal/escalation.py`(`InterestingOrigin`)

고정 커밋은 `ssot/references.json`에서 읽었고 `git -C reference/copyleft/hypothesis rev-parse HEAD`가 같은 값을 돌려준다. 앞선 기록(`Choices.similarity.md`, `Gen.similarity.md`)의 46ae1a2f 뒤로 참조가 옮겨졌다. 원본은 읽기만 했다. 비교한 우리 코드는 #54 작업 트리의 커밋 전 상태다: 새 파일 `CaseShrinker.cs`와 `Choices.cs`, `Gen.cs`, `Prop.cs`의 변경(`git diff`). `CaseShrinker.cs` 1행에 `// idea: reference/copyleft/hypothesis`가 있다. `Prop.cs`에는 idea 머리말이 없고, 축소기를 부르는 배선만 바뀌었다.

아이디어의 출처는 설계 노트(`src/engine/experiments/archive/choice-sequence-shrink/README.md` 2절과 4절)다. 노트의 패스 표 여덟 줄이 `CaseShrinker`의 패스와 거의 하나씩 맞는다. 아래 비교는 노트가 이미 정한 아이디어 위에서 표현(구조, 이름, 주석, 상수, 순서)이 원본과 얼마나 가까운지를 본다.

## 축별 비교

| 축 | 우리 코드 | 원본 | 판정 |
|---|---|---|---|
| 구조(겉) | 축소기가 본문을 부르지 않는다. `TryNext`가 후보를 내고 부른 쪽이 돌린 뒤 `Offer`로 결과를 알린다. 패스는 `IEnumerable<ulong[]>` 반복자이고 `Plan`이 이어 붙인다 (`CaseShrinker.cs:93-162`) | `Shrinker`가 엔진의 `cached_test_function`을 직접 부르고, 패스는 `chooser`를 받는 메서드이며 `ChoiceTree`가 패스 안의 선택을 단계로 나눈다 (`shrinker.py:300`, `988-1016`) | 닮지 않음 |
| 구조(바깥 루프) | 고정 순서 여섯 패스 → 기록이 짧아졌으면 처음부터, 아니면 짝 패스 셋 → 받아들인 후보가 없으면 끝. 전체 후보 수 상한 `Limit` (`CaseShrinker.cs:148-162`) | `fixate_shrink_passes`: 패스마다 연속 실패 20번까지 돌고, 실패가 절반을 넘으면 무작위 순서로 바꾸고, 바퀴마다 쓸모에 따라 패스 순서를 다시 정렬하고, 패스 사이마다 `remove_discarded`를 돌린다. 멈춤은 `max_stall`(마지막 개선 뒤 호출 수) (`shrinker.py:1018-1110`, `489`, `542-544`) | 닮지 않음 |
| 구조(크기 순서) | `Shortlex.Compare`: 길이 먼저, 같으면 원래 값의 사전순 (`CaseShrinker.cs:38-42`) | `sort_key`/`sort_key_lt`: 길이 먼저, 같으면 `choice_to_index`의 사전순 (`shrinker.py:77-114`) | 아이디어만 같음 (설계 노트 2절, 논문의 shortlex) |
| 구조(결과 캐시) | 후보와 실제로 읽은 기록 둘 다를 SHA-256 앞 16바이트 열쇠로 결과(`Kept`/`Lost`/`RanOut`)에 묶는다 (`CaseShrinker.cs:65-66`, `115-116`, `453-458`) | 엔진의 LRU 캐시가 실제 선택의 `choices_key`로 결과나 `Overrun`을 묶고 (`engine.py:364-366`, `465-471`, `536-588`), 값 축소기는 본 값의 집합을 둔다 (`shrinking/common.py`의 `consider`) | 아이디어만 같음 (설계 노트 4절 "결과를 캐시한다") |
| 구조(구간 지우기) | `RemoveRanges`: 길이가 있는 구간을 긴 것부터, 실패하면 다음 구간 (`CaseShrinker.cs:166-176`) | 현재 원본에는 구간 하나를 지우는 독립 패스가 없다. 지우기는 노드 프로그램과 `try_shrinking_nodes`의 정리 단계 안에 있다 (`shrinker.py:1477-1523`) | 닮지 않음 |
| 구조(연달은 선택 지우기) | `RemoveRuns`: 길이 8, 4, 2, 1마다 앞에서부터, 성공하면 같은 자리 (`CaseShrinker.cs:178-189`) | `node_program("X" * 5)`부터 `"X" * 1`까지 다섯 패스. 고른 자리에서 한 번 해 보고, 되면 `find_integer`로 왼쪽으로 넓히고 반복 횟수를 키운다 (`shrinker.py:497-501`, `1581-1631`, `2171-2200`) | 아이디어만 같음 (설계 노트 4절 2번) |
| 구조(지운 뒤 개수 고치기) | `Remove`: 지운 후보가 `RanOut`이면, 지운 자리 앞의 길이 1인 구간(개수 정수 모양) 가운데 감싼 구간보다 깊지 않은 것을 앞에서부터 하나씩 1 낮춘다 (`CaseShrinker.cs:191-215`) | 방향이 반대다. `minimize_individual_choices`는 정수 하나를 낮추는 데 실패하면 그 값을 1 낮춘 뒤 그 뒤의 구간이나 노드 하나를 지운다 (`shrinker.py:2044-2105`). `try_shrinking_nodes`는 값을 바꾼 뒤 잃은 노드 수만큼 뒤를 지운다 (`shrinker.py:1477-1523`) | 아이디어만 같음 (설계 노트가 논문 출처로 적은 "구간을 지우면서 앞의 선택을 1 낮추기") |
| 구조(구간을 0으로) | `ClearRanges`: 바깥 구간부터 모두 0으로. 안 되고 재생이 그 자리 구간을 더 짧게 읽었으면 실제로 읽은 길이만큼의 0으로 다시 (`CaseShrinker.cs:217-240`) | `try_trivial_spans`: 고른 구간을 가장 단순한 값으로. 되면 같은 라벨의 앞 구간들도 `find_integer`로 함께 비운다. 안 되면 시도 결과에서 같은 번호의 구간이 실제로 읽은 노드를 잘라 끼워 다시 본다 (`shrinker.py:1929-1977`) | 아이디어만 같음 (가장 가까운 곳. 아래 결론) |
| 구조(안쪽 구간으로 바꾸기) | `LiftNested`: 바깥 구간부터, 그 안의 같은 `Kind` 구간 가운데 짧은 것부터 끼워 본다. 받아들이면 같은 자리를 다시 (`CaseShrinker.cs:242-269`) | `pass_to_descendant`: 같은 라벨의 구간 목록에서 조상 하나와 이분 탐색으로 찾은 자손 하나를 `chooser`로 골라 끼운다 (`shrinker.py:1193-1249`) | 아이디어만 같음 (설계 노트 4절 4번) |
| 구조(값 낮추기) | `LowerEach` → `LowestKept`: 0 먼저, 안 되면 [0, from) 이분 탐색. 짝 패스는 `probe`로 한 칸 아래를 먼저 본다 (`CaseShrinker.cs:273-282`, `380-411`) | `minimize_individual_choices` → `minimize_nodes` → `Integer.shrink`: 0과 1, 높은 비트 지우기, 바이트로 줄이기, 오른쪽 시프트, 2와 1의 배수 빼기를 `find_integer`(1..4 선형, 지수 탐색, 이분)로 (`shrinker.py:1868-1927`, `1995-2105`, `shrinking/integer.py:26-75`, `junkdrawer.py:435-470`) | 아이디어만 같음 (이분 탐색은 공통 관용구) |
| 구조(형제 정렬) | `OrderSiblings`: 같은 부모 아래 같은 `Kind` 형제 묶음을 크기 순서로 한 번 통째로 정렬한 후보 하나 (`CaseShrinker.cs:284-304`, `434-451`) | `reorder_spans`: 구간 하나와 자식의 라벨 하나를 고르고 `Ordering.shrink`(통째 정렬 먼저, 안 되면 이웃 구역 정렬, 틈 둔 정렬)를 `sort_key`로 (`shrinker.py:2107-2152`, `shrinking/ordering.py:29-102`) | 아이디어만 같음 (설계 노트 4절 8번. 통째 정렬만 하는 점이 다르다) |
| 구조(같은 값 함께) | `LowerEqual`: 0이 아닌 같은 값의 자리 묶음을 `LowestKept`로 함께 (`CaseShrinker.cs:308-318`) | `minimize_duplicated_choices`: (형식, 값)으로 묶은 노드들을 `minimize_nodes`로 함께 (`shrinker.py:1569-1579`, `1633-1660`) | 아이디어만 같음 (설계 노트 4절 6번) |
| 구조(둘 함께 낮추기) | `LowerTogether`: 모든 앞뒤 짝을 거리 순으로, 둘을 같은 양만큼 낮춘다. 한 칸 아래를 먼저 보고 이분 탐색 (`CaseShrinker.cs:320-343`, `368-376`) | `lower_integers_together`: 앞 노드 하나와 3칸 안의 뒤 노드 하나를 같은 양만큼 `shrink_towards` 쪽으로, `find_integer`로 (`shrinker.py:1735-1767`) | 아이디어만 같음 (설계 노트 4절 표에 없는 패스. 아래 결론) |
| 구조(옮기기) | `MoveBetween`: 모든 앞뒤 짝을 거리 순으로, 앞을 낮춘 만큼 뒤를 높인다. 앞을 0으로 비우는 것부터 (`CaseShrinker.cs:345-366`) | `redistribute_numeric_pairs`: 앞 노드와 4칸 안의 뒤 노드, 정수와 실수, `find_integer`로 옮길 양을 키운다 (`shrinker.py:1662-1733`) | 아이디어만 같음 (설계 노트 4절 7번) |
| 구조(같은 실패) | 런타임 예외 형식이 처음 실패와 같으면 같은 실패 (`Prop.cs:407-416`) | `InterestingOrigin`: 예외 형식, 파일, 줄, 원인 사슬, 예외 묶음 (`escalation.py:126-138`) | 닮지 않음 |
| 식별자 | `CaseShrinker`, `Trial`, `TrialOutcome.Kept`/`Lost`/`RanOut`, `Region(Start, End, Depth, Kind)`, `Shortlex`, `Best`, `TryNext`, `Offer`, `Worth`, `Plan`, `RemoveRanges`, `RemoveRuns`, `Remove`, `ClearRanges`, `LiftNested`, `LowerEach`, `OrderSiblings`, `LowerEqual`, `LowerTogether`, `Lowered`, `MoveBetween`, `Moved`, `Pairs`, `LowestKept`, `ByInterval`, `Inside`, `SiblingGroups`, `KeyOf`, `tried`, `improvements` | `Shrinker`, `ShrinkPass`, `shrink_target`, `consider_new_nodes`, `cached_test_function`, `try_trivial_spans`, `node_program`, `pass_to_descendant`, `reorder_spans`, `minimize_duplicated_choices`, `minimize_individual_choices`, `redistribute_numeric_pairs`, `lower_integers_together`, `find_integer`, `sort_key`, `Span`(`label`, `children`), `Status.OVERRUN`, `max_stall`, `regions_to_delete`(지역 변수, `shrinker.py:1490`), `sort_regions`(`ordering.py`) | 아이디어만 같음 (아래 결론) |
| 주석 | 한국어. 패스마다 한두 문장으로 무엇과 왜를 쓴다. 예: "같은 원소가 둘 있어야 실패하는 경우" (`:308`), "두 값의 차가 실패의 조건인 경우" (`:320`), "합이 실패의 조건인 경우" (`:345`), "식을 그 부분식으로, 트리를 그 하위 트리로, 다시 뽑은 Where를 마지막 뽑기로" (`:243`) | 영어 docstring이 길다. 패스 설계 지침(`shrinker.py:300-433`), `y not in ls` 예 (`:1633-1656`), 합이 한계를 넘어야 하는 예 (`:1662-1665`), 이진 트리 예와 O(n²) 경고 (`:1193-1210`), 크기 의존 반패턴 (`:2036-2054`) | 아이디어만 같음 (같은 동기를 짧게 쓴다. 번역으로 읽히는 문장이 없다) |
| 상수 | `Limit = 20_000`(측정한 최댓값 2078의 약 10배라는 가설, `:55-60`), `RunLengths = [8, 4, 2, 1]` (`:62-63`), 짝 거리 상한 없음 | `max_stall = 200` (`shrinker.py:489`), `max_failures = 20` (`:1052`), 노드 프로그램 길이 5..1 (`:497-501`), 짝 창 +4와 +3 (`:1690`, `:1743`), `find_integer`의 선형 구간 1..4 (`junkdrawer.py:445`), `MAX_SHRINKS = 500` (`engine.py:93`), `MAX_SHRINKING_SECONDS = 300` (`engine.py:105`), `reduce_each_alternative`의 10 (`shrinker.py:904`) | 닮지 않음 |
| 순서(패스) | 지우기(구간 → 연달은 선택) → 0으로 → 안쪽 구간 → 하나씩 낮추기 → 형제 정렬 / 짝: 같은 값 → 둘 함께 낮추기 → 옮기기 | 0으로(구간 → 원소) → 지우기 5..1 → 자손 → 정렬(구간 → 원소) → 같은 값 → 하나씩 낮추기 → 옮기기 → 둘 함께 낮추기 → 유니코드 → 구간 넓히기. 그 앞에 한 번만 `reduce_each_alternative`, 바퀴마다 순서를 다시 정렬 (`shrinker.py:494-511`, `864-875`, `1104-1110`) | 닮지 않음 (지우기와 0으로의 앞뒤, 정렬과 낮추기의 앞뒤, 마지막 둘의 앞뒤가 다르다. 우리 순서는 설계 노트 4절 표를 따른다) |

## 변경된 파일

- `Choices.cs`(idea 머리말 있음, 기록은 `Choices.similarity.md`): `LaneState.Kinds` (`Choices.cs:101`), `CloseRange(lane, kind)`가 닫는 구간마다 값의 형식을 더한다 (`:166-176`), `Trial(lane)`이 실제로 읽은 값과 구간을 `Trial`로 낸다 (`:178-190`). 원본에서 구간을 묶는 열쇠는 전략마다 정한 정수 `label`이고 구간 기록이 trail과 함께 가진다 (`data.py:185-280`). 우리 열쇠는 생성기가 낸 값의 .NET 형식(`typeof(T)`, `Gen.cs:96`)이라 다른 생성기라도 형식이 같으면 같은 묶음이다. 같은 형식의 구간을 함께 다룬다는 아이디어는 같고 열쇠와 저장 방식이 다르다. 판정: 아이디어만 같음.
- `Gen.cs`(idea 머리말 있음, 기록은 `Gen.similarity.md`): `CloseRange`에 `typeof(T)`를 넘기는 한 줄 (`Gen.cs:96`). 위와 같다.
- `Prop.cs`(idea 머리말 없음): 축소기를 부르는 배선과 같은 실패의 판정(`Prop.cs:389-424`), 취소되면 줄인 데까지로 끝내기(`:171-172`). 원본의 엔진 배선(`engine.py`의 `shrink`, 예제 데이터베이스, 시간 한도)과 대응하는 구조가 없다. 판정: 닮지 않음.

## 결론

표현이 닮아 다시 써야 할 곳은 없다. 패스 하나하나의 아이디어는 원본과 같다. 설계 노트 4절의 패스 표가 원본의 패스 집합을 우리 말로 옮긴 것이고, 축소기는 그 표를 따랐기 때문이다. 표현은 다르다. 축소기가 본문을 부르지 않는 반복자 구조, 고정 순서와 길이에 따른 짝 패스 생략(원본은 연속 실패 20번, 무작위 전환, 쓸모에 따른 재정렬), 0 먼저 그다음 이분 탐색인 값 낮추기(원본은 `find_integer`와 비트 연산), 거리 상한 없는 짝(원본은 +3, +4 창), 상수, 이름, 주석이 모두 원본과 다르다.

가장 가까운 곳은 다음 셋이다. 셋 다 이름을 바꿀 필요는 없다.

- `ClearRanges`의 다시 보기 (`CaseShrinker.cs:231-238`)와 `try_trivial_spans`의 다시 보기 (`shrinker.py:1974-1977`): 둘 다 0으로 바꾼 시도가 실패하면 시도 결과에서 그 자리 구간이 실제로 읽은 만큼으로 다시 본다. 다만 우리는 실제 길이만큼의 0을 끼우고 구간을 시작 위치, 깊이, 형식으로 맞추며, 원본은 시도가 읽은 노드 자체를 구간 번호로 잘라 끼운다. 원본은 성공한 뒤 앞 구간들을 함께 비우는 단계도 있고 우리는 없다. 설계 노트 4절 3번과 실험의 유사성 검사가 이 아이디어를 ECOOP 2020 논문 출처로 이미 적었다.
- `LowerTogether` (`CaseShrinker.cs:320-343`)와 `lower_integers_together` (`shrinker.py:1735-1767`): 설계 노트 4절 표에는 없는 패스인데 원본에는 같은 일을 하는 패스가 있다. 두 선택을 같은 양만큼 낮춘다는 것은 차가 조건인 실패(축소 과제 difference)를 풀 때 거의 하나로 정해지는 연산이고, 짝 고르기(모든 거리 대 3칸 창), 탐색(한 칸 먼저 보고 이분 대 `find_integer`), 앞의 값이 바뀌었을 때 버리는 검사(`Lowered`의 차 보존 조건)가 다르다. 원본을 보지 않고 과제에서 나올 수 있는 아이디어다. 커밋 본문에 이 패스가 노트에 없던 것이고 어떤 과제에서 나왔는지 적어 두면 다음 검토가 쉬워진다.
- 이름 `Shrinker`(`CaseShrinker`), `Shortlex`, `Region`: `Shrinker`와 shortlex는 PBT와 순서론의 일반 용어이고, 원본은 shortlex를 docstring에서만 쓴다(`shrinker.py:305`, `333`). `Region`은 원본에서 지역 변수 `regions_to_delete`와 `Ordering`의 메서드 이름 `sort_regions`에만 나오고 구간 형식의 이름은 `Span`이다. 필드 `Start`/`End`/`Depth`는 `Choices.similarity.md`에서 본 대로 구간의 정의에서 나온다. `Kind`는 원본의 `label`과 이름이 다르다.

권고(의무 아님): `LowerTogether`의 출처를 설계 노트나 커밋 본문에 적는다. 그 밖에는 없다.

## 재검토(2026-12-20)

리뷰어: 별도 에이전트(Claude Opus 5.5). 이 코드를 쓰지 않았고 고치지도 않았다
비교한 우리 코드: 커밋 3dba26565eab2f4d62ddfff2d73df7c726496489
원본: reference/copyleft/hypothesis 커밋 29d9e1d8226a72a41db70cf5950b17f2626d9bf2 (첫 검토와 같다. `git rev-parse HEAD`로 확인)

**바뀐 것:** `git diff 064b800 HEAD -- src/engine/src/CaseShrinker.cs`. 코드를 바꾼 커밋은 5599091 하나다. 후보 상한을 속성 `Cap`으로 두고, 상한에 닿았을 때 낼 후보가 더 있었는지를 `Capped`에 적는다 (`CaseShrinker.cs:93-113`). 패스, 순서, 상수는 그대로다.

**비교한 것:** 바뀐 곳만이 아니라 `CaseShrinker.cs` 전체를 원본 `shrinker.py` 전체, `shrinking/common.py`, `shrinking/integer.py`, `shrinking/ordering.py`, `junkdrawer.py`의 `find_integer`, `engine.py`의 멈춤 처리와 처음부터 다시 견주었다. 두 쪽의 식별자를 낱말로 뽑아 겹침도 보았다. 겹치는 이름은 일반 낱말(`improvements`, `replacement`, `shorter` 등)과 아래의 shortlex뿐이다.

| 곳 | 우리 코드 | 원본 | 판정 |
|---|---|---|---|
| 상한에서 멈춤(새 코드) | 돌린 후보의 수를 센다. 상한에서 반복자를 한 번 더 넘겨 보아 남은 후보가 있었을 때만 `Capped` (`CaseShrinker.cs:93-113`) | 성공한 축소 500번, 300초, 마지막 개선 뒤 호출 수로 멈추고 예외(`StopShrinking`, `RunIsComplete`)로 빠져나간다. 남은 일이 있었는지 보지 않는다 (`shrinker.py:489`, `542-544`, `engine.py:809-826`) | 닮지 않음 |
| 둘 함께 낮추기 | `LowerTogether`: 모든 짝에서 작은 쪽 값을 공통 양으로 잡고, 차를 지킨 채 그 양을 0 쪽으로 줄인다 (`CaseShrinker.cs:329-352`) | 첫 검토가 견준 `lower_integers_together`(`shrinker.py:1735-1767`) 말고 `lower_common_node_offset`(`shrinker.py:1251-1329`)도 같은 일을 한다. 값이 바뀐 노드들의 최소 거리를 공통 양으로 잡아 함께 줄인다 | 아이디어만 같음 (아래) |
| 성공하면 같은 자리 | `RemoveRuns`의 안쪽 반복: 지워 보고 안 되면 자리를 하나 옮긴다 (`CaseShrinker.cs:187-197`) | `Shrinker` docstring의 설명용 예제가 선택 하나를 지우는 같은 꼴의 반복문이다 (`shrinker.py:377-383`). 실제 지우기 패스(`_node_program`)는 다른 구조다 | 아이디어만 같음 (아래) |

**첫 검토에서 바로잡을 것** (앞 절은 고치지 않고 여기에 적는다):

- 첫 검토는 `lower_common_node_offset`을 다루지 않았다. 공통 양을 "두 값 가운데 작은 쪽"으로 잡고 나머지를 지킨 채 줄이는 계산이 `LowerTogether`와 같아서, `lower_integers_together`보다 이쪽이 더 가깝다. 그 계산은 차를 지키면서 둘을 0까지 낮추려면 하나로 정해진다. 표현은 다르다. 원본은 값 축소가 성공한 뒤 그동안 바뀐 노드를 추적해 개수 제한 없이 한꺼번에 낮추고, `Integer.shrink`를 양과 음 두 방향으로 부른다. 우리는 추적 없이 모든 짝을 거리 순으로 돌고, 한 칸을 먼저 본 뒤 이분 탐색하며, 다른 후보가 자리를 바꿨는지 `Lowered`가 검사한다. 우리 쪽 출처는 실험의 구현 일지 1번(difference-2가 차를 유지하며 4씩만 줄던 실행)에 있다.
- 첫 검토는 원본이 shortlex를 docstring에서만 쓴다고 적었으나, `engine.py:123`에 `shortlex` 함수가 있다. 길이와 값의 짝을 돌려주는 한 줄이고 우리는 `Compare` 메서드를 가진 형식이다. shortlex는 순서론의 일반 용어이므로 판정은 그대로다.

반복문의 꼴은 탐욕적으로 하나씩 지우는 축소에서 흔한 관용구다. 우리 쪽은 지우는 길이가 8, 4, 2, 1이고, 한 자리에서 후보를 여럿 낼 수 있고(`Remove`), 본문을 부르지 않고 후보만 내므로 예제를 옮긴 것으로 보지 않는다.

**결론:** 표현이 닮아 다시 써야 할 곳은 없다. 가장 가까운 곳은 `LowerTogether`와 `lower_common_node_offset`, `ClearRanges`와 `try_trivial_spans`(첫 검토의 판정과 같다)이고, 둘 다 아이디어만 같다.

**확인하지 못한 것:** 설계 노트가 출처로 든 ECOOP 2020 논문은 열지 않았다. 머리말의 "원본 소스는 열지 않았다"는 코드만 보고 확인할 수 없다.
