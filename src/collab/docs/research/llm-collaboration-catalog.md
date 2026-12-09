# 요구사항 → LLM → Property → TDD: 협업 레이어 조사와 우리만의 강점 후보

> 스냅숏(2026-12-08, 커밋 4c55079 기준). 조사 당시의 기록이며 규칙의 원천이 아닙니다. 낡아도 고치지 않고, 다시 조사하면 이 줄을 새로 씁니다. 현재 규칙은 `AGENTS.md`와 `ssot/`에 있습니다.

- 작성일: 2026-12-08
- 짝 문서: `src/engine/docs/research/pbt-feature-catalog.md`(PBT 엔진 기능). 이 문서는 그 위의 **협업 레이어**를 다룬다.
- 근거 표기: [사실] 출처 확인, [추론] 우리의 해석, [미확인] 확인 못 함. 로컬 근거는 `reference/` 기준 `경로:줄`.

---

## 1. 조사 범위

| 축 | 대상 |
|---|---|
| A. 스펙 주도 개발(SDD) 도구 | Kiro, GitHub Spec Kit, OpenSpec, Tessl, BMAD-METHOD(TEA), Reqnroll, LightBDD, TDD Guard/Probity |
| B. PBT 도구의 에이전트 레이어(로컬 코드) | CsCheck 플러그인, ephyra STARTUP/CLI, Hypothesis `.claude` 명령, fast-check skill, fsharp-hedgehog chatmode, mattpocock TDD skill |
| C. 연구·업계 근거 | Vikram 외(LLM이 쓴 PBT 품질), Agentic PBT(Anthropic), PGS, PBT-Bench, TDD+LLM 연구, Datadog ephyra, Claude Code 검증 블로그 |

---

## 2. 스펙 주도 도구 비교

| 도구 | 요구사항 표현 | 테스트 도출 | 추적성 | TDD red 인지 | PBT | 결정성/재현 | 에이전트 피드백 | .NET | 성숙도 |
|---|---|---|---|---|---|---|---|---|---|
| **Kiro** (AWS) | EARS, requirements/design/tasks.md, bugfix.md | LLM이 인수 기준 → "for any" property → PBT(생성기 포함) | IDE UI에서 property↔요구사항↔태스크 | **Bugfix만**: 수정 전 코드에서 red 확인 + 보존 테스트 | **있음**(Hypothesis, fast-check, 100회) | seed 정책 문서 없음 | 반례 제시, 코드/스펙/테스트 중 수정 선택. **IDE 전용** | 없음 | GA, 상용 |
| Spec Kit | US(P1..), Given/When/Then, FR-001, SC-001 | LLM, 테스트 optional | 태스크↔US, FR↔테스트 없음 | **규칙만**(Article III) | 없음 | 없음 | 프롬프트 수준 | 언어 중립 | 1.0, MIT |
| OpenSpec | Requirement(SHALL)+Scenario, 델타 | 없음 | 스펙↔변경 | 없음 | 없음 | 없음 | `validate --json`, exit 0/1(구조만) | 중립 | 2.x, MIT |
| Tessl | `.spec.md`, `[@test]` 파일 링크 | LLM | 파일 단위(ID 없음) | 없음 | 없음 | 없음 | [미확인] | [미확인] | beta |
| BMAD TEA | PRD/스토리 | LLM, ATDD red 모드 | **traceability matrix + 게이트**(P0 100%, P1 90%) | red 모드 | 없음 | 없음 | 마크다운 산출물 | JS 중심 | v7, MIT |
| Reqnroll / LightBDD | Gherkin 태그 / `[Label]` | 사람 | 태그·라벨, living doc | 없음 | 없음 | – | 러너 결과 | **네이티브** | 안정 |
| TDD Guard → Probity | – | – | – | **hook으로 red 강제** | 없음 | – | hook 차단 | 없음 | 초기 |

출처: kiro.dev/docs/specs/correctness, kiro.dev/blog/property-based-testing, kiro.dev/blog/bug-fix-paradox, github.com/github/spec-kit, github.com/Fission-AI/OpenSpec, tessl.io, bmad-code-org TEA 문서, github.com/reqnroll/Reqnroll, github.com/LightBDD/LightBDD, github.com/nizos/tdd-guard.

**요점**
- "요구사항 → property(PBT)"를 제품 기능으로 가진 것은 **Kiro 하나**다. 단 IDE 전용, Python/TS, 생성기와 property를 LLM이 자유 작성, seed·회귀 정책 미문서화, 기능 개발에는 red 강제 없음.
- red를 **실행으로 증명**하는 것은 Kiro bugfix, BMAD TEA red 모드, TDD Guard뿐이며 **property 단위 red 검증은 없다**.
- .NET 네이티브(Reqnroll, LightBDD)는 LLM·PBT 모두 없다.

---

## 3. PBT 도구의 에이전트 레이어 (로컬 코드)

| | CsCheck | ephyra | Hypothesis | fast-check | Hedgehog | TDD skill |
|---|---|---|---|---|---|---|
| 워크플로 | 스킬 3개 루프(갭 측정→버그 탐색→작성→hollow 재검사) | 8단계, "정답의 출처 먼저", 깨끗하면 계속 | Todo 4단계 | 규칙집 | 발견→겹침 제거→**제안(구현 전)**→구현 | seam 합의→vertical slice |
| 오라클 카탈로그 | model > metamorphic > round-trip > invariant > no-exception, "오라클은 코드 밖에서" | 5종 노력순 | 9종 + 제외 기준 | 5종 | 7종 + 겹침 제거 | – |
| 트리아지·약화 금지 | 약화 금지, 대다수 실패면 property 의심, skip+버그명 | **4분류(real/test/intended/env), 1% 임계, 테스트 편집 금지, "no reproducer, no fix"** | 확신할 때만 버그 | NEVER 제약 | 과제약 경고 | tautology 금지 |
| 기계 계약 | mutants results.json(단, survivor 있어도 exit 0) | **exit 0/1/2, Report JSON, regressions JSONL, "needs a generator"** | `@example` | – | – | – |
| 환각 방지 | 제거된 v4 API 목록 | **"Things that do not exist"** | – | `g()` 함정 | "does NOT exist" | – |
| 커버리지/변이 | **uncovered/candidates/mutants.cs**, Spec.Faults | in-proc coverage, localize | – | – | – | – |
| 요구사항 | **Spec: id + 원문 문장, `CaughtBy`**(stateful 한정) | 인용 가능한 문장 요구 | 범위 인자 | – | "실행 가능한 명세" | – |
| TDD | 없음 | 버그 수정에만 | 없음 | 없음 | 없음 | red before green(확인 절차 없음) |

근거: `permissive/CsCheck/plugins/cscheck/**`, `permissive/ephyra/STARTUP.md:29-151`, `permissive/ephyra/API.md:362-370`, `permissive/ephyra/crates/ephyra-cli/src/check.rs:53-72`, `copyleft/hypothesis/.claude/commands/hypothesis.md`(MPL, 아이디어만), `permissive/fast-check/skills/javascript-testing-expert/SKILL.md`, `permissive/fsharp-hedgehog/docs/assets/Hedgehog-Xunit-CSharp-Tester.chatmode.md`.

---

## 4. 연구·업계 근거 (설계에 직접 영향)

| 발견 | 근거 | 설계 시사점 |
|---|---|---|
| LLM이 쓴 PBT 중 유효 39%, **유효+건전 26%**. 최고 조합도 property coverage ~20% | Vikram 외, arXiv:2307.04346 | 품질(유효성·건전성·커버리지)을 **도구가 측정**해야 한다 |
| **두 단계**(property 목록 추출 → 테스트 작성)가 모든 모델에서 우세 | 같은 논문 | 워크플로를 2단계로 강제 |
| 생성 테스트의 **8–17%가 버그를 정답으로 고정**, 그중 83–91%가 이후에도 생존 | Charoosaei 외, arXiv:2610.11835 | property는 **구현이 아닌 요구사항**에서 도출, 구현 전에 확정 |
| "TDD 해라" 절차 지시만으로는 효과 없음/해로움(회귀 6.08%→9.94%), 맥락 제공 시 1.82% | TDAD arXiv:2603.17973, Chen 외 arXiv:2602.07900 | 절차 문서가 아니라 **도구가 강제·측정**. 에이전트 문서는 짧게 |
| **좋은 테스트/property가 주어지면** 큰 효과: PGS pass@1 +23–37%, TDFlow 94%, TiCoder +46%p(사람 승인) | arXiv:2506.18315, 2510.23761, 2404.10100 | 가치는 **property 품질 보증**과 **사람 승인 게이트**에 있다 |
| 에이전트가 try/except로 테스트를 통과시킴 | Anthropic Agentic PBT | 예외 삼킴·assertion 미도달 탐지 |
| 핵심 난제는 트리거 영역에 집중하는 정밀 생성기 | PBT-Bench arXiv:2605.15229 | 생성기 분포 리포트, 커버리지 피드백 |
| 속성 변이체(property mutant)로 property 강도 측정 | Vikram, Meta ACH(arXiv:2501.12862) | `validate`: property가 변이체를 죽이는지 |
| flaky는 에이전트에게 "재실행" 습관을 가르침, 자기 검사 수정 금지 | Claude Code 검증 블로그 | 결정성 기본값, 판정자(property) 보호 |
| 생성기 최적화는 에이전트, property 정의는 사람 | Datadog ephyra 블로그 | 역할 분담을 도구 계약으로 |
| **vacuity 표준 지표 없음**, seed 재현이 에이전트 성공률에 미치는 효과 측정 연구 없음, **.NET LLM+PBT 연구 없음** | 조사 결과 | 우리가 **첫 정의·첫 측정** 가능 |

---

## 5. 공백 지도 (아무도 안 하는 것)

| # | 공백 | 가장 가까운 기존 사례 | 왜 부족한가 |
|---|---|---|---|
| G1 | **.NET**에서 요구사항 → property(PBT) | Kiro(Python/TS, IDE 전용) | 언어·도구 종속 |
| G2 | **property 단위 red 증명**(구현 전 stub/변이 구현에서 실제 실패 확인 + 증거 기록) | Kiro bugfix, BMAD red 모드, TDD Guard | 버그 수정 한정 / 인수 테스트 단위 / PBT 없음 |
| G3 | **결정성 기본값 + 회귀 기억**을 요구사항 흐름에 결합 | ephyra(Rust, 버그 사냥용) | 요구사항·TDD와 무관 |
| G4 | **property 품질 게이트**(유효성·건전성·vacuity·property 변이 점수)를 한 단계로 | CsCheck mutants(구현 후), Hedgehog 겹침 제거, Vikram 지표(연구) | 흩어져 있음, vacuity 지표 부재 |
| G5 | 요구사항 ID ↔ property ↔ 테스트 ↔ **실행 결과**를 코드로 추적 + "property 없는 요구사항" 기계 출력 | Kiro IDE UI, BMAD matrix(문서), CsCheck Spec(stateful) | UI/문서 수준, 실행 결과와 미결합 |
| G6 | 요구사항 ID·property·반례·seed·TDD 단계를 담은 **에이전트용 JSON 계약 + 종료 코드** | ephyra(PBT만), OpenSpec(스펙 구조만) | 요구사항·TDD 차원 없음 |
| G7 | **판정자 보호**: 승인된 property는 구현 변경으로 약화 불가 | Claude Code 팀 규칙, ephyra "테스트 편집 금지"(문서) | 규칙일 뿐, 도구 강제 없음 |
| G8 | 모호·모순 요구사항 → 질문 게이트, 가정 기록 | Kiro "Analyze Requirements", ephyra "사용자에게 보여라" | PBT와 미결합 |
| G9 | 구현 전(시그니처만 있을 때) property 작성 지침 | 없음 | 모든 PBT 도구가 기존 코드 전제 |

---

## 6. 우리만의 강점 후보

**포지셔닝 한 줄(초안)**: *Kiro가 IDE 안에서 Python/TS로 하는 "요구사항 → property"를, .NET에서 **엔진 수준의 결정성과 property 품질 보증**을 갖춘 **도구 중립 계약**으로 제공하고, TDD의 각 단계를 **실행 증거**로 닫는다.*

| ID | 강점 후보 | 메우는 공백 | 근거 | 엔진 필요? |
|---|---|---|---|---|
| S1 | **결정성 기본값**: 기본 고정 seed, 결정적 축소, 버전·생성기 변경에 강한 재현 키, 자동 회귀 기억 | G3 | flaky→재실행 습관(Claude 팀), 기존 .NET 엔진 비결정(CsCheck) | **예** |
| S2 | **Property 품질 게이트**: 유효성, 건전성, vacuity(분기·분포·assertion 도달), property 변이 점수, 예외 삼킴 탐지를 한 명령으로 | G4 | 유효+건전 26%, vacuity 표준 지표 없음 → **우리가 정의** | 일부(분포·도달은 엔진) |
| S3 | **Property 단위 red 증명**: 구현 전 stub·변이 구현에 대해 각 property가 실패함을 실행으로 확인하고 증거를 기록 | G2, G9 | fault-enforcing 8–17%, TDD 절차 지시 무효 | 아니오(레이어) |
| S4 | **실행 가능한 추적성**: `REQ-xxx` ↔ property ↔ 테스트 ↔ 결과, "property 없는 요구사항" 목록, 요구사항 커버리지 | G5, G1 | Kiro는 UI 링크뿐 | 아니오 |
| S5 | **에이전트 계약**: JSON 리포트(요구사항·property·반례·seed·단계), 종료 코드(통과/실패/남은 작업), 처방형 health, 짧은 agent 문서 | G6 | ephyra 계약의 요구사항·TDD 확장, 큰 스킬 파일은 비용만↑ | 일부 |
| S6 | **판정자 보호**: 승인된 property·요구사항 매핑을 잠그고, 약화(생성기 축소, 조건 추가, assertion 제거)를 탐지 | G7 | "Changes can't modify their own checks" | 아니오 |
| S7 | **두 단계 + 사람 승인 워크플로**: property 목록(요구사항 인용 포함) 승인 → 테스트 작성 → red 증명 → 구현 | G8 | two-stage 우세, TiCoder 승인 +46%p | 아니오 |
| S8 | **.NET 11 / C# 15 네이티브, 도구 중립**(CLI + MCP/스킬), 독립 PBT로도 사용 가능 | G1 | Kiro IDE 종속, .NET 공백 | 예 |

**측정 가능한 주장으로 바꾸기**(벤치마크 B4, B5와 연결)
- S1: 같은 seed·같은 코드 N회 실행 시 결과·반례 일치율 100% (CsCheck 기준선 대비)
- S2/S3: LLM이 쓴 property 중 품질 게이트를 통과한 것의 유효+건전 비율 (26% 기준선 대비)
- S4/S5/S7: 요구사항 세트 → 에이전트 구현 성공률, 반복 수, 토큰, 거짓 green 비율 (CsCheck 어댑터 기준선 대비)

---

## 7. 이름 관련 메모

- "Probity"는 TDD Guard 후속 프로젝트(nizos/probity)가 사용 중 → 후보에서 제외.
- NuGet ID 미사용 확인(2026-12-08): Holds, Keel, Specwright, Lodestar, Verity, Provable, Axiomatic, Proofline, Warrant, Steadfast, Tenetic, Heed. (GitHub·상표 확인은 최종 후보에 대해 추가 필요)
