# order-service

주문 금액 요구사항을 Proofmark로 증명하는 통합 예제입니다. 기능을 함께 쓰는 실제 프로젝트의 모양을 보여 주고, 마일스톤마다 새 기능을 더해 자랍니다. 단계별 설명은 [튜토리얼](../../tutorials/requirement-to-green/README.md)이 맡습니다.

- `requirements/`: 승인한 요구사항(`*.req.md`)
- `src/OrderService/`: 구현. `-p:RedStub=zero`나 `-p:RedStub=negative`로 빌드하면 구현 대신 stub이 되어, 커밋한 red 기록을 다시 만들 수 있습니다
- `tests/OrderService.Tests/`: property와 커밋한 red 기록(`.proofmark/red/`)

이 폴더에서 돌립니다. `dotnet proofmark test`는 새 세션으로 테스트를 돌려 그 실행의 결과만 판정하고, 모든 property가 '증명됨'이면 0으로 끝납니다. `--` 뒤의 인자는 `dotnet test`에 넘어갑니다.

```sh
dotnet proofmark test --record -- --project tests/OrderService.Tests -p:RedStub=zero
dotnet proofmark test -- --project tests/OrderService.Tests
```

첫 줄은 stub으로 돌려 반증된 property의 red 기록을 쓰고, 둘째 줄은 구현을 판정합니다.

공개 학습 자료이므로 평가용 정답을 두지 않습니다. CI가 이 예제를 빌드하고, red 기록을 다시 만들어 커밋한 것과 같은지, 구현에서 모든 property가 '증명됨'인지 확인합니다.
