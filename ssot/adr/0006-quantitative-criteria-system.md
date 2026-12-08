---
status: accepted
date: 2026-12-08
topics: [criteria, roadmap]
---

# 정량 기준 체계: 기준 하나의 단일 원천, 결정적 지표는 재계산, 재현 불가능한 것만 출시 단위로 기록

출시 기준은 `ssot/release-criteria.json` 하나가 소유하고, 마일스톤과 고객은 `ssot/roadmap.json`이 소유한다. `ssot/roadmap.md`는 사람이 쓴 문장과 두 JSON에서 생성한 표로 이루어진 부분 생성 문서다. 기준마다 질문, 정의와 그 버전, 측정 장비, 기준선, 규칙(relative/absolute), 문턱값, 상태(proposed → hypothesis → evidenced → retired), 출처, 재검토 조건, 측정 주기, 비용 예산, 변경 이력을 둔다. 근거 없는 절대값은 지어내지 않고 `hypothesis`로 표시하며, 가능하면 같은 측정 장비에서 잰 기준선에 대한 상대 기준을 쓴다. 비교는 정의 버전, 측정 장비 해시, 기준선, LLM 모델과 effort, 파일 형식 버전이 모두 같은 값끼리만 한다. 결정적 지표는 태그에서 다시 계산하고, 출시 때 모든 지표 값을 `releases/<version>.json`에 스냅샷으로 남긴다(오래된 SDK나 패키지를 구할 수 없게 되어도 과거가 남도록). LLM 실행, 사람 관찰, 성능 수치는 그 기록이 유일한 원천이다. `criteria lint`는 id 삭제, 의미가 바뀌었는데 정의 버전이 그대로인 경우, 이유 없는 문턱값·상태·기준선 변경, history 수정을 거부한다. 판정 형태 `{id, verdict, evidence[]}`는 0.2 JSON 리포트의 초안이며, 0.3부터 기준을 `*.req.md`로 옮겨 Proofmark가 스스로 판정한다.

## Considered Options

- 모든 측정을 git에 추가만 하는 JSONL로 쌓기: squash와 rebase로 커밋 해시가 사라지고, 브랜치끼리 충돌하고, 결정적 지표는 다시 계산할 수 있으므로 쌓을 이유가 없다. 기각(독립 반박과 판정, 8라운드).
- 데이터 전용 orphan 브랜치: 측정이 주 1회를 넘으면 도입한다. 지금은 과하다.
- GQM 다층 구조와 마일스톤별 절대 목표치 램프: 수치에 근거가 없었다. 기각하고 상대 기준과 hypothesis 표시로 대체.
- 재계산만으로 과거 보존: 장기적으로 오래된 SDK, 패키지를 구할 수 없을 수 있어 출시 스냅샷을 함께 둔다.
