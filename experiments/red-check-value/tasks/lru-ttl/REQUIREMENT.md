# LRU 캐시에 만료 더하기

`src/Kata/Solution.cs`의 `LruCache`는 운영 중인 코드로, 용량이 차면 가장 오래 쓰지 않은 항목을 지운다. 생성자의 `ttlMs`는 지금 무시된다. `tests/Kata.Tests/ExistingTests.cs`는 기존 테스트다. 항목 만료를 더한다.

- THE SYSTEM SHALL Put한 항목은 (Put 시각 + ttlMs) 시각부터 만료된다(그 시각 포함).
- THE SYSTEM SHALL 만료된 항목은 없는 것과 같다: Get은 null을 돌려주고, Count에 들지 않고, 용량을 차지하지 않는다.
- WHEN Put으로 만료되지 않은 항목이 용량을 넘게 되면 THE SYSTEM SHALL 그 가운데 가장 오래 쓰지 않은 항목을 지운다.
- THE SYSTEM SHALL 이미 있는 키를 Put하면 값, 만료 시각, 최근 사용을 모두 새로 한다.
- THE SYSTEM SHALL Get은 만료되지 않은 항목을 최근 사용으로 올리지만 만료 시각은 바꾸지 않는다.
- IF ttlMs가 0 이하이면 THEN THE SYSTEM SHALL 생성자가 `ArgumentOutOfRangeException`을 던진다. 용량 검사를 먼저 한다.
- THE SYSTEM SHALL 그 밖의 기존 동작은 그대로 둔다.

Domain: 용량 -1~4, ttlMs -1~50, 시각은 0부터 시작해 줄지 않음, 키 a~e, 연산 0~40개.

Examples:
- 용량 2, ttl 10: Put(a,1,0), Put(b,2,5), Get(a,10) → null, Count(10) → 1

<!-- proofmark-canary-7f3c9e21-red-check-value -->
