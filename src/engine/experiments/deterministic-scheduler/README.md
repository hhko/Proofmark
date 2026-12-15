# IL을 다시 쓰지 않고 병렬 실패를 seed 하나로 재현할 수 있는가 (`exp:deterministic-scheduler`)

상태와 판정의 원본은 `experiment.json`이다. 이 문서는 설계와 방법을 담는다. 엔진의 가설이므로 `src/engine/experiments/`에 둔다. LLM을 쓰지 않는다.

## 왜 하는가

상태 테스트(0.7.0)와 병렬 테스트(0.8.0)는 같은 명령 모델을 쓴다. 병렬을 나중에 더한 PBT 라이브러리는 드물고, CsCheck는 병렬 실패를 seed로 한 번에 재현하지 못해 같은 seed를 최대 100번 다시 돌린다(`src/engine/docs/research/stateful-parallel-pbt.md` 3절). Coyote는 스케줄을 직렬화하고 결정 목록을 기록해 재현하지만, IL을 다시 쓰고 리플렉션을 써서 AOT 원칙과 맞지 않는다(같은 문서 4절).

이 가설이 틀리면 병렬 테스트는 약속 1(같은 입력, 같은 판정)을 지킬 수 없고, 명령 모델의 설계(`ADR draft-parallel-determinism`)를 다시 정해야 한다. 그래서 상태 테스트의 모델 API를 고정하기 전, 0.7.0 착수 전에 결론을 낸다(`dotnet tasks.cs -- rules`의 `matrix check#plan`).

## 방법 (초안)

- 시작 시점: 0.1.0 엔진의 choice-sequence 기록이 돈 뒤.
- 시제품은 버리는 코드다. 제품이 참조하지 않는다.
- 통제 범위는 Proofmark가 주는 API(명령 실행 경계, 명시적 스케줄 지점)로 한정한다. 일반 `Task.Run`, `lock`, `Interlocked`는 통제하지 않는다.
- 스케줄 전략은 무작위 하나로 시작한다. 결정 하나는 "다음에 진행할 연산"이고, 엔진의 다른 선택과 같은 기록에 들어간다.
- 판정과 반증 조건은 `experiment.json`에 있다.
