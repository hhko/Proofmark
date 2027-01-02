permissive (MIT, `reference/permissive/fast-check`, 커밋 7d3b9ca02463f9c9ff610f03a39f878ee229f653)

# fast-check: 입력에서 셈한 가짜 답, 전역 상태의 앞뒤 견주기, 개체를 먼저 만들고 나중에 잇기

> 스냅숏(2027-01-02, 커밋 d1ba3cb 기준). 조사 당시의 기록이며 규칙의 원천이 아닙니다. 낡아도 고치지 않고, 다시 조사하면 새로 씁니다. 현재 규칙은 `AGENTS.md`와 `ssot/`에 있습니다.

- 근거: 고정 커밋의 소스와 문서를 읽은 결과. 빌드하거나 실행하지 않았다. 경로는 저장소 기준이고 `S/`는 `packages/fast-check/src/`, `W/`는 `packages/worker/`, `P/`는 `packages/poisoning/src/`를 줄인 것이다.
- 읽은 파일: `S/arbitrary/func.ts`, `S/arbitrary/_internals/builders/CompareFunctionArbitraryBuilder.ts`, `S/arbitrary/entityGraph.ts`, `S/arbitrary/_internals/OnTheFlyLinksForEntityGraphArbitrary.ts`, `S/arbitrary/_internals/mappers/UnlinkedToLinkedEntities.ts`, `S/utils/stringify.ts`(75~130줄), `S/check/plugin/`의 `TimeoutPlugin.ts`, `InterruptAfterTimeLimitPlugin.ts`, `EqualValuesPlugins.ts`, `S/check/runner/RunnerIterator.ts`, `S/check/runner/reporter/RunDetails.ts`, `P/main.ts`, `P/internals/TrackDiffsOnGlobal.ts`, `P/internals/CaptureAllGlobals.ts`, `W/README.md`, `W/src/internals/worker-pool/BasicPool.ts`, `W/src/internals/MainThreadRunner.ts`(85~112줄), `skills/javascript-testing-expert/SKILL.md`(1~140줄), `website/docs/guides/race-conditions.md`(1~140줄).

## 읽은 것

### 1. 조금만 확인하는 테스트

- 재는 기능은 없다. 에이전트에게 주는 안내서가 "통과하게 만드는 것을 빼면 테스트가 깨지는지 보라"고 적을 뿐이다(`skills/javascript-testing-expert/SKILL.md:99-100`).

### 2. 틀린 답을 무엇으로 만드나

- **가짜 함수는 답 목록과 씨앗을 미리 뽑고, 인자를 글로 바꿔 해시해 그 가운데 하나를 고른다**(`S/arbitrary/func.ts:19-50`). 같은 입력에는 같은 답이 나온다. 답을 기억하지 않아도 되므로 프로세스를 나눠도 같다.
- 답은 사용자가 준 생성기에서만 나온다. 그래서 만들 수 없는 값은 사용자가 넣지 않는 한 나오지 않는다.
- **제멋대로인 함수가 깨면 안 되는 성질은 따로 지킨다.** 비교 함수는 인자마다 해시한 값을 견주므로 앞뒤가 맞는다(`CompareFunctionArbitraryBuilder.ts:10-24`).

### 3. 흔들리는 테스트

- **전역 상태의 처음 모습을 적어 두고 견준다.** 더해짐, 없어짐, 바뀜을 온전한 이름과 함께 모으고, 되돌리는 법도 함께 둔다(`P/internals/TrackDiffsOnGlobal.ts:50-95`). 바뀌면 이름을 대고 실패한다(`P/main.ts:40-73`).
- 값의 안쪽까지 견주지는 않고 같은 것인지만 본다(`TrackDiffsOnGlobal.ts:60-62`). 대신 전역에서 닿는 객체마다 따로 적어 둔다(`CaptureAllGlobals.ts:63-110`).

### 4. 끝나지 않음, 비동기

- **한 프로세스 안의 시간 초과는 끊는 것이 아니다.** 비동기에서는 먼저 돌아올 뿐이고, 동기 코드는 끝난 뒤에 잰다(`S/check/plugin/TimeoutPlugin.ts:38-61`, `:78-84`).
- **동기로 도는 코드는 일꾼 스레드에서 돌리고 그 스레드를 끝낸다**(`W/src/internals/MainThreadRunner.ts:99-102`, `BasicPool.ts:135-143`). 일꾼이 죽으면 종료 코드를 적어 그 입력의 실패로 친다(`BasicPool.ts:101-113`).
- **늦게 온 답을 버린다.** 실행마다 번호를 붙이고, 지금 번호와 다른 답은 무시한다(`BasicPool.ts:62-64`).
- **전체 시간으로 끊긴 실행은 기본이 성공이다.** 실패가 없고 한 번이라도 돌았으면 통과로 센다(`S/check/plugin/InterruptAfterTimeLimitPlugin.ts:100-108`, `:140-164`).
- 비동기의 차례는 `scheduler`가 정한다. 사용자가 넘긴 약속만 다루고 `fetch` 같은 바깥 것은 기다리지 못한다(`website/docs/guides/race-conditions.md:28`).

### 5. 도는 구조, 빈 값

- **차례가 있다**: 어느 개체가 어느 번호에 이어지는지를 먼저 정하고, 값을 만들고, 사본을 만든 다음 번호를 진짜 참조로 바꾼다(`OnTheFlyLinksForEntityGraphArbitrary.ts:293-319`, `UnlinkedToLinkedEntities.ts:26-51`).
- **새 개체를 만들지는 번호 하나로 정한다.** 이미 있는 개체의 번호면 잇고, 개수와 같은 번호면 새로 만든다(`OnTheFlyLinksForEntityGraphArbitrary.ts:264-277`). 그래서 도는 것과 함께 쓰는 것이 저절로 나온다.
- **돌지 않게 하는 설정이 있다.** 뒤의 번호만 고르게 한다(`:29-32`).
- 이을 때 이미 만든 객체의 필드에 넣는다(`UnlinkedToLinkedEntities.ts:45`). 만든 뒤 바꿀 수 없는 형식에는 이 길이 없다.
- **글로 바꿀 때 이웃은 `<형식#번호>`로 적는다**(`UnlinkedToLinkedEntities.ts:18-20`, `:56-70`). 그 밖의 도는 자리는 `[cyclic]`이다(`S/utils/stringify.ts:98-102`).

### 6. 빨리

- **같은 값은 다시 돌리지 않는다.** 글로 견준다. 돌린 뒤 글이 달라졌으면 입력이 바뀐 것으로 보고 기억을 쓰지 않는다(`S/check/plugin/EqualValuesPlugins.ts:104-118`, `:133-154`).
- 동기 property는 약속을 만들지 않고 돌다가, 첫 비동기 답을 만나면 그때 비동기 길로 옮긴다(`S/check/runner/PropertyRunner.ts:16-27`).

## Proofmark에 주는 것

| 배운 것 | 쓸 자리(이슈) | 쓸지 |
|---|---|---|
| 입력을 해시해 답을 고른다 | 틀린 답(#418), 흔들림(#268) | 후보. 틀린 답이 입력마다 정해지므로 다시 돌려도 같고 기억할 것이 없다. 답 목록은 제품이 실제로 낸 답에서만 고른다 |
| 비교 함수는 앞뒤가 맞게 만든다 | 만들 수 없는 값(#368, #375) | 쓴다. 형식만 맞고 약속을 어기는 답은 틀린 답으로 세지 않는다 |
| 정적 상태를 앞뒤로 견주고 이름을 댄다 | #268 | 후보. .NET에서는 제품 어셈블리의 정적 필드만 본다. AOT와 리플렉션 금지 때문에 재는 호스트에서만 할 수 있다 |
| 개체와 번호를 먼저, 참조는 나중에 | 도는 구조(#414) | 쓴다. 바꿀 수 있는 속성이 있을 때만 된다. 생성자로만 만드는 형식은 못 만든다고 알린다 |
| 도는 자리를 번호로 적는다 | 반례 글(#412, #414) | 쓴다 |
| 실행 번호로 늦은 답을 버린다 | 비동기(#246, #303) | 쓴다. 앞 사례의 답이 다음 사례의 것으로 세어지지 않는다 |
| 시간에 끊긴 실행을 성공으로 셈 | #246 | 쓰지 않는다. 덜 본 것을 증명으로 내게 된다 |
| 같은 값을 건너뛰기 | 빨리(v0.1.4) | 후보. 값이 적은 형식에서만 이득이다. 입력을 바꾸는 코드에서는 끈다 |

## 확인하지 못한 것

- `scheduler`의 구현(`SchedulerImplem.ts`), 줄이기, 시험 파일, 안내서의 나머지는 읽지 않았다.
- `BasicPool.ts:139-140`은 끝낼 일꾼이 아닌 것의 번호를 찾는 것으로 보인다(`!==`). 실행해 보지 않았으므로 버그라고 말하지 못한다.
- 상류는 보지 않았다.
