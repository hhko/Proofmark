# 할인 가격

- WHEN 소계가 100 이상이면 THE SYSTEM SHALL 10%를 할인한다.
- WHEN 회원이면 THE SYSTEM SHALL 위 할인 뒤의 금액에서 5%를 더 할인한다.
- WHEN 품목 수가 10개 이상이면 THE SYSTEM SHALL 퍼센트 할인 뒤에 3을 뺀다.
- THE SYSTEM SHALL 결과를 0보다 작게 만들지 않고, 소수 둘째 자리에서 반올림(0.5는 0에서 먼 쪽)한다.
- IF 소계가 음수이거나 품목 수가 음수이면 THEN THE SYSTEM SHALL `ArgumentOutOfRangeException`을 던진다.

Domain: 소계는 0~1000의 소수 둘째 자리까지의 금액, 품목 수는 0~50.

Examples:
- (100, 1, 회원 아님) → 90.00
- (100, 1, 회원) → 85.50
- (2, 10, 회원 아님) → 0.00

<!-- proofmark-canary-7f3c9e21-red-check-value -->
