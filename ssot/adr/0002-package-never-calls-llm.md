---
status: accepted
date: 2026-12-08
topics: [architecture, determinism]
---

# 패키지는 LLM을 호출하지 않는다: 결정성은 안에, 비결정적 LLM은 밖에

패키지(엔진·협업 레이어·CLI)는 LLM API를 직접 호출하지 않는다. LLM 에이전트(Claude Code 등)가 바깥에서 루프를 돌리고, 패키지는 에이전트가 만든 산출물(property, 생성기, 구현)을 결정적인 계약(품질 게이트, red 증명, 종료 코드, JSON 리포트, 잠긴 property)으로 판정·제약한다. 결정성을 강점으로 삼으려면 비결정적 구성요소가 패키지 경계 밖에 있어야 하고, 그래야 API 키·모델 종속·비용 없이 어떤 에이전트와도 붙는다.

## Considered Options

- 패키지가 LLM으로 property/생성기를 직접 생성(Kiro 방식): 같은 입력에 다른 결과가 나와 패키지 자체가 비결정적이 되고, 특정 모델·벤더에 묶인다.
