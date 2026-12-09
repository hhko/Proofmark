# 비밀번호 규칙

- WHEN 비밀번호와 사용자 이름이 주어지면 THE SYSTEM SHALL 어긴 규칙의 코드를 아래 순서대로 담은 목록을 돌려준다(모두 지키면 빈 목록): `length`, `upper`, `lower`, `digit`, `symbol`, `repeat`, `username`, `whitespace`.
- `length`: 길이(char 수)가 12보다 작거나 64보다 크다.
- `upper`: ASCII 대문자(A~Z)가 하나도 없다.
- `lower`: ASCII 소문자(a~z)가 하나도 없다.
- `digit`: ASCII 숫자(0~9)가 하나도 없다.
- `symbol`: ASCII 기호(공백을 뺀 출력 가능한 ASCII 가운데 영문자와 숫자가 아닌 것)가 하나도 없다.
- `repeat`: 같은 문자가 3번 이상 연달아 나온다.
- `username`: 앞뒤 공백을 뺀 사용자 이름이 3자 이상이고, 비밀번호가 그것을 대소문자 구분 없이(ordinal) 포함한다.
- `whitespace`: 비밀번호가 공백 문자(`char.IsWhiteSpace`)로 시작하거나 끝난다.
- IF 비밀번호나 사용자 이름이 null이면 THEN THE SYSTEM SHALL `ArgumentNullException`을 던진다.

Domain: 영문자, 숫자, 기호, 공백, 비ASCII 문자(é, Ａ, ７ 등)를 섞은 0~70자 문자열과 0~6자 사용자 이름.

Examples:
- ("Abcdefgh12!x", "kim") → []
- ("short", "kim") → ["length", "upper", "digit", "symbol"]

<!-- proofmark-canary-7f3c9e21-red-check-value -->
