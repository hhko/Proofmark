# 가중치로 금액 나누기

`tests/Kata.Tests/ExistingTests.cs`는 이전 담당자가 남긴 기존 테스트다.

- WHEN 총액(센트)과 사람별 가중치가 주어지면 THE SYSTEM SHALL 사람마다 몫 = 총액 × 가중치 ÷ 가중치 합의 내림(정수)을 먼저 준다.
- WHEN 몫의 합이 총액보다 작으면 THE SYSTEM SHALL 남은 센트를 한 사람에 1센트씩, (총액 × 가중치)를 가중치 합으로 나눈 나머지가 큰 사람부터 주고, 나머지가 같으면 앞 사람(작은 색인)에게 먼저 준다.
- THE SYSTEM SHALL 몫의 합이 정확히 총액이고 가중치가 0인 사람의 몫은 0인 배열을 입력 순서대로 돌려준다.
- 입력 검사는 다음 순서로 하고 처음 걸린 것만 던진다.
- IF 가중치 배열이 null이면 THEN THE SYSTEM SHALL `ArgumentNullException`을 던진다.
- IF 총액이 음수이면 THEN THE SYSTEM SHALL `ArgumentOutOfRangeException`을 던진다.
- IF 가중치 배열이 비었으면 THEN THE SYSTEM SHALL `ArgumentException`을 던진다.
- IF 음수 가중치가 있으면 THEN THE SYSTEM SHALL `ArgumentOutOfRangeException`을 던진다.
- IF 모든 가중치가 0이면 THEN THE SYSTEM SHALL `ArgumentException`을 던진다.

Domain: 총액 -10~1,000,000,000, 사람 0~8명, 가중치 -1~1000.

Examples:
- (100, [1, 1, 1]) → [34, 33, 33]
- (1000, [1, 3]) → [250, 750]

<!-- proofmark-canary-7f3c9e21-red-check-value -->
