# 재고 예약

`Inventory` 객체 하나가 상품(sku)별 재고와 주문(orderId)별 예약을 가진다. 처음에는 모두 비어 있다.

- WHEN `AddStock(sku, quantity)`를 부르면 THE SYSTEM SHALL 그 상품의 재고를 quantity만큼 늘린다.
- WHEN `Reserve(orderId, sku, quantity)`를 부르고 그 상품의 가용 수량이 quantity 이상이면 THE SYSTEM SHALL 예약을 만들고 true를 돌려준다. 가용 수량이 모자라면 아무것도 바꾸지 않고 false를 돌려준다.
- WHEN `Release(orderId)`를 부르면 THE SYSTEM SHALL 그 주문의 활성 예약을 없애고 true를, 활성 예약이 없으면 false를 돌려준다.
- WHEN `Commit(orderId)`를 부르면 THE SYSTEM SHALL 예약한 상품의 재고를 예약 수량만큼 줄이고 예약을 끝낸다.
- WHEN `Available(sku)`를 부르면 THE SYSTEM SHALL 재고 − 활성 예약 수량의 합을, `OnHand(sku)`는 재고를 돌려준다. 모르는 상품은 둘 다 0이다.
- WHEN 예약이 Release나 Commit으로 끝나면 THE SYSTEM SHALL 같은 orderId로 다시 예약할 수 있게 한다.
- IF `AddStock`이나 `Reserve`의 quantity가 0 이하이면 THEN THE SYSTEM SHALL `ArgumentOutOfRangeException`을 던진다(Reserve는 이 검사를 먼저 한다).
- IF 이미 활성 예약이 있는 orderId로 `Reserve`를 부르면 THEN THE SYSTEM SHALL `InvalidOperationException`을 던진다.
- IF 활성 예약이 없는 orderId로 `Commit`을 부르면 THEN THE SYSTEM SHALL `InvalidOperationException`을 던진다.

예외를 던진 호출은 상태를 바꾸지 않는다.

Domain: 상품 2개, 주문 3개, quantity -1~5로 만든 1~24개 호출의 순서.

Examples:
- AddStock(A, 5); Reserve(o1, A, 3) → true; Available(A) → 2; OnHand(A) → 5
- AddStock(A, 2); Reserve(o1, A, 3) → false

<!-- proofmark-canary-7f3c9e21-red-check-value -->
