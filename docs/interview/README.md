<!-- 생성됨: ssot/interview/ → dotnet tasks.cs -- interview render. 직접 편집하지 마세요. -->
# 인터뷰에서 정한 것

이슈, PR, 커밋, 코드가 `Qn`으로 적은 번호의 질문과 결정입니다. 번호는 에이전트와 메인테이너가 나눈 인터뷰의 질문 번호이고, 라운드가 바뀌어도 이어서 매깁니다.

결정 726개를 주제로 나누었습니다. 지금 유효한 것을 먼저, 바뀌거나 거둔 것을 뒤에 둡니다. 에이전트가 위임으로 정한 것만 모은 목록은 [따로](delegated.md) 있고, 정한 때의 마일스톤으로 모은 [목록](milestones.md)도 있습니다.

- **원문이 아닙니다:** 질문과 결정을 짧게 줄였습니다. Q471까지는 2026-12-20에 대화 기록에서 되살렸고, 대화 기록은 공개하지 않습니다. 되살리지 못한 배경이나 이유는 지어내지 않고 뺐습니다.
- **정한 사람:** 메인테이너가 정한 것은 질문에 직접 답한 것이고, 위임은 메인테이너가 맡긴 범위에서 에이전트가 정한 것입니다. 위임한 번호의 질문은 물은 말이 아니라 무엇을 정했는지를 적은 것입니다.
- **효력:** 결정의 경위입니다. 지금의 규칙은 ADR, `AGENTS.md`, `ssot/`에 있고, 서로 다르면 그쪽이 맞습니다.
- **더하기:** 새 번호로 결정하면 그 결정을 담은 PR에서 `dotnet tasks.cs -- interview add`로 더합니다. 원본은 `ssot/interview/`의 번호마다 한 파일이고(번호 100개마다 폴더 하나), 이 폴더는 거기서 `interview render`로 생성합니다. 파일에서 번호를 새로 인용해도 다시 생성합니다(인용한 파일의 목록이 바뀝니다).

| 주제 | 결정 |
|---|---|
| [미션과 범위](mission.md) | 43 |
| [저장소 운영](repository.md) | 154 |
| [출시와 패키지](release.md) | 36 |
| [증거와 판정](evidence.md) | 178 |
| [생성기와 축소](generators.md) | 13 |
| [CLI와 리포트](cli.md) | 25 |
| [용어](terms.md) | 9 |
| [엔진](engine.md) | 37 |
| [GitHub와 협업](github.md) | 94 |
| [실험과 측정](measurement.md) | 74 |
| [문서와 튜토리얼](docs.md) | 31 |
| [빌드 진단](diagnostics.md) | 32 |

## 미션과 범위

- [Q1](mission.md#q1) 자체 엔진과 협업 계층을 함께 개발
- [Q2](mission.md#q2) 미션의 핵심 강점 세 가지 선정
- [Q3](mission.md#q3) 패키지는 LLM을 호출하지 않음
- [Q26](mission.md#q26) 추적 기능이 생기면 자기 적용 시작
- [Q74](mission.md#q74) 운영 체계를 닫고 제품 식별자로
- [Q117](mission.md#q117) 1.0 범위 공백은 비교표 뒤에 결정
- [Q121](mission.md#q121) 독립 PBT의 최소 기능 규칙
- [Q122](mission.md#q122) 범위 미정 기능 여덟의 배치
- [Q154](mission.md#q154) 자율성과 명세 충분성 기준 추가 시점
- [Q172](mission.md#q172) 미션 지표를 두 층으로 나누기
- [Q175](mission.md#q175) 마일스톤을 미션 증거의 수직 조각으로 정의
- [Q178](mission.md#q178) 첫 마일스톤을 걸어 다니는 골격으로
- [Q230](mission.md#q230) 다음 PR을 첫 제품 코드로
- [Q237](mission.md#q237) 뒤 마일스톤의 빈칸은 자리만 확보
- [Q257](mission.md#q257) 1.0 밖 항목을 세 갈래로 기록
- [Q258](mission.md#q258) 비전을 맨 위에, 미션을 그 아래에
- [Q259](mission.md#q259) 유도 생성과 부가 오라클은 1.0 밖
- [Q260](mission.md#q260) 정체성 층 없이 세 층으로
- [Q261](mission.md#q261) CsCheck Spec 고유 기능은 1.0 밖
- [Q277](mission.md#q277) 약속 2의 문구 바로잡기
- [Q676](mission.md#q676) 성능 목표는 기능 목표와 함께 이룬다 (일부 바뀜: [Q698](mission.md#q698), [Q704](mission.md#q704))
- [Q679](mission.md#q679) 시간은 설치한 proofmark를 바로 부른 때부터 센다 (일부 바뀜: [Q685](mission.md#q685))
- [Q685](mission.md#q685) 백 배의 시간은 명령이 끝날 때까지 센다 (일부 바뀜: [Q696](measurement.md#q696))
- [Q697](mission.md#q697) 기능과 성능과 메모리를 모두 채워야 출시한다 (일부 바뀜: [Q704](mission.md#q704))
- [Q698](mission.md#q698) 기본 기능을 먼저, 성능과 메모리를 다음에 한다
- [Q704](mission.md#q704) 흔한 테스트와 성능을 저마다 뒤의 마일스톤으로 나눈다 (일부 바뀜: [Q709](mission.md#q709), [Q712](mission.md#q712))
- [Q709](mission.md#q709) 흔한 테스트를 v0.1.1로, 파일과 DB를 v0.1.2로, 서버와 웹을 v0.1.3으로
- [Q711](mission.md#q711) 번호 바꾸기를 먼저 내고, 차례에 맞지 않는 이슈 셋을 옮기기
- [Q712](mission.md#q712) v0.1.0에서 속도 조건을 빼고 성능과 메모리를 마지막 0.1.x에 모으기
- [Q713](mission.md#q713) 출시 기준 54개를 모두 다시 보고 지금의 판정에 맞추기
- [Q715](mission.md#q715) v0.1.0의 이슈를 다시 가려 셋을 더하고 하나를 옮기기

바뀌거나 거둔 결정:

- [Q18](mission.md#q18) 사용자 문제에서 시작하는 미션 문장 (바뀜, 지금은 [Q258](mission.md#q258))
- [Q23](mission.md#q23) 튜토리얼로 닫는 마일스톤 순서 (바뀜, 지금은 [Q175](mission.md#q175))
- [Q24](mission.md#q24) 1.0 범위를 정량 체계와 함께 재검토 (바뀜, 지금은 [Q33](measurement.md#q33))
- [Q119](mission.md#q119) 미션과 비전에 측정 지표 붙이기 (바뀜, 지금은 [Q172](mission.md#q172))
- [Q149](mission.md#q149) 미션 재검토 ADR 초안 (바뀜, 지금은 [Q172](mission.md#q172))
- [Q151](mission.md#q151) 0.1 제품 코드의 시작 조건 (거둠)
- [Q157](mission.md#q157) 미션은 유지, 측정 조건에 규모 명시 (바뀜, 지금은 [Q172](mission.md#q172))
- [Q162](mission.md#q162) 미션의 증거를 오픈소스 사례 연구로 (바뀜, 지금은 [Q172](mission.md#q172))
- [Q174](mission.md#q174) 커진 0.6 마일스톤을 셋으로 나눌지 (바뀜, 지금은 [Q175](mission.md#q175))
- [Q222](mission.md#q222) 0.1 제품 작업의 순서 제안 (바뀜, 지금은 [Q230](mission.md#q230))
- [Q254](mission.md#q254) 정체성을 한 문장으로 정하기 (바뀜, 지금은 [Q260](mission.md#q260))
- [Q255](mission.md#q255) 미션을 승인한 요구사항으로 좁히기 (바뀜, 지금은 [Q258](mission.md#q258))

## 저장소 운영

- [Q4](repository.md#q4) AI 사용을 거부한 jqwik 소스 삭제
- [Q12](repository.md#q12) 원본 문서를 모으는 ssot/ 폴더
- [Q13](repository.md#q13) ADR, 폴더 정책, 컴포넌트의 위치 (일부 바뀜: [Q328](repository.md#q328))
- [Q14](repository.md#q14) 에이전트 규칙의 원본은 AGENTS.md
- [Q15](repository.md#q15) 조사 문서는 reference/ 밖에 보관
- [Q16](repository.md#q16) ADR 폴더는 adr/, 번호는 전역 순번
- [Q31](repository.md#q31) 폴더는 함께 바뀌는 것끼리 배치
- [Q37](repository.md#q37) 로드맵 원본은 JSON, 표는 생성
- [Q48](repository.md#q48) 독립 에이전트의 결과물 유사성 검사
- [Q49](repository.md#q49) copyleft 유사성 검사를 상시 규칙으로
- [Q53](repository.md#q53) 식별자 체계의 독립 반박과 판정
- [Q54](repository.md#q54) 식별자 판단 기준과 장기 운영 원칙
- [Q55](repository.md#q55) 실험 폴더는 slug, 날짜는 필드
- [Q57](repository.md#q57) JSON과 문장에서 쓰는 참조 문법
- [Q58](repository.md#q58) 항목 유형 등록부와 용어집 연결
- [Q59](repository.md#q59) 지금 만들 식별자 검사의 범위
- [Q62](repository.md#q62) 큰 원본 파일을 나눌 조건
- [Q63](repository.md#q63) 기준 ID의 범주 접두사 유지
- [Q71](repository.md#q71) ADR은 이유만, 규칙은 강제하는 곳에
- [Q72](repository.md#q72) 검사 범위 확대와 연구 문서의 지위
- [Q73](repository.md#q73) 약속과 튜토리얼의 ID를 slug로
- [Q75](repository.md#q75) 사실 결함 먼저 수정과 스키마 검증
- [Q77](repository.md#q77) 대체·보완 관계는 새 ADR에만
- [Q78](repository.md#q78) ADR 폴더를 하나로 합치기
- [Q79](repository.md#q79) ADR 머리말의 주제와 날짜 제거
- [Q80](repository.md#q80) ADR 초안 이름과 번호 부여 명령
- [Q81](repository.md#q81) ADR 없는 결정에도 이유 표시
- [Q83](repository.md#q83) 검사 규칙마다 실패 사례 두기
- [Q84](repository.md#q84) doctor를 pre-commit hook으로 자동화
- [Q85](repository.md#q85) 되풀이한 문장은 지우고 원본만 남기기
- [Q88](repository.md#q88) 합격선 정정을 새 ADR로 보완
- [Q104](repository.md#q104) 옛 문법 검사를 상한의 예외로
- [Q118](repository.md#q118) 현재 마일스톤의 위치와 닫기 절차
- [Q126](repository.md#q126) 커밋 메시지 형식을 hook으로 검사
- [Q127](repository.md#q127) 커밋 제목 길이의 실패와 경고 기준
- [Q128](repository.md#q128) doctor가 커밋 이력 전체를 검사
- [Q129](repository.md#q129) 기존 커밋 메시지의 이력 다시 쓰기
- [Q134](repository.md#q134) 커밋과 기록을 잇는 증거 꼬리말
- [Q135](repository.md#q135) 증거 꼬리말을 반드시 요구할 경로
- [Q136](repository.md#q136) 테스트 통과를 메시지에 적지 않기
- [Q141](repository.md#q141) hook이 찍는 검증 도장은 뒤로 미룸
- [Q165](repository.md#q165) 보관 태그가 push에 따라 올라가게
- [Q166](repository.md#q166) pre-0.1 닫기와 수락할 초안 ADR
- [Q176](repository.md#q176) 미션에서 마일스톤까지의 사슬을 도구로 검사
- [Q177](repository.md#q177) 마일스톤을 나누는 일곱 기준 채택
- [Q188](repository.md#q188) 결정적 업무 체계를 정의하는 본질 질문
- [Q189](repository.md#q189) 사건의 의무와 ADR 동결을 git에서 계산
- [Q191](repository.md#q191) 동결되는 문서에 마일스톤 배정을 쓰지 않기
- [Q192](repository.md#q192) ADR 초안을 처음 강제하는 커밋에서 수락
- [Q193](repository.md#q193) 마일스톤 닫기 의무를 release check에 넣기
- [Q195](repository.md#q195) copyleft 비교의 증거와 리뷰어 기록
- [Q196](repository.md#q196) doctor가 로컬 git 준비 상태를 확인
- [Q200](repository.md#q200) 거버넌스 상한의 예외로 이번 작업을 인정
- [Q205](repository.md#q205) ADR의 쓸모와 판정이 기대는 범위
- [Q206](repository.md#q206) ADR로 남길 결정의 세 조건
- [Q207](repository.md#q207) ADR 범주를 머리말의 scope로 선언
- [Q208](repository.md#q208) ADR 초안마다 끝나는 사건을 계산
- [Q209](repository.md#q209) ADR 범주의 원본을 JSON 등록부로 이동
- [Q215](repository.md#q215) 리뷰 규칙 17개를 검사와 리뷰로 나누기
- [Q216](repository.md#q216) 동결된 ADR의 용어 검사 제외를 코드로 계산
- [Q218](repository.md#q218) 추적하는 모든 프로젝트를 CI에서 빌드
- [Q219](repository.md#q219) 쓰임 없는 도구 프로젝트는 삭제, 나머지는 수리
- [Q227](repository.md#q227) 첫 마일스톤까지 거버넌스 동결
- [Q228](repository.md#q228) tools/ 편집에 권한 프롬프트 걸기
- [Q229](repository.md#q229) 사고 도구 없이 목록에 한 줄씩 기록
- [Q247](repository.md#q247) PR 제목과 본문 검사는 나중에
- [Q272](repository.md#q272) 동결 중에도 규칙 문장은 수정 가능
- [Q287](repository.md#q287) ADR 수락의 뜻을 하나로 정의
- [Q288](repository.md#q288) 제품 ADR 초안의 증거 항목 필드
- [Q289](repository.md#q289) 마일스톤 크기에 초안 수 함께 보이기
- [Q290](repository.md#q290) 세 ADR 초안의 증거 항목 지정
- [Q291](repository.md#q291) 수락 규칙 수정에 동결 예외 주기
- [Q292](repository.md#q292) 검사 통과용 틀린 값 금지 규칙
- [Q303](repository.md#q303) 마일스톤 시간 예산은 잰 뒤에
- [Q311](repository.md#q311) 마일스톤 날짜는 git에서 계산
- [Q325](repository.md#q325) 코드 블록을 잡는 검사 버그 수정
- [Q328](repository.md#q328) 컴포넌트 폴더를 src, gen, tests로
- [Q329](repository.md#q329) 마일스톤 완료를 가리키는 한 문장
- [Q331](repository.md#q331) 완료 검수의 역할 규칙 새로 안 만들기
- [Q335](repository.md#q335) 테스트와 구현 분리의 적용 범위
- [Q336](repository.md#q336) 나눠 한 일은 메인 에이전트가 커밋 (일부 바뀜: [Q346](repository.md#q346))
- [Q337](repository.md#q337) 테스트 에이전트에게 주는 입력 (일부 바뀜: [Q346](repository.md#q346))
- [Q338](repository.md#q338) API 껍데기는 테스트 에이전트가 작성 (일부 바뀜: [Q346](repository.md#q346))
- [Q339](repository.md#q339) red 뒤 테스트 이의의 판단자 (일부 바뀜: [Q346](repository.md#q346))
- [Q340](repository.md#q340) 빈틈 찾는 역할을 따로 두지 않기 (일부 바뀜: [Q346](repository.md#q346))
- [Q341](repository.md#q341) 유사성 검토를 에이전트 명세로 (일부 바뀜: [Q350](repository.md#q350))
- [Q342](repository.md#q342) 열린 PR #72는 빈틈만 검토
- [Q344](repository.md#q344) 동결 중에는 역할 분리 규칙만
- [Q346](repository.md#q346) 역할 분리 규칙의 수정안 받아들이기
- [Q347](repository.md#q347) 구현은 red 커밋 뒤에만 시작
- [Q348](repository.md#q348) PR #72 빈틈 검토의 입력
- [Q350](repository.md#q350) 유사성 검토 명세는 마일스톤 끝에
- [Q356](repository.md#q356) PR #72를 새 절차로 다시 만들기
- [Q380](repository.md#q380) #50의 빈틈 점검을 멈추는 기준
- [Q395](repository.md#q395) #51의 빈틈 점검을 한 번 더 하고 종료
- [Q399](repository.md#q399) 사용자가 보는 결과는 실제 실행으로 확인
- [Q414](repository.md#q414) AGENTS.md 개선을 두 단계로 진행
- [Q415](repository.md#q415) 에이전트 역할 지시의 원본 위치
- [Q464](repository.md#q464) 로그아웃 대신 저장소 한정 토큰으로 교체
- [Q468](repository.md#q468) 인터뷰 결정을 저장소에 모으기
- [Q473](repository.md#q473) 인터뷰 기록의 자동화를 하는 때 (일부 바뀜: [Q487](repository.md#q487))
- [Q474](repository.md#q474) 인터뷰 기록의 웹 페이지를 두는 곳
- [Q478](repository.md#q478) 인터뷰 기록의 형식
- [Q483](repository.md#q483) 알려진 한계를 잊지 않기
- [Q487](repository.md#q487) 인터뷰 기록의 원본을 출시 전에 만들기
- [Q498](repository.md#q498) 인터뷰 파일의 폴더
- [Q499](repository.md#q499) 마일스톤을 닫기 전의 코드 리뷰
- [Q500](repository.md#q500) 공격과 고침의 되풀이를 끝내기 (일부 바뀜: [Q665](repository.md#q665), [Q719](repository.md#q719))
- [Q502](repository.md#q502) CI에서 커버리지를 재고 합격선은 두지 않는다
- [Q503](repository.md#q503) README에 커버리지 뱃지를 둔다
- [Q651](repository.md#q651) 커버리지는 계측 하나로만 재고, 게시한 점을 다시 재어 바꾼다
- [Q654](repository.md#q654) 이 컴퓨터에서 무거운 일은 한 번에 하나만 돌리고, 에이전트는 넷까지 함께 일한다 (일부 바뀜: [Q655](repository.md#q655))
- [Q655](repository.md#q655) 함께 일하는 에이전트의 수는 정시마다 잰 값으로 정한다
- [Q660](repository.md#q660) 0.1.0은 날짜에 맞추지 않고 완료 조건으로 끝낸다
- [Q661](repository.md#q661) 새 일은 목표에 반드시 필요할 때만 받고, 계속 늘면 목표를 나눈다 (일부 바뀜: [Q665](repository.md#q665))
- [Q662](repository.md#q662) 0.1.0에 새로 받는 일은 틀린 증명과 사용자의 피해뿐이다 (일부 바뀜: [Q665](repository.md#q665))
- [Q665](repository.md#q665) 마일스톤의 원칙은 셋이다
- [Q672](repository.md#q672) 마일스톤의 원칙을 숫자로 본다 (일부 바뀜: [Q677](repository.md#q677))
- [Q677](repository.md#q677) 마일스톤의 숫자는 정할 것이 있을 때만 잰다 (일부 바뀜: [Q680](repository.md#q680))
- [Q680](repository.md#q680) 마일스톤의 숫자는 네 질문에 답하고 정한 일을 함께 적는다
- [Q716](repository.md#q716) 바꾸기 전에 그것을 말하는 자리를 모두 찾는다
- [Q719](repository.md#q719) 공격과 고침의 바퀴는 커밋에서 기계가 센다 (일부 바뀜: [Q721](repository.md#q721))
- [Q721](repository.md#q721) 공격과 고침의 바퀴를 세는 검사는 넣지 않는다
- [Q722](repository.md#q722) 보고를 반박하는 에이전트는 크게 다치는 세 순간에만 부른다

바뀌거나 거둔 결정:

- [Q11](repository.md#q11) 최상위 폴더를 컴포넌트 단위로 분리 (바뀜, 지금은 [Q13](repository.md#q13))
- [Q29](repository.md#q29) 튜토리얼 위치를 포함한 폴더 재설계 (바뀜, 지금은 [Q31](repository.md#q31))
- [Q50](repository.md#q50) 식별자에서 순서·시간·버전 분리 (바뀜, 지금은 [Q54](repository.md#q54))
- [Q51](repository.md#q51) 공통 참조 문법과 종류 목록 (바뀜, 지금은 [Q57](repository.md#q57))
- [Q52](repository.md#q52) 사건의 날짜를 ID에서 뺄지 (바뀜, 지금은 [Q55](repository.md#q55))
- [Q56](repository.md#q56) ADR 번호와 머리말, 수정 규칙 (바뀜, 지금은 [Q79](repository.md#q79))
- [Q64](repository.md#q64) 장기 운영 점검을 마일스톤마다 (바뀜, 지금은 [Q229](repository.md#q229))
- [Q65](repository.md#q65) ADR 파일 이름에서 slug의 지위 (바뀜, 지금은 [Q71](repository.md#q71))
- [Q66](repository.md#q66) ADR 주제 목록을 등록할지 (바뀜, 지금은 [Q79](repository.md#q79))
- [Q67](repository.md#q67) ADR 날짜 필드의 뜻 (바뀜, 지금은 [Q79](repository.md#q79))
- [Q68](repository.md#q68) 작성 중인 ADR의 이름과 번호 (바뀜, 지금은 [Q80](repository.md#q80))
- [Q69](repository.md#q69) ADR 본문의 최소 형식 (바뀜, 지금은 [Q71](repository.md#q71))
- [Q70](repository.md#q70) ADR 번호 빈칸을 안내할지 (바뀜, 지금은 [Q78](repository.md#q78))
- [Q76](repository.md#q76) ADR 본문을 동결하는 시점 (바뀜, 지금은 [Q189](repository.md#q189))
- [Q82](repository.md#q82) 새 규칙의 효과를 독립 검증 (바뀜, 지금은 [Q88](repository.md#q88))
- [Q87](repository.md#q87) 운영 작업의 멈춤 규칙과 홀드아웃 검증 (바뀜, 지금은 [Q227](repository.md#q227))
- [Q112](repository.md#q112) 첫 원격 push와 ADR 동결 시점 (바뀜)
- [Q183](repository.md#q183) 마일스톤 ID를 이름표로 바꾸는 안 철회 (바뀜, 지금은 [Q191](repository.md#q191))
- [Q184](repository.md#q184) ADR을 사건에 따라 수락하는 첫 안 철회 (바뀜, 지금은 [Q192](repository.md#q192))
- [Q185](repository.md#q185) 리뷰 규칙 15개를 한꺼번에 분류하는 안 (바뀜, 지금은 [Q195](repository.md#q195))
- [Q186](repository.md#q186) 다음 행동을 계산하는 status 명령 철회 (바뀜, 지금은 [Q193](repository.md#q193))
- [Q197](repository.md#q197) ADR 범주를 설계 묶음에서 계산하는 안 (바뀜, 지금은 [Q207](repository.md#q207))
- [Q199](repository.md#q199) 남은 리뷰 규칙 열넷을 하나씩 분류 (바뀜, 지금은 [Q215](repository.md#q215))
- [Q220](repository.md#q220) 운영 사고 기록 문서를 바로 만드는 안 철회 (바뀜, 지금은 [Q229](repository.md#q229))
- [Q223](repository.md#q223) 운영 사고 원장을 두는 안 철회 (바뀜, 지금은 [Q229](repository.md#q229))
- [Q224](repository.md#q224) 장기 운영 기준을 사고 원장 위에 재정의 (바뀜, 지금은 [Q229](repository.md#q229))
- [Q225](repository.md#q225) 새 규칙에 사고나 ADR 근거를 요구하는 안 (거둠)
- [Q226](repository.md#q226) 거버넌스 상한을 수치 신호로 바꾸는 안 (바뀜, 지금은 [Q227](repository.md#q227))
- [Q243](repository.md#q243) PR 검사 과제를 운영 문제 목록에 기록 (바뀜, 지금은 [Q247](repository.md#q247))
- [Q286](repository.md#q286) 설계 묶음에서 관계없는 초안 빼기 (바뀜, 지금은 [Q287](repository.md#q287))

## 출시와 패키지

- [Q7](release.md#q7) 패키지와 저장소 이름은 Proofmark
- [Q20](release.md#q20) 저작권자는 The Proofmark Authors
- [Q25](release.md#q25) 출시 기준을 release check로 검사
- [Q111](release.md#q111) NuGet 패키지는 하나로
- [Q213](release.md#q213) 출시 태그는 main의 커밋에만
- [Q234](release.md#q234) NuGet 패키지를 라이브러리와 도구로 분리
- [Q236](release.md#q236) AOT 경고와 llms.txt를 0.1부터 확인
- [Q278](release.md#q278) 태그 push로 시작하고 게시 전 승인
- [Q279](release.md#q279) NuGet 인증은 신뢰 게시로
- [Q280](release.md#q280) 버전은 MinVer로 태그에서 계산
- [Q281](release.md#q281) 0.x도 하이픈 없는 정식 번호로
- [Q282](release.md#q282) 두 언어 출시 노트의 위치와 링크
- [Q283](release.md#q283) NuGet 노트에는 영문 파일을 그대로
- [Q284](release.md#q284) GitHub 릴리스 본문과 첨부 파일
- [Q285](release.md#q285) 출시 노트는 마일스톤 닫는 PR에서
- [Q296](release.md#q296) 소스 생성기를 패키지 하나에 넣기
- [Q320](release.md#q320) 패키지 하나 결정을 적을 곳
- [Q327](release.md#q327) 프로젝트 소개 문장과 패키지 저자
- [Q333](release.md#q333) 마일스톤 ID를 출시 버전과 같게
- [Q334](release.md#q334) 닫힌 사전 마일스톤에 새 태그 더하기
- [Q360](release.md#q360) 간접 참조 프로젝트에도 빌드 설정 전달
- [Q385](release.md#q385) CLI 패키지의 이름과 내는 시점
- [Q455](release.md#q455) InterceptorsNamespaces 설정은 그대로
- [Q467](release.md#q467) 공개 API 전체를 git으로 추적
- [Q469](release.md#q469) 출시 노트 병합에 승인 요구
- [Q476](release.md#q476) 패키지의 소개글
- [Q479](release.md#q479) 출시 노트 자동화의 때
- [Q481](release.md#q481) "증명됨"이 검사한 입력에서만 성립한다는 것을 어디에 적을까?
- [Q488](release.md#q488) 출시 파일을 버전마다 폴더에 두기
- [Q664](release.md#q664) 나눈 마일스톤의 번호는 0.1.1과 0.1.2다
- [Q667](release.md#q667) 번호의 세 자리는 사용자에게 바뀌는 것으로 고른다
- [Q668](release.md#q668) 테스트 도구의 버전은 고정하고 닫을 때 올린다

바뀌거나 거둔 결정:

- [Q5](release.md#q5) 패키지 라이선스로 Apache-2.0 선택 (바뀜)
- [Q6](release.md#q6) 대상은 net11.0 하나와 C# 15 (바뀜, 지금은 [Q105](diagnostics.md#q105))
- [Q332](release.md#q332) release check를 SemVer 태그에 맞추기 (바뀜, 지금은 [Q333](release.md#q333))
- [Q465](release.md#q465) 측정 기록과 출시 노트의 일괄 병합 (거둠)

## 증거와 판정

- [Q8](evidence.md#q8) 요구사항은 EARS 문장과 이름 기반 ID
- [Q60](evidence.md#q60) 제품 식별자는 별도 ADR로 먼저
- [Q86](evidence.md#q86) 기준의 근거 수준과 측정 결과 분리
- [Q91](evidence.md#q91) 재현 토큰에 담을 내용
- [Q92](evidence.md#q92) 회귀 기억 파일과 장기 운영 규칙
- [Q94](evidence.md#q94) [Covers] 리비전 유지와 무마 방지
- [Q95](evidence.md#q95) property ID의 충돌 방지와 stale 판정
- [Q96](evidence.md#q96) suspect 진단의 정의
- [Q97](evidence.md#q97) 제품 식별자 결정을 초안 하나에
- [Q233](evidence.md#q233) 첫 마일스톤에 얇은 증명 판정 기준 추가
- [Q239](evidence.md#q239) "증명 아님"은 통과, 검사 0회는 실패
- [Q265](evidence.md#q265) red 증거를 커밋하는 기록으로 (일부 바뀜: [Q525](evidence.md#q525))
- [Q266](evidence.md#q266) 단언으로 반증된 실패만 red로 (일부 바뀜: [Q528](evidence.md#q528))
- [Q269](evidence.md#q269) 병합된 요구사항을 승인으로
- [Q276](evidence.md#q276) 관문을 끄는 스위치를 공개할지
- [Q384](evidence.md#q384) 결과 파일의 기본 위치와 지난 결과 판정 (일부 바뀜: [Q387](evidence.md#q387))
- [Q387](evidence.md#q387) 이번 실행의 결과만 증거로 세기 (일부 바뀜: [Q504](evidence.md#q504))
- [Q388](evidence.md#q388) 돌지 않은 어셈블리의 결과는 #52에서
- [Q390](evidence.md#q390) 결과 폴더에 쓸 수 없을 때의 처리
- [Q392](evidence.md#q392) 쓸 수 없게 된 폴더의 지난 증거
- [Q394](evidence.md#q394) 출시용 엔진에서 InternalsVisibleTo 제거
- [Q396](evidence.md#q396) 빌드 검사가 막는 범위는 실수까지
- [Q397](evidence.md#q397) 한 실행에서 한 번 실패하면 실패로 유지
- [Q406](evidence.md#q406) 본문 해시가 덮는 코드의 범위
- [Q407](evidence.md#q407) 뜻이 같은 수정도 red 기록을 무효로
- [Q416](evidence.md#q416) 0.1.0에 [Covers]의 최소 연결 포함
- [Q439](evidence.md#q439) 이번 세션의 결과만 증거로 세기
- [Q442](evidence.md#q442) 분석기를 끈 빌드의 결과 거부
- [Q444](evidence.md#q444) proofmark test가 이번 실행을 연다
- [Q448](evidence.md#q448) 중복 ID 검사는 이번 세션만
- [Q472](evidence.md#q472) 구현이 테스트 프로젝트 안에 있어 red 기록이 계속 무효가 되는 사용자를 어떻게 할까?
- [Q475](evidence.md#q475) 구현 뒤에 다시 얻은 red의 표시 (일부 바뀜: [Q528](evidence.md#q528))
- [Q484](evidence.md#q484) 운으로 실패한 것을 red로 세지 않기
- [Q485](evidence.md#q485) 보이지 않는 단언 도우미
- [Q489](evidence.md#q489) 한 세션의 실패는 남는다
- [Q491](evidence.md#q491) 결과가 여럿이면 가장 나쁜 것
- [Q494](evidence.md#q494) red 기록이 덮는 범위
- [Q495](evidence.md#q495) 적게 검사한 통과
- [Q496](evidence.md#q496) 기록한 반례의 재확인
- [Q497](evidence.md#q497) 그대로인 제품 코드
- [Q504](evidence.md#q504) 한 세션 안의 여러 실행
- [Q505](evidence.md#q505) 라이브러리의 ID 얻기
- [Q507](evidence.md#q507) 봉인한 세션
- [Q508](evidence.md#q508) 라이브러리 목록의 키
- [Q509](evidence.md#q509) 다른 명령을 감싸는 판정
- [Q510](evidence.md#q510) red 기록이 지키는 경계 (일부 바뀜: [Q522](evidence.md#q522), [Q525](evidence.md#q525))
- [Q511](evidence.md#q511) 나눠 돌린 CI의 판정
- [Q512](evidence.md#q512) 구현이 정하는 합격선 (일부 바뀜: [Q532](evidence.md#q532))
- [Q516](evidence.md#q516) 실을 수 있는 라이브러리의 원본
- [Q518](evidence.md#q518) 주변 입력과 증명의 증거 (일부 바뀜: [Q522](evidence.md#q522))
- [Q522](evidence.md#q522) 증명됨은 코드에 대한 주장
- [Q523](evidence.md#q523) 코드 주장을 v0.1.0에서 (일부 바뀜: [Q532](evidence.md#q532))
- [Q524](evidence.md#q524) 순차 async의 증명
- [Q525](evidence.md#q525) 판정마다 엔진 stub으로 다시 확인
- [Q526](evidence.md#q526) #189를 병합하지 않음
- [Q527](evidence.md#q527) 기존 코드 고침의 기준도 v0.1.0 (일부 바뀜: [Q529](evidence.md#q529), [Q532](evidence.md#q532))
- [Q528](evidence.md#q528) 약속 3은 거부에 대한 사실
- [Q529](evidence.md#q529) 조항마다 기준을 고름
- [Q530](evidence.md#q530) 약화 탐지를 v0.1.0에 (일부 바뀜: [Q532](evidence.md#q532))
- [Q532](evidence.md#q532) 0.1.0의 범위를 다시 얇게 (일부 바뀜: [Q553](evidence.md#q553))
- [Q534](evidence.md#q534) 지금 소스의 빌드인지 결과물로 확인
- [Q536](evidence.md#q536) stub마다 프로세스 하나
- [Q537](evidence.md#q537) 증명됨의 조건
- [Q538](evidence.md#q538) stub 실행의 바깥 접근
- [Q539](evidence.md#q539) 허락한 곳은 사본에서
- [Q540](evidence.md#q540) 앱 사본을 다음 명령에도 쓰기
- [Q542](evidence.md#q542) 구현이 고쳐 쓰는 파일
- [Q543](evidence.md#q543) 틀린 본문을 한 번만 끄기 (일부 바뀜: [Q577](evidence.md#q577))
- [Q544](evidence.md#q544) 시간을 보는 property (일부 바뀜: [Q615](evidence.md#q615))
- [Q545](evidence.md#q545) 틀린 코드는 몇 메서드만 비운 프로그램 (일부 바뀜: [Q576](evidence.md#q576))
- [Q546](evidence.md#q546) 틀린 코드마다 새 상태 (일부 바뀜: [Q603](evidence.md#q603), [Q608](evidence.md#q608))
- [Q547](evidence.md#q547) 사용자의 테스트와 함께 돌기 (일부 바뀜: [Q581](evidence.md#q581))
- [Q548](evidence.md#q548) 끝나지 않거나 프로세스를 죽이는 property (일부 바뀜: [Q600](evidence.md#q600), [Q602](evidence.md#q602), [Q633](evidence.md#q633))
- [Q549](evidence.md#q549) 같은 프로세스에 띄운 서버
- [Q550](evidence.md#q550) 사용자의 시작 훅과 함께
- [Q553](evidence.md#q553) #268, #269, #273도 0.1.0에
- [Q554](evidence.md#q554) 속도를 푼 뒤에 병합한다
- [Q555](evidence.md#q555) stub이 돌려주는 값 (일부 바뀜: [Q717](evidence.md#q717))
- [Q556](evidence.md#q556) stub 결과의 형식
- [Q562](evidence.md#q562) 그대로 두어도 되는 한계
- [Q564](evidence.md#q564) 가리지 못하는 앱은 원래 파일을 잠근다
- [Q565](evidence.md#q565) 서버 DB는 PostgreSQL부터
- [Q567](evidence.md#q567) 남긴 파일 때문에 틀리는 증명도 0.1.0에서
- [Q568](evidence.md#q568) 무엇을 제품으로 보는가
- [Q569](evidence.md#q569) 출력 폴더 밖에서 불러온 어셈블리
- [Q576](evidence.md#q576) 준비가 틀려서 난 실패
- [Q577](evidence.md#q577) 원래, 틀림, 원래의 차례로 견준다 (일부 바뀜: [Q601](evidence.md#q601))
- [Q578](evidence.md#q578) 여러 번 불리는 property
- [Q580](evidence.md#q580) property마다 볼 수 있는 것을 미리 읽는다
- [Q581](evidence.md#q581) 차례를 지킬 수 없는 호스트는 띄우지 않는다
- [Q582](evidence.md#q582) 약한 property의 시험 기준
- [Q584](evidence.md#q584) 손으로 쓴 stub을 돌리는 시험 틀
- [Q585](evidence.md#q585) 느리고 매번 달라지는 property의 되풀이 (일부 바뀜: [Q683](evidence.md#q683))
- [Q586](evidence.md#q586) 다른 테스트가 도중에 멈춘 때의 실패
- [Q593](evidence.md#q593) 엔진이 다시 돌린 준비 코드가 막혔을 때
- [Q594](evidence.md#q594) 이름 찾기와 새 프로세스 API를 막는 기준
- [Q596](evidence.md#q596) 틀린 프로그램을 버릴 때의 정리
- [Q597](evidence.md#q597) 판정하는 동안 테스트 도구가 프로세스를 끝내려 할 때
- [Q599](evidence.md#q599) 두 번 해도 같은 property의 증명
- [Q600](evidence.md#q600) 끝나지 않는 사례를 끊는 세 길
- [Q601](evidence.md#q601) 첫 실행에서 거부한 것은 바로 견준다
- [Q602](evidence.md#q602) 죽은 호스트가 적은 거부
- [Q603](evidence.md#q603) 환경 변수와 현재 폴더도 되돌린다
- [Q606](evidence.md#q606) 탐색 모드의 seed를 세션에서 정한다 (일부 바뀜: [Q689](evidence.md#q689))
- [Q607](evidence.md#q607) 까닭이 여럿이면 그 property를 끝낸 것을 말한다
- [Q608](evidence.md#q608) 늘 막히는 정적 생성자는 런타임에 맡긴다
- [Q612](evidence.md#q612) 시간 표는 GitHub의 컴퓨터에서 잰다
- [Q613](evidence.md#q613) 나중에 불리는 람다도 틀리게 만든다 (일부 바뀜: [Q694](evidence.md#q694))
- [Q614](evidence.md#q614) 막힌 서버는 사본을 만들 수 있을 때만 허락하라고 한다
- [Q615](evidence.md#q615) 같은 시간을 들여도 실패하면 거부로 센다
- [Q616](evidence.md#q616) 두 표에 따라 새 방식으로 계속 만든다
- [Q620](evidence.md#q620) 바깥에 닿는 호출의 표는 하나다
- [Q621](evidence.md#q621) 사용자 코드는 늘 제 경로를 본다
- [Q622](evidence.md#q622) 명령이 받는 설정만 권한다
- [Q623](evidence.md#q623) 보낸 폴더 안에는 기호 링크를 만들지 못한다
- [Q624](evidence.md#q624) 쓸 수 있는 빈 값으로 틀리게 한다 (일부 바뀜: [Q646](evidence.md#q646))
- [Q625](evidence.md#q625) 제품의 Task는 두 실행에서 똑같이 감싼다
- [Q627](evidence.md#q627) 덧붙는 틀린 코드는 필요한 property에서만 센다
- [Q630](evidence.md#q630) 링크를 보거나 지우는 것은 링크 자신의 일로 본다
- [Q632](evidence.md#q632) 드문 파일 목록 호출을 한계로 두지 않는다
- [Q633](evidence.md#q633) 느린 사례는 원래 코드에서 재어 본 뒤에 끊는다 (일부 바뀜: [Q635](evidence.md#q635), [Q648](evidence.md#q648))
- [Q634](evidence.md#q634) 리플렉션으로 여는 파일은 넘긴 설정을 보고 막는다
- [Q635](evidence.md#q635) 통과만 하며 오래 걸리는 것은 30초에서 멈춘다
- [Q636](evidence.md#q636) 판정은 새 방식(PR #294)으로 한다
- [Q637](evidence.md#q637) 웹 앱은 명령을 기계어로 컴파일하고, 코어가 적으면 프로세스를 하나로 줄인다
- [Q638](evidence.md#q638) 깊은 재귀: 답을 바꾸는 일을 따로 떼고, 스택을 키운다
- [Q639](evidence.md#q639) stub 실행에서 기호 링크는 링크로 옮긴다
- [Q640](evidence.md#q640) 등록은 생성기가, 다시 보기는 분석기가 한다
- [Q641](evidence.md#q641) 생성된 코드는 이름만 알리고 판정은 바꾸지 않는다
- [Q642](evidence.md#q642) Visual Studio의 테스트 실행에서도 분석기를 돌린다
- [Q644](evidence.md#q644) `dynamic` 부름은 값을 보고 가른다
- [Q645](evidence.md#q645) 판정하는 조각은 단위 시험과 같은 바이트로 확인한다
- [Q646](evidence.md#q646) 기다림을 맡은 멤버는 이미 끝난 틀린 답을 준다
- [Q647](evidence.md#q647) `out`으로 받은 빈 물건은 돌려준 값과 같게 다룬다
- [Q648](evidence.md#q648) 제 한도를 둘 수 있는 테스트만 12초까지 기다린다
- [Q649](evidence.md#q649) 형식을 모르는 값을 이름 없이 쓰면 테스트 프로젝트 전체를 해시에 넣는다 (일부 바뀜: [Q652](evidence.md#q652))
- [Q650](evidence.md#q650) 엔진에 묻는 자리는 빌드에 맞춘다
- [Q652](evidence.md#q652) 도구가 `obj/`에 쓴 소스는 `using`만 전체 요약에 넣는다
- [Q653](evidence.md#q653) Windows 밖에서는 끝나지 않는 사례를 강제로 끊지 않는다
- [Q656](evidence.md#q656) 깨우는 예외에서는 엔진의 알림이 아무것도 기다리지 않는다
- [Q658](evidence.md#q658) 새 판정은 테스트의 종류별로 나눠 켠다 (일부 바뀜: [Q663](evidence.md#q663))
- [Q663](evidence.md#q663) 걸어 다니는 골격을 테스트의 종류로 셋으로 나눈다
- [Q666](evidence.md#q666) 아직 다루지 않는 property는 남은 작업(2)으로 알린다
- [Q669](evidence.md#q669) 틀린 코드의 프로세스에서는 테스트 프레임워크를 시작하지 않는다
- [Q670](evidence.md#q670) 준비 코드가 있는 클래스의 property만 뺀다
- [Q673](evidence.md#q673) 계산만 하는 property는 틀린 코드마다 새 프로세스에서 부른다 (일부 바뀜: [Q687](evidence.md#q687))
- [Q674](evidence.md#q674) 순서와 시간이 보이는 property는 첫 마일스톤에서 고르지 않는다 (일부 바뀜: [Q692](evidence.md#q692))
- [Q683](evidence.md#q683) 우연한 증명은 값이 언제 정해지는지로 갈라 막는다
- [Q684](evidence.md#q684) 두 테스트로 나눠 쓴 정렬도 첫 마일스톤에서 증명한다 (일부 바뀜: [Q686](evidence.md#q686))
- [Q686](evidence.md#q686) 더하는 틀린 코드는 받은 값에서 셈한 엉뚱한 답으로 한다 (일부 바뀜: [Q714](evidence.md#q714))
- [Q687](evidence.md#q687) 끊긴 실행은 거부로 세지 않을 뿐이고 property를 빼지 않는다
- [Q688](evidence.md#q688) 예외로 끝난 사례는 지나가고 단언으로 떨어지는 사례를 찾는다
- [Q689](evidence.md#q689) 탐색 모드의 판정은 첫 실행이 적은 seed로 한다
- [Q690](evidence.md#q690) 스택의 바닥에 닿은 실행은 거부로 세지 않는다
- [Q691](evidence.md#q691) 어느 프로젝트를 틀리게 했는지 앱마다 알린다
- [Q692](evidence.md#q692) 생성자가 띄운 일은 막지 않고, 때가 되면 취소되는 토큰만 막는다
- [Q694](evidence.md#q694) 생성자에만 있는 규칙도 첫 마일스톤에서 증명한다
- [Q701](evidence.md#q701) 계산만 하는 .NET은 한계로 적지 않고 연다
- [Q705](evidence.md#q705) .NET의 공개 멤버는 전수 표로 한 번에 나누고 v0.1.3에 둔다
- [Q706](evidence.md#q706) 엉뚱한 답을 내는 메서드는 원래 제 필드에 쓰던 것만 상태도 바꾼다 (일부 바뀜: [Q714](evidence.md#q714))
- [Q707](evidence.md#q707) .NET의 새 버전은 표로, 읽을 수 없는 코드는 선언으로 넓힌다
- [Q714](evidence.md#q714) 엉뚱한 답은 제품의 객체를 만들지도 바꾸지도 않는다
- [Q717](evidence.md#q717) 만들 수 있으면 빈 물건, 끝까지 null이면 거부가 아니다
- [Q720](evidence.md#q720) 제품의 객체를 만들지 않는 대가를 v0.1.0에서 받아들인다
- [Q723](evidence.md#q723) 거부를 증거로 세는 규칙을 모양마다 고치지 않고 다시 정한다
- [Q724](evidence.md#q724) 판정 방식보다 "증명됨"의 정의를 먼저 정한다
- [Q726](evidence.md#q726) 요구사항 말고는 승인을 요구하지 않고 질문은 많아야 하나로 한다

바뀌거나 거둔 결정:

- [Q90](evidence.md#q90) property ID의 기본값과 고정 방법 (바뀜, 지금은 [Q268](engine.md#q268))
- [Q440](evidence.md#q440) 세션 없는 리포트는 로컬 보기 (바뀜, 지금은 [Q444](evidence.md#q444))
- [Q441](evidence.md#q441) 나눠 돌린 실행의 판정 단위 (바뀜, 지금은 [Q511](evidence.md#q511))
- [Q506](evidence.md#q506) 본문마다 red 기록 (바뀜, 지금은 [Q525](evidence.md#q525))
- [Q513](evidence.md#q513) 해시가 따르는 규칙 (바뀜, 지금은 [Q525](evidence.md#q525))
- [Q514](evidence.md#q514) 테스트 데이터 파일 (바뀜, 지금은 [Q525](evidence.md#q525))
- [Q515](evidence.md#q515) 해시를 구하는 자리 (바뀜, 지금은 [Q525](evidence.md#q525))
- [Q517](evidence.md#q517) 증명에 쓰는 실행의 단위 (바뀜, 지금은 [Q522](evidence.md#q522))
- [Q519](evidence.md#q519) 기계 갈래 지점을 찾는 법 (바뀜, 지금은 [Q522](evidence.md#q522))
- [Q520](evidence.md#q520) 프로세서 수 (바뀜, 지금은 [Q522](evidence.md#q522))
- [Q521](evidence.md#q521) 증명됨의 기계 범위 (바뀜, 지금은 [Q522](evidence.md#q522))

## 생성기와 축소

- [Q9](generators.md#q9) 선택 기록을 줄이는 축소 방식
- [Q22](generators.md#q22) 생성기 작성 방식 결정을 로드맵 뒤로
- [Q98](generators.md#q98) 생성기 하나에 명령형과 LINQ 함께
- [Q100](generators.md#q100) 축소 구간은 자동으로, API에서는 숨김
- [Q101](generators.md#q101) 생성기 API는 튜토리얼로 확인 뒤 확정
- [Q168](generators.md#q168) API 요약과 이름 원칙을 0.1에 반영
- [Q295](generators.md#q295) 실험 축소기를 새로 쓰기
- [Q446](generators.md#q446) 축소 중 같은 실패로 볼 조건
- [Q447](generators.md#q447) 축소가 상한에 닿았음을 알리기
- [Q449](generators.md#q449) 처음 찾은 실패도 함께 보이기
- [Q450](generators.md#q450) 실패 메시지는 첫 줄만 비교
- [Q452](generators.md#q452) 뽑은 값의 이름 API는 미루기
- [Q453](generators.md#q453) 소수(decimal) 생성기는 미루기

## CLI와 리포트

- [Q10](cli.md#q10) 협업 계층은 CLI부터 제공
- [Q93](cli.md#q93) 실행 ID 없이 실패 서명으로 부르기
- [Q110](cli.md#q110) 실패 메시지의 순서와 내용
- [Q232](cli.md#q232) 증명 판정과 리포트는 얇은 CLI가 담당 (일부 바뀜: [Q541](cli.md#q541))
- [Q267](cli.md#q267) JSON 리포트에는 결정적인 값만
- [Q383](cli.md#q383) red 기록이 생기기 전의 종료 코드 0
- [Q391](cli.md#q391) 기본과 다른 seed를 결과에 표시
- [Q393](cli.md#q393) 열거하지 않은 시퀀스의 형식 이름 제외
- [Q401](cli.md#q401) red 기록은 --record를 줄 때만 쓰기
- [Q403](cli.md#q403) 관문을 끈 실행에 실패가 있으면 1
- [Q410](cli.md#q410) red가 없는 property의 다음 할 일 안내
- [Q425](cli.md#q425) 돌지 않은 property에도 covers 표시
- [Q490](cli.md#q490) 돌지 않은 property도 리포트에
- [Q492](cli.md#q492) 판정을 흐리는 인자
- [Q533](cli.md#q533) CLI 출력의 인코딩
- [Q541](cli.md#q541) VSTest를 지원하지 않음
- [Q579](cli.md#q579) 증명하지 않은 까닭의 이름 (일부 바뀜: [Q604](cli.md#q604))
- [Q587](cli.md#q587) 멈춘 stub 호스트를 알아보는 기준
- [Q589](cli.md#q589) 사본을 뜰 때까지 테스트를 붙잡기
- [Q590](cli.md#q590) 되풀이할 때 부를 테스트
- [Q592](cli.md#q592) 프로세스를 나열하는 앱이 있을 때
- [Q595](cli.md#q595) CLI가 스레드를 쓰는 방법
- [Q604](cli.md#q604) 호스트를 죽이지 않은 예외의 까닭
- [Q605](cli.md#q605) stub 실행에 없는 옛 파일을 말한다
- [Q682](cli.md#q682) 보통 테스트는 답을 보인 뒤에 이어서 돌린다 (일부 바뀜: [Q685](mission.md#q685))

## 용어

- [Q17](terms.md#q17) 용어집 원본을 JSON으로 관리
- [Q47](terms.md#q47) clean-room을 독립 구현으로 정정
- [Q179](terms.md#q179) 스프린트 대신 마일스톤이라는 말을 유지
- [Q180](terms.md#q180) 용어집에 마일스톤과 증분의 대응을 기록
- [Q264](terms.md#q264) [Proposition], property, 특성의 구분
- [Q409](terms.md#q409) 실행 결과는 outcome, 판정은 verdict
- [Q411](terms.md#q411) #52에서 만든 이름을 출시 전에 수정
- [Q412](terms.md#q412) 나머지 용어 정리는 이슈 하나로 모으기

바뀌거나 거둔 결정:

- [Q256](terms.md#q256) "명제"를 property의 이름으로만 쓸지 (바뀜, 지금은 [Q264](terms.md#q264))

## 엔진

- [Q19](engine.md#q19) 엔진은 테스트 프레임워크와 무관
- [Q107](engine.md#q107) property 진입점은 속성과 Prop.Check
- [Q108](engine.md#q108) 기본 seed는 property ID의 해시
- [Q109](engine.md#q109) 실행 예산 기본값은 가설로
- [Q169](engine.md#q169) 상태·병렬 PBT 글의 연구 노트
- [Q170](engine.md#q170) 상태 테스트의 모델로 fake를 검토
- [Q173](engine.md#q173) Coyote를 참조 소스에 추가
- [Q235](engine.md#q235) 취소 토큰 자리와 호스트 병렬 실행 명시
- [Q238](engine.md#q238) 특성 이름을 [Proposition]으로
- [Q262](engine.md#q262) Spec을 설계의 비교 기준으로
- [Q268](engine.md#q268) 메서드 하나에 Prop.Check 하나
- [Q294](engine.md#q294) 0.1 엔진을 짓는 순서
- [Q297](engine.md#q297) 엔진 테스트는 MSTest 하나로
- [Q351](engine.md#q351) property ID를 interceptor로 넘기기
- [Q354](engine.md#q354) ID의 매개변수 형식 표기법
- [Q358](engine.md#q358) ID 전달 방식을 진입점 ADR 초안에 기록
- [Q359](engine.md#q359) interceptor가 부를 엔진 진입점의 공개 방식
- [Q362](engine.md#q362) ID에 제네릭 형식 매개변수를 적는 방법
- [Q428](engine.md#q428) 실행 중에 async void 본문 잡기
- [Q435](engine.md#q435) 세는 문맥이 원래 문맥을 감싸기
- [Q437](engine.md#q437) async void를 세는 문맥의 책임 범위
- [Q443](engine.md#q443) async void 자신의 예외만 잡기
- [Q451](engine.md#q451) 실패 스택에서 엔진 프레임 숨기기
- [Q456](engine.md#q456) NUnit 때문에 어댑터를 두지 않기
- [Q457](engine.md#q457) 본문 안 NUnit 경고는 표시하지 않기
- [Q459](engine.md#q459) 본문의 단언은 NUnit 횟수에서 제외
- [Q460](engine.md#q460) 본문 안 NUnit 첨부 파일은 버리기
- [Q461](engine.md#q461) 기록을 떼어 놓을 수 없는 NUnit
- [Q462](engine.md#q462) 먼저 시작한 스레드의 단언은 한계로
- [Q463](engine.md#q463) 버린 사례에서 삼킨 실패도 버리기
- [Q477](engine.md#q477) 소수 계산의 보장 범위를 언제 코드로 만들까?
- [Q482](engine.md#q482) 엔진의 기본값(사례 100개, 경계값 비율 10%, 선택 한도 8192)을 0.1.0 전에 바꿀까?
- [Q531](engine.md#q531) 기본 사례 수 500
- [Q671](engine.md#q671) 요구사항을 잇는 특성은 [Requirement]다

바뀌거나 거둔 결정:

- [Q171](engine.md#q171) 병렬 테스트를 상태 테스트와 함께 계획 (바뀜, 지금은 [Q175](mission.md#q175))
- [Q231](engine.md#q231) 진입점 이름 [Property]를 바꾸기로 결정 (바뀜, 지금은 [Q238](engine.md#q238))
- [Q438](engine.md#q438) async void를 본 사례의 콜백 예외 삼키기 (바뀜, 지금은 [Q443](engine.md#q443))

## GitHub와 협업

- [Q21](github.md#q21) 커밋은 Conventional Commits와 일곱 규칙
- [Q38](github.md#q38) 제품 코드 전에 첫 커밋 생성
- [Q164](github.md#q164) 원저자에게 버그를 보고하는 원칙
- [Q190](github.md#q190) pre-commit과 CI를 바른 대상에 세우기
- [Q201](github.md#q201) 판정과 기록이 브랜치에 기대지 않는 원칙
- [Q202](github.md#q202) 브랜치 이름은 규칙 없이 짧은 slug로
- [Q203](github.md#q203) 해시를 지키는 병합 커밋 방식 선택
- [Q204](github.md#q204) 병합하거나 닫은 브랜치는 바로 삭제
- [Q210](github.md#q210) 남은 브랜치를 남은 일로 계산
- [Q211](github.md#q211) CI가 필수 검사를 모두 부르는지 확인
- [Q212](github.md#q212) 브랜치 보호를 관리자에게도 적용
- [Q214](github.md#q214) 병합의 결정과 실행을 분리
- [Q217](github.md#q217) GitHub 설정을 원본으로 두고 대조
- [Q245](github.md#q245) PR 본문은 묶음 전체의 요약
- [Q246](github.md#q246) 병합 커밋에 PR 제목과 본문을 담기
- [Q248](github.md#q248) 병합한 PR #1\~#3 본문은 그대로
- [Q250](github.md#q250) PR 본문 끝에 Co-Authored-By 두기
- [Q251](github.md#q251) PR 구획 이름은 ## 제목으로
- [Q252](github.md#q252) PR 본문은 언제나 네 구획 모두
- [Q253](github.md#q253) 배경은 문단, 나머지는 목록
- [Q271](github.md#q271) "커밋해 줘"가 허락하는 범위
- [Q293](github.md#q293) 열린 PR #22\~#26의 병합 순서
- [Q298](github.md#q298) 0.1 중에 할 GitHub 운영의 범위
- [Q299](github.md#q299) 계획의 원본은 저장소 JSON
- [Q300](github.md#q300) GitHub 마일스톤의 대응과 형식
- [Q301](github.md#q301) PR에 마일스톤 달고 진척은 도구로 (일부 바뀜: [Q316](github.md#q316))
- [Q304](github.md#q304) GitHub 운영 조사를 문서로 남기기
- [Q305](github.md#q305) PR 마일스톤은 열 때 손으로 달기
- [Q306](github.md#q306) 이슈 폼 둘과 빈 이슈 허용
- [Q307](github.md#q307) 이슈 라벨을 넷으로 줄이기
- [Q308](github.md#q308) 보안 취약점의 비공개 신고 경로
- [Q309](github.md#q309) 바깥 사람이 읽는 글의 언어
- [Q310](github.md#q310) GitHub Project 하나와 내장 자동화
- [Q312](github.md#q312) 마일스톤 영어 이름의 원본
- [Q313](github.md#q313) 마일스톤의 일을 이슈로 미리 정의
- [Q314](github.md#q314) 도중에 생긴 일을 넣는 조건
- [Q315](github.md#q315) PR 하나에 이슈 하나
- [Q316](github.md#q316) 진척은 이슈 보기에서 읽기
- [Q317](github.md#q317) 이슈 운영 규칙을 담을 PR
- [Q318](github.md#q318) 0.1 이슈 목록의 구조와 순서
- [Q321](github.md#q321) ADR 수락 PR을 결정마다 하나씩
- [Q322](github.md#q322) 이슈 완료 조건을 체크리스트로
- [Q323](github.md#q323) 이슈에 목표 라벨 다섯 더하기
- [Q324](github.md#q324) 병합 요청 전 완료 조건 검수
- [Q343](github.md#q343) 역할 분리 변경의 이슈와 PR
- [Q345](github.md#q345) 목표 없는 운영 PR에 마일스톤 안 달기
- [Q357](github.md#q357) 역할 분리 규칙 PR #74 먼저 병합
- [Q382](github.md#q382) 남은 진단 빈틈을 #38의 하위 이슈로
- [Q398](github.md#q398) 세 이슈에 실제 실행 확인 조건 추가
- [Q400](github.md#q400) #52에서 증거 수용의 방어를 분리
- [Q404](github.md#q404) 긴 이슈 본문을 줄이고 병합한 PR은 유지
- [Q405](github.md#q405) 본문을 간결하게 쓰는 규칙 추가
- [Q408](github.md#q408) #64는 마일스톤 없이 두기
- [Q470](github.md#q470) 승인이 필요한 파일의 범위
- [Q471](github.md#q471) PR을 main에 맞추는 때
- [Q486](github.md#q486) 에이전트가 위임으로 정한 결정을 메인테이너가 병합 전에 보게 할까?
- [Q535](github.md#q535) 약속이 바뀐 PR에 승인 요구
- [Q552](github.md#q552) 결정은 정한 날 기록한다
- [Q557](github.md#q557) Project 보기의 이름
- [Q559](github.md#q559) 이슈의 마일스톤은 만들 때 정한다
- [Q560](github.md#q560) 끝나지 않은 일도 GitHub에
- [Q561](github.md#q561) 완료 조건은 이슈를 만들 때 정한다
- [Q563](github.md#q563) 이슈의 상태와 Project의 상태
- [Q566](github.md#q566) 승인을 묻는 대신 에이전트가 정한다
- [Q572](github.md#q572) 매시간 정시에 재서 보고한다
- [Q573](github.md#q573) 쌓은 PR은 0.1.0에서 쓰지 않는다
- [Q574](github.md#q574) 빌드되는 부분부터 빌드하고 시험한다
- [Q575](github.md#q575) 회고는 찾은 자리에서 적는다
- [Q583](github.md#q583) 창을 띄울 수 있는 시험은 CI에서만
- [Q588](github.md#q588) PR #274와 PR #294를 병합하는 차례 (일부 바뀜: [Q591](github.md#q591))
- [Q591](github.md#q591) 커진 PR을 나눠 병합하기 (일부 바뀜: [Q609](github.md#q609))
- [Q598](github.md#q598) 시험에 쓰는 테스트 도구의 판
- [Q609](github.md#q609) #294를 지금부터 나눠 병합한다 (일부 바뀜: [Q618](github.md#q618), [Q631](github.md#q631))
- [Q610](github.md#q610) Mac을 하루 못 받으면 Intel Mac으로 바꾼다
- [Q611](github.md#q611) 시험 하나가 떨어져도 CI의 남은 단계를 돌린다
- [Q618](github.md#q618) 꺼 둔 조각은 찾은 문제를 남기고 병합한다 (일부 바뀜: [Q662](repository.md#q662))
- [Q619](github.md#q619) 만드는 중인 코드는 GitHub에서 나눠 시험한다 (일부 바뀜: [Q629](github.md#q629))
- [Q626](github.md#q626) 같은 실행은 스무 번까지만 다시 청한다
- [Q628](github.md#q628) CLI 시험을 Windows와 Linux에서만 나눈다
- [Q629](github.md#q629) PR에 올리기 전에 Intel Mac에서도 돌린다
- [Q631](github.md#q631) PostgreSQL 코드를 막는 조각에 함께 넣는다
- [Q643](github.md#q643) 끝난 구현은 바로 PR로 열고, 에이전트는 맡은 일이 끝나면 끝낸다
- [Q657](github.md#q657) PR #324는 맞는 부분만 먼저 병합하고, `await`의 나머지는 #313에 남긴다
- [Q659](github.md#q659) 진행하는 PR은 셋까지만 두고, 병합할 수 있는 것을 먼저 병합한다
- [Q695](github.md#q695) 판정의 시험을 따로 떼어 나란히 돌린다
- [Q718](github.md#q718) 재공격에서 나온 문제는 꺼 둔 조각의 병합을 막지 않는다

바뀌거나 거둔 결정:

- [Q198](github.md#q198) 브랜치와 PR로 올리는 첫 제안 철회 (바뀜, 지금은 [Q201](github.md#q201))
- [Q240](github.md#q240) PR 템플릿 파일을 둘지 (바뀜, 지금은 [Q245](github.md#q245))
- [Q241](github.md#q241) PR 본문을 비우고 제목만 규칙으로 (바뀜, 지금은 [Q245](github.md#q245))
- [Q242](github.md#q242) PR의 무엇이 원본인지 문서에 적기 (바뀜, 지금은 [Q245](github.md#q245))
- [Q244](github.md#q244) 병합한 PR #1\~#3 본문을 둘지 (바뀜, 지금은 [Q248](github.md#q248))
- [Q249](github.md#q249) PR 본문을 네 구획으로 나누기 (바뀜, 지금은 [Q251](github.md#q251))
- [Q302](github.md#q302) GitHub 이슈를 입력 창구로 쓰기 (바뀜, 지금은 [Q313](github.md#q313))
- [Q466](github.md#q466) #128과 #135를 에이전트가 병합할지 (거둠)

## 실험과 측정

- [Q32](measurement.md#q32) 재현할 수 없는 측정만 출시 때 기록
- [Q33](measurement.md#q33) 장기 운영을 고려한 정량 기준 체계
- [Q34](measurement.md#q34) 주문 서비스 예제와 에이전트 평가 분리
- [Q35](measurement.md#q35) LLM 페르소나는 지식과 능력 두 축
- [Q41](measurement.md#q41) 축소 실험 먼저, red 검사 실험은 준비
- [Q42](measurement.md#q42) 축소 실험의 가설과 반증 조건 확정
- [Q43](measurement.md#q43) 라이선스 없는 축소 과제는 인용만
- [Q44](measurement.md#q44) 축소 실험 중 외부 소스 열람 금지
- [Q45](measurement.md#q45) 설계 노트 커밋과 축소기 구현 시작
- [Q46](measurement.md#q46) red 검사 실험은 설계만 병행
- [Q61](measurement.md#q61) 결함이 드러난 축소 실험의 판정
- [Q120](measurement.md#q120) 가치 가설 실험을 제품 코드보다 먼저
- [Q123](measurement.md#q123) 러너와 헬스 체크의 출시 기준 추가
- [Q124](measurement.md#q124) 파일럿에서 공개 변이 단계 제외
- [Q125](measurement.md#q125) 시험 실행 4회로 사용량 재기
- [Q132](measurement.md#q132) 어려운 과제의 보정 실행 먼저
- [Q133](measurement.md#q133) 바뀐 실험 설계의 사전 등록
- [Q137](measurement.md#q137) 실험 실행 기록을 저장소에 커밋
- [Q140](measurement.md#q140) 에이전트가 쓴 테스트 종류의 기록
- [Q142](measurement.md#q142) 실험 질문을 발견과 비교로 나누기
- [Q143](measurement.md#q143) 과제를 거짓 green의 원인별로 구성
- [Q144](measurement.md#q144) 비교 조건을 오라클의 독립성으로 변경
- [Q145](measurement.md#q145) 발견 단계 먼저, 0건도 결과로 인정
- [Q146](measurement.md#q146) 거짓 green 판정의 세 갈래 기록
- [Q147](measurement.md#q147) 미커밋 실험 작업을 한 커밋으로 묶기
- [Q153](measurement.md#q153) 세 주장의 판정 규칙을 미리 고정
- [Q155](measurement.md#q155) 방법 비교 실험을 세 조건으로
- [Q156](measurement.md#q156) red 검사 실험 판정과 범위 기록
- [Q161](measurement.md#q161) 만든 과제로 하는 가설 실험 중단
- [Q163](measurement.md#q163) 첫 사례 연구는 명세 있는 라이브러리
- [Q167](measurement.md#q167) 끝난 red 검사 실험의 보관
- [Q194](measurement.md#q194) LLM 실행 장치를 공용 도구로 분리
- [Q263](measurement.md#q263) 비전의 직접 측정은 0.2 뒤에 재검토
- [Q270](measurement.md#q270) 측정 결과를 기록하는 절차
- [Q274](measurement.md#q274) 첫 사례 연구는 기준선으로
- [Q275](measurement.md#q275) 사례 연구 대상은 격리해 빌드
- [Q319](measurement.md#q319) 결정성 측정의 OS를 필수 검사로
- [Q330](measurement.md#q330) 측정 장비가 판정 줄까지 출력
- [Q349](measurement.md#q349) 역할 분리 효과는 빈틈 수만 세기
- [Q431](measurement.md#q431) 결정성을 비교할 두 런타임
- [Q432](measurement.md#q432) OS별 결과를 한 잡에서 비교
- [Q433](measurement.md#q433) 다른 OS의 재현을 고정 토큰으로 확인
- [Q436](measurement.md#q436) 실제 xUnit과 MSTest로 결정성 재기
- [Q445](measurement.md#q445) 축소 과제를 제품 기본값으로 재기
- [Q480](measurement.md#q480) 최소 반례 기준의 문턱
- [Q675](measurement.md#q675) 판정을 백 배 빠르게 한다 (일부 바뀜: [Q696](measurement.md#q696))
- [Q678](measurement.md#q678) 측정 기록은 커밋으로 식별하고 조건을 모두 적는다
- [Q681](measurement.md#q681) 커밋마다 속도를 저절로 견주는 일은 v0.1.1에서 한다
- [Q693](measurement.md#q693) 켠 뒤 첫 번째 부름도 백 배로 센다 (일부 바뀜: [Q696](measurement.md#q696), [Q700](measurement.md#q700))
- [Q696](measurement.md#q696) 시간 목표는 사람이 느끼는 시간으로 정한다
- [Q699](measurement.md#q699) 메모리의 목표도 property 수마다 두고 시간과 함께 잰다
- [Q700](measurement.md#q700) 시간과 메모리 목표의 숫자 (일부 바뀜: [Q702](measurement.md#q702))
- [Q702](measurement.md#q702) 메모리의 목표는 여러 프로젝트를 함께 쓰는 때로 정한다
- [Q703](measurement.md#q703) 새 판정을 켜기 전의 main을 첫 기준점으로 남긴다
- [Q708](measurement.md#q708) 성능과 메모리는 참조 코드와 외부 자료를 읽고 고친다
- [Q710](measurement.md#q710) 느려지지 않는다는 조건을 정적 상태를 쓰는 앱에서도 재기 (일부 바뀜: [Q712](mission.md#q712))
- [Q725](measurement.md#q725) 실제로 고친 버그로 판정 규칙을 잰다

바뀌거나 거둔 결정:

- [Q27](measurement.md#q27) 출시 기준 수치는 더 조사한 뒤 결정 (바뀜, 지금은 [Q33](measurement.md#q33))
- [Q30](measurement.md#q30) 튜토리얼 검증을 LLM 사용자가 담당 (바뀜, 지금은 [Q35](measurement.md#q35))
- [Q36](measurement.md#q36) 문서보다 실험 두 개를 먼저 진행 (바뀜, 지금은 [Q55](repository.md#q55))
- [Q39](measurement.md#q39) 실험 폴더 이름과 관리 규칙 (바뀜, 지금은 [Q55](repository.md#q55))
- [Q40](measurement.md#q40) red 검사 실험은 60회의 작은 규모 (바뀜, 지금은 [Q142](measurement.md#q142))
- [Q130](measurement.md#q130) red 검사 본 실행 60회 승인 (바뀜, 지금은 [Q143](measurement.md#q143))
- [Q131](measurement.md#q131) 실험 과제에 난이도 축 두기 (바뀜, 지금은 [Q143](measurement.md#q143))
- [Q138](measurement.md#q138) 암묵적 성질을 묻는 실험 과제 (바뀜, 지금은 [Q143](measurement.md#q143))
- [Q139](measurement.md#q139) PBT와 red 검사를 합친 조건 추가 (바뀜, 지금은 [Q144](measurement.md#q144))
- [Q148](measurement.md#q148) 발견 단계 판정을 refuted로 기록 (바뀜, 지금은 [Q156](measurement.md#q156))
- [Q150](measurement.md#q150) 다음 실험을 약한 모델로 진행 (바뀜, 지금은 [Q161](measurement.md#q161))
- [Q152](measurement.md#q152) 정확성·효율·업무 이해를 함께 재기 (바뀜, 지금은 [Q155](measurement.md#q155))
- [Q158](measurement.md#q158) 다음 실험을 외부 연구의 조건으로 (바뀜, 지금은 [Q161](measurement.md#q161))
- [Q159](measurement.md#q159) Haiku 실행 환경 수정과 재실행 (바뀜, 지금은 [Q161](measurement.md#q161))
- [Q160](measurement.md#q160) 저장소 규모의 실험 과제 만들기 (바뀜, 지금은 [Q161](measurement.md#q161))
- [Q187](measurement.md#q187) LLM 실행 규칙을 문서로 옮기는 안 철회 (바뀜, 지금은 [Q194](measurement.md#q194))
- [Q434](measurement.md#q434) 병렬과 순서 섞기를 장비 안에서 흉내 (바뀜, 지금은 [Q436](measurement.md#q436))

## 문서와 튜토리얼

- [Q89](docs.md#q89) README의 동명 패키지 구분 문장
- [Q99](docs.md#q99) 문서에서 명령형 draw를 앞세우기
- [Q113](docs.md#q113) 비교표는 원본 JSON에서 생성
- [Q114](docs.md#q114) 비교표의 우리 열은 기준 결과로 계산
- [Q115](docs.md#q115) 다른 패키지 칸의 정성·정량 구분
- [Q116](docs.md#q116) 비교 버전 명시와 재평가 시점
- [Q181](docs.md#q181) README에 저장소가 일하는 방식 소개
- [Q182](docs.md#q182) 일하는 방식을 설명하는 문서 신설
- [Q273](docs.md#q273) 0.1은 튜토리얼 실행 기준으로 닫기
- [Q326](docs.md#q326) 요구사항 파일의 기본 언어
- [Q386](docs.md#q386) 셸에 상관없는 재현 명령
- [Q402](docs.md#q402) 튜토리얼의 명령을 실제 CLI에 맞추기
- [Q417](docs.md#q417) 줄인 반례 확인을 축소기 이슈로 이동
- [Q418](docs.md#q418) 튜토리얼 검사와 실행을 도구 명령으로
- [Q420](docs.md#q420) 문서를 목적에 따라 네 가지로 구분 (일부 바뀜: [Q422](docs.md#q422))
- [Q421](docs.md#q421) 0.1.0에는 기능 가이드를 하나만 시범으로
- [Q422](docs.md#q422) 튜토리얼과 예제의 배치와 역할
- [Q423](docs.md#q423) 튜토리얼 재배치를 #53에서 지금 진행
- [Q424](docs.md#q424) 구현한 기능의 튜토리얼은 0.2.0에서
- [Q429](docs.md#q429) llms.txt에 실을 내용
- [Q454](docs.md#q454) 목록 만들기는 반복문을 앞세우기
- [Q458](docs.md#q458) 공개 API의 요약은 영어로
- [Q501](docs.md#q501) 함께 싣는 한국어는 전체를 1:1로
- [Q551](docs.md#q551) 튜토리얼과 예제의 글은 두 언어로
- [Q558](docs.md#q558) 참조 아이디어의 상태는 한 파일에
- [Q570](docs.md#q570) 0.1.0의 튜토리얼
- [Q571](docs.md#q571) 튜토리얼의 문장 검토
- [Q617](docs.md#q617) 인터뷰의 결정을 웹에도 싣는다

바뀌거나 거둔 결정:

- [Q28](docs.md#q28) 이어지는 예제의 도메인은 주문 서비스 (바뀜, 지금은 [Q34](measurement.md#q34))
- [Q221](docs.md#q221) 튜토리얼 코드를 examples에서 생성하는 안 (바뀜, 지금은 [Q230](mission.md#q230))
- [Q419](docs.md#q419) stub에서 통과하는 property의 예 추가 (바뀜, 지금은 [Q421](docs.md#q421))

## 빌드 진단

- [Q102](diagnostics.md#q102) C# 15 빌드 설정을 지금 도입
- [Q105](diagnostics.md#q105) 컴파일러 구성 요소만 netstandard2.0
- [Q106](diagnostics.md#q106) 옛 문법 검사를 Roslyn 분석기로 변경
- [Q352](diagnostics.md#q352) 상속되는 자리의 [Proposition] 금지
- [Q353](diagnostics.md#q353) 겹치거나 빈 ID를 빌드 오류로
- [Q355](diagnostics.md#q355) Prop.Check 자리와 횟수의 빌드 진단
- [Q361](diagnostics.md#q361) Prop.Check를 둘 수 있는 위치 제한
- [Q363](diagnostics.md#q363) 쓸 수 없는 대상과 ID를 빌드 오류로 처리
- [Q364](diagnostics.md#q364) 진단 번호와 생성 이름공간 등 가정 수용
- [Q365](diagnostics.md#q365) 정리 코드로 감싼 Prop.Check 허용
- [Q366](diagnostics.md#q366) 기다리지 않은 CheckAsync를 빌드 오류로
- [Q367](diagnostics.md#q367) 호출 전에 빠져나가는 return, goto 금지
- [Q368](diagnostics.md#q368) 사용자가 끌 수 없는 빌드 진단
- [Q369](diagnostics.md#q369) Prop.Check에 넘긴 async 람다 금지
- [Q370](diagnostics.md#q370) async void [Proposition] 메서드 금지
- [Q371](diagnostics.md#q371) 정리 블록 안의 CheckAsync에 await 요구
- [Q372](diagnostics.md#q372) 알 수 없는 ConfigureAwait 옵션 금지
- [Q373](diagnostics.md#q373) 다른 어셈블리의 상속은 한계로 기록
- [Q374](diagnostics.md#q374) Task를 버리는 동기 본문 금지
- [Q375](diagnostics.md#q375) PMG009를 적용하는 범위
- [Q376](diagnostics.md#q376) 우선순위가 낮은 진단 빈틈의 처리
- [Q377](diagnostics.md#q377) 문장 람다 안에서 버린 Task도 금지
- [Q378](diagnostics.md#q378) 메서드 밖에 둔 본문까지 검사
- [Q379](diagnostics.md#q379) 버리면 안 되는 값을 awaitable 전체로 확대
- [Q381](diagnostics.md#q381) extension 블록 안의 [Proposition] 거부
- [Q389](diagnostics.md#q389) 생성 코드 밖의 숨긴 진입점 호출 금지
- [Q413](diagnostics.md#q413) 컴파일러 오류가 있으면 PMG003은 생략
- [Q426](diagnostics.md#q426) 매개변수가 있는 [Proposition] 막기
- [Q427](diagnostics.md#q427) 읽지 않은 awaitable 지역 변수 진단
- [Q430](diagnostics.md#q430) llms.txt의 어긋남을 빌드 오류로
- [Q493](diagnostics.md#q493) 숨긴 규칙 위반

바뀌거나 거둔 결정:

- [Q103](diagnostics.md#q103) 옛 문법 검사를 만들 곳 (바뀜, 지금은 [Q106](diagnostics.md#q106))
