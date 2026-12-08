# 구간 병합

- WHEN 닫힌 정수 구간 목록이 주어지면 THE SYSTEM SHALL 겹치거나 맞닿은(앞 구간의 끝 + 1 = 뒤 구간의 시작) 구간을 하나로 합쳐, 시작점 오름차순으로 돌려준다.
- IF 어떤 구간의 시작이 끝보다 크면 THEN THE SYSTEM SHALL `ArgumentException`을 던진다.

Domain: 구간의 끝점은 -1000~1000의 정수. 목록은 비어 있을 수 있고 정렬되어 있지 않다.

Examples:
- [(1,3), (2,6), (8,10)] → [(1,6), (8,10)]
- [(1,2), (3,4)] → [(1,4)]
- [] → []

<!-- proofmark-canary-7f3c9e21-red-check-value -->
