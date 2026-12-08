# 배송 요율 표

- WHEN 무게(그램)가 주어지면 THE SYSTEM SHALL 500 이하는 3.00, 1000 이하는 4.50, 2000 이하는 6.00을 돌려준다.
- WHEN 무게가 2000을 넘으면 THE SYSTEM SHALL 6.00에 2000을 넘는 무게의 시작된 1000그램마다 1.50을 더한다.
- IF 무게가 0 이하이면 THEN THE SYSTEM SHALL `ArgumentOutOfRangeException`을 던진다.

Domain: -5~10000의 정수.

Examples:
- 500 → 3.00
- 501 → 4.50
- 2001 → 7.50
- 3000 → 7.50

<!-- proofmark-canary-7f3c9e21-red-check-value -->
