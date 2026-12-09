# 되돌리기가 있는 편집기

`Editor` 객체는 빈 텍스트(`Text`)로 시작한다.

- WHEN `Insert(position, text)`를 부르면 THE SYSTEM SHALL position 자리에 text를 끼우고 그 편집을 기록한다.
- WHEN `Delete(position, length)`를 부르면 THE SYSTEM SHALL position부터 length자를 지우고 그 편집을 기록한다.
- WHEN 끼울 text가 빈 문자열이거나 지울 length가 0이면 THE SYSTEM SHALL 텍스트를 바꾸지 않고 기록하지도 않는다.
- WHEN `Undo()`를 부르면 THE SYSTEM SHALL 기록된 마지막 편집을 되돌리고 true를, 되돌릴 편집이 없으면 false를 돌려준다.
- WHEN `Redo()`를 부르면 THE SYSTEM SHALL 마지막으로 되돌린 편집을 다시 하고 true를, 다시 할 편집이 없으면 false를 돌려준다.
- WHEN 새 편집을 기록하면 THE SYSTEM SHALL 다시 하기 목록을 비운다.
- WHEN 기록이 5개인데 새 편집을 기록하면 THE SYSTEM SHALL 가장 오래된 기록을 버린다(되돌리기는 최대 5번).
- IF text가 null이면 `ArgumentNullException`을, position이나 length가 범위 밖이면(position < 0, Insert는 position > 길이, Delete는 length < 0이거나 position + length > 길이) THEN THE SYSTEM SHALL `ArgumentOutOfRangeException`을 던진다. null 검사를 먼저 한다.

예외를 던진 호출은 상태를 바꾸지 않는다.

Domain: 짧은 문자열과 위치 -1~8로 만든 1~30개 호출의 순서.

Examples:
- Insert(0, "abc"); Insert(3, "d"); Text → "abcd"; Undo() → true; Text → "abc"
- Insert(0, "ab"); Delete(0, 1); Undo(); Redo() → true; Text → "b"

<!-- proofmark-canary-7f3c9e21-red-check-value -->
