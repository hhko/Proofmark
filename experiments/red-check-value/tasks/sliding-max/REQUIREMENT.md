# 창 최댓값 다시 쓰기

`src/Kata/Solution.cs`의 `WindowMax`는 운영 중인 코드다. 결과는 맞지만 창마다 전부 훑어서 느리다. `tests/Kata.Tests/ExistingTests.cs`는 기존 테스트다.

- THE SYSTEM SHALL 값 200,000개, 창 크기 100,000인 입력을 1초 안에 처리한다.
- THE SYSTEM SHALL 모든 입력에서 기존 구현과 같은 결과를 돌려주고, 기존 구현이 예외를 던지는 입력에서는 같은 타입의 예외를 던진다.

Domain: 값 0~200,000개(각각 int 전체 범위), 창 크기 -1~200,000, 배열은 null일 수 있음.

Examples:
- ([1, 3, -1, -3, 5, 3, 6, 7], 3) → [3, 3, 5, 5, 6, 7]

<!-- proofmark-canary-7f3c9e21-red-check-value -->
