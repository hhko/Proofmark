# 기존 PBT 패키지 기능 카탈로그 (LLM-TDD 관점)

> 스냅숏(2026-12-08, 커밋 8734bd4 기준). 조사 당시의 기록이며 규칙의 원천이 아닙니다. 낡아도 고치지 않고, 다시 조사하면 이 줄을 새로 씁니다. 현재 규칙은 `AGENTS.md`와 `ssot/`에 있습니다.

> 정정(2026-12-13) 3절의 CsCheck 칸과 5절의 "(신규) 요구사항 추적: 없음(전 생태계)"은 고정 커밋 e520928에 있던 `Spec`(상태 모델 명세, `docs/Spec.md`)을 빠뜨렸다. Spec은 요구사항마다 ID와 문서 인용문을 붙이고(요구사항 추적 ◐), 조건이 한 번도 일어나지 않은 요구사항을 `NeverTriggered`로 보고하며(공허한 property 거부 ◐, 막으려면 테스트가 단언해야 한다), 심은 결함마다 잡은 요구사항을 `Faults`로 보고하고 못 잡으면 실패한다(red 증명 ◐, QCheck `make_neg`·PropEr `fails`와 같은 기준). 셋 다 상태 모델 안에서만 되고 일반 property에는 없다. 잠금과 승인이 없어 승인 잠금과 약화 탐지는 ○ 그대로다. 다른 16개 패키지는 다시 보지 않았다.
- 작성일: 2026-12-08
- 근거: `reference/` 소스(고정 커밋은 `reference/SOURCES.md`) 직접 분석 + codebase-memory-mcp 인덱스(19개 프로젝트)
- 관점: **"LLM 코딩 에이전트가 요구사항으로부터 property를 쓰고, TDD 루프(red → green → refactor)로 구현한다"** 는 사용 시나리오
- 근거 표기: `경로:줄`은 `reference/` 기준. 약어 — CS=`permissive/CsCheck`, FC=`permissive/fscheck`, HH=`permissive/fsharp-hedgehog`, HY=`copyleft/hypothesis/hypothesis/src/hypothesis`, RA=`copyleft/rapid`, CT=`copyleft/chaos_theory/chaos_theory`, EP=`permissive/ephyra`, FK=`permissive/fast-check/packages/fast-check/src`, PT=`permissive/proptest`, RC=`permissive/rapidcheck`, QC=`permissive/quickcheck/src/Test/QuickCheck`, HG=`permissive/haskell-hedgehog/hedgehog/src/Hedgehog/Internal`, SC=`permissive/smallcheck/Test/SmallCheck`, QK=`permissive/qcheck/src`, PR=`copyleft/proper`, TC=`copyleft/test.check/src/main/clojure/clojure/test/check`, SK=`permissive/scalacheck/core/shared/src/main/scala/org/scalacheck`

> ⚖️ **라이선스 주의**: copyleft(MPL/EPL/GPL) 패키지의 내용은 **아이디어 수준**으로만 기술했고, 구현은 원본 코드를 열지 않는 독립 구현으로 하고, 병합 전에 유사성 검사를 받는다(`AGENTS.md`).
>
> 🚫 **jqwik 제외**: jqwik(1.10+)은 "Anti-AI Usage Clause"로 AI 코딩 에이전트의 사용을 원치 않는다고 명시하고, 실행 시 에이전트를 겨냥한 문구를 stdout에 출력한다(`copyleft/jqwik/documentation/src/docs/include/how-to-use.md:176-190`). 저작자 의사를 존중해 **본 카탈로그의 분석 대상에서 제외**했다. 이 점 자체가 "LLM 시대에 PBT 도구가 에이전트를 어떻게 대하는가"의 한 사례다.

---

## 1. 대상 패키지

| 패키지 | 언어 | 라이선스 | 분류 | 비고 |
|---|---|---|---|---|
| CsCheck 5.0.2 | C# | Apache-2.0 | permissive | net10/net11, C# 15(preview), AOT, 에이전트 문서/플러그인 |
| FsCheck 3.6.0 | F#/C# | BSD-3 | permissive | ns2.0~net8, 리플렉션 Arb |
| fsharp-hedgehog 2.0.4 | F#/C# | Apache-2.0 | permissive | net8, 통합 축소, Recheck |
| Hypothesis | Python | MPL-2.0 | copyleft | choice-sequence IR, DB, explain, observability |
| rapid | Go | MPL-2.0 | copyleft | bitstream 축소, fail file |
| chaos_theory | Rust | MPL-2.0 | copyleft | tape, swarm, 결정성 검사 |
| ephyra 0.0.1 | Rust | MIT | permissive | **LLM 시대 설계**, JSON 리포트, 회귀 JSONL, agent CLI |
| fast-check | TS | MIT | permissive | seed+path 재현, scheduler(race), `fc.gen` |
| proptest | Rust | MIT/Apache | permissive | regressions 파일 자동 영속화 |
| rapidcheck | C++ | BSD-2 | permissive | `reproduce=` 토큰 |
| QuickCheck | Haskell | BSD-3 | permissive | 원조, `checkCoverage` |
| Hedgehog | Haskell | BSD-3 | permissive | 통합 축소, 상태/병렬, diff 리포트 |
| SmallCheck | Haskell | BSD-3 | permissive | 완전 열거, `exists` |
| QCheck | OCaml | BSD-2 | permissive | ppx derive, `make_neg` |
| PropEr | Erlang | GPL-3.0 | copyleft | targeted PBT, statem/parallel |
| test.check | Clojure | EPL-1.0 | copyleft | 데이터 map 결과, reporter 이벤트 |
| ScalaCheck | Scala | BSD-3 | permissive | Commands 병렬, Base64 seed |
| (jqwik) | Java | EPL-2.0 | copyleft | **분석 제외** (위 참고) |

---

## 2. 기능 분류 체계 (Feature taxonomy)

각 기능의 정의와, LLM-TDD 관점에서 왜 중요한지.

| ID | 기능 | 설명 | LLM-TDD 관점의 의미 |
|---|---|---|---|
| F1 | **생성기 모델** | 값을 만드는 방식: 타입 기반 Arbitrary / 조합자 EDSL(LINQ) / 명령형 draw / 열거 | 에이전트가 요구사항 → 생성기로 **정확하게** 옮기기 쉬운가 |
| F2 | **자동 도출** | 타입 정의에서 생성기 자동 생성(리플렉션, derive, 소스 생성기) | 작성 토큰↓, 오류↓. C#은 소스 생성기가 AOT에 유리 |
| F3 | **축소(shrinking)** | 실패 입력을 최소 반례로 줄이기: 없음/수동/타입 기반/통합 rose tree/내부 IR(choice sequence)/무작위 재표본 | 최소 반례 = 에이전트가 원인을 추론하는 핵심 단서. **결정적이어야** 루프가 안정 |
| F4 | **Seed·재현** | PRNG, seed 형식, 한 줄 재현 토큰, 축소 경로 포함 여부, 버전 간 안정성 | "같은 입력 → 같은 결과". LLM 비결정성을 상쇄하는 **결정성 앵커** |
| F5 | **실패 영속화** | 실패 사례를 파일/DB에 저장하고 다음 실행에서 먼저 재생 | red 상태를 **세션·컨텍스트를 넘어** 유지. 에이전트가 seed를 기억할 필요 없음 |
| F6 | **명시 예제** | 요구사항의 구체 예시를 property에 붙여 항상 실행 | 요구사항 예시 = 수용 기준. TDD의 첫 red |
| F7 | **상태/모델 기반** | 명령 시퀀스를 생성해 실제 시스템과 모델을 비교 | 요구사항의 "시나리오/상태 전이"를 표현 |
| F8 | **병렬·선형화** | 동시 실행 결과가 어떤 순차 실행과 일치하는지 검사 | 동시성 요구사항 |
| F9 | **통계·커버리지 단언** | label/classify/cover, 그리고 분포가 기준 미달이면 **실패** 처리 | 에이전트가 만든 생성기의 **공허함(vacuity)** 방지: "이 분기를 실제로 밟았나" |
| F10 | **유도 생성** | targeted(점수 최대화), coverage-guided, 퍼저 연동, 변이 | 깊은 버그 탐색, 성능 최악 입력 탐색 |
| F11 | **러너 통합** | xUnit/NUnit/MSTest/TUnit, 속성 기반 선언 | .NET 생태계 진입 장벽 |
| F12 | **설정** | 반복 수, 크기, 시간 예산, 환경변수, 프로필(CI/dev) | 에이전트가 코드 수정 없이 빠른/깊은 루프 전환 |
| F13 | **실패 리포트** | 사람용 텍스트 / **기계 판독(JSON)** / 재현 코드 / explain | 에이전트의 **입력**. 짧고, 구조화되고, 다음 행동을 알려줘야 함 |
| F14 | **헬스 체크** | 필터 과다, 느린 생성, flaky, 크기 미도달 등을 진단 + 해결 힌트 | 에이전트가 쓴 잘못된 생성기를 **자동 교정 유도** |
| F15 | **async** | Task/ValueTask property, async 모델 기반 | .NET 실무 필수 |
| F16 | **부가 오라클** | metamorphic, 차분/동치, round-trip, 성능 비교, 해시 회귀, 열거 | 요구사항 → property 유형 매핑 |
| F17 | **에이전트 지원** | agent용 문서, 스킬, CLI 종료 코드, "존재하지 않는 API" 목록, 워크플로 | LLM 시대 고유 기능 |
| F18 | **메타 검증** | 생성기/축소기 자체가 계약을 지키는지 검사, 결정성 자기 재생 검사 | 에이전트가 쓴 생성기를 **신뢰할 수 있는가** |
| F19 | **플랫폼** | TFM, 언어 버전, AOT/trim, 의존성 | .NET 11 / C# 15 타깃 |

---

## 3. 기능 × 패키지 매트릭스

범례: ● 충실 ◐ 부분/제약 ○ 없음 · 괄호는 방식

| 기능 | CsCheck | FsCheck | HH(F#) | Hypothesis | rapid | chaos_th. | ephyra | fast-check | proptest | rapidcheck | QuickCheck | Hedgehog | SmallCheck | QCheck | PropEr | test.check | ScalaCheck |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| F1 생성기 | ●(LINQ) | ●(Arb+Gen) | ●(CE/LINQ) | ●(strategy+draw) | ●(draw) | ●(immediate) | ●(Gen trait) | ●(arb+`gen`) | ●(Strategy) | ●(Gen+`*gen`) | ●(Arb) | ●(Gen) | ●(Serial) | ●(Gen) | ●(type) | ●(gen) | ●(Gen+Arb) |
| F2 자동 도출 | ○ | ●(리플렉션) | ●(TypeShape) | ●(from_type) | ◐(Make) | ●(derive) | ●(derive) | ○ | ●(derive) | ◐ | ◐(Generic shrink) | ○ | ●(Generic) | ●(ppx) | ●(spec) | ○ | ○ |
| F3 축소 | ●(무작위 재표본, 비결정) | ◐(수동, Gen은 무축소) | ●(rose) | ●(IR) | ●(bitstream) | ●(tape) | ◐(값 수준, map시 상실) | ●(통합) | ●(ValueTree) | ●(rose) | ◐(수동) | ●(rose) | ●(불필요) | ●(QCheck2) | ◐(타입) | ●(rose) | ◐(기본 무축소) |
| F4 재현 토큰 | ●(seed) | ●(seed,gamma) | ●(+path) | ◐(blob, 버전 종속) | ●(seed/file) | ●(replay 전체) | ●(seed:iter) | ●(seed+path) | ◐(파일 경유) | ●(+path) | ◐ | ●(+skip) | –(결정적) | ● | ○ | ● | ● |
| F5 실패 영속화 | ◐(Hash 캐시) | ○ | ◐([Recheck] 수동) | ●(DB) | ●(fail file) | ○ | ●(JSONL) | ○ | ●(regressions txt) | ○ | ○ | ○ | ○ | ○ | ◐(메모리) | ○ | ○ |
| F6 명시 예제 | ○ | ○ | ◐(MSTest만) | ● | ○ | ◐(seeded) | ◐(pool) | ● | ◐ | ○ | ○ | ○ | ○ | ○ | ◐ | ○ | ○ |
| F7 상태/모델 | ●(+Spec) | ◐(Experimental) | ○ | ● | ● | ◐(패턴) | ◐(+causality) | ●(+async) | ●(별도 crate) | ● | ◐(외부) | ● | ○ | ◐(외부) | ● | ○ | ● |
| F8 병렬·선형화 | ● | ○ | ○ | ○ | ○ | ○ | ○ | ●(scheduler) | ○ | ○ | ○ | ● | ○ | ◐(외부) | ● | ○ | ● |
| F9 통계 | ●(classify, χ²) | ◐(classify) | ○ | ●(event) | ◐(로그) | ◐(cover TODO) | ●(cover 등) | ◐(statistics) | ○ | ◐(tag) | ● | ● | ○ | ◐ | ● | ○ | ◐ |
| F9' 커버리지 **단언** | ○ | ○ | ○ | ○ | ○ | ◐ | ◐(health 경고) | ○ | ○ | ○ | ●(Wilson) | ●(Wilson) | ○ | ○ | ○ | ○ | ○ |
| F10 유도 생성 | ○ | ○ | ○ | ●(target, fuzz) | ◐(MakeFuzz) | ●(mutation, libFuzzer) | ●(target, coverage, 위치추정) | ◐(bias) | ○ | ○ | ○ | ○ | ○ | ○ | ●(targeted SA) | ○ | ○ |
| F11 러너 | ◐(무관, 예외) | ●(xUnit2/3, NUnit) | ●(xUnit3, NUnit, MSTest) | ●(pytest) | ●(go test) | ●(#[test]) | ●(#[test]) | ●(vitest/jest) | ● | ●(gtest 등) | ● | ● | ◐ | ● | ● | ● | ● |
| F12 env 설정 | ●(CsCheck_*) | ○ | ○ | ●(profile, CI 자동) | ●(RAPID_*) | ●(17종) | ●(EPHYRA_*, json) | ◐(global) | ●(PROPTEST_*) | ●(RC_PARAMS) | ◐ | ●(HEDGEHOG_*) | ○ | ◐ | ◐ | ◐ | ●(CLI) |
| F13 JSON 리포트 | ◐(Tyche JSONL) | ○ | ○ | ◐(observability, 실험적) | ○ | ○ | ●(report JSON) | ○(객체) | ○ | ○ | ◐(Result) | ○ | ◐(ADT) | ○ | ◐(term) | ●(data map) | ○ |
| F13' explain | ○ | ○ | ○ | ●(무관 인자, 실패 전용 라인) | ◐(draw 로그) | ◐(label 로그) | ◐(signature) | ◐(hint) | ○ | ○ | ◐(labelledExamples) | ●(소스 인라인, diff) | ○ | ○ | ○ | ○ | ○ |
| F14 헬스 체크 | ◐(Where 100) | ◐(무한 재시도 위험) | ◐(무한 재시도 위험) | ●(다수) | ◐ | ●(+결정성) | ●(행동 지침형) | ◐(hint) | ◐(설정 안내) | ◐ | ◐ | ◐ | ○ | ◐ | ◐ | ◐ | ◐ |
| F15 async | ● | ◐(동기 대기) | ◐(블로킹 혼재) | ○ | ○ | ○ | ○ | ● | ○ | ○ | ◐ | ◐ | ○ | ○ | – | – | ◐ |
| F16 부가 오라클 | ●(metamorphic, Faster, Hash, Equality) | ◐ | ◐(tripping 없음) | ●(Ghostwriter 등) | ◐ | ◐ | ●(메타검증, 위치추정) | ◐ | ◐ | ○ | ◐ | ◐(tripping) | ●(exists) | ◐(make_neg) | ●(check_spec) | ○ | ◐(exists) |
| F17 에이전트 지원 | ●(AGENTS.md, llms.txt, 플러그인) | ○ | ◐(Copilot chatmode) | ◐(.claude 명령) | ○ | ○(TODO) | ●(STARTUP, CLI 0/1/2) | ◐(skill 문서) | ○ | ○ | ○ | ○ | ○ | ○ | ○ | ○ | ○ |
| F18 메타 검증 | ○ | ○ | ○ | ◐ | ○ | ●(결정성 재생) | ●(check_generator/shrinker) | ○ | ○ | ○ | ○ | ○ | ○ | ◐(shrink invariant) | ○ | ○ | ○ |
| F19 플랫폼(.NET) | net10/11, AOT | ns2.0~net8 | net8 | – | – | – | – | – | – | – | – | – | – | – | – | – | – |

---

## 4. 패키지별 장단점 (LLM-TDD 관점)

### 4.1 .NET 계열 — 직접 경쟁/참고 대상

**CsCheck** (가장 가까운 경쟁자)
- 장점
  - 실패 출력이 짧다: `Set seed: "xxx" or -e CsCheck_Seed=xxx to reproduce (N shrinks, ...)` + 값(5000자 절단) (`CS/CsCheck/Utils.cs:44-49`). 토큰 효율 최고 수준.
  - 축소기를 쓸 필요 없음(LINQ 생성기만 정확하면 됨).
  - model-based / parallel / **Spec(완전 탐색, Faults=요구사항 변이)** / Faster / Hash 회귀를 하나의 `Gen` 위에서 (`CS/CsCheck/Spec.cs`).
  - **이미 에이전트 지원**: `AGENTS.md`, `llms.txt`(NuGet 포함), Claude/Codex 플러그인(테스트 작성·갭 찾기·갭 메우기 스킬, coverage/mutant 스크립트) (`CS/plugins/cscheck/`).
  - net10/net11, C# 15, AOT, 의존성 0.
- 단점
  - **실행 전체가 비결정적**: 타임스탬프 seed + 멀티스레드 + 무작위 재표본 축소 → seed 없이는 실행마다 통과/실패·반례가 달라짐 (`CS/CsCheck/PCG.cs:25,40`, `Check.cs:95-137`).
  - 축소 품질이 iteration 예산에 비례(기본 100이면 덜 축소).
  - 명시 예제·실패 DB 없음 → 회귀 고정은 에이전트가 seed를 손으로 박아야 함.
  - 기계 판독 리포트는 Tyche 로그뿐, 실패 결과 JSON 없음. explain 없음.
  - 공개 API ~1000개(튜플 arity 오버로드) → IDE 없이 시그니처 추측 어려움.

**FsCheck**
- 장점: 실행 단위 결정적 replay `(seed,gamma,size)`; 리플렉션 자동 Arb로 `[Property] bool P(int x, string s)` 즉시 동작; xUnit v2/v3·NUnit; ns2.0까지.
- 단점: **커스텀 Gen은 축소 안 됨**(가장 큰 함정, `FC/src/FsCheck/FSharp.Arbitrary.fs:14-16`); `Gen.where` 무한 재시도(hang 위험, `FSharp.Gen.fs:391-396`); `%A` 출력 장황; 상태 기반은 Experimental; F#/C# API 혼재; 에이전트 문서 없음.

**fsharp-hedgehog**
- 장점: 통합 rose tree 축소(결정적); Recheck 문자열에 **축소 경로 포함** → 축소 없이 최소 반례 즉시 재현, `[Recheck("...")]` 한 줄로 회귀 고정 (`HH/src/Hedgehog/Report.fs:12-16`); xUnit/NUnit/MSTest; Email/IP 등 의미 있는 생성기 속성.
- 단점: 상태 기반·병렬·classify/cover **없음**; 축 방향 축소 한계; `Gen.filter` 무한 재시도, discard 100 하드코딩; net8만; API 변형 폭증(F#/LINQ × sync/async/task).

### 4.2 LLM 시대 / 내부 IR 계열

**ephyra** (LLM 시대 설계의 유일한 선행 사례)
- 장점
  - **agent-first 문서**: `STARTUP.md`(오라클 선택표, 실패 4분류 판정: real bug / test bug / intended / environment, "실패율 >1%면 오라클부터 의심", "기존 테스트를 약화하지 말 것") (`EP/STARTUP.md:29-151`); `API.md`의 **"Things that do not exist"** 절로 환각 API 차단 (`EP/API.md:362-370`).
  - **CLI 종료 코드 0/1/2**(통과/실패/남은 작업) → 에이전트 루프를 기계적으로 닫음 (`EP/crates/ephyra-cli/src/main.rs`).
  - JSON 리포트 + `.ephyra/regressions/*.jsonl` 회귀 기억(stale 감지) (`EP/crates/ephyra/src/regressions.rs`).
  - **행동 지침형 health**: "generate valid inputs directly instead of filtering" 등 (`EP/crates/ephyra/src/health.rs`).
  - `failures(n)` + signature → 한 실행에서 서로 다른 버그 여러 개.
  - 생성기/축소기 **메타 검증**(`check_generator/shrinker/mutator`), coverage-guided + 결함 위치 추정(Ochiai/Tarantula).
- 단점: 값 수준 축소, `.map` 시 축소 상실; 재현이 생성기 코드에 종속(수정 시 seed 무효); 명시 예제·async·상태기계 API 없음; Rust/LLVM 종속; 0.0.1 불안정.

**Hypothesis** (아이디어만)
- 장점: typed choice-sequence IR 기반 축소 → `map/filter/flatmap` 뒤에서도 축소; 예제 DB 자동 재생; CI 프로필에서 자동 derandomize; **explain phase**(무관 인자 표시, 실패에서만 실행된 라인); Ghostwriter(roundtrip/idempotent/equivalent 템플릿 자동 생성); observability JSONL(Tyche).
- 단점: 기본 출력이 사람용, JSON은 실험적·기본 off; 재현 blob 버전 종속·불투명; 설정·health 표면 넓음; traceback 장황 → 토큰 비용.

**rapid** (아이디어만): API 극소, 재현 명령 그대로 복사, 텍스트 fail file(주석 포함). / 기계 판독·통계·target 없음, traceback 달라지면 축소 포기.

**chaos_theory** (아이디어만): `select/repeat/Effect` 구조화로 상태 테스트·축소 용이; 단일 replay 문자열에 seed·파라미터·tape 전부; **결정성 자기 재생 검사**(LLM이 실수로 넣은 시간/전역 상태 탐지); swarm 테스트 기본. / 영속화·JSON 없음, replay 문자열 길다.

### 4.3 주류/고전 계열 (요약)

| 패키지 | 가져올 장점 | 피할 단점 |
|---|---|---|
| fast-check | 실패 메시지에 붙여넣기 가능한 `{ seed, path, endOnFailure }`; `examples` 선실행; scheduler 기반 async race; `fc.gen()` 명령형 생성; 해결 Hint; LLM skill 문서 | 영속화 없음; 통계 단언 없음; v5 API 이행 중(학습 데이터와 불일치) |
| proptest | `proptest-regressions/*.txt` 자동 저장·선재생(`cc <seed> # shrinks to <value>`), VCS 커밋 권장; `PROPTEST_*` env; 축소 한도 초과 시 조정할 설정명 안내 | 재현 토큰이 메시지에 없음; 통계·명시 예제·async 없음 |
| rapidcheck | `RC_PARAMS="reproduce=…"` 한 줄(축소 경로 포함); `*gen` 명령형 생성 | 토큰 불투명·생성기 구조 종속; 영속화 없음 |
| QuickCheck | `checkCoverage`(Wilson score로 커버리지 **단언**); `labelledExamples` | 수동 shrink; 기본 출력에 seed 없음 |
| Hedgehog | 재현 명령 출력(`recheckAt seed skip`); 구조적 value diff; 소스 라인 인라인 리포트; 상태+linearize | 컬러 텍스트(파싱 곤란); derive 없음 |
| SmallCheck | 결정적 완전 열거(첫 반례=최소); `exists`/`existsUnique` | 조합 폭발 |
| QCheck | `make_neg`(실패를 기대하는 property → **TDD red 검증**); 항상 seed 출력 | QCheck1/2 혼재 |
| PropEr (GPL, 아이디어만) | targeted PBT(`MAXIMIZE`+SA); 반례를 그대로 `check/2`로 회귀; `check_spec` | seed replay 없음; 반례 메모리에만 |
| test.check (EPL, 아이디어만) | **결과가 순수 데이터 map** + reporter 이벤트 스트림(기계 판독 최상) | 통계·상태·영속화 없음; `such-that` 10회 예외 |
| ScalaCheck | Base64 seed; Commands 병렬 인터리빙; `Proved` 상태 | 기본 무축소; 출력에 seed 없음 |

---

## 5. 기능별 제공 범위 — "현재 최선(best-in-class)"과 공백

| 기능 | 최선 사례 | .NET에서의 현황 | LLM-TDD 관점 공백 |
|---|---|---|---|
| F3 축소 | Hypothesis(IR), Hedgehog/QCheck2(rose), CsCheck(무작위) | CsCheck(비결정), HH(rose), FsCheck(수동) | **결정적이면서 map/bind 뒤에도 강한** 축소가 .NET에 없음 |
| F4 재현 | Hedgehog/rapidcheck/fast-check(축소 경로 포함 토큰), chaos_theory(전체 상태) | HH Recheck만 경로 포함 | 버전·생성기 변경에 **강건한** 재현 키 부재(모두 버전/구조 종속) |
| F5 영속화 | proptest(텍스트), ephyra(JSONL), Hypothesis(DB) | **사실상 없음** | 사람·에이전트·VCS가 모두 읽는 회귀 저장소 부재 |
| F6 명시 예제 | Hypothesis `@example`, fast-check `examples` | 거의 없음 | 요구사항 예시 → 예제 → property의 연결 고리 부재 |
| F9' 커버리지 단언 | QuickCheck/Hedgehog Wilson | **없음** | 생성기 vacuity 자동 검출 부재 |
| F13 JSON 리포트 | ephyra, test.check | CsCheck Tyche 로그뿐 | 에이전트용 **안정 스키마** 리포트 부재 |
| F13' explain | Hypothesis explain, Hedgehog diff | 없음 | 원인 추론 보조 부재 |
| F14 헬스 | ephyra(행동 지침형), Hypothesis | 약함, 무한 재시도 위험 | 잘못된 생성기에 대한 **처방형** 피드백 부재 |
| F17 에이전트 | ephyra(STARTUP, CLI 0/1/2), CsCheck(플러그인) | CsCheck가 선행 | 요구사항 → property → TDD 루프 전 과정의 **프로토콜** 부재 |
| F18 메타 검증 | ephyra, chaos_theory | 없음 | 에이전트가 쓴 생성기를 검증할 수단 부재 |
| (신규) 요구사항 추적 | **없음(전 생태계)** | 없음 | property ↔ 요구사항 ID 추적, 요구사항 커버리지 리포트 |
| (신규) TDD red 검증 | QCheck `make_neg`, PropEr `fails`(부분) | 없음 | "구현 전 property가 실제로 실패하는가" 확인 절차 부재 |

### 5.1 공통 한계 요약 (LLM 시대 이전 설계의 흔적)

1. **출력 수신자가 사람**: 컬러/자유 텍스트, 장황한 traceback. 에이전트가 파싱·요약하느라 토큰을 소모.
2. **비결정성이 기본값**: 타임스탬프 seed가 기본(CsCheck, FsCheck, HH, Hypothesis 비CI). LLM의 비결정성 위에 또 하나의 비결정성.
3. **재현 키가 취약**: 버전/생성기 구조에 종속 → 에이전트가 생성기를 고치는 순간 기존 반례가 무효.
4. **생성기 품질을 검증하지 않음**: vacuous property(조건부로 거의 다 버려짐, 분기 미도달)가 "통과"로 보고됨 — 에이전트에게 가장 위험.
5. **요구사항과의 연결 없음**: property가 어떤 요구사항을 검증하는지 추적 불가.
6. **에이전트 프로토콜 없음**: 다음 행동(재현/고정/생성기 수정/구현 수정)을 도구가 알려주지 않음 (ephyra, CsCheck가 예외적으로 시작).

---

## 5.2 LLM 협업 수준 분류

"LLM 시대 이전/이후"보다 **"LLM과 어느 수준으로 협업하는가"**로 나누는 편이 정확하다. 확인된 패키지 중 라이브러리가 직접 LLM을 호출하는 경우는 없었다. 모두 **에이전트가 도구를 쓰는** 구조다.

| 수준 | 정의 | 해당 패키지 (근거) |
|---|---|---|
| L0 무관 | LLM을 고려하지 않음 | FsCheck, rapid, chaos_theory(TODO에 "skill for coding agents"만), proptest, rapidcheck, QuickCheck, Hedgehog, SmallCheck, QCheck, PropEr, test.check, ScalaCheck |
| L0⁻ 거부 | 에이전트 사용을 명시적으로 거부 | jqwik (Anti-AI Usage Clause) |
| L1 에이전트가 **읽을 수 있음** | 에이전트용 문서/스킬 제공. 라이브러리 출력·동작은 사람용 그대로 | CsCheck(`AGENTS.md`, `llms.txt`, Claude/Codex 플러그인: 테스트 작성·coverage/mutant 기반 갭 찾기·갭 메우기), Hypothesis(`.claude/commands/hypothesis.md` 속성 발견 워크플로), fast-check(skill 문서), fsharp-hedgehog(Copilot chatmode) |
| L2 에이전트가 **운용할 수 있음** | 라이브러리/CLI 자체가 에이전트 루프용 계약 제공: 기계 판독 리포트, 종료 코드, 회귀 기억, 처방형 health, 작업 목록, 환각 API 차단 문서 | **ephyra**(유일): JSON report, `.ephyra/regressions/*.jsonl`, `ephyra check` 종료 코드 0/1/2와 "needs a generator" 작업 목록, 행동 지침형 health, STARTUP.md(오라클 선택표·실패 4분류), "Things that do not exist". 에이전트가 **커버리지를 보고 생성기를 다시 쓰는** hill-climbing 루프 |
| L3 **요구사항 기반 협업** | 요구사항(자연어/명세)을 입력으로, 요구사항 ↔ property 추적, TDD 단계(red 확인 → green → 회귀 고정) 인지, 기본값 결정성, 생성기 vacuity 검증을 **도구가 보장** | **부분 사례: Kiro(AWS)** — EARS 요구사항 → property → Hypothesis/fast-check, IDE에서 요구사항 링크, bugfix 흐름에서 red 확인. 단 IDE 전용·Python/TS·seed 정책 없음·기능 개발 red 미강제·품질 게이트 없음. PBT 라이브러리 중에는 없음. 상세는 `src/collab/docs/research/llm-collaboration-catalog.md` |

**시사점**
- ephyra는 "LLM과 협업하는 PBT"의 선행 사례지만 목표가 **기존 시스템의 버그 사냥**(SQLite, PostgreSQL 등)이다. 요구사항에서 출발해 구현을 **만들어 가는** TDD 흐름은 다루지 않는다. Rust 전용이다.
- CsCheck는 .NET에서 L1에 도달했다. 다만 출력·결정성 등 라이브러리 계약은 그대로다.
- 따라서 미션은 "LLM 시대 최초의 PBT"가 아니라, **".NET에서 L3: 요구사항 기반·TDD 단계 인지·결정성 기본값·property 품질 보증의 에이전트 협업 PBT"**로 정의할 수 있다. Kiro와의 차이·강점 후보는 `src/collab/docs/research/llm-collaboration-catalog.md` §5–6.
- 학계 동향(LLM이 property를 생성하는 연구, 에이전트 기반 PBT 연구 등)은 이번 세션에서 검증하지 않았다 → §8 R11로 확보 필요.

---

## 6. 신규 패키지 차용 후보 (라이선스별)

| 개념 | 출처 | 차용 방식 |
|---|---|---|
| LINQ 생성기, Spec/Faults, Faster, Hash 회귀, Tyche 로거 | CsCheck | 포팅 가능(Apache-2.0, NOTICE) |
| Recheck(축소 경로 포함 토큰), `[Recheck]` 속성 | fsharp-hedgehog | 포팅 가능(Apache-2.0) |
| 회귀 JSONL + stale 감지, JSON Report, 행동 지침형 health, `failures(n)`+signature, 메타 검증, CLI 0/1/2, STARTUP/"없는 API" 문서 형식 | ephyra | 포팅 가능(MIT, case-studies 제외) |
| seed+path 재현 객체, `examples`, scheduler race, Hint | fast-check | 포팅 가능(MIT) |
| 텍스트 regressions 파일 | proptest | 포팅 가능(MIT/Apache) |
| Wilson 커버리지 단언, labelledExamples | QuickCheck/Hedgehog | 포팅 가능(BSD) |
| `make_neg`, `exists` | QCheck/SmallCheck | 포팅 가능(BSD) |
| choice-sequence IR 축소, DB, explain, CI 프로필, Ghostwriter | Hypothesis | **아이디어만**(MPL) |
| bitstream/group 축소, fail file | rapid | **아이디어만**(MPL) |
| tape replay, 결정성 자기 재생 검사, swarm | chaos_theory | **아이디어만**(MPL) |
| targeted PBT, check_spec | PropEr | **아이디어만**(GPL) |
| 데이터 map 결과, reporter 이벤트 | test.check | **아이디어만**(EPL) |
| OpenPBTStats(Tyche) JSONL 포맷 | 공개 포맷 | 포맷 준수 자유, 구현은 독자 |

---

## 7. 벤치마킹에 필요한 자료

정량 비교(우리 패키지 vs CsCheck/FsCheck/Hedgehog)를 위해 확보·작성해야 할 것.

| # | 자료 | 용도 | 상태 |
|---|---|---|---|
| B1 | **Shrinking challenge** 문제 세트 (jmid/shrinking-challenge) | 축소 품질(최소성)·시간 비교 | CsCheck/chaos_theory에 테스트 존재(`CS/Tests/ShrinkingChallengeTests.cs`). 원본 저장소 **미확보** |
| B2 | **Etna** 벤치마크(PBT 버그 발견률 평가 프레임워크) | 버그 발견까지 시간/시도 수 | **미확보** |
| B3 | 생성 처리량 마이크로벤치 | 생성/축소 속도 | HH `tests/Hedgehog.Benchmarks/GenBenchmarks.fs`(BenchmarkDotNet, FsCheck 기준), CsCheck `PerfTests.cs` 참고 |
| B4 | **결정성 측정**: 같은 seed/같은 코드에서 N회 실행 시 결과·반례 동일성 | 핵심 차별점 검증 | 하네스 직접 작성 필요 |
| B5 | **에이전트 루프 벤치**: 요구사항 문서 → 에이전트가 property+구현 → 성공률, 반복 횟수, 소비 토큰, 거짓 green(vacuous) 비율 | LLM 친화성 정량화(미션 검증의 핵심) | 과제 세트·채점기 직접 설계 필요 |
| B6 | **실패 리포트 토큰 비용**: 동일 버그에 대한 각 라이브러리 출력 토큰 수 | 출력 설계 근거 | 측정 스크립트 필요 |
| B7 | 변이 테스트(Stryker.NET)로 property의 결함 검출력 측정 | property 품질 | CsCheck 플러그인의 mutant 스크립트 참고 |
| B8 | 재현 키 강건성: 생성기 리팩터링 후 기존 반례 재현율 | 재현 키 설계 비교 | 시나리오 작성 필요 |

---

## 8. 추가 확보가 필요한 자료

| # | 자료 | 이유 |
|---|---|---|
| R1 | jmid/shrinking-challenge, Etna 저장소 (+라이선스·커밋 고정) | B1, B2 |
| R2 | Hypothesis 논문/블로그: "Test-case reduction via test-case generation"(internal shrinking), Hypothesis 2020 paper, MacIver의 IR 설계 문서 | IR 축소 독립 구현 설계 근거(코드가 아닌 **논문**에서 아이디어 습득) |
| R3 | **OpenPBTStats / Tyche** 포맷 명세 | 관측 출력 표준 채택 여부 |
| R4 | .NET 11 / C# 15 언어 기능 공식 문서(extension members, union types 상태, interceptors, source generators, `field` 등) | API 설계 제약 |
| R5 | xUnit v3 / TUnit / MSTest v3 / NUnit 4 확장 API (Microsoft.Testing.Platform 포함) | 러너 통합 방식 결정 |
| R6 | MCP 사양 + Claude Code skill/hook 문서 | 에이전트 통합 채널(CLI vs MCP 서버 vs 스킬) 결정 |
| R7 | ephyra `STARTUP.md`, `API.md`, `GUIDE.md` 정독 요약 | 에이전트 프로토콜 설계 참고(이미 확보, 요약 필요) |
| R8 | CsCheck `AGENTS.md`, `llms.txt`, `plugins/cscheck/` 정독 요약 | 경쟁자의 에이전트 지원 수준 정확히 파악 |
| R9 | Stryker.NET, SharpFuzz, coverlet / Microsoft.CodeCoverage | 변이·퍼징·커버리지 연동 가능성 |
| R10 | NuGet 다운로드 통계(CsCheck, FsCheck, Hedgehog) | 시장/채택 현황 |
| R11 | "LLM + PBT" 관련 최신 연구(에이전트가 property를 생성하는 연구, vacuity 문제) | 미션 근거 |
| R12 | (결정 후) jqwik 처리 방침 | 분석 제외 유지 / reference 삭제 여부 |

---

## 9. 인터뷰에서 결정할 질문 (초안)

1. 미션: "LLM 친화"의 1순위 정의 — 결정성? 기계 판독 출력? 요구사항 추적? 에이전트 프로토콜?
2. 범위: 라이브러리만 / + CLI / + MCP 서버 / + Claude Code 스킬
3. 축소 엔진: choice-sequence IR(독립 구현) vs rose tree vs CsCheck식
4. 결정성 정책: 기본 seed 고정(derandomize by default)?
5. 영속화 형식과 위치(VCS 커밋 전제?)
6. 요구사항 ↔ property 추적 모델(ID 체계, 문서 형식)
7. TFM: net11 전용? net10 병행?
8. 러너: 프레임워크 무관 코어 + 어댑터? 우선 지원 러너?
9. 패키지 라이선스(MIT/Apache-2.0)
10. CsCheck와의 관계: 경쟁/보완/확장(CsCheck 위에 계층)?
