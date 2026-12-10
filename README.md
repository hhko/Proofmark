# Proofmark

[![CI](https://github.com/hhko/Proofmark/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/hhko/Proofmark/actions/workflows/ci.yml)

> 요구사항이 증명되기 전에는 끝난 것이 아니다.

.NET 11 / C# 15용 property-based testing. 요구사항에서 출발해 코딩 에이전트와 함께 TDD로 구현할 때, 각 요구사항이 증명되었는지를 결정적으로 판정합니다.

## 미션

코딩 에이전트가 쓴 코드를 사람이 다 읽지 않고도 믿을 수 있게 한다.

Proofmark는 요구사항 하나하나를 결정적인 property 테스트로 묶고, 그 테스트가 구현 전에 실패했고(red) 구현 후에 통과했다는 재현 가능한 증거를 남깁니다. 판정에는 LLM이 끼어들지 않습니다.

## 비전

에이전트가 "다 됐습니다"라고 말할 때, 어떤 요구사항이 어떤 증거로 증명되었는지 한 번의 명령으로 확인되는 .NET 개발.

<!-- generated:goal-measures -->
무엇으로 재나(생성 구역, 원본은 `ssot/roadmap.json`의 `goalMeasures`):

| 목표 | 기준 | 질문 | 마일스톤 | 통과 기준 | 문턱 근거 | 지금 판정 |
|---|---|---|---|---|---|---|
| 미션 | `crit:agent.false-green` | Proofmark가 에이전트의 거짓 green을 줄이는가? | 0.5 | 차이 >= 10%p 그리고 95% CI가 0을 포함하지 않음 | 가설 | 측정 안 함 |
| 비전 | `crit:trace.report` | 추적 리포트가 결정적인가? | 0.3 | 100% 동일 | 근거 있음 | 측정 안 함 |
| 비전 | `crit:dogfood.requirements` | Proofmark가 자기 요구사항을 스스로 추적, 증명하는가? | 0.3 | 추적 100%(0.3), 증명 100%(0.9) | 근거 있음 | 측정 안 함 |
<!-- /generated:goal-measures -->

## 세 가지 약속

1. **같은 입력, 같은 판정.** 같은 seed는 어느 머신에서든 같은 결과를 냅니다. 한 번 찾은 반례는 잊지 않습니다.
2. **증거 없는 통과는 없다.** 항상 참이거나 아무것도 검사하지 않는 property는 통과로 치지 않고 거부합니다.
3. **먼저 실패한 것만 증거가 된다.** 구현 전에 실패하지 않은 property는 요구사항을 증명한 것으로 인정하지 않습니다.

## 하지 않는 것

- LLM 래퍼가 아닙니다. 패키지는 LLM을 호출하지 않습니다.
- 테스트를 자동으로 만들어 주는 도구가 아닙니다. 쓰는 것은 사람이나 에이전트가 하고, Proofmark는 판정합니다.
- 협업 기능이 없어도 독립 PBT로서 제값을 합니다.

## 지금 어디까지 왔나

<!-- generated:features -->
지금 마일스톤: `pre-0.1` 0.1 이전 실험. 생성 구역입니다. 원본은 `ssot/feature-matrix.json`이고 `dotnet tasks.cs -- matrix render`로 만듭니다.

| 기능 | Proofmark 지금 | Proofmark 1.0 목표 | CsCheck 5.0.2 | FsCheck 3.6.0 | Hedgehog (F#) 2.0.4 | Hypothesis 6.170.33 | ephyra 0.0.1 |
|---|---|---|---|---|---|---|---|
| 생성기 (F1) | ○ 0/1 | 0.1 | ●(LINQ) | ●(Arb+Gen) | ●(CE/LINQ) | ●(strategy+draw) | ●(Gen trait) |
| 자동 도출 (F2) | ○ 기준 없음 | 0.6 | ○ | ●(리플렉션) | ●(TypeShape) | ●(from_type) | ●(derive) |
| 축소 (F3) | ○ 0/3 | 0.1 | ●(무작위 재표본, 비결정) | ◐(수동, Gen은 무축소) | ●(rose) | ●(IR) | ◐(값 수준, map시 상실) |
| 재현 토큰 (F4) | ○ 0/2 | 0.1 | ●(seed) | ●(seed,gamma) | ●(+path) | ◐(blob, 버전 종속) | ●(seed:iter) |
| 실패 영속화 (F5) | ○ 0/1 | 0.1 | ◐(Hash 캐시) | ○ | ◐([Recheck] 수동) | ●(DB) | ●(JSONL) |
| 명시 예제 (F6) | ○ 기준 없음 | 0.3 | ○ | ○ | ◐(MSTest만) | ● | ◐(pool) |
| 상태/모델 (F7) | ○ 0/1 | 0.6 | ●(+Spec) | ◐(Experimental) | ○ | ● | ◐(+causality) |
| 병렬·선형화 (F8) | ○ | 1.0 이후 | ● | ○ | ○ | ○ | ○ |
| 통계 (F9) | ○ 기준 없음 | 0.4 | ●(classify, χ²) | ◐(classify) | ○ | ●(event) | ●(cover 등) |
| 커버리지 단언 (F9') | ○ 0/2 | 0.4 | ○ | ○ | ○ | ○ | ◐(health 경고) |
| 유도 생성 (F10) | ○ | 1.0 이후 | ○ | ○ | ○ | ●(target, fuzz) | ●(target, coverage, 위치추정) |
| 러너 (F11) | ○ 0/1 | 0.1 | ◐(무관, 예외) | ●(xUnit2/3, NUnit) | ●(xUnit3, NUnit, MSTest) | ●(pytest) | ●(#[test]) |
| env 설정 (F12) | ○ 0/1 | 0.1 | ●(CsCheck_*) | ○ | ○ | ●(profile, CI 자동) | ●(EPHYRA_*, json) |
| JSON 리포트 (F13) | ○ 0/2 | 0.2 | ◐(Tyche JSONL) | ○ | ○ | ◐(observability, 실험적) | ●(report JSON) |
| explain (F13') | ○ 0/1 | 0.2 | ○ | ○ | ○ | ●(무관 인자, 실패 전용 라인) | ◐(signature) |
| 헬스 체크 (F14) | ○ 0/1 | 0.4 | ◐(Where 100) | ◐(무한 재시도 위험) | ◐(무한 재시도 위험) | ●(다수) | ●(행동 지침형) |
| async (F15) | ○ 기준 없음 | 0.1 | ● | ◐(동기 대기) | ◐(블로킹 혼재) | ○ | ○ |
| 부가 오라클 (F16) | ○ | 1.0 이후 | ●(metamorphic, Faster, Hash, Equality) | ◐ | ◐(tripping 없음) | ●(Ghostwriter 등) | ●(메타검증, 위치추정) |
| 에이전트 지원 (F17) | ○ 0/2 | 0.2 | ●(AGENTS.md, llms.txt, 플러그인) | ○ | ◐(Copilot chatmode) | ◐(.claude 명령) | ●(STARTUP, CLI 0/1/2) |
| 메타 검증 (F18) | ○ 기준 없음 | 0.4 | ○ | ○ | ○ | ◐ | ●(check_generator/shrinker) |
| 플랫폼(.NET) (F19) | ○ 0/1 | 0.9 | ●(net10/11, AOT) | ◐(ns2.0~net8) | ◐(net8) | – | – |
| 공허한 property 거부 (신규) | ○ 0/3 | 0.4 | ○ | ○ | ○ | ○ | ◐(health 경고) |
| 요구사항 추적 (신규) | ○ 0/3 | 0.3 | ○ | ○ | ○ | ○ | ○ |
| red 증명과 약화 탐지 (신규) | ○ 0/3 | 0.5 | ○ | ○ | ○ | ○ | ○ |

기호: ● 충실 · ◐ 부분이나 제약 · ○ 없음 · – 해당 없음. Proofmark 칸은 연결된 출시 기준 가운데 `results/`에 통과로 기록된 수이고(손으로 쓰지 않음), 다른 패키지 칸은 2026-12-08의 정성 판단입니다(`src/engine/docs/research/pbt-feature-catalog.md`).

측정값:

| 측정 | 대상 | Proofmark | 비교 | 출처 |
|---|---|---|---|---|
| shrinking-challenge 13과제에서 최소 반례에 도달한 과제 수(seed 0~99) | 실험 엔진(제품 아님) | 12/13 | CsCheck 5.0.2 (iter 1e5, 하니스 기본값): 2/13 | `exp:choice-sequence-shrink` · e8e5266 · 2026-12-08 |
| 둘 다 최소에 도달한 실행의 축소 호출 수 비율 중앙값(Proofmark ÷ CsCheck) | 실험 엔진(제품 아님) | 0.30 | CsCheck 5.0.2 (iter 1e5): 1 (기준) | `exp:choice-sequence-shrink` · e8e5266 · 2026-12-08 |
| 같은 seed로 두 번 돌린 결과 파일이 바이트 단위로 같은가 | 실험 엔진(제품 아님) | 같음 | – | `exp:choice-sequence-shrink` · e8e5266 · 2026-12-08 |

패키지 17개 전체, 비교 버전과 고정 커밋, 기준 연결: `docs/feature-matrix.md`.
<!-- /generated:features -->

## 저장소 둘러보기

- 폴더마다 무엇이 있고 어떻게 다루는지: `docs/repo-layout.md`(생성 문서, 원본은 `ssot/layout.json`)
- 원본 파일의 지도: `ssot/README.md`
- 에이전트와 기여자의 규칙: `AGENTS.md`. 시작은 `dotnet tasks.cs -- hooks install`, 점검은 `dotnet tasks.cs -- doctor`

## 라이선스

MIT. `LICENSE`를 보세요.
