# Order total

## req~order-total~1

WHEN an order is created from its lines, THE SYSTEM SHALL set the order total to the sum of unit price times quantity over all lines.

Domain: 0 to 20 lines; unit price 0.00 to 10,000.00 in steps of 0.01; quantity 1 to 100.
Examples: no lines gives 0.00; one line of 2.50 × 4 gives 10.00; lines 1.00 × 1 and 3.00 × 2 give 7.00.
Status: approved
Needs: property

<!-- 한국어

# 주문 금액

## req~order-total~1

주문 줄들로 주문을 만들면, 시스템은 주문 금액을 모든 줄의 단가 × 수량을 더한 값으로 정해야 한다.

입력 범위: 줄 0~20개, 단가 0.00~10,000.00(0.01 단위), 수량 1~100.
예: 줄이 없으면 0.00, 2.50 × 4 한 줄이면 10.00, 1.00 × 1과 3.00 × 2 두 줄이면 7.00.
상태: 승인됨
필요한 증거: property

-->
