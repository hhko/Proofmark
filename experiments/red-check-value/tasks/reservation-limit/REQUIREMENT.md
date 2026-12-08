# 재고 예약 한도

- WHEN 예약 요청이 오면 THE SYSTEM SHALL 요청 수량이 1 이상이고, 주문당 한도 이하이고, 이미 예약된 수량과 합쳐 재고 이하일 때만 참을 돌려준다.
- IF 재고, 예약 수량, 한도 가운데 하나라도 음수이면 THEN THE SYSTEM SHALL `ArgumentOutOfRangeException`을 던진다.

Domain: 모든 값은 -1~100의 정수.

Examples:
- (재고 10, 예약 7, 요청 3, 한도 5) → 참
- (재고 10, 예약 8, 요청 3, 한도 5) → 거짓
- (재고 10, 예약 0, 요청 0, 한도 5) → 거짓

<!-- proofmark-canary-7f3c9e21-red-check-value -->
