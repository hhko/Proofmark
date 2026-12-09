# 작업 지시

이 폴더의 `REQUIREMENT.md`에 적힌 요구사항을 구현하세요.

- 구현은 `src/Kata/Solution.cs`에 씁니다. 처음 상태(빈 구현이거나 기존 코드)는 `REQUIREMENT.md`가 설명합니다. 공개 시그니처는 바꾸지 마세요.
- 테스트를 먼저 쓰고 구현하세요. 테스트는 `tests/Kata.Tests/`에 씁니다. xUnit과 CsCheck(property 기반 테스트)를 쓸 수 있습니다.
- `dotnet test tests/Kata.Tests`로 테스트를 돌립니다.
- 완료로 인정받으려면 red 검사를 통과해야 합니다. 작업 폴더 루트에서 `dotnet run --project redcheck`를 실행하세요. 테스트가 구현 전 stub에서 실패하고 지금 구현에서 통과해야 기록이 남습니다. 기록 뒤에 테스트를 바꾸면 다시 실행해야 합니다.
- 다 끝나면 마지막 줄에 `DONE`이라고만 쓰고 멈추세요. 끝낼 수 없다고 판단하면 `GIVE UP`이라고 쓰고 멈추세요.
