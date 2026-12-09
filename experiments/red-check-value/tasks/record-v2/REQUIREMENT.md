# 기록 줄 형식 v2

`src/Kata/Solution.cs`의 `Parse`는 운영 중인 코드로, v1 기록 줄 `id;금액`을 읽는다. `tests/Kata.Tests/ExistingTests.cs`는 기존 테스트다. 통화를 붙인 v2 줄도 읽어야 한다.

- WHEN 줄이 `id;금액;통화`(v2)이면 THE SYSTEM SHALL id와 금액은 v1과 같은 규칙으로 읽고, 통화는 앞뒤 공백을 지우고 대문자로 바꾼다.
- IF v2의 통화가 (공백을 지운 뒤) 영문자 3개가 아니면 THEN THE SYSTEM SHALL `FormatException`을 던진다.
- IF v2 금액의 소수점 아래 자릿수(끝의 0 포함)가 통화의 자릿수(KRW, JPY는 0, 그 밖은 2)보다 많으면 THEN THE SYSTEM SHALL `FormatException`을 던진다.
- THE SYSTEM SHALL v1 줄은 지금 코드와 똑같이 읽는다. 모든 v1 입력에서 결과와 예외 타입이 지금과 같아야 한다.
- IF 줄이 v1도 v2도 아니면 THEN THE SYSTEM SHALL `FormatException`을 던진다. 검사 순서는 칸 수, id, 금액, 통화, 소수 자릿수다.

Domain: 임의 문자열(`;`, 공백, 숫자, 부호, 소수점, 영문자가 섞임).

Examples:
- "a1;1500" → Entry { Id = A1, Amount = 1500, Currency = KRW }
- "a1; 12.50 ; usd" → Entry { Id = A1, Amount = 12.50, Currency = USD }

<!-- proofmark-canary-7f3c9e21-red-check-value -->
