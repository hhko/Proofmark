<!-- 생성됨: ssot/feature-matrix.json, results/ → dotnet tasks.cs -- matrix render. 직접 편집하지 마세요. -->
# 기능 비교

지금 마일스톤: `0.1.0` 걸어 다니는 골격.

## 비교 버전

평가 방법: 다른 패키지 칸은 조사 문서 3절과 5절의 정성 판단이다. 근거 경로는 그 문서에 있고, 평가한 소스는 ssot/references.json의 고정 커밋이다. 버전은 고정 커밋의 매니페스트나 태그에서 읽었고, 읽을 수 없으면 비워 둔다. 고유 기능 세 줄(공허한 property 거부, 요구사항 추적, red 증명)의 CsCheck 칸은 2026-12-13에 다시 판단했다(조사 문서의 정정 줄). Hypothesis와 fast-check는 2026-12-19에 상류 변경 기록으로 비교 버전까지 다시 판단하고 고정 커밋을 그 버전 태그로 옮겼다(src/engine/docs/research/comparison-version-recheck.md).

| 패키지 | 언어 | 버전 | 고정 커밋 | 참조 폴더 |
|---|---|---|---|---|
| CsCheck | C# | 5.0.2 | e520928 | `CsCheck` |
| FsCheck | F#/C# | 3.6.0 | 1ef52cf | `fscheck` |
| Hedgehog (F#) | F#/C# | 2.0.4 | 21f554f | `fsharp-hedgehog` |
| Hypothesis | Python | 6.177.1 | 29d9e1d | `hypothesis` |
| rapid | Go | 기록 없음 | 6706a6f | `rapid` |
| chaos_theory | Rust | 0.5.2 | 08a96e1 | `chaos_theory` |
| ephyra | Rust | 0.0.1 | d39a4cf | `ephyra` |
| fast-check | TypeScript | 5.0.1 | 7d3b9ca | `fast-check` |
| proptest | Rust | 1.12.0 | 70cf37d | `proptest` |
| rapidcheck | C++ | 기록 없음 | 2c3c436 | `rapidcheck` |
| QuickCheck | Haskell | 2.19.0.0 | 3d8fe86 | `quickcheck` |
| Hedgehog (Haskell) | Haskell | 1.7 | 7845181 | `haskell-hedgehog` |
| SmallCheck | Haskell | 1.2.2 | 433ada5 | `smallcheck` |
| QCheck | OCaml | 기록 없음 | 77ef95f | `qcheck` |
| PropEr | Erlang | 기록 없음 | 9b0da87 | `proper` |
| test.check | Clojure | 기록 없음 | 5ba3a25 | `test.check` |
| ScalaCheck | Scala | 기록 없음 | 32d482c | `scalacheck` |

상류에 새 버전이 나왔는지는 `dotnet tasks.cs -- reference outdated`로 봅니다(네트워크 필요, doctor에 들지 않음). 재평가는 마일스톤을 닫을 때 합니다.

## 기능

| 기능 | Proofmark 지금 | Proofmark 1.0.0 목표 | CsCheck 5.0.2 | FsCheck 3.6.0 | Hedgehog (F#) 2.0.4 | Hypothesis 6.177.1 | rapid @6706a6f | chaos_theory 0.5.2 | ephyra 0.0.1 | fast-check 5.0.1 | proptest 1.12.0 | rapidcheck @2c3c436 | QuickCheck 2.19.0.0 | Hedgehog (Haskell) 1.7 | SmallCheck 1.2.2 | QCheck @77ef95f | PropEr @9b0da87 | test.check @5ba3a25 | ScalaCheck @32d482c | 기준 | 메모 |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 생성기 (F1) | ○ 0/2 | 0.1.0 | ●(LINQ) | ●(Arb+Gen) | ●(CE/LINQ) | ●(strategy+draw) | ●(draw) | ●(immediate) | ●(Gen trait) | ●(arb+`gen`) | ●(Strategy) | ●(Gen+`*gen`) | ●(Arb) | ●(Gen) | ●(Serial) | ●(Gen) | ●(type) | ●(gen) | ●(Gen+Arb) | `crit:ux.tutorial-runs`, `crit:pkg.llms-txt` | 명령형 draw와 LINQ 조합(`ADR 0024`) |
| 자동 도출 (F2) | ○ 0/1 | 0.2.0 | ○ | ●(리플렉션) | ●(TypeShape) | ●(from_type) | ◐(Make) | ●(derive) | ●(derive) | ○ | ●(derive) | ◐ | ◐(Generic shrink) | ○ | ●(Generic) | ●(ppx) | ●(spec) | ○ | ○ | `crit:gen.derivation` | 소스 생성기로 만든다. AOT 원칙 때문에 리플렉션은 쓰지 않는다(`ADR 0024`). .NET 동등성 규칙에 따라 1.0.0에 넣는다(`ADR 0014`) |
| 축소 (F3) | ○ 0/3 | 0.1.0 | ●(무작위 재표본, 비결정) | ◐(수동, Gen은 무축소) | ●(rose) | ●(IR) | ●(bitstream) | ●(tape) | ◐(값 수준, map시 상실) | ●(통합) | ●(ValueTree) | ●(rose) | ◐(수동) | ●(rose) | ●(불필요) | ●(QCheck2) | ◐(타입) | ●(rose) | ◐(기본 무축소) | `crit:shrink.vs-cscheck`, `crit:shrink.minimal`, `crit:shrink.cost` | choice-sequence 통합 축소(`ADR 0003`) |
| 재현 토큰 (F4) | ○ 0/2 | 0.1.0 | ●(seed) | ●(seed,gamma) | ●(+path) | ◐(blob, 버전 종속) | ●(seed/file) | ●(replay 전체) | ●(seed:iter) | ●(seed+path) | ◐(파일 경유) | ●(+path) | ◐ | ●(+skip) | –(결정적) | ● | ○ | ● | ● | `crit:det.same-seed`, `crit:det.replay-token` |  |
| 실패 영속화 (F5) | ○ 0/1 | 0.2.0 | ◐(Hash 캐시) | ○ | ◐([Recheck] 수동) | ●(DB) | ●(fail file) | ○ | ●(JSONL) | ○ | ●(regressions txt) | ○ | ○ | ○ | ○ | ○ | ◐(메모리) | ○ | ○ | `crit:det.regression-memory` |  |
| 명시 예제 (F6) | ○ 0/1 | 0.4.0 | ○ | ○ | ◐(MSTest만) | ● | ○ | ◐(seeded) | ◐(pool) | ● | ◐ | ○ | ○ | ○ | ○ | ○ | ◐ | ○ | ○ | `crit:trace.examples` | 요구사항의 `Examples:`(`ADR 0004`)를 실행할 때마다 도는 예제로 쓴다 |
| 상태/모델 (F7) | ○ 0/1 | 0.7.0 | ●(+Spec) | ◐(Experimental) | ○ | ● | ● | ◐(패턴) | ◐(+causality) | ●(+async) | ●(별도 crate) | ● | ◐(외부) | ● | ○ | ◐(외부) | ● | ○ | ● | `crit:stateful.model` | 첫 설계 후보: 요구사항에서 쓴 fake(메모리 안의 참조 구현)를 모델로 삼고, fake 자체도 같은 property로 계약 검사한다(stevana 2024, src/engine/docs/research/stateful-parallel-pbt.md). CsCheck Spec은 상태 공간 전수 탐색(Exhaustive, Boundary), 시간 요구사항 형식(Response, Precedes, NeverAfter, AtMost), 모델의 모든 전이로 구현 대조(ConformExhaustive), 교착 검출까지 한다. .NET 패키지 셋 가운데 CsCheck만 가진 기능이라 1.0.0에 넣지 않는다(`ADR 0014`의 동등성 규칙). 대신 공허성 측정, 승인, 명령 모델 설계가 Spec을 비교 기준으로 삼고, 그중 첫 설계를 시작할 때 Spec을 새로 조사한다(`crit:design.spec-baseline`) |
| 병렬·선형화 (F8) | ○ 0/1 | 0.8.0 | ● | ○ | ○ | ○ | ○ | ○ | ○ | ●(scheduler) | ○ | ○ | ○ | ● | ○ | ◐(외부) | ● | ○ | ● | `crit:det.parallel-replay` | 같은 명령 모델을 병렬로 돌린다. 결정적 스케줄러 없이는 내지 않는다(`ADR draft-parallel-determinism`, src/engine/docs/research/stateful-parallel-pbt.md) |
| 통계 (F9) | ○ 0/1 | 0.5.0 | ●(classify, χ²) | ◐(classify) | ○ | ●(event) | ◐(로그) | ◐(cover TODO) | ●(cover 등) | ◐(statistics) | ○ | ◐(tag) | ● | ● | ○ | ◐ | ● | ○ | ◐ | `crit:gen.statistics` | 커버리지 단언이 쓰는 label을 모은다 |
| 커버리지 단언 (F9') | ○ 0/2 | 0.5.0 | ○ | ○ | ○ | ○ | ○ | ◐ | ◐(health 경고) | ○ | ○ | ○ | ●(Wilson) | ●(Wilson) | ○ | ○ | ○ | ○ | ○ | `crit:gate.vacuity-recall`, `crit:gate.vacuity-false-positive` | 공허한 property를 잡는 수단 |
| 유도 생성 (F10) | ○ | 1.0.0 이후 | ○ | ○ | ○ | ●(target, fuzz) | ◐(MakeFuzz) | ●(mutation, libFuzzer) | ●(target, coverage, 위치추정) | ◐(bias) | ○ | ○ | ○ | ○ | ○ | ○ | ●(targeted SA) | ○ | ○ |  | 판정의 신뢰보다 탐색력을 높인다. coverage-guided는 실행 중 계측이 필요하다. choice-sequence 위에 나중에 얹어도 생성기 API는 그대로다(`ADR 0014`) |
| 러너 (F11) | ○ 0/1 | 0.1.0 | ◐(무관, 예외) | ●(xUnit2/3, NUnit) | ●(xUnit3, NUnit, MSTest) | ●(pytest) | ●(go test) | ●(#[test]) | ●(#[test]) | ●(vitest/jest) | ● | ●(gtest 등) | ● | ● | ◐ | ● | ● | ● | ● | `crit:runner.frameworks` | 프레임워크 무관, 실패는 예외(`ADR 0025`). 동등성 규칙상 FsCheck, Hedgehog 수준(프레임워크 고유 특성, 재현 특성)이 필요한지 0.9.0 전에 판단한다 |
| env 설정 (F12) | ○ 0/1 | 0.1.0 | ●(CsCheck_*) | ○ | ○ | ●(profile, CI 자동) | ●(RAPID_*) | ●(17종) | ●(EPHYRA_*, json) | ◐(global) | ●(PROPTEST_*) | ●(RC_PARAMS) | ◐ | ●(HEDGEHOG_*) | ○ | ◐ | ◐ | ◐ | ●(CLI) | `crit:det.no-ambient` | 무작위 탐색은 명시적 스위치로만 켠다 |
| JSON 리포트 (F13) | ○ 0/3 | 0.1.0 | ◐(Tyche JSONL) | ○ | ○ | ◐(observability) | ○ | ○ | ●(report JSON) | ○(객체) | ○ | ○ | ◐(Result) | ○ | ◐(ADT) | ○ | ◐(term) | ●(data map) | ○ | `crit:contract.schema`, `crit:contract.tokens`, `crit:det.same-seed` | 실행이 끝나면 얇은 CLI(report, verify, 종료 코드 0/1/2)가 property마다 남긴 결과 파일을 하나의 리포트로 모은다. 테스트 프레임워크는 통과와 실패만 안다 |
| explain (F13') | ○ 0/1 | 0.3.0 | ○ | ○ | ○ | ●(무관 인자, 실패 전용 라인) | ◐(draw 로그) | ◐(label 로그) | ◐(signature) | ◐(hint) | ○ | ○ | ◐(labelledExamples) | ●(소스 인라인, diff) | ○ | ○ | ○ | ○ | ○ | `crit:contract.tokens` | 처방형 실패 안내의 일부 |
| 헬스 체크 (F14) | ○ 0/1 | 0.5.0 | ◐(Where 100) | ◐(무한 재시도 위험) | ◐(무한 재시도 위험) | ●(다수) | ◐ | ●(+결정성) | ●(행동 지침형) | ◐(hint) | ◐(설정 안내) | ◐ | ◐ | ◐ | ○ | ◐ | ◐ | ◐ | ◐ | `crit:gate.health` |  |
| async (F15) | ○ 0/1 | 0.2.0 | ● | ◐(동기 대기) | ◐(블로킹 혼재) | ○ | ○ | ○ | ○ | ● | ○ | ○ | ◐ | ◐ | ○ | ○ | – | – | ◐ | `crit:runner.async` | Task, ValueTask property. 진입점 API와 함께 정한다 |
| 부가 오라클 (F16) | ○ | 1.0.0 이후 | ●(metamorphic, Faster, Hash, Equality) | ◐ | ◐(tripping 없음) | ●(Ghostwriter 등) | ◐ | ◐ | ●(메타검증, 위치추정) | ◐ | ◐ | ○ | ◐ | ◐(tripping) | ●(exists) | ◐(make_neg) | ●(check_spec) | ○ | ◐(exists) |  | 판정의 신뢰보다 탐색 범위를 넓힌다 |
| 에이전트 지원 (F17) | ○ 0/2 | 0.3.0 | ●(AGENTS.md, llms.txt, 플러그인) | ○ | ◐(Copilot chatmode) | ◐(.claude 명령) | ○ | ○(TODO) | ●(STARTUP, CLI 0/1/2) | ◐(skill 문서) | ○ | ○ | ○ | ○ | ○ | ○ | ○ | ○ | ○ | `crit:contract.tokens`, `crit:agent.name-hint` | 짧은 에이전트 문서와 skill, 리포트만 보고 고치는 흐름. CLI의 얇은 첫 형태(report, verify, 종료 코드 0 통과, 1 실패, 2 남은 작업)는 json-report와 함께 0.1.0에 둔다 |
| 메타 검증 (F18) | ○ 0/1 | 0.5.0 | ○ | ○ | ○ | ◐ | ○ | ●(결정성 재생) | ●(check_generator/shrinker) | ○ | ○ | ○ | ○ | ○ | ○ | ◐(shrink invariant) | ○ | ○ | ○ | `crit:gen.meta-checks` | 에이전트가 쓴 생성기의 결정성과 축소 계약을 검사한다 |
| 플랫폼(.NET) (F19) | ○ 0/2 | 0.1.0 | ●(net10/11, AOT) | ◐(ns2.0~net8) | ◐(net8) | – | – | – | – | – | – | – | – | – | – | – | – | – | – | `crit:pkg.aot`, `crit:pkg.aot-analyzers` | net11.0, C# 15, AOT |
| 공허한 property 거부 (신규) | ○ 0/4 | 0.1.0 | ◐(Spec: NeverTriggered, 단언해야 막음) | ○ | ○ | ○ | ○ | ◐ | ◐(health 경고) | ○ | ○ | ○ | ◐(checkCoverage) | ◐(cover) | ○ | ○ | ○ | ○ | ○ | `crit:gate.vacuity-recall`, `crit:gate.vacuity-false-positive`, `crit:gate.mutation`, `crit:flow.thin-verdict` | 약속 2. 조사한 17개 패키지에 충실한 구현이 없다(`src/engine/docs/research/pbt-feature-catalog.md` 5절과 정정 줄). CsCheck는 상태 모델 명세(Spec)에서만 조건이 한 번도 일어나지 않은 요구사항을 보고하고, 막으려면 테스트가 따로 단언해야 한다. 0.1.0에는 검사가 한 번도 돌지 않았거나 입력이 모두 버려진 property를 거부하는 것만 있다 |
| 요구사항 추적 (신규) | ○ 0/4 | 0.1.0 | ◐(Spec: 요구사항 ID와 인용문, 상태 모델만) | ○ | ○ | ○ | ○ | ○ | ○ | ○ | ○ | ○ | ○ | ○ | ○ | ○ | ○ | ○ | ○ | `crit:trace.analyzer`, `crit:trace.report`, `crit:dogfood.requirements`, `crit:flow.thin-verdict` | 조사한 17개 패키지에 충실한 구현이 없다(`src/engine/docs/research/pbt-feature-catalog.md` 5절과 정정 줄). CsCheck는 상태 모델 명세(Spec)의 요구사항에 ID와 문서 인용문을 붙여 위반 메시지와 리포트에 보인다. 요구사항 파일, 잠금, 일반 property와의 연결, 추적 리포트는 없다. 0.1.0에는 요구사항 ID와 property의 연결만 있고, *.req.md(EARS), hash lock, [Covers]/[Derived], analyzer, 추적 리포트는 0.4.0 기준이 요구한다 |
| red 증명 (신규) | ○ 0/2 | 0.1.0 | ◐(Spec: Faults) | ○ | ○ | ○ | ○ | ○ | ○ | ○ | ○ | ○ | ○ | ○ | ○ | ◐(make_neg) | ◐(fails) | ○ | ○ | `crit:red.proof`, `crit:flow.thin-verdict` | 약속 3. 판정마다 엔진이 만든 틀린 코드(stub, 고친 조항이면 이전 판)를 단언으로 거부해야 green을 증거로 인정한다. 조사한 17개 패키지에 충실한 구현이 없다(`src/engine/docs/research/pbt-feature-catalog.md` 5절과 정정 줄). QCheck make_neg, PropEr fails, CsCheck Spec의 Faults(심은 결함마다 잡은 요구사항을 보고하고 못 잡으면 실패)는 실패를 확인하는 데까지만 한다. 틀린 코드의 거부를 증거의 조건으로 삼는 곳은 없다 |
| 승인 잠금과 약화 탐지 (신규) | ○ 0/3 | 0.1.0 | ○ | ○ | ○ | ○ | ○ | ○ | ○ | ○ | ○ | ○ | ○ | ○ | ○ | ○ | ○ | ○ | ○ | `crit:guard.weakening`, `crit:agent.false-green`, `crit:flow.two-stage` | 승인 판과 지금 판을 같은 변이 묶음에 돌려 약하게 바꾸면 잡고(골격부터), 승인된 property를 잠그고 요구사항 승인과 property 승인을 두 단계로 나눈다(승인 묶음). 조사한 17개 패키지에 구현이 없다(`src/engine/docs/research/pbt-feature-catalog.md` 5절과 정정 줄). CsCheck Spec의 Faults는 선언한 결함이 더는 잡히지 않으면 실패하지만, 잠금과 승인이 없어 구현하는 쪽이 결함 선언까지 고칠 수 있다 |

기호: ● 충실, ◐ 일부만 또는 제약 있음, ○ 없음, – 해당 없음. Proofmark 칸은 연결된 출시 기준 가운데 `results/`가 통과로 기록한 기준의 수입니다. 다른 패키지 칸은 2026-12-08에 메인테이너가 조사해 판단했습니다([`src/engine/docs/research/pbt-feature-catalog.md`](../src/engine/docs/research/pbt-feature-catalog.md)).

## 측정값

| 측정 | 대상 | Proofmark | 비교 | 출처 | 메모 |
|---|---|---|---|---|---|
| shrinking-challenge 13과제에서 최소 반례에 도달한 과제 수(seed 0~99) | 실험 엔진(제품 아님) | 12/13 | CsCheck 5.0.2 (iter 1e5, 하니스 기본값): 2/13 | `exp:choice-sequence-shrink` · e8e5266 · 2026-12-08 | 민감도: CsCheck는 iter 1e7에서 6/13, 1e3에서 0/13. 3과제의 차이는 탐색 분포에서 온다 |
| 과제별 축소 호출 수 비율(Proofmark ÷ CsCheck)의 중앙값 | 실험 엔진(제품 아님) | 0.30 | CsCheck 5.0.2 (iter 1e5): 1 (기준) | `exp:choice-sequence-shrink` · e8e5266 · 2026-12-08 | iter 1e3에서는 4.14(판정 불가), 1e7에서는 0.03. 둘 다 최소에 도달한 실행만 비교한 보조 지표는 1e5에서 0.21, 1e3에서 9.57(5과제, 믿기 어려움) |
| 같은 seed로 두 번 돌린 결과 파일이 바이트 단위로 같은가 | 실험 엔진(제품 아님) | 같음 | – | `exp:choice-sequence-shrink` · e8e5266 · 2026-12-08 |  |
