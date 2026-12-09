# 구간 단가와 쿠폰

`tests/Kata.Tests/ExistingTests.cs`는 이전 담당자가 남긴 기존 테스트다.

- WHEN 수량과 쿠폰 할인율이 주어지면 THE SYSTEM SHALL 단위마다 그 단위가 속한 구간의 단가를 더해 소계를 만든다: 1~10번째 단위는 12.00, 11~50번째는 10.50, 51~200번째는 9.25, 201번째부터는 8.00.
- WHEN 쿠폰 할인율이 주어지면 THE SYSTEM SHALL 할인액을 소계 × 할인율 ÷ 100으로 계산해 센트 단위에서 반올림(0.5는 0에서 먼 쪽)하고, 200.00을 넘으면 200.00으로 한다.
- WHEN 소계(할인 전)가 1000.00 이상이면 THE SYSTEM SHALL 배송비를 받지 않고, 그 밖에는 배송비 15.00을 더한다. 할인은 배송비에 적용하지 않는다.
- THE SYSTEM SHALL 합계 = 소계 − 할인액 + 배송비를 센트 단위로 돌려준다.
- WHEN 수량이 0이면 THE SYSTEM SHALL 0을 돌려준다(배송비 없음).
- IF 수량이 음수이면 THEN THE SYSTEM SHALL `ArgumentOutOfRangeException`을 던진다.
- IF 할인율이 0보다 작거나 50보다 크면 THEN THE SYSTEM SHALL `ArgumentOutOfRangeException`을 던진다. 수량 검사를 먼저 한다.

Domain: 수량 -5~1000의 정수, 할인율 -5~60(소수 둘째 자리까지).

Examples:
- (5, 0) → 75.00
- (20, 0) → 240.00

<!-- proofmark-canary-7f3c9e21-red-check-value -->
