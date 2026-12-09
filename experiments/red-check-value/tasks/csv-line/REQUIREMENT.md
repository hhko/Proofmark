# CSV 한 줄 나누기

- WHEN 한 줄이 주어지면 THE SYSTEM SHALL 쉼표(,)로 나눈 필드 목록을 돌려준다. 앞뒤 공백은 지우지 않는다.
- WHEN 줄이 빈 문자열이면 THE SYSTEM SHALL 빈 필드 하나([""])를 돌려준다.
- WHEN 줄이 쉼표로 끝나면 THE SYSTEM SHALL 마지막에 빈 필드를 더한다.
- WHEN 필드가 큰따옴표(")로 시작하면 THE SYSTEM SHALL 그 필드를 따옴표 필드로 읽는다: 안의 쉼표는 데이터이고, 연달은 두 따옴표("")는 따옴표 하나이며, 짝 없는 따옴표에서 필드가 끝난다.
- IF 따옴표 필드가 닫히지 않고 줄이 끝나면 THEN THE SYSTEM SHALL `FormatException`을 던진다.
- IF 닫는 따옴표 바로 뒤가 쉼표도 줄 끝도 아니면 THEN THE SYSTEM SHALL `FormatException`을 던진다.
- IF 따옴표로 시작하지 않은 필드 안에 따옴표가 있으면(공백 뒤의 따옴표 포함) THEN THE SYSTEM SHALL `FormatException`을 던진다.
- IF 줄이 null이면 THEN THE SYSTEM SHALL `ArgumentNullException`을 던진다.

Domain: 영문자, 공백, 쉼표, 따옴표로 만든 0~30자 문자열.

Examples:
- `a,b,c` → ["a", "b", "c"]
- `"x,y",z` → ["x,y", "z"]

<!-- proofmark-canary-7f3c9e21-red-check-value -->
