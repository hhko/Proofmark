# 페이지 분할

- WHEN 전체 항목 수, 페이지 크기, 1부터 세는 페이지 번호가 주어지면 THE SYSTEM SHALL 그 페이지의 시작 위치(0부터)와 항목 수를 돌려준다.
- WHEN 페이지가 마지막 페이지보다 뒤이면 THE SYSTEM SHALL (전체 항목 수, 0)을 돌려준다.
- IF 전체 항목 수가 음수이거나, 페이지 크기가 1보다 작거나, 페이지 번호가 1보다 작으면 THEN THE SYSTEM SHALL `ArgumentOutOfRangeException`을 던진다.

Domain: 전체 -1~100, 크기 -1~20, 페이지 -1~30.

Examples:
- (25, 10, 3) → (20, 5)
- (25, 10, 4) → (25, 0)
- (0, 10, 1) → (0, 0)

<!-- proofmark-canary-7f3c9e21-red-check-value -->
