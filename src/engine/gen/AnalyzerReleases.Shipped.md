; 출시한 규칙. 출시할 때마다 Unshipped의 규칙을 그 버전의 제목 아래로 옮긴다.

## Release 0.1.0

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
PMG001 | Proofmark | Error | [Proposition] 메서드 밖에서 Prop.Check나 Prop.CheckAsync를 부름
PMG002 | Proofmark | Error | [Proposition] 메서드 하나에서 진입점을 두 번 이상 부름
PMG003 | Proofmark | Error | [Proposition] 메서드가 진입점을 부르지 않음
PMG004 | Proofmark | Error | [Proposition]이 일반 메서드가 아닌 곳(로컬 함수, 람다, 접근자, 연산자, 종료자, 명시적 인터페이스 구현, extension 블록의 멤버)에 붙음
PMG005 | Proofmark | Error | [Proposition]이 여러 형식이 함께 쓰는 형식에 있음
PMG006 | Proofmark | Error | 한 컴파일 안에서 두 property의 ID가 대소문자를 무시하고 같음
PMG007 | Proofmark | Error | 쓸 수 없는 명시적 ID
PMG008 | Proofmark | Error | 진입점 호출이 한 번 돌고 실패를 그대로 전한다고 볼 수 없는 자리에 있음(앞선 점프, 정리 범위 안에서 돌려준 작업, 실패를 삼키거나 확인할 수 없는 ConfigureAwait 포함)
PMG009 | Proofmark | Error | 컴파일 어디서든 Action<Drawer>로 바뀌는 관찰할 수 없는 본문(async 람다, awaitable을 돌려주거나 버리는 람다, async 메서드 그룹)
PMG010 | Proofmark | Error | async void [Proposition] 메서드
PMG011 | Proofmark | Error | 생성된 코드만 부르는 숨긴 진입점(PropertyEntry.Check, CheckAsync, PropertyRegistry.Register, IsolateCases)을 사용자 코드가 부르거나 메서드 그룹, 대리자로 잡음
PMG012 | Proofmark | Error | [Proposition] 메서드에 CancellationToken 하나가 아닌 매개변수가 있음(매개변수 테스트의 [Theory], [DataRow], [TestCase], [Arguments] 포함)
