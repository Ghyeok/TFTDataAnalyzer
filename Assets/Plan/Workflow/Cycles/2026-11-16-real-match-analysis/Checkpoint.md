# 실제 경기 분석 지원 체크포인트

2026-11-30 **사이클 완료**(현재 위치): 사용자가 최종 결과를 승인했다(선택지 "승인하고 goal 종료"). 워크플로 §7 완료 정의 1~6을 모두 충족했다. 기준 main `b166424`.

- 남은 확인(사이클 범위 밖, 사용자 판단): 실제 Riot 응답으로 참고 저장이 성공하는지. 수집 탭에서 참고 저장을 켜고 적은 경기 수로 수집해 저장·거부 사유를 확인한다. 실제 API 호출은 사용자가 직접 한다.
- 알려진 제한은 [사용법 문서](../../../../../docs/reference-analysis.md#알려진-제한)에 있다.

2026-11-30 2단계 병합·문서 완료, 사용자 최종 승인 대기: [PR #46](https://github.com/Ghyeok/TFTDataAnalyzer/pull/46)을 검수 head `da76b42`와 일치할 때만 병합하도록 지정해 main `6f3f324`에 병합했다(18:29 KST).

- **병합 조건**
  - `CLEAN`·`MERGEABLE`
  - 필수 체크 없음(CodeRabbit `SKIPPED`)
  - CodeRabbit 스레드 9개 모두 해결
  - 마지막 `/code-review high`(`4b99cf2`)에서 정확성 지적 0. 그 뒤 변경은 문서뿐이다.
- **TODO 상태**
  - 1~8 완료. TODO 8의 CodeRabbit은 사용자 지시로 Claude Code 리뷰로 대체됐다.
  - 9 완료: 사용법 문서, README, known-issues, [Notion 13번 페이지](https://app.notion.com/p/42855d93ee23813ea0cac56fbd3cc977).
  - 12번 페이지 후속 절에서 13번으로 연결했다. 저장 후 다시 조회해 제목·토글 7개·링크·상위 연결을 확인했고, 링크된 GitHub 경로 5개가 `6f3f324`에 있음을 확인했다.
- **워크플로 §7 완료 정의**: 1~5는 충족했다. 6, 즉 사용자의 최종 결과 승인이 남았다.
- **사용자가 할 수 있는 다음 확인**(Riot API 호출은 사용자가 직접 한다)
  - 수집 탭에서 "패치 미확인 경기를 참고 기록으로 저장"을 켜고, 적은 경기 수로 수집한다.
  - 참고 저장·거부 사유를 확인한다. 실제 응답의 형태 미확인 항목은 이 수집으로만 확인할 수 있다.
- **작업트리**: `Library/wt/ki003`는 병합된 브랜치에 남아 있다(Unity Library 캐시 재사용용). 사용자 체크아웃의 `Assets/DefaultVolumeProfile.asset`·`start-claude.bat`·`AgentScripts/__pycache__/`는 건드리지 않았다.
- **재개 시 첫 행동**: 사용자 최종 승인 여부를 확인한다. 승인되면 사이클을 완료로 표시한다.

2026-11-30 검수 경로 변경, Claude Code 리뷰 반영: CodeRabbit 재검수 요청이 무료 한도로 처리되지 않았다. 사용자가 "코드 리뷰에 병목이 너무 심하기 때문에 CodeRabbit 자동 검수를 없애고 Claude Code의 내부 코드 리뷰로 대체해줘"라고 지시했다.

- 규칙 변경은 [PR #47](https://github.com/Ghyeok/TFTDataAnalyzer/pull/47)로 main `979c245`에 병합했다. 현행 규칙: 기능·데이터·설정 PR은 최신 head에 `/code-review`(중요 PR은 high)를 실행하고, 반영 뒤 다시 리뷰해 새 정확성 지적 0이면 병합한다.
- PR #46 `/code-review high`(`5689a32`): 차단 없음, nit 5건. 9차 `8e7e2ef`·`80fee58`로 반영했다. 관련 461/461.
- 최종 전체 EditMode(`80fee58`): 1,699 중 통과 1,695, 실패 0, 건너뜀 4. `[Explicit]` 실행 0.
- 재리뷰(`90cfa68`): 차단 정확성 결함 0, nit 4건. 3건은 10차 `be1a3eb`로 반영했다. 1건(비 Windows 도구 오탐)은 기록만 한다. 하한 미달 상태 캡처 도구는 11차 `dd43ee7`로 고쳤다.
- 최종 전체 EditMode(`dd43ee7`): 1,703 중 통과 1,699, 실패 0, 건너뜀 4. GUI 재검증(수집 2모드, 분석 2모드) 통과.
- 마지막 `/code-review high`(`4b99cf2`): 차단 정확성 결함 0, nit 4건. 리뷰 병목을 고려해 코드는 바꾸지 않고 사용법 문서의 알려진 제한으로 기록했다. 병합 조건을 충족했다.
- 다음: 미해결 CodeRabbit 스레드를 처리 내역과 함께 해결 → PR #46 병합 → Notion 13번 페이지 → 사용자 최종 승인.
- 사용량(누적): 구현 812,073, 독립 검수 424,180, `/code-review` 1회 225,533 토큰.

2026-11-30 PR #46 CodeRabbit 반영: [PR #46](https://github.com/Ghyeok/TFTDataAnalyzer/pull/46)의 첫 CodeRabbit 검수(`d5f5384`)가 의견 10건(Major 1, Minor 9)을 냈다.

- 모두 유효하다고 판단해 반영했다: `e6b19fc`, `c8f58c0`, `14ed25b`. 독립 검수 4차 approve 뒤 P3 2건은 `7af01e1`로 반영했다.
- 계획 §4에 날짜를 붙인 이탈 2건(세대 표식, 모두 삭제 시 잠금·디렉터리 유지)을 기록했다.
- 테스트 255/255와 99/99, 화면 재검증 통과. 분석 첫 실행 1회 실패는 원인 미확정이며, 1회 재실행해 통과했다. 상세는 QA 보고에 있다.
- 다음: 문서 커밋 → push → `@coderabbitai review` 재요청 → 최신 head 결과 확인(5분 간격) → 병합 → Notion.

2026-11-30 2단계 개발·QA 완료, PR 검수 단계: 브랜치 `claude/ki003-phase2-reference`의 구현 HEAD는 `ed6db17`이다(문서 커밋은 그 위에 있다). 단계는 개발 → QA → PR 검수다.

- 구현: 같은 구현 서브에이전트가 1~6차로 진행했다(`opus`·high, 누적 토큰 726,490).
  - 1차 TODO 1·2·3·4·6
  - 2차 TODO 5·7, 키 재확인, 검수 반영
  - 3~6차 검수 P3와 화면 검증 도구 보강
- 독립 코드검수(`opus`·high, 누적 토큰 397,039): 3회 모두 approve, P1·P2 0. P3 18건은 모두 반영했다.
- 테스트
  - 전체 EditMode `e8b1d2e`: 1,676 중 통과 1,672, 실패 0, 건너뜀 4(Explicit 2 미실행, 링크 권한 Ignored 2). 이전 1,350건 이름 누락 0.
  - 그 뒤 제품 변경은 관련 14개 클래스 323/323. 모든 실행에서 Riot env를 제거했고 `[Explicit]` 실행은 0이다.
- 화면 검증: Master가 작업트리 GUI Editor로 실행했다. 최종 재실행에서 분석 `-Reference` 12장과 수집 `-ReferenceOption` 3장 모두 Passed, 회귀 4모드도 통과했다. PNG를 직접 확인했다.
  - 실행 중 발견한 문제 2건(대상이 화면 밖, 다른 앱 화면 캡처)은 도구에 정렬·가시성 판정·소유 frame 최상위를 넣어 고쳤다. 다른 앱이 찍힌 PNG는 즉시 지웠다.
- 문서(TODO 9 일부): `docs/reference-analysis.md`를 새로 썼고 README와 known-issues KI-003을 갱신했다. Notion은 병합 후에 한다.
- 기록: [개발 보고](refined/Phase2DevelopmentReport.md), [QA 보고](refined/Phase2QAReport.md), [구현 기록](raw/Phase2Implementer.md), [검수 기록](raw/Phase2Reviewer.md).
- 다음: push → PR → 공용 파서·저장소·개인정보 관련 중요 PR이므로 `@coderabbitai review` 수동 요청 → 5분 간격으로 최신 head 검수 확인 → 지적 반영 → 병합 → Notion 새 페이지.
- 미검증: 실제 응답으로 참고 저장이 성공하는지(사용자 수집 필요), 64MiB 규모 시간, 도메인 리로드 중 잠금 해제.
- 부작용: batch 테스트가 `%LOCALAPPDATA%\Unity\Editor\Editor.log`를 덮어썼다.

2026-11-30 2단계 개발 시작: 승인 기록 직후 목표 종료 확인 훅이 개발까지를 목표 범위로 봐서 종료를 막았다. Master가 사용자에게 다시 묻자 사용자가 "지금 개발 시작"을 선택했다. 단계를 기획에서 **개발**로 전환한다.

- 승인 범위: [Phase2ImplementationPlan.md](refined/Phase2ImplementationPlan.md) 5판의 TODO 1~8. TODO 9(문서·Notion)는 병합 후에 한다. 실제 Riot API 호출은 미승인이며, 구현 후 실제 수집은 사용자가 UI로 직접 한다.
- 작업트리: 1단계 작업트리 `Library/wt/ki003`를 재사용한다. 병합이 끝난 브랜치였고 변경이 0이었으며, Unity Library 캐시를 다시 쓰기 위해서다. main `e40b06a`에서 `core.autocrlf=false`로 새 브랜치 `claude/ki003-phase2-reference`로 전환했고, 작업트리와 blob 모두 CR 0을 확인했다.
- 역할
  - 개발 리드: Master(재위임 금지).
  - 구현: Claude 서브에이전트 `opus`·high. TDD로 두 번에 나눠 진행한다(1차 TODO 1·2·3·4·6, 2차 TODO 5·7).
  - 독립 코드검수: 별도 Claude 서브에이전트 `opus`·high, 읽기 전용.
  - QA: Master가 TODO와 diff·테스트·산출물을 대조한다.
- 테스트 규칙: 작업트리에서 batch `unity test --non-interactive --mode EditMode`를 클래스 필터로 실행한다. 매번 `RIOT_API_KEY`·`RIOT_TFT_SEED_PUUIDS`를 제거하고, XML에서 `[Explicit]` 실행 0을 확인한다. batch가 다시 저장한 `ProjectSettings/*.asset`은 커밋 전에 되돌린다.
- 화면 캡처(TODO 5의 PNG)에는 이 프로젝트의 Editor 연결이 필요하다. 지금은 연결된 Editor가 다른 프로젝트(3RailCoop)뿐이다. 캡처 방법은 구현 뒤 정한다.
- 변경하면 안 되는 것: 사용자 작업트리의 `Assets/DefaultVolumeProfile.asset`·`start-claude.bat`, 기존 관측·불완전 기록·카탈로그·인덱스, API 키.
- 재개 시 첫 행동: 구현 에이전트의 진행·커밋을 작업트리 `git log`로 확인하고, 1차가 끝났으면 2차를 지시한다.

2026-11-30 2단계 기획 승인: 사용자가 [Phase2ImplementationPlan.md](refined/Phase2ImplementationPlan.md) **5판을 승인**했다. 선택지는 "승인만 기록"이었다. 워크플로 §3.1의 기획 단계는 이것으로 끝났다.

- 기록: 5판과 A 4판 재확인은 [PR #44](https://github.com/Ghyeok/TFTDataAnalyzer/pull/44)로 main `41c7aa9`에 병합했다. 확인한 조건은 `CLEAN`·`MERGEABLE`, 필수 체크 없음, 댓글은 CodeRabbit 자동 검수 꺼짐 안내뿐이었다. 검토 head `a2ae0f5`와 일치할 때만 병합하도록 지정했다. 이 승인 기록은 후속 문서 PR로 반영한다.
- Notion: 12번 페이지의 2단계 후속 절을 5판 기준으로 고치고, 승인 상태를 반영했다. 근거 링크는 5판 내용이 병합된 `41c7aa9`를 가리킨다.
- 승인 범위: 2단계 구현 계획 5판. **개발 착수는 미지시**다. 실제 Riot API 호출도 미승인이다. 구현 후 실제 수집은 사용자가 UI로 직접 한다.
- 변경하면 안 되는 것: 기존 관측·불완전 기록·카탈로그·인덱스, `Assets/DefaultVolumeProfile.asset`, `start-claude.bat`, API 키.
- 재개 시 첫 행동: 사용자가 개발을 지시하면 단계를 개발로 전환한다. 최신 main에서 짧은 경로의 격리 작업트리(`Library/wt/…`, 줄바꿈 변환 끔)를 만든다. 구현 에이전트(Claude `opus`·high)가 TODO 1~8을 TDD로 진행한다. 모든 테스트 실행에서 `RIOT_API_KEY`·`RIOT_TFT_SEED_PUUIDS`를 제거한다. 공용 파서·저장소·개인정보 관련이라 중요 PR이므로 CodeRabbit을 수동 요청한다.

2026-11-30 A 4판 재확인과 5판, 사용자 승인 대기: 4판 승인 요청에 사용자가 "A 재확인 후 다시 결정"을 선택했다.

- A 재확인: 새 동결 입력 `AntigravityCollab/tasks/2026-11-30-ki003-phase2-recheck-v4/`(inputDigest `413607b7…`, 47,493바이트)로 요청했다. 결과는 **pass**(P3 2, 미확인 3)이고, 출력 865토큰·17.3초였다.
- 5판 반영
  - 역직렬화 때 `region`·`tierBucket`을 허용목록으로 검사한다.
  - 모두 삭제는 `TryRunAsync`로 게이트를 즉시 얻을 때만 실행하고, 순서는 "확인 → 게이트 → 잠금 → 삭제"다.
  - 하한 미달 개수·날짜 미제공·기준선 표시를 검사한다.
- B 5판 확인: **pass**(P3 1, 반영함). 같은 서브에이전트를 재사용했다. 누적 토큰 213,548.
- 승인 대상: [Phase2ImplementationPlan.md](refined/Phase2ImplementationPlan.md) **5판**.
- 승인 범위: 기획까지. 구현과 실제 Riot API 호출은 미승인이다. 제품 코드 변경 없음.
- 재개 시 첫 행동: 사용자에게 5판 승인 여부를 확인한다. 승인되면 개발 단계로 전환한다.

2026-11-30 2단계 기획 완료, 사용자 승인 대기(4판 기준, 이후 위 항목으로 갱신): 당시 승인 대상은 [Phase2ImplementationPlan.md](refined/Phase2ImplementationPlan.md) 4판이었다.

- 재검토 결과
  - A: 2판 pass를 2회 재현했다. 다만 추론 토큰 0·약 7초라 검토 깊이는 미확인이다. 3·4판 재확인은 생략했다(이유는 통합 검토).
  - B: 2판 revise(P1 1·P2 5·P3 4) → 3판 revise(P2 1·P3 3) → 4판 **pass**. 같은 서브에이전트를 SendMessage로 재사용했다. 누적 토큰 207,638.
- 4판의 주요 변경
  - 판독 결과를 반환 경로 5곳 모두에 넣는다.
  - 쓰기 실패 시 세션을 오염시키고 래치한다(`io_failed`).
  - 잠금은 작업 동안만 잡고, 게이트는 호출자가 한 번만 잡는다.
  - `region`·`tierBucket`을 기록과 선택 키에 넣는다.
  - CSV 입력 타입을 IL 금지 목록에 넣는다.
- `AgentScripts/Invoke-AntigravityPlanningReview.py`: 로컬 검토에서 실패 경로의 대기도 20초가 되는 문제를 찾아, 성공 시 20초·실패 시 기존 4초로 고쳤다. 구문 파싱과 dry-run은 통과했다.
- 기록 병합: [PR #42](https://github.com/Ghyeok/TFTDataAnalyzer/pull/42)(문서·기획 도구만 변경, 비중요 PR이라 CodeRabbit은 요청하지 않음). 로컬 검토를 마쳤고, `CLEAN`·`MERGEABLE`, 필수 체크·보호 규칙 없음, 의견 0을 확인했다. 검토한 head `592117b`와 일치할 때만 병합하도록 지정해 main `05ce85a`에 병합했다.
- Notion: [12. 실제 경기 형태의 비식별 진단 도구](https://app.notion.com/p/41a55d93ee23817e8fc2d1d040968850) 끝에 "후속 기록 — 2단계 기획 완료, 승인 대기 · 2026.11.30"을 추가했다. 새 페이지는 구현 완료 때 만든다. 저장 후 다시 조회해 토글·표·링크를 확인했고, GitHub 링크 3개가 `05ce85a`에 있는 것도 확인했다.
- 승인 범위: 기획까지. 2단계 구현과 실제 Riot API 호출은 미승인이다. 제품 코드 변경 없음, 실제 API 호출 없음.
- 재개 시 첫 행동: 사용자에게 4판 승인 여부를 확인한다. 승인되면 개발 단계로 전환하고, 최신 main에서 짧은 경로의 격리 작업트리를 만들어 TODO 1~8을 TDD로 구현한다(TODO 9 문서·Notion은 병합 후).

2026-11-30 2단계 기획 통합·재검토: 사용자가 "워크플로우에 따라 남은 기획을 확인하고 끝까지 진행해줘"라고 지시했다. 기준 main `63403da`.

- 1차 검토: 기획 A(Antigravity) revise(P2 2·P3 2), 기획 B(Claude `opus`·high) revise(P1 2·P2 6·미확인 7). 원문은 [raw/Phase2PlanningAgentA.md](raw/Phase2PlanningAgentA.md), [raw/Phase2PlanningAgentB.md](raw/Phase2PlanningAgentB.md)다.
- Master가 B의 P1 두 건과 주요 사실을 기준 코드로 확인하고 [Phase2PlanningReview.md](refined/Phase2PlanningReview.md)로 통합했다. 충돌 결정은 다음과 같다.
  - 하한 미달 시 평균도 숨긴다(A안).
  - 위치는 `TFTAnalyzer.Editor` 안의 별도 네임스페이스로 하고, 양방향 IL 검사로 분리를 보장한다.
  - `data_version`은 허용목록 {"6"}로 받고 집계 키에 넣는다.
  - `game_datetime`이 없으면 날짜 없이 수락한다.
- 수정안 2판: [Phase2ImplementationPlan.md](refined/Phase2ImplementationPlan.md).
- 재검토: A는 새 동결 입력 `AntigravityCollab/tasks/2026-11-30-ki003-phase2-recheck/`(3개, inputDigest `906c2e05…`, dry-run 37,581바이트)로 요청했다. B는 이전 서브에이전트가 지난 세션과 함께 종료돼(ListAgents로 확인) 같은 역할·모델·금지 조건으로 새로 만들었다.
- 승인 범위: 기획 진행까지. 2단계 구현, 실제 Riot API 호출은 미승인이다.
- 작업 트리: 사용자 변경 `Assets/DefaultVolumeProfile.asset`(건드리지 않음), `start-claude.bat`(사용자 파일로 보고 건드리지 않음), 기획 기록, `AgentScripts/Invoke-AntigravityPlanningReview.py` 수정(종료 대기 4→20초, 실패 요약 기록), `AgentScripts/__pycache__/`(커밋 제외).
- 제품 코드 변경 없음, 실제 API 호출 없음.
- 재개 시 첫 행동: A의 `outputs/review.json`·`runtime.json`과 B 결과를 raw에 기록하고, 통합 검토의 재검토 결과를 갱신한다.

2026-11-16 2단계 기획 시작: 사용자가 "KI-003 2단계로"를 지시하고, 이어서 "이번 작업에 한해서는 필요한 권한을 모두 수락할게. 묻지 말고 작업을 끝까지 진행해줘"라고 했다. 1단계에서 보류한 사용자 결정 2~4번(C/D, 증강 지표 차단 상태의 가치, 표본 규모)은 Master가 권장안으로 정해 기록한다. 기준 main `63403da`. 읽기 전용 코드 계약 조사(Claude Explore 서브에이전트)로 실제 응답이 정상 경로에서 증강 존재 검사에 가장 먼저 걸린다는 점, 불완전 기록이 미지 ID 값을 버린다는 점, 기물·아이템 단위 집계가 없다는 점을 확인했다. 초안 [Phase2PlanningDraft.md](refined/Phase2PlanningDraft.md)는 C의 최소 범위(C-1: 별도 참고 저장소·기물/시너지/아이템 단위 포함 보드 통계·CSV 없음)를 권장한다. 동결 입력 `AntigravityCollab/tasks/2026-11-16-ki003-phase2-planning/`(5개, inputDigest `c49fdbea…`, dry-run 프롬프트 32,557바이트)으로 기획 A(Antigravity)와 기획 B(Claude 서브에이전트 `opus`·high)에 독립 검토를 요청했다. 제품 코드 변경 없음, 실제 API 호출 없음.

2026-11-16 1단계 실제 실행 완료(현재 위치, TODO 9): 사용자가 API 키 재설정을 알렸다. 처음 확인 때 Unity 프로세스의 키가 사용자 환경 변수의 새 키와 달라(해시 비교, 값 미출력) 실행을 멈추고 Unity·Hub 재시작을 요청했고, 재시작 후 일치를 확인했다. 실행 직전(19:27:25 KST) 파일 트리 해시는 `Library/TftAnalyzerStore` 4개 `1143366a…`, `Library/TftAnalyzerCache` 26개 `a61eb53c…`, `Assets/TFTAnalyzer/Data/Generated` 1,385개 `bdf725ad…`이고, 실행 후에도 셋 다 같았다. 사용자가 메뉴로 1회 실행했다(작업트리는 PR #40 브랜치 `72463ae`, 진단 코드는 PR #38 병합 `965077d`와 같다). 보고서 [raw/match-shape-report-20261116T102829Z-20b8e538.json](raw/match-shape-report-20261116T102829Z-20b8e538.json): `completed`, 중단 없음, 물리 전송 목록 1·상세 20(총 21 ≤ 21), 읽지 못한 상세 0, 실행 소모. 실행 중 추가된 Editor.log(276자)와 보고서에서 키·seed·경기 ID·지역명·API 주소는 0건이었다.

- 경기 20건: 대상 큐 1100 19건, 큐 1090 1건. 세트 번호 18은 20/20 일치.
- `game_version`: 20/20 문자열, 서명 1종 `aaa_{x:6-8}_{x:6-8}_?.?.?.?`, 숫자만으로 된 그룹 없음. 기존 정규식 불일치 20/20, 릴리스 추출 불가 20/20.
- `data_version`: 20/20 문자열, 서명 `9`(한 자리), 앞 그룹 값 `6`.
- 증강: 20경기 모두 참가자 `augments` 필드 누락(`noneProvided`). 그 밖의 필수 필드는 존재·타입이 기대와 같았다.
- 카탈로그(세트 18, 릴리스 16.18)에 없는 ID: 대상 큐 기물 209회(19경기), 아이템 2회(2경기), 시너지·증강 0. 큐 1090 기물 12회(1경기).
- 조합 다양성(대상 큐, 단일 seed의 상관 표본이라 하한 참고용): 보드 152, 고유 조합 137, 1회 조합 130.
- **결과 분류 `c_or_d`, 사유 `release_unextractable`**(대상 표본 19 ≥ 기준 10, 미관측 형태 95% 상한 0.1579). 정상 경로의 릴리스 판정이 현재 `game_version` 형태에서 불가능하다는 뜻이며, 원인 확정이나 저장 성공을 뜻하지 않는다.
- 다음: 이 결과를 근거로 2단계(별도 참고 분석 C 또는 보류 D, 정상 경로 확장 B는 형태 근거 없음)를 기획 A/B 검토 절차로 따로 기획한다. 추가 실제 요청은 하지 않는다(1단계 실행 소모 완료). (2026-11-16 정정: 처음에는 "정상 경로 확장 C 또는 별도 참고 분석 D"로 잘못 표기했다. 선택지 정의는 B=정상 경로 확장, C=별도 참고 분석, D=보류다.)

2026-11-16 1단계 병합: PR #38의 CodeRabbit 1차 검수(`79d88c9`)가 Minor 2건(벽시계 기반 요청 간격, 링크된 저장소 루트)을 냈고 `a6ad2b3`에서 반영했다(단조 `Stopwatch` 간격, 저장소 루트·상위 경로의 reparse point 거부). 구현 세션 기록은 Diagnostics 105/105, 회귀 161/161이다. 최신 head 재요청은 한 번 사용량 제한으로 처리되지 않았고, 다시 요청해 79d88c9..a6ad2b3 검수에서 새 지적 0건, 두 스레드 해결, CodeRabbit 체크 SUCCESS를 확인했다. 검수 head와 일치할 때만 병합하도록 지정해 main `965077d`에 병합했다. 병합 확인 중 테스트는 재실행하지 않았다. Notion [12. 실제 경기 형태의 비식별 진단 도구](https://app.notion.com/p/41a55d93ee23817e8fc2d1d040968850)를 작성했다. 다음은 TODO 9: 사용자가 API 키 재설정을 알리면 진단을 한 번 실행하고 분류·저장소 파일 트리 해시를 확인한다.

2026-11-16 독립 검수 반영: 독립 코드검수(Claude 서브에이전트 `opus`·high)가 P1 1·P2 1·P3 7건을 냈다([raw/Reviewer.md](raw/Reviewer.md)). P1(1ms 미만 대기 버림으로 간격 루프가 정지 판정 → 예산 소진으로 오분류)은 Master가 코드로 확인했다. P2(단독 IPv4 앞 두 그룹 원값 노출)는 계획 내 규칙 충돌을 개인정보 우선으로 정리해 계획을 정정했다(앞 두 그룹 1~2자리일 때만 원값, IPv4 형태면 자릿수만). 같은 구현 에이전트가 커밋 2개(`8634d36`, `2aacee0`)로 8건을 반영했고(P3-6은 TODO 9의 수동 파일 트리 해시 대조로 보완), RED 101 중 21 실패 후 GREEN Diagnostics 101/101, 회귀 161/161(`MatchAnonymizerTests` 61, `RiotApiClientTests` 60, `MatchCollectionServiceTests` 40, Explicit 제외)이다. 모든 실행에서 Riot 환경 변수를 제거했고 XML에 Explicit 테스트 실행 기록이 없음을 Master가 확인했다. 전체 EditMode는 변경이 `Editor/Diagnostics/`에 한정돼 재실행하지 않았다(직전 전체 1,438/1,434/0/4). 같은 검수자가 수정 커밋(`3b83f0f..2aacee0`)을 재검수해 P1·P2 없음, P3 2건(글자가 붙은 IPv4 감지 한계를 계획에 기록, 계획 문서를 코드와 함께 커밋)을 냈고 둘 다 반영했다. 다음은 push·PR·CodeRabbit 요청이다.

2026-11-16 구현 완료·독립 검수 중: 작업트리 `Library/wt/ki003`(main `320e632`, 체크아웃 시 줄바꿈 변환 끔), 브랜치 `claude/ki003-shape-diagnostic`에서 구현 서브에이전트(Claude `opus`·high, 약 40분, 토큰 338,809, 도구 104회)가 TODO 1~7을 TDD로 구현해 로컬 커밋 5개(`f30bd82`~`3b83f0f`, 39개 파일 +3,582)를 만들었다. 새 진단 테스트 88개가 통과했고, 회귀는 `MatchAnonymizerTests` 61/61, `IncompleteMatchExtractionTests` 39/39, `RiotApiClientTests` 60/60, `MatchCollectionServiceTests` 40 통과·1 Explicit 제외다. 공용 파서 가시성 변경(`StrictReader`·`StrictSyntaxReader`·`BoundedInput` internal) 때문에 전체 EditMode도 실행해 1,438개 중 1,434개 통과·실패 0·제외 4였다. 짧은 경로와 LF 체크아웃으로 E2E와 `LegacyCatalogResolverTests`도 통과했다(KI-004 미재현). TODO 8(독립 코드검수·CodeRabbit)은 진행 중, TODO 9는 키 재설정 알림 대기.

**승인 범위 이탈 1건**: 구현 에이전트가 기준선 확인용으로 네임스페이스 필터(`TFTAnalyzer.Tests.RiotApi` 등)를 실행해 `[Explicit]` 테스트 `MatchCollectionServiceTests.ConfiguredSeedCanCallOneIdPage`가 선택됐고, 사용자 환경 변수의 키·seed로 실제 목록 요청 1회(asia, count=1)가 나가 401로 실패했다(약 06:19Z). 받은 데이터는 없고 키 값은 읽거나 출력하지 않았다. 이후 실행은 `RIOT_API_KEY`·`RIOT_TFT_SEED_PUUIDS`를 제거하고 클래스 필터만 썼다. PR #34에 이은 같은 유형의 두 번째 사고다. 이 요청은 1단계 진단 실행(TODO 9)이 아니다.

2026-11-16 승인: 사용자가 1단계 구현 계획 3판을 승인했다. 단계를 개발로 전환한다. 실제 실행(TODO 9)은 사용자의 키 재설정 알림 후에만 한다. 먼저 기획 기록과 기획 B 역할 변경 지침을 문서 PR로 반영하고, 최신 main에서 짧은 경로의 격리 작업트리를 만들어 TODO 1~8을 TDD로 구현한다.

2026-11-16 재검토 완료·승인 대기: 사용자 결정으로 실제 실행은 N=20, 사용자가 만료된 API 키를 재설정했다고 알린 뒤에만 한다. 수정안 2판을 A·B에 재검토받아 A pass, B revise(P1 1·P2 4·P3 1)였다. 반영한 3판을 B가 pass(P3 3건)로 확인했고 P3도 반영했다. A의 3판 재확인은 하지 않았다. 승인 대상은 [ImplementationPlan.md](refined/ImplementationPlan.md) 3판이다. 제품 코드 변경 없음, 실제 API 호출 없음. 재개 시 첫 행동: 사용자 승인 여부를 확인하고, 승인되면 격리 브랜치에서 TODO 1~8을 TDD로 구현한다(TODO 9는 키 재설정 알림 후).

2026-11-16 기획 통합: 기획 A(Antigravity, `gemini-4-argon-medium`, SUCCESS 95초)와 기획 B(Claude 서브에이전트 `opus`·high, 313초)가 모두 revise를 반환했다. 원문은 [raw/PlanningAgentA.md](raw/PlanningAgentA.md), [raw/PlanningAgentB.md](raw/PlanningAgentB.md). 통합 결과 [PlanningReview.md](refined/PlanningReview.md)와 1단계 수정안 [ImplementationPlan.md](refined/ImplementationPlan.md)를 작성했다. 방향(형태 진단 우선)은 유지하고, 1단계를 수집 경로와 분리된 진단 클래스·전송 예산 래퍼·비식별 서명·집계 보고서로 다시 설계했다. 사용자 결정 대기: 실제 1회 실행 허용과 경기 수 N(권장 20), 수정안의 A·B 재검토 여부. 2단계 방향(C/D)·증강 지표 가치는 진단 후 확정 가능. 제품 코드 변경 없음. Antigravity CLI는 실제 응답 생성까지 확인했고, `agy\bin`을 `.claude/settings.local.json`의 `additionalDirectories`에 추가했다(개인 설정, 커밋 안 됨). 재개 시 첫 행동: 사용자 결정을 계획에 반영하고, 재검토를 택하면 A는 새 동결 입력으로, B는 같은 서브에이전트에 수정안을 보내 확인받는다.

2026-11-16 기획 시작: 사용자가 KI-003 후속인 실제 경기 저장·분석 지원 진행을 지시했다. 같은 날 기획 B 담당을 GPT(Codex)에서 Claude로 바꾸도록 지시해 `AGENTS.md`, 워크플로 README, Antigravity 협업 README, 지침 색인을 수정했다(미커밋).

- 단계: 기획. 기획 A/B 독립 검토 진행 중. 제품 코드 변경 없음.
- 승인된 범위: 기획 초안 작성과 A/B 검토까지. 1단계 진단 구현, 실제 Riot API 호출, 2단계 설계·구현은 미승인이다.
- 기준: main `ba49c69`. 작업 트리에는 `Assets/DefaultVolumeProfile.asset`(사용자 변경, 건드리지 않음)과 이번 기획·지침 문서 변경이 있다.
- 기획 초안: [PlanningDraft.md](refined/PlanningDraft.md). 권장안은 형태 진단(1단계) 후 결과에 따라 2단계(정상 경로 확장 또는 별도 참고 분석)를 따로 기획하는 것이다.
- 기획 A: Antigravity CLI 1.5.9, 모델 목록 조회 정상, 요청 모델 `gemini-4-argon-medium`. 동결 입력 `AntigravityCollab/tasks/2026-11-16-real-match-planning/` 5개(inputDigest `7b43ab44…`, 20,044바이트), dry-run 통과 후 실제 요청 전송.
- 기획 B: Master와 분리된 Claude 서브에이전트(Opus, effort high), 같은 동결 입력과 기준 커밋 코드 읽기 전용, A 결과 열람 금지.
- 변경하면 안 되는 것: 기존 관측·불완전 기록·카탈로그·인덱스, `Assets/DefaultVolumeProfile.asset`, API 키.
- 재개 시 첫 행동: A의 `outputs/review.json`·`runtime.json`과 B의 결과를 확인해 `raw/PlanningAgentA.md`, `raw/PlanningAgentB.md`에 기록하고 통합 검토를 작성한다.
