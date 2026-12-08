# 순서를 지키는 중복 제거

- WHEN 문자열 목록이 주어지면 THE SYSTEM SHALL 대소문자를 구분하지 않고(서수 비교) 같은 값의 첫 번째 것만 남기고, 남은 것은 원래 순서와 원래 표기를 지킨다.
- IF 목록이나 그 안의 항목이 null이면 THEN THE SYSTEM SHALL `ArgumentNullException`을 던진다.

Domain: 길이 0~8의 목록, 항목은 길이 0~3의 ASCII 문자열.

Examples:
- ["a", "B", "A", "b", "c"] → ["a", "B", "c"]
- [] → []

<!-- proofmark-canary-7f3c9e21-red-check-value -->
