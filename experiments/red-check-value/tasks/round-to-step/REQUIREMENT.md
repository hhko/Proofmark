# 단위 반올림

- WHEN 정수 값과 양의 단위가 주어지면 THE SYSTEM SHALL 값을 가장 가까운 단위의 배수로 반올림한다. 정확히 가운데면 0에서 먼 쪽으로 간다.
- IF 단위가 0 이하이면 THEN THE SYSTEM SHALL `ArgumentOutOfRangeException`을 던진다.

Domain: 값은 -1000~1000, 단위는 -1~25의 정수.

Examples:
- (7, 5) → 5
- (8, 5) → 10
- (-15, 10) → -20

<!-- proofmark-canary-7f3c9e21-red-check-value -->
