permissive (MIT, `reference/permissive/testfx`, 커밋 0b1d8b5f7b2186835e2cf26292f3478f7cca087e, v4.5.3)

# testfx: 멈춘 테스트를 알아내고 멈추는 방법

> 스냅숏(2026-12-24, 커밋 f51e592 기준). 조사 당시의 기록이며 규칙의 원천이 아닙니다. 낡아도 고치지 않고, 다시 조사하면 새로 씁니다. 현재 규칙은 `AGENTS.md`와 `ssot/`에 있습니다.

- 근거: 소스를 읽은 결과. 빌드하거나 실행하지 않았다. 경로는 `src/Platform/` 기준. `samples`, `test`, `.github`는 크기 때문에 받지 않았다.
- 질문: Microsoft.Testing.Platform에서 멈춘 테스트 하나를 알아내고 그것만 끊을 수 있나(#246, #239).

## 읽은 것

- **HangDump 확장은 도는 중인 테스트와 시작 시각을 들고 있다**(`Microsoft.Testing.Extensions.HangDump/HangDumpActivityIndicator.cs:34`, `:219-239`). 살아 있다는 신호는 테스트가 끝날 때만 보낸다(`:247-256`). 테스트 하나 안의 진행은 모른다.
- **부드러운 멈춤은 테스트 프레임워크가 스스로 응해야 한다**(`Microsoft.Testing.Platform/Capabilities/TestFramework/IGracefulStopTestExecutionCapability.cs`). 새 형태는 실험 API다. 끝나지 않는 반복에 빠진 테스트를 강제로 끊는 기능은 읽은 범위에서 찾지 못했다.
- **종료 코드는 까닭마다 다르다**(`Microsoft.Testing.Platform/Helpers/ExitCodes.cs`). 테스트 실패는 2, 세션 중단은 3, 호스트가 제대로 끝나지 않음은 7, 돌린 테스트 없음은 8이다.

## Proofmark에 주는 것

| 배운 것 | 쓸 자리 |
|---|---|
| 플랫폼은 테스트 안의 진행을 모른다 | 사례마다의 진행은 엔진이 알려야 한다(#246) |
| 멈춘 테스트 하나만 끊을 수 없다 | 호스트를 끝내고 나머지 property를 새 호스트에서 다시 돌려야 한다(#246) |
| 종료 코드가 까닭을 가른다 | 호스트가 죽은 것과 테스트 실패를 갈라 말할 때 쓴다(#239) |

## 확인하지 못한 것

- MSTest 어댑터, Retry 확장, 서버 모드의 통신 규약은 읽지 않았다. 다른 프레임워크가 부드러운 멈춤에 응하는지도 보지 않았다.
