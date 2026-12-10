---
amends: [0015]
scope: product
---

# 미션은 두 층으로 잰다: 버그를 찾는가, 그리고 PBT 자체의 거짓 green을 줄이는가

## 배경

`ADR 0015`는 미션의 증거를 실제 .NET 오픈소스 사례 연구로 내기로 하고, `crit:agent.false-green`을 "Proofmark property가 찾은 버그 중 원저자가 확인하고 고친 수"로 바꿨다(정의 버전 2). 그런데 버그를 찾는 일은 CsCheck 같은 다른 PBT 패키지도 한다. 같은 property를 다른 패키지로 돌려도 같은 버그를 찾을 수 있으므로, 이 지표만으로는 Proofmark였기 때문에 찾았다고 말할 수 없다.

거짓 green은 두 층에 생긴다.

- 예시 테스트의 거짓 green: 예시 테스트는 통과했지만 코드가 틀렸다. 어떤 PBT든 property를 쓰면 이 층의 버그를 찾는다.
- PBT 자체의 거짓 green: property가 통과했지만 아무것도 증명하지 않는다. 어떤 입력에도 참인 property, 생성기가 경계에 닿지 못하는 property, 구현 전에 한 번도 실패하지 않은 property, 고치는 도중에 약해진 property가 그렇다. 다른 PBT 패키지는 이것들도 green으로 통과시킨다.

에이전트에게 PBT를 쓰게 하면 에이전트가 쓴 property가 두 번째 층의 원천이 된다. Proofmark의 세 가지 약속과 고유 기능 셋(공허한 property 거부, red 증명, 약화 탐지)은 이 층을 막으려고 있다. `exp:red-check-value`가 거짓 green 0을 본 것은 첫 번째 층이었고, 두 번째 층은 아직 재지 않았다.

## 결정

- 미션을 두 기준으로 잰다. README의 미션 줄에 둘 다 보인다(`goalMeasures`).
  - `crit:casestudy.bugs`(첫 번째 층): `crit:agent.false-green` 정의 버전 2의 내용을 그대로 옮긴다. 원저자가 확인하고 고친 버그 수, 버그 나이 분포, 명세 조항과 property의 연결률이다. 조항 연결률은 골격의 요구사항 연결로 잴 수 있고, 엔진이 독립 PBT로 완성되는 마일스톤에서 처음 잰다. 어느 마일스톤인지는 기준의 원본(`ssot/release-criteria.json`)이 정한다.
  - `crit:agent.false-green`(두 번째 층, 정의 버전 3): 사례 연구에서 에이전트가 쓴 property 묶음을 Proofmark 관문을 끈 상태와 켠 상태로 돌려, 통과했지만 증거가 되지 못하는 property가 증거로 인정된 수를 비교한다. 관문을 끈 상태는 다른 PBT 패키지와 같은 조건이므로, 차이가 곧 Proofmark의 몫이다. 관문 셋이 모두 갖춰지는 마일스톤에서 잰다(시점은 기준의 원본이 정한다).
- 문턱값은 둘 다 첫 사례 연구 뒤에 상대 규칙으로 정한다.

## 기각한 안

- **버그 찾기 하나로 잰다(`ADR 0015`의 정의 버전 2):** 다른 도구와 구별되지 않는다.
- **같은 property를 CsCheck와 Proofmark로 돌려 비교한다:** 첫 번째 층에서는 두 패키지가 같은 버그를 찾을 가능성이 크고, 차이가 나도 생성기와 탐색 분포의 차이라 미션과 무관하다.

## 결과

- `crit:casestudy.bugs`가 새로 생기고, `crit:agent.false-green`의 정의 버전이 3이 된다(기준선 변경 이유는 기준의 history에 있다).
- 사례 연구 하니스는 관문을 끄고 켜는 스위치가 필요하다. 공허성 관문과 red 증명 관문의 설계가 이 스위치를 전제로 한다.
