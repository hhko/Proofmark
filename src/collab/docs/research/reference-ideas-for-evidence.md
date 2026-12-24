# 참조 소스 재조사: 틀린 코드를 거부하는 증명에 쓸 아이디어

> 스냅숏(2026-12-24, 커밋 f51e592 기준). 조사 당시의 기록이며 규칙의 원천이 아닙니다. 낡아도 고치지 않고, 다시 조사하면 새로 씁니다. 현재 규칙은 `AGENTS.md`와 `ssot/`에 있습니다.

- 질문: "증명됨 = property가 틀린 제품 코드를 지금 거부한다"(#226)를 바르고 빠르고 안전하게 하는 데 무엇을 배울 수 있나.
- 계기: `src/engine/docs/research/pbt-feature-catalog.md`는 이 방식을 정하기 전의 조사다. stryker-net은 받아 두기만 하고 거의 읽지 않았다.
- 방법: 소스와 문서를 읽기만 했다. 외부 코드는 빌드하거나 실행하지 않았고, 코드를 옮기지도 않았다.
- 근거 표기: 경로는 각 저장소 기준이고, 따로 적지 않으면 고정 커밋이다. "상류"는 고정 커밋 뒤의 판이다.
- 라이선스: copyleft(MPL, EPL, GPL)는 아이디어만 우리 말로 적는다. 라이선스가 없는 저장소는 인용만 한다.
- "우리에게 있나"는 아직 병합하지 않은 stub 작업본(56d9fd9와 그 뒤의 변경)을 보고 적었다.

## 1. 저장소마다 읽은 판

| 저장소 | 분류 | 고정 커밋 | 상류가 앞선 수 | 고정 뒤 우리에게 닿는 변경 |
|---|---|---|---|---|
| CsCheck | permissive | `e520928` | 8 | 변이 도구가 든 플러그인이 새로 생김 |
| ephyra | permissive | `d39a4cf` | 51 | 기본 사례 수를 10만으로 올리고 1분 예산을 둠 |
| fscheck | permissive | `1ef52cf` | 0 | 바뀐 것 없음 |
| quickcheck | permissive | `3d8fe86` | 0 | 바뀐 것 없음 |
| fsharp-hedgehog | permissive | `21f554f` | 0 | 바뀐 것 없음 |
| haskell-hedgehog | permissive | `7845181` | 2 | 찾지 못함 |
| fast-check | permissive | `7d3b9ca` | 57 | 찾지 못함 |
| proptest | permissive | `70cf37d` | 0 | 바뀐 것 없음 |
| scalacheck | permissive | `32d482c` | 12 | 찾지 못함 |
| rapidcheck | permissive | `2c3c436` | 0 | 바뀐 것 없음 |
| qcheck | permissive | `77ef95f` | 0 | 바뀐 것 없음 |
| smallcheck | permissive | `433ada5` | 0 | 바뀐 것 없음 |
| coyote | permissive | `4d2f9dd` | 32 | 이름 있는 개체를 거부함, 판정의 까닭과 경고를 나눔 |
| stryker-net | permissive | `66294b6` | 55 | #4057(부푼 점수의 원인), #4040, #3990 |
| hypothesis | copyleft | `29d9e1d` | 10 | 찾지 못함 |
| rapid | copyleft | `6706a6f` | 0 | 바뀐 것 없음 |
| chaos_theory | copyleft | `08a96e1` | 0 | 바뀐 것 없음 |
| test.check | copyleft | `5ba3a25` | 0 | 바뀐 것 없음 |
| proper | copyleft | `9b0da87` | 0 | 바뀐 것 없음 |
| pbt-frameworks | no-license | `c8760c2` | 0 | 바뀐 것 없음 |
| shrinking-challenge | no-license | `54c577b` | 0 | 바뀐 것 없음 |
| rattle | permissive | `3237c14` | 0 | 바뀐 것 없음 |

rattle은 `src/engine/docs/research/libraries/rattle.md`에 따로 있다.

## 2. 채택하거나 보류한 아이디어

| 아이디어 | 배운 곳 | 결정 | 이슈 |
|---|---|---|---|
| stub 코드가 실제로 돌았을 때만 거부로 센다 | CsCheck 상류, stryker-net | 채택 | #245 |
| 진행이 멈춘 실행만 끊고 메모리에 한도를 둔다 | proptest, CsCheck 상류 | 채택 | #246 |
| 무작위로 만든 결과 조합으로 판정기를 검사한다 | ephyra | 채택 | #247 |
| 이름 있는 Mutex처럼 다른 프로세스와 나뉘는 개체도 막는다 | coyote 상류 | 채택 | #236 |
| 단언 도구가 diff 창을 띄우다 막히지 않게 한다 | stryker-net | 확인 뒤 정함 | #236 |
| 느린 property의 시간 측정에 끊긴 실행의 수도 적는다 | stryker-net 상류 | 채택 | #239 |
| 실제 버그 묶음으로 증명된 property를 잰다 | ETNA(참조 밖) | 채택 | #248 |
| 고친 버그를 되살리는 패치로 테스트를 다시 확인한다 | ephyra | 채택 | #251 |
| 준비 코드가 사례마다 돌지 않는다고 문서에 적는다 | Hypothesis(아이디어만) | 채택 | #252 |
| 저장한 반례에 사람이 읽을 값도 적는다 | proptest | 채택 | #174 |
| 분류하지 못한 바깥 호출을 이름과 함께 알린다 | coyote 상류 | 채택 | #222 |
| 통과한 사례도 몇 개 다시 돌려 흔들림을 찾는다 | chaos_theory, Hypothesis(아이디어만) | 보류 | #222 |
| 서로 다른 입력의 수를 알리고, 가짓수가 적으면 모두 돌린다 | ephyra, smallcheck | 채택, 모두 돌리기는 재고 정함 | #249 |
| 처음 거부한 사례의 번호를 리포트에 싣는다 | quickcheck, haskell-hedgehog를 읽다가 | 채택, 판정에 쓰는 것은 보류 | #250 |
| 변이 묶음을 조건과 문장 중심으로 다시 고른다 | CsCheck 상류 | 재고 정함 | #227 |
| 변이가 많을 때 한 프로세스에서 스위치로 바꿔 켠다 | CsCheck 상류, stryker-net | 보류 | #227 |

### stub 코드가 돌았을 때만 센다

- CsCheck의 변이 도구(상류 411f7329, `plugins/cscheck/skills/finding-test-gaps/scripts/mutants.cs:3008`)는 바꾼 코드가 돌지 않은 채 난 실패를 새 프로세스에서 다시 본다. stryker-net(`src/Stryker.Core/Stryker.Core/CoverageAnalysis/CoverageAnalyser.cs:126-178`)은 아무 테스트도 닿지 않은 변이를 따로 센다.
- 우리는 다시 실패한 단언이면 모두 거부로 셌다. 제품을 부르지 않고 시간이나 환경 때문에 실패한 property도 증명됨을 받을 수 있다.
- 조심할 점: 동시에 도는 property끼리 섞일 수 있다. 픽스처가 stub의 값을 미리 받아 두면 본문은 property 안에서 돌지 않는다.

### 멈춘 것만 끊고 메모리를 지킨다

- proptest(`proptest/src/test_runner/runner.rs:1029-1074`)는 자식이 쓰는 진행 파일이 정한 시간 동안 자라지 않을 때만 끊는다.
- CsCheck(상류, 같은 파일 `:1300-1316`)는 끝없이 목록에 더하는 변이가 시간 한도 전에 약 12GB를 쓸 수 있다고 적고, GC 힙 한도를 준다.
- 우리는 실행 전체에 적어도 1분의 한도 하나만 두었다. 끊긴 실행은 거부로 세지 않으므로 틀린 증명 쪽으로는 가지 않는다.

### 증명된 property가 실제 버그를 잡나

- pbt-frameworks(no-license)에는 심은 버그가 없고 기능 표만 있다.
- 참조 밖의 ETNA 라이브러리별 저장소에는 버그마다 고친 커밋, 지켜야 할 성질, 버그를 되살리는 패치, 실패하는 입력이 `etna.toml`에 있다.
- GitHub가 표시한 라이선스: `alpaylan/hex-etna`와 `itertools-etna`는 Apache-2.0, `strsim-etna`와 `humanize-etna`는 MIT다. 라이선스 파일은 열어 보지 않았다. 원본 `jwshii/etna`는 표시가 없다.

### 변이 묶음은 재고 고른다

- CsCheck(상류, `references/mutants.md:7-36`)는 조건 고정, `&&`와 `||`의 한쪽 빼기, 문장 지우기가 빈틈을 잘 드러냈고 비교, 상수, 연산 바꾸기는 더한 것이 적었다고 적는다.
- #227의 최소 묶음은 뒤의 종류에 가깝다. 다만 그 시험은 자료가 공개되지 않았고 목표도 "테스트의 빈틈 찾기"라서, 우리 말뭉치로 견준 뒤 정한다.

### stub마다 프로세스 하나는 그대로 둔다

- stryker-net은 속도를 위해 호스트를 다시 쓴다. 열린 이슈 #4018의 제목은 앞 변이 뒤에 정적 초기화의 변이가 다르게 판정된다고 말한다(본문은 읽지 못했다).
- 우리도 호스트를 다시 쓸 때 틀린 증명됨을 겪었다. 속도 때문에 되돌아가지 않는다.

## 3. 기각한 것

| 아이디어 | 배운 곳 | 까닭 |
|---|---|---|
| 시간 예산으로 사례 수를 정한다 | ephyra 상류 | 느린 컴퓨터가 적게 검사하고도 통과해 약속 1에 어긋난다 |
| 거부하지 못한 stub에만 사례를 더 준다 | CsCheck 상류 | 구현과 stub을 다른 기준으로 검사하게 된다 |
| 분포를 통계로 확인하며 사례 수를 늘린다 | quickcheck, haskell-hedgehog | 입력의 분포를 확인할 뿐 버그가 없음을 확인하지 않는다 |
| 예외와 시간 초과도 변이를 잡은 것으로 센다 | stryker-net | 상류 #4057의 예에서 느려진 테스트 때문에 점수가 53.33%에서 86.67%로 부풀었다 |
| 모르는 호출을 만나면 알리고 계속한다 | coyote | 바깥의 데이터를 망가뜨릴 수 있어 우리는 막는 것이 기본이다 |
| 제품 DLL을 제자리에서 바꾸고 되돌린다 | stryker-net | 중간에 죽으면 사용자의 폴더에 틀린 코드가 남는다 |
| 도구 판이 다르면 저장한 반례를 무시한다 | rapid(아이디어만) | 도구를 올리는 날 반례가 조용히 사라진다. 기록이 맞는지로 가린다 |
| 하나가 실패하면 나란히 돌던 나머지를 멈춘다 | scalacheck | 어느 실패가 남을지 시점에 달려 약속 1에 어긋난다 |

## 4. 답을 찾지 못한 것

- 도우미 너머의 단언(#178), 제품이 기준을 정하는 property(#212), 여러 컴퓨터에 나눈 실행의 봉인(#213)에 바로 쓸 것은 읽은 범위에서 찾지 못했다.
- DB와 파일을 지키는 방법은 stryker-net의 코드와 문서에서 찾지 못했다.
- fsharp-hedgehog, rapidcheck, qcheck, scalacheck, test.check, proper에서는 새로 쓸 것을 찾지 못했다.

## 5. 확인하지 못한 것

- 아이디어의 효과와 비용은 하나도 재지 않았다. CsCheck, stryker-net, ephyra가 적은 수치는 저자의 주장이다.
- "찾지 못했다"는 검색한 범위의 결과이고, 없다는 증명이 아니다.
- stryker-net: 이슈 #4018, #3695, #2144, #4119, #1021의 본문. 상류 커밋은 #4057의 문서와 #3990, #4040만 내용을 읽었다.
- coyote: 상류의 PR 본문과 리포트 구현. 비교한 파일 목록이 300개에서 잘렸을 수 있다.
- CsCheck: `mutants.cs`와 `worker.cs`는 실행과 판정 부분만 읽었다. 시험의 원자료는 공개되지 않았다.
- ephyra: CLI와 커버리지의 상류 코드, `case-studies`.
- fast-check: 생성기의 상류 코드. FsCheck: 출시 노트만 다시 읽었다. Hypothesis: 흔들림, 건강 검사, 관측, 사례 수에 관한 부분만 읽었다.
- quickcheck 계열과 proper, test.check: 위 질문에 닿는 파일만 읽었다. 상태 기계와 목표 지향 탐색은 읽지 않았다.
- chaos_theory의 실험 폴더와 커버리지, haskell-hedgehog의 축소 시간 제한, shrinking-challenge의 구현들, pbt-frameworks의 바깥 링크는 읽지 않았다.
- ETNA: 저장소 넷의 `etna.toml`만 보았다. 패치와 property 코드, C#으로 옮기기 쉬운지는 모른다.
