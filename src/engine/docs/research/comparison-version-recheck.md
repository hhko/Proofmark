# 비교 버전 재확인: Hypothesis, fast-check, SmallCheck

> 스냅숏(2026-12-19, 커밋 99ae80a 기준). 조사 당시의 기록이며 규칙의 원천이 아닙니다. 낡아도 고치지 않고, 다시 조사하면 이 문서를 새로 씁니다. 현재 규칙은 `AGENTS.md`와 `ssot/`에 있습니다.

- 작성일: 2026-12-19
- 계기: `dotnet tasks.cs -- reference outdated`가 세 패키지의 비교 버전이 낡았다고 보고했다. Hypothesis 6.170.33(상류 6.177.1), fast-check 4.11.0(상류 5.0.1), SmallCheck 1.2.2(상류 "exhaustive-v2").
- 방법: 비교 버전 다음부터 상류 최신까지의 변경 기록(1차 출처)을 읽고, `ssot/feature-matrix.json`의 칸마다 판정이 바뀌는지 본다. 칸의 정의와 이전 판정은 `src/engine/docs/research/pbt-feature-catalog.md` 3절이다. 소스를 처음부터 다시 분석하지는 않았다. 변경 기록이 칸에 닿는데 기록만으로 판정할 수 없을 때만 새 버전 태그의 파일을 GitHub에서 읽었다.
- 한계: `pbt-feature-catalog.md`의 `경로:줄` 근거는 이전 고정 커밋 기준이다. 고정 커밋을 새 버전 태그로 옮겼으므로 Hypothesis와 fast-check의 줄 번호는 맞지 않을 수 있다.

## 1. Hypothesis 6.170.33 → 6.177.1

분류: copyleft(MPL-2.0). 아이디어 수준으로만 적는다.

- 출처: `hypothesis/docs/changelog.rst`(태그 v6.177.1, https://github.com/HypothesisWorks/hypothesis/blob/v6.177.1/hypothesis/docs/changelog.rst)의 6.170.34–6.177.1 항목.
- 고정 커밋: 이전 46ae1a2(태그 v6.170.33과 같음) → 29d9e1d(태그 v6.177.1).

| 버전 | 변경 | 닿는 칸 | 판정 |
|---|---|---|---|
| 6.174.0 | observability가 실험 단계를 벗어났다. 설정 항목 하나로 켜고, 테스트 케이스마다 시간, 커버리지, 인자 표현, 결과를 JSON Lines로 남긴다. 세부 설정 클래스는 아직 안정이 아니다 | F13 JSON 리포트 | ◐ 유지, 표기에서 "실험적"을 뺀다. 테스트 케이스 단위 관측 로그라는 점은 CsCheck의 Tyche JSONL(◐)과 같고, 에이전트가 읽을 실패 결과 리포트는 여전히 아니다 |
| 6.171.0, 6.173.4, 6.176.1 | 커버리지 유도 퍼저(HypoFuzz)를 본체에 합쳤고(MPL-2.0), 전략 구조를 따라 입력을 변이하며, 어느 테스트를 퍼징할지 고르는 방식을 바꿨다 | F10 유도 생성 | ●(target, fuzz) 유지 |
| 6.173.4, 6.176.0 | explain 단계가 "다른 값이어도 된다"는 인자를 전략에서 새로 뽑아 확인하고, 실패에서만 실행된 줄을 첫 줄 하나(와 사용자 코드의 첫 줄)로 줄여 보고한다 | F13' explain | ● 유지 |
| 6.170.37, 6.174.1, 6.175.0 | 문자열과 바이트열 축소를 선택 하나하나처럼 다루고, 문자열 map 결과의 축소를 넓혔다 | F3 축소 | ●(IR) 유지 |
| 6.170.41, 6.177.0 | derandomize에서 실행 중 만든 전략이 실행마다 다른 예를 내던 버그를 고쳤고, derandomize에 seed를 주면 경고한다 | F4 재현, F12 env 설정 | 유지 |
| 6.170.43, 6.177.0 | 예제 DB의 경쟁 조건과, 잘린 항목이 다른 테스트 케이스로 재생되던 버그를 고쳤다 | F5 실패 영속화 | ●(DB) 유지 |
| 6.175.0 | 상태 테스트의 규칙과 불변식에 deadline을 적용한다 | F7 상태/모델 | ● 유지 |
| 6.172.0 | 저수준 API 이름공간(가중 불리언, 컬렉션 크기 제어)을 더했다 | F1 생성기 | ● 유지 |

- 나머지는 버그 수정, 타입 주석, 내부 이름 변경이다.
- 에이전트 지원(F17): `.claude/commands/hypothesis.md`가 v6.177.1에도 그대로 있다(태그의 파일 트리로 확인). ◐ 유지.
- 고유 기능 세 줄(공허한 property 거부, 요구사항 추적, red 증명)과 승인 잠금: 닿는 변경 없음. ○ 유지.

## 2. fast-check 4.11.0 → 5.0.1

분류: permissive(MIT).

- 출처: `packages/fast-check/CHANGELOG.md`(태그 v5.0.1과 v4.11.1), 이전 안내 https://fast-check.dev/docs/migration-guide/from-4.x-to-5.x/. 5.0.0의 비교 기준은 v4.10.1이고, 4.11.0은 5.x의 일부 옵션을 미리 옮긴 출시다. 4.11.1은 난수 생성기 복제 버그 수정 하나다.
- 고정 커밋: 이전 469f5bf(매니페스트 4.11.0) → 7d3b9ca(태그 v5.0.1, 매니페스트 5.0.1).

| 버전 | 변경 | 닿는 칸 | 판정 |
|---|---|---|---|
| 5.0.0 | 동기와 비동기 property를 하나로 합쳤다. 모든 property가 비동기 property처럼 돌고 `assert`는 Promise를 돌려준다 | F15 async | ● 유지 |
| 5.0.0 | `fc.check`를 없앴고, reporter 계열 매개변수를 플러그인으로 옮겼으며, 기본 오류 보고를 공개 API에서 뺐다. 실행 결과 객체는 실패와 중단을 따로 표시한다 | F13 JSON 리포트, F11 러너 | ○(객체), ●(vitest/jest) 유지. 결과는 여전히 객체이고 정해진 JSON 형식이 없다 |
| 5.0.0 | `statistics`가 비동기가 되어 출력 대신 범주별 개수를 돌려주고, 여러 arbitrary를 받는다 | F9 통계 | ◐ 유지. property 실행과 따로 표본을 뽑는 도구이고, 실행 중에 label을 모으지 않는다 |
| 5.0.0 | `unbiased`, `timeout`, 시간 제한 중단, 전역 설정의 훅을 플러그인으로 옮겼다 | F10 유도 생성, F12 env 설정 | ◐(bias), ◐(global) 유지 |
| 5.0.0, 5.0.1 | 문자열로 난수 생성기를 고르던 방식을 없애고 jump 가능한 pure-rand 생성기만 받는다 | F4 재현 토큰 | ●(seed+path) 유지. v5.0.1의 `Parameters.ts`에 `seed`, `path`, `endOnFailure`가 있고, `DefaultReporterPlugin.ts`의 실패 메시지가 `{ seed, path, endOnFailure }`를 그대로 보인다 |
| 5.0.0 | 매개변수 `examples` 변경 없음(v5.0.1 `Parameters.ts`) | F6 명시 예제 | ● 유지 |
| 5.0.0 | 실패 메시지의 Hint가 그대로 있다(v5.0.1 `RunDetailsFormatter.ts`) | F13' explain, F14 헬스 체크 | ◐(hint) 유지 |
| 5.0.0 | 건너뛴 값이 너무 많으면 실패이자 중단으로 보고하고, 실패 없이 시간 제한에 걸린 실행은 기본으로 실패가 아니다 | 공허한 property 거부 | ○ 유지. 공허함을 따로 잡는 장치가 아니다 |
| 4.10.3, 5.0.0 | scheduler 복제본이 같은 순서로 작업을 돌리도록 고쳤다 | F8 병렬·선형화 | ●(scheduler) 유지 |
| 5.0.0 | 문서를 Markdown으로도 제공하고 `AI_POLICY.md`를 더했다. `skills/javascript-testing-expert/SKILL.md`가 v5.0.1에도 있다 | F17 에이전트 지원 | ◐(skill 문서) 유지 |

- 나머지는 arbitrary 세부(문자열 단위 옵션 이름, `iterator`, `dictionary` 제네릭), 런타임 요구(Node 22.12+, ESM 전용), 성능, CI, 문서다.
- `pbt-feature-catalog.md` 4.3절의 "v5 API 이행 중"은 5.0.0 출시로 끝났다. 매트릭스 칸은 아니다.

## 3. SmallCheck 1.2.2와 "exhaustive-v2"

분류: permissive(BSD-3-Clause).

- SmallCheck에는 패키지 저장소 항목이 없어 `reference outdated`가 git 태그에서 최신 버전을 찾는다.
- 상류 태그(2026-12-19): 버전 태그는 `v0.2.1`–`v1.1.5`, `1.1.6`–`1.2.1`이고, 그 밖에 `exhaustive-v1`, `exhaustive-v2`, `testframework-v0.1`, `testframework-v0.1.1`, `testframework-v0.2`가 있다. 1.2.2 태그는 없다.
- Hackage의 최신 정상 버전은 1.2.2이고(https://hackage.haskell.org/package/smallcheck/preferred), 고정 커밋 433ada5는 기본 브랜치의 "Bump version to 1.2.2" 커밋이다. 비교 버전 1.2.2는 최신이다.
- 원인: 도구가 태그 이름에서 처음 나오는 숫자열을 버전으로 읽었다. `exhaustive-v2`는 2.0으로 읽혀 1.2.2보다 높았다. `exhaustive-`, `testframework-`는 이 패키지가 아닌 다른 이름의 태그다.
- 조치: 출시 태그를 "버전 숫자뿐(v 접두 허용)이거나 저장소 이름 뒤에 붙은 버전"으로 좁혔다(`tools/RepoTools/Matrix/MatrixCommands.cs`). 사전 출시 꼬리(-RC1, -alpha1)도 출시가 아니다. 패키지 저장소에서 최신 안정 버전을 고르는 경로와 맞춘 것이다. 고친 뒤 SmallCheck는 1.2.2로 최신이다.
- 칸 변경 없음.

## 4. 결과

- 바뀐 칸: Hypothesis F13 JSON 리포트 `◐(observability, 실험적)` → `◐(observability)`. 판정 기호는 그대로다.
- 비교 버전과 고정 커밋: Hypothesis 6.177.1(29d9e1d), fast-check 5.0.1(7d3b9ca). SmallCheck는 1.2.2 그대로다.
- copyleft 비교 기록(`src/engine/src/*.similarity.md`)은 비교한 Hypothesis 커밋 46ae1a2를 적어 두었다. 그 기록은 그 커밋에 대한 것이고, 다음 비교는 새 고정 커밋에 대해 한다.
