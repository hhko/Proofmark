# 약한 명세를 막는 데 쓴 선례

> 스냅숏(2027-01-02, 커밋 ca705d4 기준). 조사 당시의 기록이며 규칙의 원천이 아닙니다. 낡아도 고치지 않고, 다시 조사하면 새로 씁니다. 현재 규칙은 `AGENTS.md`와 `ssot/`에 있습니다.

- 근거: 논문은 본문의 글을 읽었고 그림과 표는 다 보지 못했다. 소스는 읽기만 했다.
- 질문: 틀린 코드를 놓친 것을 까닭으로 승인을 막은 곳이 있나(#226, #418). 앞 노트 `src/collab/docs/research/spec-strength.md`는 연구 도구만 보아 이것을 놓쳤다.

## 막는 곳

- **하드웨어의 형식 검증은 막는다**(Infineon, `infineon-mutation-completeness` V절). 승인하려면 넣은 결함을 100% 찾아야 한다. 닿지 않는 코드와 군더더기는 먼저 뺀다. 남는 예외는 하나씩 위험을 따지고 까닭을 적은 것만 받는다.
  - **property 하나가 아니라 모듈의 property 모두를 합쳐 센다.** 맞지만 조금만 보는 property가 떨어지지 않는 까닭이다.
  - 값: 결함 수만 개에 property 수백 개면 며칠에서 몇 주가 걸린다(VI절).
- **Stryker.NET은 점수로 막을 수 있으나 기본은 꺼짐이다**(`reference/permissive/stryker-net/docs/configuration.md`의 `thresholds`, `break: 0`). 프로젝트 전체의 점수라 어느 테스트가 약한지는 말하지 않는다.

## property 종류마다 잡는 버그

- Hughes(`how-to-specify-it` 5절)는 이진 탐색 트리에 버그 여덟을 넣었다. 늘 지켜야 할 모양만 보는 property는 다섯을 놓쳤다. 사후 조건, 두 부름의 관계, 모델과 견주는 property는 종류마다 모두 잡았다.
- **두 부름의 관계를 보는 property는 하나씩은 약하고 모이면 강하다**(5.1절). 하나씩 세면 맞는 것을 떨어뜨린다는 근거다.

## 소스가 있는지

| 논문 | 결과 |
|---|---|
| Testing Polymorphic Properties | 저자가 낸 구현을 찾지 못했다. 본문도 도구로 만드는 일을 앞으로 할 일로 적는다. 다른 사람의 것: hawnzug/polycheck(BSD-3-Clause, Haskell, 2021), larsrh/polycheck(Apache-2.0, Scala, 2016에 멈춤). 이 논문의 방법 그대로인지는 확인하지 못했다 |
| Equivalent Mutants in the Wild | 자료와 분석 스크립트는 figshare 26948143(71.6MB, 사용 조건 적혀 있지 않음)에 있다. 거르는 규칙은 Major 안에 구현했다고 적으며 그 소스는 찾지 못했다. 견준 도구는 kintism/ted에 있다 |
| FitSpec | rudymatela/fitspec(BSD-3-Clause). `src/collab/docs/research/libraries/fitspec.md` |

## 이미 받아 두고 쓰지 않던 것

- **CsCheck의 빈틈 찾기 안내서**(`reference/permissive/CsCheck/plugins/cscheck/skills/finding-test-gaps/`, Apache-2.0). 앞선 노트에는 실행 도구의 한 줄만 적혀 있었다.
  - 빈틈을 찾은 변이의 종류를 많이 찾은 차례로 적는다(`references/mutants.md`): 조건을 참이나 거짓으로 고정, 목록에서 하나 빼기, 결과에 더하는 문장 지우기, 비슷한 부름으로 바꾸기(`First`와 `Last`), 같은 형식의 인자 바꾸기, 상수와 기본값 바꾸기, 일찍 돌려주는 값 바꾸기.
  - Stryker.NET의 나머지 변이는 그들의 시험에서 새로 찾은 것이 없었고, 경계를 옮기는 변이가 가장 헛것이 많았다고 적는다. 그들의 시험에서 나온 값이라 우리 사례로 재야 한다.
  - 변이 하나에 2~3초, 파일 하나에 3~7분이 들었다(`SKILL.md` 0절).
- **본문을 비워도 통과하는 메서드**(`pseudo-tested-methods`): 개발자와 함께 본 101개 가운데 테스트를 더할 만하다고 본 것은 30개다. 놓친 것마다 막으면 사람이 중요하지 않다고 볼 것까지 막는다.
- **실행 중에 물건 담기**(`ocat` 3.1절): 메서드에 들어온 물건을 실행 중에 담아 두었다가 쓴다. 제품의 객체를 지어내지 않고 얻는 길이다(#368, #375).
- **Hypothesis**(`reference/copyleft/hypothesis/hypothesis/docs/tutorial/flaky.rst`, 아이디어만): 테스트 안에 무작위가 있어도 되고, 판정에 보이는 결과만 정해져 있으면 된다고 선을 긋는다(#268).

## Proofmark에 주는 것

1. 합쳐 센다: 요구사항마다 묶어 "증명됨"을 정하는 쪽에 선례가 있다.
2. 예외에는 까닭을 남긴다: 막더라도 사람이 까닭을 적어 넘기는 길이 함께 있다. 우리에게 둘지는 정하지 않았다.
3. 걸리는 시간이 크다. 소프트웨어 테스트에서 같은 값이 나오는지는 재야 한다.

## 받아 둔 논문

저작권이 남에게 있어 파일은 저장소에 올리지 않는다. 같은 판인지는 SHA-256으로 확인한다. 2027-01-02에 받았다.

| 이름 | 주소 | SHA-256 |
|---|---|---|
| fitspec | https://eprints.whiterose.ac.uk/118200/1/FitSpec.pdf | `1ffa8ca0d2766e578a7666b4929aa151d5c164a3b5c6a5610a21bf5b3faa7e23` |
| testing-polymorphic-properties | https://www.cs.tufts.edu/~nr/cs257/archive/koen-claessen/testing-poly.pdf | `bfd712e2baa044a7749724d62877bc2f4d08cb52823b06a17a68b4f69daa6656` |
| checked-coverage | https://www.st.cs.uni-saarland.de/publications/files/schuler-icst-2011.pdf | `4983cd98002012dfcdca34e6db64e3f7fd3d853978d465a3597662aa615e3326` |
| equivalent-mutants-ems | https://homes.cs.washington.edu/~rjust/publ/equi_mutants_ems_issta_2024.pdf | `066f44388d042384987edcb61c1938472970f89af68a3ba887edea19e232ae28` |
| probe | https://aclanthology.org/2026.findings-acl.683.pdf | `dbf8c5a7dc9a785c9eb377c0d2e019a14ebbbaa2999e3a88c19334319552689e` |
| dafnycert | https://arxiv.org/pdf/2611.15548 | `b22cac7a4fa1e90210b9eb361c5e7536ea89c24312be3908b0960008b23d9077` |
| llm-postconditions | https://arxiv.org/pdf/2310.01831 | `4a95f98e49d8b511bab4c18d0c4bbf6ea95c2ab6c93b8efd5821cf1877df9ddf` |
| user-intent-formalization | https://arxiv.org/pdf/2406.09757 | `2421fd1085bb8a99a25f76393f6e3abe6da264ca1b1e840a204f834b327aa6b8` |
| pseudo-tested-methods | https://arxiv.org/pdf/1807.05030 | `800a690a684b2b6c76855aec797192ab40a5231225b7012383f213a58adeef4b` |
| claimcheck | https://arxiv.org/pdf/2610.17358 | `7eb78d3cfe19314e13ac57673753b6170ef6ffea27ec4fc9cb07d70a7be28e0b` |
| mutation-testing-at-scale | https://arxiv.org/pdf/2102.11378 | `a9bdf44159a7b8a6f4b77d7e347650e52d9915bf68f765ff5333f7feee56a081` |
| how-to-specify-it | https://research.chalmers.se/publication/517894/file/517894_Fulltext.pdf | `e36ac31b3eeaa6ae4b084369fa4befbfe3b353ea41be47028033ed1710027eef` |
| infineon-mutation-completeness | https://dvcon-proceedings.org/wp-content/uploads/75412.pdf | `659cf69c50ce75b556a5b2546a462e42f4bee7d67c2778d6426be146eb8570ad` |
| formal-property-qualification | https://dvcon-proceedings.org/wp-content/uploads/qualification-of-formal-properties-for-productive-automotive-microcontroller-verification.pdf | `4076c8a63b6fd399a30a19aac71377c97157092da8385949d19787e5d28010cd` |
| mutation-coverage-signoff | https://dvcon-proceedings.org/wp-content/uploads/Using-Mutation-Coverage-for-Advanced-Bug-Hunting-and-Verification-Signoff.pdf | `04630543a20485bc1c6b04ed4cfa202acba99aa0d098d8be81a97210c8b6e807` |
| ocat | https://hunkim.cse.ust.hk/images/9/99/Ocat_issta2010.pdf | `e8c13ba244071796259a821de57ea95fa47fe297108320373f9ee3f613bdbad8` |
