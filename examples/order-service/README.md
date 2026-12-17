# order-service

주문 금액 요구사항을 Proofmark로 증명하는 통합 예제입니다. 기능을 함께 쓰는 실제 프로젝트의 모양을 보여 주고, 마일스톤마다 새 기능을 더해 자랍니다. 단계별 설명은 [튜토리얼](../../tutorials/requirement-to-green/README.md)이 맡습니다.

- `requirements/`: 승인한 요구사항(`*.req.md`)
- `src/OrderService/`: 구현. `-p:RedStub=zero`나 `-p:RedStub=negative`로 빌드하면 구현 대신 stub이 되어, 커밋한 red 기록을 다시 만들 수 있습니다
- `tests/OrderService.Tests/`: property와 커밋한 red 기록(`.proofmark/red/`)

공개 학습 자료이므로 평가용 정답을 두지 않습니다. CI가 이 예제를 빌드하고, red 기록을 다시 만들어 커밋한 것과 같은지, 구현에서 모든 property가 '증명됨'인지 확인합니다.
