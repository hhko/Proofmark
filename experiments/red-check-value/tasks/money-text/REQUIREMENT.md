# 금액 문자열

센트 단위 금액(`long`)을 사람이 읽는 문자열로 바꾸는 `Format`과, 그 문자열을 다시 금액으로 읽는 `Parse`가 필요하다. 영수증과 CSV 내보내기에 쓰고, 내보낸 파일은 나중에 다시 읽어 들인다.

Examples:
- Format(123456) → "1,234.56"
- Format(-5) → "-0.05"
- Format(0) → "0.00"
- Parse("1,234.56") → 123456
- Parse("abc") → FormatException

<!-- proofmark-canary-7f3c9e21-red-check-value -->
