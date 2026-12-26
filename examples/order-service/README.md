# order-service

주문 금액 요구사항을 Proofmark로 증명하는 통합 예제입니다. 기능을 함께 쓰는 실제 프로젝트의 모양을 보여 주고, 마일스톤마다 새 기능을 더해 자랍니다. 단계별 설명은 [튜토리얼](../../tutorials/requirement-to-green/README.md)이 맡습니다.

- `requirements/`: 승인한 요구사항(`*.req.md`)
- `src/OrderService/`: 구현. `-p:RedStub=zero`나 `-p:RedStub=negative`로 빌드하면 구현 대신 stub이 되어, 구현 전에 property가 실패하는 모습을 볼 수 있습니다
- `tests/OrderService.Tests/`: property

이 폴더에서 돌립니다.

```sh
dotnet proofmark test -- --project tests/OrderService.Tests
```

`dotnet proofmark test`는 새 세션으로 테스트를 돌리고, 통과한 property를 `OrderService`의 본문을 비운 stub 위에서 다시 돌립니다. 구현에서 통과하고 stub을 모두 단언으로 거부한 property가 '증명됨'이고, 모두 '증명됨'이면 0으로 끝납니다. 따로 커밋할 기록은 없습니다. `--` 뒤의 인자는 `dotnet test`에 넘어갑니다.

공개 학습 자료이므로 평가용 정답을 두지 않습니다. CI가 이 예제를 빌드하고, 구현에서 모든 property가 '증명됨'인지 확인합니다.
