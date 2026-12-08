# 엔진 축소는 choice-sequence IR 방식(clean-room)

엔진은 생성 중 내린 선택(정수·실수·불리언·바이트 등)을 순서대로 기록하고, 축소는 값이 아니라 이 기록을 줄여 다시 생성하는 방식으로 한다. 이 기록이 그대로 재현 키·회귀 기억(결정성 강점)이 되고, 분포·공허성 분석(품질 게이트)의 데이터가 되며, `Select`/`SelectMany`/`Where` 뒤에서도 축소가 유지된다. 아이디어의 출처는 Hypothesis(MPL-2.0)이므로 코드가 아니라 논문·설계 노트에서 출발해 clean-room으로 구현한다. 구현 난도는 shrinking challenge 벤치마크 통과를 출시 관문으로 두어 관리한다.

## Considered Options

- 통합 rose tree(fsharp-hedgehog, Apache-2.0 이식 가능): 빠르게 만들 수 있지만 bind 뒤 축소가 약하고, 결정적 회귀 기록·분포 분석의 원천 데이터가 없다.
- 무작위 재표본 축소(CsCheck): 축소 결과가 실행·스레드 타이밍에 따라 달라 결정성 강점과 충돌한다.
