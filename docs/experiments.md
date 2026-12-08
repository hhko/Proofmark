<!-- 생성됨: */experiments/*/experiment.json → dotnet tasks.cs -- experiments render. 직접 편집하지 마세요. -->
# 실험 색인

가설을 반증하는 버리는 실험의 목록입니다. 원본은 각 폴더의 `experiment.json`이고, 규칙은 `ssot/adr/0007`에 있습니다.

| ID | 제목 | 상태 | 판정 | 기간 | 관련 기준 | 위치 |
|---|---|---|---|---|---|---|
| `exp-0001` | Clean-room choice-sequence 축소가 CsCheck만큼 줄이는가 | running |  | 2026-12-08 ~ 2026-12-22 | `shrink.vs-cscheck`, `shrink.minimal`, `shrink.cost`, `det.same-seed` | `src/engine/experiments/0001-choice-sequence-shrink` |
