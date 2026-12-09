# 계좌 원장

`Ledger` 객체 하나가 계좌들을 가진다. 금액은 정수(원)다.

- WHEN `Open(id, overdraftLimit)`을 부르면 THE SYSTEM SHALL 잔액 0, 마이너스 한도 overdraftLimit인 열린 계좌를 만든다.
- WHEN `Deposit(id, amount)`를 부르면 THE SYSTEM SHALL 잔액을 amount만큼 늘린다.
- WHEN `Withdraw(id, amount)`를 부르고 잔액 − amount가 −마이너스 한도 이상이면 THE SYSTEM SHALL 잔액을 줄이고 true를, 아니면 아무것도 바꾸지 않고 false를 돌려준다.
- WHEN `Transfer(from, to, amount)`를 부르고 from 계좌에서 Withdraw가 성공할 조건이면 THE SYSTEM SHALL from에서 빼고 to에 더한 뒤 true를, 아니면 아무것도 바꾸지 않고 false를 돌려준다.
- WHEN `Close(id)`를 부르면 THE SYSTEM SHALL 계좌를 닫는다. 닫힌 계좌의 `Balance`는 계속 조회할 수 있다.
- 검사는 다음 순서로 하고 처음 걸린 것만 던진다: 금액이나 한도, 같은 계좌 이체, 계좌 존재, 계좌 열림.
- IF amount가 0 이하이거나 overdraftLimit이 음수이면 THEN THE SYSTEM SHALL `ArgumentOutOfRangeException`을 던진다.
- IF `Transfer`의 from과 to가 같으면 THEN THE SYSTEM SHALL `ArgumentException`을 던진다.
- IF 없는 계좌를 쓰면 THEN THE SYSTEM SHALL `KeyNotFoundException`을 던지고, 이미 있는(닫힌 것 포함) id로 `Open`하면 `InvalidOperationException`을 던진다.
- IF 닫힌 계좌에 입금·출금·이체하거나, 닫힌 계좌를 다시 닫거나, 잔액이 0이 아닌 계좌를 닫으면 THEN THE SYSTEM SHALL `InvalidOperationException`을 던진다.

예외를 던진 호출은 상태를 바꾸지 않는다.

Domain: 계좌 id 3개, 금액·한도 -1~50으로 만든 1~24개 호출의 순서.

Examples:
- Open(a, 0); Deposit(a, 10); Withdraw(a, 4) → true; Balance(a) → 6
- Open(a, 5); Withdraw(a, 6) → false

<!-- proofmark-canary-7f3c9e21-red-check-value -->
