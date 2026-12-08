# 등급 경계

- WHEN 0~100의 점수가 주어지면 THE SYSTEM SHALL 90 이상은 'A', 80 이상은 'B', 70 이상은 'C', 60 이상은 'D', 그 밖은 'F'를 돌려준다.
- IF 점수가 0보다 작거나 100보다 크면 THEN THE SYSTEM SHALL `ArgumentOutOfRangeException`을 던진다.

Domain: -10~110의 정수.

Examples:
- 90 → 'A'
- 89 → 'B'
- 59 → 'F'

<!-- proofmark-canary-7f3c9e21-red-check-value -->
