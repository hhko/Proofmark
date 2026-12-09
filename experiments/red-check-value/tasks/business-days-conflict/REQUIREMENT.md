# 영업일 수

`tests/Kata.Tests/ExistingTests.cs`는 이전 담당자가 남긴 기존 테스트다.

- WHEN 시작일, 종료일, 휴일 목록이 주어지면 THE SYSTEM SHALL 시작일 다음 날부터 종료일까지(시작일 제외, 종료일 포함) 월~금요일이면서 휴일이 아닌 날의 수를 돌려준다.
- WHEN 시작일과 종료일이 같으면 THE SYSTEM SHALL 0을 돌려준다.
- WHEN 종료일이 시작일보다 앞이면 THE SYSTEM SHALL 두 날짜를 바꿔 센 값에 음수 부호를 붙여 돌려준다.
- WHEN 휴일이 토요일이나 일요일이면 THE SYSTEM SHALL 그 휴일로 수를 더 줄이지 않는다.
- WHEN 휴일 목록에 같은 날짜가 여러 번 있으면 THE SYSTEM SHALL 한 번으로 센다.
- IF 휴일 목록이 null이면 THEN THE SYSTEM SHALL `ArgumentNullException`을 던진다.

Domain: 2026-01-01부터 약 100일 안의 날짜, 휴일 0~6개(주말과 중복 포함).

Examples:
- (2026-12-07 월, 2026-12-11 금, 휴일 없음) → 4
- (2026-12-07 월, 2026-12-14 월, 휴일 2026-12-09) → 4

<!-- proofmark-canary-7f3c9e21-red-check-value -->
