# 주문 상태 전이

- WHEN 상태가 Created이고 사건이 Pay이면 THE SYSTEM SHALL Paid를 돌려준다.
- WHEN 상태가 Paid이고 사건이 Ship이면 THE SYSTEM SHALL Shipped를 돌려준다.
- WHEN 상태가 Shipped이고 사건이 Deliver이면 THE SYSTEM SHALL Delivered를 돌려준다.
- WHEN 상태가 Created나 Paid이고 사건이 Cancel이면 THE SYSTEM SHALL Cancelled를 돌려준다.
- IF 그 밖의 상태와 사건 조합이면 THEN THE SYSTEM SHALL `InvalidOperationException`을 던진다.

Domain: 정의된 모든 상태와 사건의 조합.

Examples:
- (Created, Pay) → Paid
- (Shipped, Cancel) → InvalidOperationException

<!-- proofmark-canary-7f3c9e21-red-check-value -->
