<!-- 생성됨: */experiments/*/experiment.json → dotnet tasks.cs -- experiments render. 직접 편집하지 마세요. -->
# 실험 색인

가설을 반증하는 버리는 실험의 목록입니다. 원본은 각 폴더의 `experiment.json`이고, 규칙은 `ADR 0007`과 `ADR 0008`에 있습니다.

| 만든 날 | ID | 제목 | 상태 | 판정 | 기간 | 관련 기준 | 위치 |
|---|---|---|---|---|---|---|---|
| 2026-12-08 | `exp:choice-sequence-shrink` (옛 이름 exp-0001) | 독립 구현한 choice-sequence 축소가 CsCheck만큼 줄이는가 | archived | confirmed | 2026-12-08 ~ 2026-12-22 | `crit:shrink.vs-cscheck`, `crit:shrink.minimal`, `crit:shrink.cost`, `crit:det.same-seed` | src/engine/experiments/archive/choice-sequence-shrink |
| 2026-12-08 | `exp:red-check-value` (옛 이름 exp-0002) | Red 검사가 에이전트의 거짓 green을 줄이는가 (파일럿) | archived | refuted | 2026-12-09 ~ 2026-12-09 | `crit:agent.false-green`, `crit:red.proof`, `crit:guard.weakening` | experiments/archive/red-check-value |
| 2026-12-10 | `exp:deterministic-scheduler` | IL을 다시 쓰지 않고 병렬 실패를 seed 하나로 재현할 수 있는가 | proposed |  |  | `crit:det.parallel-replay`, `crit:stateful.model` | src/engine/experiments/deterministic-scheduler |
