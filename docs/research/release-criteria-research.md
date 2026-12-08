# 1.0 기준치와 사용성 검증 조사 (2026-12-08)

> 스냅숏(2026-12-08, 커밋 1196fa1 기준). 조사 당시의 기록이며 규칙의 원천이 아닙니다. 낡아도 고치지 않고, 다시 조사하면 이 줄을 새로 씁니다. 현재 규칙은 `AGENTS.md`와 `ssot/`에 있습니다.

`ssot/roadmap.md`의 `?` 수치와 사용성 검증 절차의 근거입니다. 문턱값을 정해 둔 1차 출처는 없어서, 권고치는 출처의 수치에서 끌어낸 판단입니다. [미검증]은 출처에서 확인하지 못한 내용입니다. `reference/`는 읽기만 했습니다.

## 축소
- 벤치마크 원본은 jlink/shrinking-challenge입니다(11개 과제). README는 보고서가 있는지만 표시하고, 최소 반례에 도달했는지는 집계하지 않습니다. https://github.com/jlink/shrinking-challenge
- CsCheck coupling 과제: 기본 100회 실행에서는 5번 중 2번만 `[1,0]`에 도달하고, 1분 실행에서는 항상 도달합니다. bound5는 100회 실행에서 축소가 2~9회에서 멈춥니다(jlink 보고서).
- `reference/permissive/CsCheck/Tests/ShrinkingChallengeTests.cs`(Apache-2.0): 11개 과제가 모두 있지만 `Explicit`이고 최소성을 단언하지 않습니다.
- MacIver & Donaldson, ECOOP 2020 §4.3, 1000회 평균 크기(Hypothesis / QuickCheck / SmartCheck):
  - bound5: 2.08 / 11.30 / 6.02
  - binheap: 9.02 / 9.00 / 9.42
  - calculator: 5.00 / 5.11 / 5.00
  - parser: 3.31 / 3.99 / 4.08
  - reverse: 모두 2.00
  - 비용은 QuickCheck의 2~3배입니다.
  - https://drops.dagstuhl.de/entities/document/10.4230/LIPIcs.ECOOP.2020.13

## 결정성
- `System.Random`은 메이저 버전 간 같은 수열을 보장하지 않습니다(Microsoft 문서). 따라서 자체 PRNG가 필수입니다. https://learn.microsoft.com/en-us/dotnet/fundamentals/runtime-libraries/system-random
- 다른 라이브러리의 PRNG:
  - CsCheck: PCG
  - Hedgehog, FsCheck: SplitMix
  - proptest: ChaCha 기본. regression 파일을 위해 알고리즘을 고를 수 있습니다.
- .NET 9에서 x86/x64의 float→int 변환이 포화 방식으로 바뀌었습니다. https://learn.microsoft.com/en-us/dotnet/core/compatibility/jit/9.0/fp-to-integer
- x64와 arm64의 초월함수 결과 차이를 다룬 .NET 문서는 찾지 못했습니다. [미검증]

## 반례 재생
- Hypothesis: 테스트나 버전이 바뀌면 DB 항목이 조용히 버려질 수 있습니다. 정확성에는 `@example`을 쓰라고 권합니다. https://hypothesis.readthedocs.io/en/latest/reference/api.html
- proptest: 전략이 바뀌면 같은 값이 재현되지 않을 수 있습니다(failure-persistence 문서).
- 재생 생존율을 측정한 자료는 찾지 못했습니다. [미검증]

## LLM이 쓴 property와 에이전트 루프
- Vikram 외: 전체 valid 39.26%, valid+sound 26.17%. 최고 조건(GPT-4 2단계)에서 valid 54.57%, sound 41.74%, property coverage 20.5%. https://arxiv.org/abs/2307.04346
- Agentic PBT: 버그 보고 중 유효 56%, 보고 가치 32%. https://arxiv.org/abs/2510.09907
- TDFlow: 사람이 쓴 테스트가 있을 때 SWE-Bench Lite 88.8%, 스스로 테스트를 만들 때 69.8%. 800회 중 테스트 해킹 7건. https://arxiv.org/abs/2510.23761
- TDAD: 회귀율 6.08% → 1.82%. TDD 프롬프트만 줄 때는 9.94%로 악화. https://arxiv.org/abs/2603.17973
- TiCoder: 5회 상호작용으로 pass@1 +45.97%p. https://arxiv.org/abs/2404.10100
- LLM 비결정성: 온도 0에서도 남습니다. τ-bench는 pass^k를 씁니다. https://arxiv.org/abs/2308.02828 , https://arxiv.org/abs/2406.12045
- 이런 연구의 과제 규모는 보통 40~100개입니다.

## 공허성
- 근거 자료:
  - tsDetect 테스트 스멜(Empty, Redundant Assertion, Unknown Test 등): https://testsmells.org/pages/testsmells.html
  - pseudo-tested methods: https://arxiv.org/abs/1807.05030
  - Hypothesis health check(filter_too_much 등)
- 공개된 오탐률은 찾지 못했습니다. [미검증]

## 실패 보고 크기
- FeedbackEval: 혼합 피드백 63.6%, 테스트 피드백 57.9%, 최소 피드백 53.1%. 이득은 2~3회 반복 뒤 줄어듭니다. https://arxiv.org/abs/2504.06939
- 첫 실패 트레이스 하나만 주는 편이 전체를 주는 것보다 낫고 토큰도 적습니다. https://arxiv.org/abs/2611.09212

## 사용성
- API 사용성 평가 방법:
  - Myers & Stylos, CACM 2016: 휴리스틱 평가, Cognitive Walkthrough, think-aloud. https://www.cs.cmu.edu/~NatProg/papers/p62-myers-CACM-API_Usability.pdf
  - Clarke의 Cognitive Dimensions와 페르소나 프로파일. https://learn.microsoft.com/en-us/archive/blogs/stevencl/api-usability-and-the-cognitive-dimensions-framework
- 문서를 먼저 쓰고 예제가 실제로 돌게 하는 방법:
  - README Driven Development. https://tom.preston-werner.com/2010/08/23/readme-driven-development.html
  - Diátaxis 튜토리얼: 매 단계 결과가 보이고, 항상 동작해야 합니다. https://diataxis.fr/tutorials/
  - 문서 예제 검증: Rust doctest가 있고, .NET에서는 MarkdownSnippets로 컴파일된 테스트 코드를 문서에 끼워 넣습니다. https://github.com/SimonCropp/MarkdownSnippets
- TTFHW(첫 성공까지 걸리는 시간) 목표치는 출처마다 15~30분입니다. https://dzone.com/articles/what-is-ttfhw
- PBT 사용성 연구:
  - Goldstein 외 ICSE 2024: 생성기 작성이 부담이고, 버그를 못 찾은 property는 다시 검토되지 않습니다. property도 빨라야 하고, 축소 과정이 보이길 원합니다. https://cis.upenn.edu/~bcpierce/papers/icse24-pbt-in-practice.pdf
  - Tyche UIST 2024: 시각화가 효과 판단을 개선합니다. https://par.nsf.gov/servlets/purl/10585033
  - de Oliveira 외 EMSE: Stack Overflow 질문의 36.62%가 생성 전략 문제입니다. https://doi.org/10.1007/s10664-026-10953-w
- 에이전트를 테스트 사용자로 쓰는 방법:
  - Mintlify 벤치마크(판매사 자료): https://www.mintlify.com/blog/llms-txt-agent-benchmark
  - 에이전트 문서 접근 관찰: https://arxiv.org/abs/2608.20195
  - 보조 신호일 뿐, 사람 평가를 대체하지 못합니다.
- 성장형 튜토리얼 사례: Rust Book, fast-check race-condition 튜토리얼(`reference/permissive/fast-check/website/docs/tutorials/`).
