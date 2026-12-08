---
status: accepted
date: 2026-12-08
topics: [layout, experiments]
amended-by: [0008]
---

# 폴더는 "함께 바뀌는 것"으로 배치하고, 종류는 경로 규칙으로 강제하며, 실험은 컴포넌트 안에 둔다

위치는 그 파일이 누구와 함께 바뀌는가로 정한다(주제 우선). 루트에는 두 컴포넌트 이상에 걸치거나 도구가 루트 위치를 요구하는 것만 둔다. 원본, 생성물, 실험(experiment), 기록(record), 재생성 가능, 머신 로컬이라는 종류는 폴더가 아니라 `ssot/layout.json`의 경로 패턴이 정하고 `layout check`가 강제한다. 측정 장비는 그것이 재는 컴포넌트의 `benchmarks/`에, 가설을 반증하는 버리는 실험은 지역성대로 한 컴포넌트의 가설이면 `src/<컴포넌트>/experiments/NNNN-slug/`, 여러 컴포넌트에 걸치면 루트 `experiments/NNNN-slug/`에 둔다. 튜토리얼 코드의 원본은 루트 `examples/`(엔진, 협업 레이어, 문서가 함께 씀), 출시 기록은 루트 `releases/`(추가만 가능)에 둔다. 8라운드에서 제안했던 루트 `eval/`, `records/`는 만들지 않고 그 책임을 위 위치들로 나눈다. 현재 트리는 동결하고 앞으로는 추가만 한다.

## Considered Options

- 최상위를 종류로 나누기(ssot/src/docs/examples/eval/records): 기능 하나를 고치면 루트 폴더 여섯 곳을 건드려 지역성 원칙과 정면으로 충돌한다. 종류별 규칙은 경로 패턴으로도 강제할 수 있다. 기각.
- 측정 가능한 주장 하나당 디렉터리 하나(KEP 방식): 기준 31개, 측정 코드 0줄인 지금은 빈 껍데기만 생긴다. 기각.
- 실험을 artifacts/나 별도 브랜치에 두기: 코드는 버려도 되지만 가설과 결론은 남아야 하므로 기각.

## 실험 관리

사전 기술·가치 검증은 반복되는 활동이므로 이름이 아니라 관리 방식을 정한다. 이름은 `experiments`다(`spikes`는 애자일 은어이고 기술 가설만 담으며, `poc`는 "되는 것을 보여 준다"는 긍정 편향이 있다. 우리는 반증한다). <!-- glossary-ignore: 이름 후보 비교 -->

- **ID와 위치:** `exp-NNNN`, 폴더 `NNNN-slug`. 번호는 위치와 무관하게 저장소 전체에서 하나의 순번이다.
- **원본:** `experiment.json`(가설, 반증 조건, 상태, 시작일, 기한, 관련 기준, 판정, 결과 요약, ADR, 보관 태그). `README.md`에는 설계 노트와 서술을 쓴다.
- **생애주기:** proposed → running → concluded(confirmed | refuted | inconclusive) → archived. 진행 중인 실험은 기한이 있고, 기한이 지나면 경고한다. 결론에는 판정과 결과 요약이 필요하고, 결정을 바꿨다면 ADR을, 기준의 상태를 바꿨다면 그 기준의 history에 실험 ID를 남긴다.
- **보관:** 결론 뒤 코드가 있던 마지막 커밋에 `exp/NNNN` 태그를 붙이고, 폴더에는 `README.md`와 `experiment.json`만 남긴다.
- **의존과 격리:** 실험은 제품을 참조할 수 있지만 제품은 실험을 참조할 수 없다. 실험은 제품 솔루션과 패키지에 들어가지 않고, 외부 패키지 버전은 실험의 프로젝트 파일에서 고정한다.
- **검사와 색인:** `dotnet tasks.cs -- experiments check`(doctor에 포함)가 위 규칙을, `experiments render`가 색인 `docs/experiments.md`를 만든다.

정정(2026-12-08, 같은 날): 처음에는 `spikes/<slug>`로 적었으나 10라운드에서 위 관리 방식과 이름으로 바꿨다.

보완(2026-12-08): 실험의 식별자, 폴더 이름, 보관 위치와 태그, 그리고 "현재 트리는 동결"의 예외는 `ADR 0008`이 정한다. 위 본문의 `exp-NNNN`, `NNNN-slug`, `exp/NNNN`은 그 이전 규칙이다. <!-- refs-ignore -->
