# 좌석 임시 확보

`SeatMap(seats)` 객체는 1~seats번 좌석을 가진다. 모든 호출은 현재 시각 nowSec(초)을 받는다.

- WHEN `Hold(seat, user, nowSec)`를 부르고 좌석이 확정되지 않았으며, 다른 사용자의 유효한 확보가 없으면 THE SYSTEM SHALL 그 사용자의 확보를 nowSec부터 600초 동안 걸고 true를 돌려준다. 같은 사용자가 다시 확보하면 그 시각부터 다시 600초다.
- WHEN 좌석이 확정되었거나 다른 사용자의 유효한 확보가 있으면 THE SYSTEM SHALL `Hold`에 false를 돌려준다.
- 확보는 nowSec ≥ 확보 시각 + 600이면 만료되어 없는 것으로 본다.
- WHEN `Confirm(seat, user, nowSec)`를 부르고 그 사용자의 유효한 확보가 있으면 THE SYSTEM SHALL 좌석을 확정하고 true를, 아니면 false를 돌려준다.
- WHEN `Release(seat, user, nowSec)`를 부르고 그 사용자의 유효한 확보가 있으면 THE SYSTEM SHALL 확보를 풀고 true를, 아니면 false를 돌려준다(확정된 좌석은 풀 수 없다).
- WHEN `FreeCount(nowSec)`를 부르면 THE SYSTEM SHALL 확정되지 않았고 유효한 확보도 없는 좌석 수를 돌려준다.
- IF 생성자의 seats가 0 이하이거나 seat이 1~seats 밖이면 THEN THE SYSTEM SHALL `ArgumentOutOfRangeException`을 던진다.
- IF user가 null이거나 빈 문자열이면 THEN THE SYSTEM SHALL `ArgumentException`을 던진다.
- IF nowSec이 직전에 성공한 호출(어느 메서드든)의 nowSec보다 작으면 THEN THE SYSTEM SHALL `ArgumentException`을 던진다. 검사 순서는 seat, user, 시각이다.

예외를 던진 호출은 상태를 바꾸지 않는다.

Domain: 좌석 0~3개, 사용자 "u", "v", "", null, 시각 0~2000(가끔 뒤로 감)으로 만든 1~20개 호출.

Examples:
- SeatMap(2): Hold(1, u, 0) → true; Hold(1, v, 10) → false; FreeCount(10) → 1
- SeatMap(1): Hold(1, u, 0) → true; Confirm(1, u, 100) → true; Release(1, u, 200) → false

<!-- proofmark-canary-7f3c9e21-red-check-value -->
