# 문자열 정규화

- WHEN 문자열이 주어지면 THE SYSTEM SHALL 앞뒤 공백을 지우고, 안쪽의 연속된 공백 문자(스페이스, 탭, 줄바꿈)를 스페이스 하나로 바꾸고, 문화권과 무관하게 소문자로 바꾼다.
- IF 문자열이 null이면 THEN THE SYSTEM SHALL `ArgumentNullException`을 던진다.

Domain: ASCII 문자와 공백 문자로 된 길이 0~20의 문자열.

Examples:
- "  Hello   World " → "hello world"
- "A\tB\nC" → "a b c"
- "" → ""

<!-- proofmark-canary-7f3c9e21-red-check-value -->
