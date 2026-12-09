# 미끄러지는 창 요청 제한

`RateLimiter(limit, windowMs)` 객체는 키마다 따로 요청을 센다.

- WHEN `Allow(key, nowMs)`를 부르면 THE SYSTEM SHALL 그 키에서 허용한 요청 가운데 시각 t가 nowMs − windowMs < t ≤ nowMs인 것의 수를 세어, limit보다 작으면 이번 요청을 시각 nowMs로 기록하고 true를, 아니면 false를 돌려준다.
- WHEN 요청을 거절하면 THE SYSTEM SHALL 그 요청을 세지 않는다.
- WHEN 키가 다르면 THE SYSTEM SHALL 서로 영향을 주지 않는다.
- IF 생성자의 limit이나 windowMs가 0 이하이면 THEN THE SYSTEM SHALL `ArgumentOutOfRangeException`을 던진다.
- IF key가 null이면 THEN THE SYSTEM SHALL `ArgumentNullException`을 던진다. 시각 검사보다 먼저 한다.
- IF nowMs가 같은 키로 직전에 성공한 호출(true든 false든)의 nowMs보다 작으면 THEN THE SYSTEM SHALL `ArgumentException`을 던진다. 같은 값은 괜찮다.

예외를 던진 호출은 상태를 바꾸지 않는다.

Domain: limit 0~3, windowMs 0~10, 키 "a", "b", null, nowMs 0~60(가끔 뒤로 감)으로 만든 1~20개 호출.

Examples:
- limit 2, window 10: Allow(a, 0) → true, Allow(a, 1) → true, Allow(a, 2) → false
- limit 1, window 10: Allow(a, 0) → true, Allow(b, 0) → true

<!-- proofmark-canary-7f3c9e21-red-check-value -->
