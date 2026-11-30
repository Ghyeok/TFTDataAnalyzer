# 2단계 기획 A 검토 기록 (Antigravity)

기준 `63403da`. 동결 입력: `AntigravityCollab/tasks/2026-11-16-ki003-phase2-planning/inputs/` 5개(inputDigest `c49fdbea…`). 요청문은 같은 폴더의 `request.md`다. 응답 원문은 [Phase2PlanningAgentA.json](Phase2PlanningAgentA.json)이며, 작업 폴더의 `outputs/review.json`과 같다.

- 실행 방식: `python -I AgentScripts/Invoke-AntigravityPlanningReview.py --scoped-text-review --model gemini-4-argon-medium`, Antigravity CLI 1.5.9.
- dry-run 프롬프트는 32,557바이트였다.
- 시도 기록: 각 시도의 `outputs/runtime*.json`은 보존했다.

| 시도 | 결과 | 토큰 | 소요 |
|---|---|---|---|
| 1 | 모델 SUCCESS, CLI가 결과 후 4초 안에 끝나지 않아 `OwnedProcessCleanupTimeout`. 스크립트 규칙대로 결과를 버렸다(내용 미확인) | 35,888 | 153.8초 |
| 2 | 모델 status `ERROR`(`AgentDidNotReturnSuccess`). 오류 내용은 당시 스크립트가 기록하지 않았다 | 25,114 | 188.4초 |
| 3 | SUCCESS, 프로토콜 검증 통과, `review.json` 저장 | 28,199 | 171.1초 |

- 2회 실패 후 Master가 `AgentScripts/Invoke-AntigravityPlanningReview.py`를 고쳤다.
  - 결과 후 프로세스 종료 대기를 4초에서 20초로 늘렸다.
  - SUCCESS가 아닐 때 결과 키와 오류 요약(300자)을 기록하게 했다.
  - 입력·프롬프트·검증 규칙은 바꾸지 않았다. 시도 3은 이 수정 후 같은 동결 입력으로 실행했다.
- 대행 검수로 대체하지 않았다. A는 B 결과를 보지 않았다(입력에 없음).

## 결과 요지

판정 **revise**: P2 2건, P3 2건, 미확인 0건.

1. **[P2]** 하한 미달 시 평균 순위까지 숨겨야 한다. 정책표(§4)와 §5.5·TODO 4가 서로 다르다. 보드 안의 같은 기물·아이템은 보드당 1회로 센다고 명시해야 한다.
2. **[P2]** `augments`가 `[]`이거나 `null`이어도 프로퍼티가 있으면 거부해야 한다. `data_version`은 실측값 `"6"`으로 한정하거나 버전별로 분리해야 한다. `game_version`의 빈 문자열·공백은 거부해야 한다.
3. **[P3]** 이름 바인딩은 활성 카탈로그의 `SetNumber`가 선택 세트와 같을 때만 해야 한다.
4. **[P3]** 참고 저장을 켜도 정상 경로 실패 집계와 불완전 기록 128건 `Full`은 그대로 발생한다. 사전 ID 중복 제외도 없다. 이 점을 UI와 문서에 안내해야 한다.

## 재검토 (수정안 2판, 2026-11-30)

- 동결 입력: `AntigravityCollab/tasks/2026-11-30-ki003-phase2-recheck/inputs/` 3개(inputDigest `906c2e05…`). 통합 검토, 수정안 2판, 위 1차 응답(JSON)이다. 요청문은 같은 폴더의 `request.md`다.
- 요청 요지: 이전 지적 4건의 해결 여부와 새 제품·정책·개인정보 위험을 판단하게 했다. 특히 다음을 보게 했다.
  - 하한 미달 시 평균 숨김
  - `game_datetime`이 없을 때 수락
  - `data_version` 허용목록
  - 정적 ID 원문·UTC 날짜·HMAC 키 저장
  - 고정 경고 7개로 확정 통계 오인을 막을 수 있는지
  - 방향 결정은 Master에게 위임됐고 계획 승인은 사용자에게 남아 있다는 점
- 실행: 같은 스크립트와 모델, Antigravity CLI **1.5.20**(1차는 1.5.9). B 결과는 보지 않았다.

| 시도 | 작업 폴더 | 결과 | 토큰(입력/출력/추론) | 응답 |
|---|---|---|---|---|
| 1 | `2026-11-30-ki003-phase2-recheck` | SUCCESS, **pass**, 지적 0, 미확인 0 | 23,698 / 120 / 0 | 6.9초 |
| 2 | `2026-11-30-ki003-phase2-recheck-2`(같은 입력, 작업 ID만 다름) | SUCCESS, **pass**, 지적 0, 미확인 0 | 23,702 / 122 / 0 | 7.2초 |

- 응답 원문: [Phase2RecheckAgentA.json](Phase2RecheckAgentA.json), [Phase2RecheckAgentA-attempt2.json](Phase2RecheckAgentA-attempt2.json).
- **한계**: 두 시도 모두 추론 토큰이 0이고 응답이 7초 안팎이었다. 이전 실행은 추론 1,490~9,247토큰, 31~163초였다. 형식 검증은 통과했지만 검토 깊이는 확인할 수 없다. 출력 스키마에는 이전 지적별 판정 항목이 없어, 지적별로 해결됐다고 본 근거도 응답에 없다. 시도 2는 이 이상을 보고 재현성만 확인하려고 한 번 더 요청한 것이다. 같은 결과가 재현돼 더 반복하지 않았다. CLI 버전 변경과의 관계는 미확인이다.

## 4판 재확인 (사용자 요청, 2026-11-30)

- 계기: Master가 3·4판의 A 재확인을 생략하고 4판 승인을 요청했다. 사용자가 "A 재확인 후 다시 결정"을 선택했다.
- 동결 입력: `AntigravityCollab/tasks/2026-11-30-ki003-phase2-recheck-v4/inputs/` 3개(inputDigest `413607b7…`, dry-run 47,493바이트). 4판 계획, 통합 검토, 위 2판 응답(JSON)이다.
- 요청 요지: 첫 회차 지적 4건이 4판에서도 해결돼 있는지 보게 했다. 그리고 3·4판의 사용자·정책 영향을 확인하게 했다. 대상은 `region`·`tierBucket` 저장, 빈 보드 수락, 래치 원인과 실패 상태 표시, 수집 중 읽기·삭제 비활성, 모두 삭제 복구 경로, 고정 경고 7개, 확정 통계·CSV 분리와 식별자 미저장 계약이다. 판단할 수 없는 것은 미확인으로 적게 했다.
- 실행: 같은 스크립트(로컬 검토로 실패 시 대기 4초를 복원한 버전의 첫 실제 실행)와 모델, CLI 1.5.20. SUCCESS. 토큰 입력/출력/추론 26,050 / 865 / 0, 응답 17.3초.
- 응답 원문: [Phase2RecheckAgentA-v4.json](Phase2RecheckAgentA-v4.json).

판정 **pass**: P3 2, 미확인 3.

1. **[P3]** `region`·`tierBucket`에 허용목록·표기 정규화 계약이 없다. 그러면 범위 키가 쪼개지거나, 검증되지 않은 문자열이 저장될 수 있다.
2. **[P3]** 하한 미달일 때 포함 보드 수·포함 경기 수가 그대로 보이는지, 날짜 미제공 수·기준선 4.5가 맞게 표시되는지를 TODO 4·5가 검사하지 않는다.

미확인

- A는 첫 회차 원문 대신 통합 검토의 요약으로 해결 여부를 판단했다.
- `MatchCollectionRequest`가 `region`·`tierBucket`을 이미 제한하는지는 확인하지 못했다. Master 확인 결과 쓰기 쪽은 이미 제한되고 있었다.
- 다른 창에서 수집 중에 확인한 "모두 삭제"가 게이트에서 기다렸다가 수집 직후 실행되는 것이 의도인지.

추론 토큰은 여전히 0이었다. 다만 이번에는 실제 지적과 미확인을 낸 응답이었다.
