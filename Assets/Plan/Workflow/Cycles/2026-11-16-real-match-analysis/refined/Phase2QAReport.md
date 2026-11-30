# 2단계 QA 보고: 패치 미확인 참고 분석(C-1)

상태: **완료**(QA 통과, 2026-11-30 PR #46 병합·사용자 최종 승인). 작성 당시: QA 통과(PR 검수 전). 2026-11-30. QA: Master(Claude Opus 5.5)가 승인된 [계획 5판](Phase2ImplementationPlan.md)의 TODO와 실제 diff·테스트·산출물을 대조했다. 대상 브랜치는 `claude/ki003-phase2-reference`, 기준 main `e40b06a`다.

## TODO 대조

| TODO | 판정 | 증거 |
|---|---|---|
| 1 판독기·기록 | 통과 | `ReferenceMatchReaderTests` 80건. 1단계 실측 형태 수락, 사유 15종 단일·복수 위반, `augments` null·[]·일부, `game_datetime` 누락·null·경계, sentinel 미포함, 정규 재직렬화 불일치 거부. 독립 검수 충족 판정 |
| 2 저장소 | 통과 | `ReferenceMatchStoreTests` 60건. 상한, 순서, 키 상태표, 키 길이, tmp, IO 오류, 꼬리 복구, 손상, 잠금 경합(실제 공유 위반 HResult 32 포함), 쓰기·복원 동시 실패, 같은 길이 교체, 기록 0의 키 채택, 취소, reparse, 모두 삭제 3종, `rootOverride` |
| 3 수집 연결 | 통과 | `ReferenceReadWithIncompleteTests` 15, `ReferenceCollectionTests` 13. 꺼짐: 결과 동일, 팩터리 0회, 실제 불완전 저장소까지 포함한 트리 해시 동일, `reference/` 미생성. 켜짐: 불변식, 반환 경로 6종, 양방향 독립(추출·저장 단계), 래치 5종, 실제 `CollectionService`와 게이트를 거쳐 제한 시간 안에 종료. 기존 `MatchAnonymizerTests` 61, `IncompleteMatchExtractionTests` 39, `MatchCollectionServiceTests` 40(Explicit 제외) 통과 |
| 4 집계·평가 | 통과 | `ReferenceAggregatorTests` 10건. 손계산 기대값, 99/100 경계, tier 0, 중복 기물·아이템, 범위 분리, 날짜 미제공, 유효 하한, 이름 바인딩 4경우 |
| 5 UI | 통과 | VM 21, Tab 4, CollectionUi 4, `AnalyzerStoreOperationsTests` 8, `CollectionViewModelTests` 63, `CollectionTabTests` 13, `TftDataAnalyzerWindowTests` 11. 화면 검증은 아래 |
| 6 분리 보장 | 통과 | `ReferenceSeparationTests` 15건. 양방향 금지 목록(형제 타입 5개 포함), 본문·제네릭 인자·지역 변수·중첩·컴파일러 생성 타입, RED 대조군, `includePlatforms` |
| 7 회귀 | 통과 | 전체 EditMode 1,676 중 통과 1,672, 실패 0, 건너뜀 4(Explicit 2 미실행, 링크 권한 Ignored 2), 이전 전체 실행 1,350건 이름 누락 0. 그 뒤 제품 변경은 관련 14개 클래스 323/323 |
| 8 검수 | 진행 중 | 독립 코드검수 3회 모두 approve(P1·P2 0). 지적 P3 18건은 모두 반영했다. 중요 PR이므로 CodeRabbit 수동 요청은 PR 생성 후 진행한다 |
| 9 문서·Notion | 부분 | 사용법 `docs/reference-analysis.md`, README, known-issues KI-003은 이 PR에 넣었다. Notion은 병합 후에 갱신한다 |

## 화면 검증 (TODO 5 §9)

실행 조건

- Master가 작업트리 프로젝트를 GUI Editor로 열어 실행했다. Editor 프로세스에서도 Riot 환경 변수를 제거했다.
- 실행 전 컴파일 상태는 idle·실패 없음이었다.
- 실행 뒤 Editor를 정상 종료했고, 작업트리 변경은 0이었다.

결과

| 도구·모드 | 결과 | 확인 |
|---|---|---|
| 분석 `-Reference` | Passed | 6상태 × 940/500px, 12장 모두 `TargetVisible`. 합성 소스 읽기 8·삭제 0, 실제 저장소 메타데이터 absent→absent. 소유 창 잔류 0, 기존 창 9·native 1 보존, 포커스 복원. PNG 12장을 직접 확인했다 |
| 수집 `-ReferenceOption` | Passed | 940 체크박스·안내·결과 줄, 500 체크박스·안내, 500 결과 줄 3장. 합성 참고 소스 읽기 0, 최상위 적용 5/5. PNG 3장을 직접 확인했다 |
| 회귀: 수집 기본·`-ProbeFailure`·`-ProbeInitializationFailure`, 분석 기본 | Passed / 의도한 실패와 정리 성공 / Passed | 소유 창 잔류 0, 보존·포커스 복원 |

실행 중 발견해 고친 문제

1. 첫 분석 실행에서 940px collapsed·expanded-table의 대상이 화면 밖에 있었다(JSON은 Passed). 대상 정렬과 `TargetVisible` 판정을 추가했다(`fc4e392`).
2. 수집 500px 결과 캡처에 다른 프로세스의 Unity Editor 화면이 찍혔다(JSON은 Passed). 그 PNG는 즉시 지우고 결과를 폐기했다. 분석 도구와 같은 소유 frame 최상위 표시를 수집 도구에 넣었다(`b994430`).
3. 최종 검수 P3(최상위 해제, 판정 근거 표시, 판정 함수 통일)를 반영했다. 그 뒤 화면 검증을 다시 실행했다(아래 "최종 재실행").

## 예외·데이터·개인정보 점검

- 정상 경로는 바뀌지 않았다. 판독기가 null이면 `ReadWithIncomplete`·`CollectOne`의 결과·예외·취소 의미가 같다(코드 대조와 테스트).
- 데이터 손상: 쓰기 실패 시 원래 길이로 복원하고 세션을 오염시킨다. 손상 판정은 파일을 고치지 않는다. 모두 삭제는 기록 삭제가 실패하면 키를 남긴다. 독립 검수는 유실 경로를 찾지 못했다.
- 개인정보: 기록은 허용목록 필드만 담는다. 경기 ID·PUUID·이름·`game_version` 원문·키 바이트는 기록·예외·요약·UI·검증 JSON에 없다(sentinel 테스트와 검수).
- 실제 Riot API 호출: 0. 테스트·검증 모두 합성 입력만 썼다.

## 남은 한계(미검증)

- 실제 응답으로 참고 저장이 성공하는지, 그리고 `game_datetime`·카탈로그 밖 ID 문자 집합·성급과 단계 범위. 사용자가 수집해야 확인할 수 있다.
- 2,000경기·64MiB 규모에서 걸리는 실제 시간. 합성 64MiB 테스트는 약 9초였다.
- 도메인 리로드 중 작업 단위 잠금 핸들이 해제되는지.
- 검증 도구의 `TargetVisible`은 레이아웃 판정이다. 픽셀은 사람이 PNG로 확인해야 한다.

## 최종 재실행 (도구 `ed6db17`, 2026-11-30 16:42~16:43)

최종 검수 P3를 반영한 뒤 작업트리 GUI Editor를 다시 열었다. 컴파일은 idle·실패 없음이었다. 아래를 한 번씩 실행했고, 결과 JSON은 모두 이 실행에서 만들어졌다. Editor는 정상 종료했다.

| 실행 | 결과 | 최상위 해제 | 확인 |
|---|---|---|---|
| 분석 `-Reference` | Passed, 12장 `TargetVisible` | `Released` | 합성 소스 읽기 8, 판정 근거·픽셀 확인 필요 표시, 잔류 0·보존·포커스 |
| 수집 `-ReferenceOption` | Passed, 3장 | `Released` | 합성 참고 소스 읽기 0, 잔류 0·보존·포커스 |
| 수집 기본 | Passed, 2장 | `Released` | 잔류 0·보존·포커스 |
| 분석 기본 | Passed, 6장 | `Released` | 잔류 0·보존·포커스 |
| 수집 `-ProbeFailure` | 의도한 실패(`ExpectedFailure`) | `NotApplied` | 잔류 0·보존·포커스 |
| 분석 `-ProbeFailure` | 의도한 실패(`ExpectedProbeFailure`) | `NotApplied` | 잔류 0·보존·포커스 |

핵심 PNG 3장을 다시 직접 확인했다. 분석 940 expanded-table, 분석 500 keyless, 수집 500 결과 줄이며, 모두 대상 창과 내용이 맞았다.

## 판정

TODO 1~7은 증거로 통과했다. TODO 8은 독립 검수만 끝났고 CodeRabbit이 남아 있다. TODO 9는 문서는 이 PR에 넣었고 Notion은 병합 후에 한다. 미구현·과구현·데이터 손상 위험은 찾지 못했다. **QA를 통과로 판정하고 PR 단계로 넘긴다.**

## PR #46 CodeRabbit 반영 후 재검증 (2026-11-30)

CodeRabbit이 `d5f5384`를 검수해 의견 10건(Major 1, Minor 9)을 냈다. Master가 실제 코드와 대조해 모두 유효하다고 판단했다. 반영은 구현 에이전트가 `e6b19fc`(제품), `c8f58c0`(테스트), `14ed25b`(도구)로 했다. 이어서 독립 검수 4차 P3 2건을 `7af01e1`로 반영했다.

- **Major**: 길이가 같은 외부 교체를 감지하지 못하면 중복 행이 추가돼 저장소가 `Corrupt`가 된다. 세대 표식으로 고쳤다. 시나리오 테스트가 RED(중복 저장)에서 GREEN(`Duplicate`, 이후 읽기 2건 정상)이 됐다.
- **Minor 9건**
  - 모두 삭제의 잠금 파일·디렉터리 유지(경합 회피, 계획 §4 이탈로 기록)
  - 삭제 후 접힌 화면 캐시 무효화
  - IL catch 절 검사
  - 금지 목록 `AggregateMetric`·`PairwiseMetric` 추가
  - 기록 필드 허용목록
  - junction 테스트의 `%` 처리
  - 두 도구의 오른쪽 경계 판정
  - 접힘 상태 읽기 0회 판정
- **테스트**
  - `pr46-green.xml` 12개 클래스 255/255
  - `pr46-p3-green.xml` 99/99
  - 모두 env 제거, `[Explicit]` 0
- **독립 검수 4차**: approve. P3 3건 중 2건은 `7af01e1`로 반영했고, 1건(계획 이탈 기록)은 Master가 반영했다.
- **화면 재검증**(엄격해진 도구, 16:55~17:08)
  - 분석 `-Reference`: 첫 실행이 표시 직후 `InvalidOperationException`으로 안전하게 실패했다. 정리는 성공했다(잔류 0, 보존, 정리 검증 True).
    - 실행 뒤 Editor 프로세스 창은 주 창·콘솔·IME 2개였다. 갓 연 Editor에서 IME 창이 늦게 생겨 "새 HWND 정확히 1개" 조건이 깨졌을 가능성이 있지만, 실패 결과에 새 HWND 목록이 없어 **원인은 미확정**이다.
    - 한 번만 다시 실행해 Passed를 얻었다. 12장 모두 가시성 판정 통과, 940 collapsed 읽기 0, 500 collapsed 증가 0.
  - 수집 `-ReferenceOption`·기본, 분석 기본: Passed.
  - 두 도구 `-ProbeFailure`: 의도한 실패와 정리 성공.

## 검수 경로 변경 뒤 최종 확인 (2026-11-30)

- CodeRabbit 재검수는 무료 한도로 처리되지 않았다. 사용자 지시로 Claude Code `/code-review`로 대체했다(PR #47, main `979c245`).
- `/code-review high`(PR #46 `5689a32`): 차단 없음, nit 5건. 모두 9차에서 반영했다(`8e7e2ef`, `80fee58`). 관련 461/461.
- 최종 전체 EditMode(`80fee58`): 1,699 중 통과 1,695, 실패 0, 건너뜀 4. `[Explicit]` 실행 0, 이전 실행 이름 누락 0.
- 9차 변경은 저장소·수집 서비스·화면 모델이다. 화면 검증 도구와 UI 배치에는 변경이 없어 GUI 재검증은 다시 하지 않았다.
- 새 head에 대한 `/code-review high` 재실행 결과는 체크포인트에 기록한다.

### 재리뷰·최종 재검증 (2026-11-30 18:20)

- 재리뷰 nit 3건은 10차(`be1a3eb`)로, 도구는 11차(`dd43ee7`)로 반영했다. 관련 165/165.
- GUI(작업트리 Editor)
  - 수집 `-ReferenceOption`·기본: Passed. 참고 저장이 꺼진 기본 화면에서 참고 결과 줄이 숨겨진 것을 PNG로 확인했다.
  - 분석 `-Reference`: 10차 직후 below-floor에서 실패했다(도구 기대가 낡음, 정리 정상). 11차 뒤 Passed, 12장 가시성 통과. 적용된 정상 기준은 below-floor 200, 나머지 100이었다.
  - 분석 기본: Passed.
- 최종 전체 EditMode(`dd43ee7`, `phase2-full-final2.xml`): 1,703 중 통과 1,699, 실패 0, 건너뜀 4. `[Explicit]` 실행 0.

### 마지막 `/code-review high` (head `4b99cf2`)

- 결과: 차단 정확성 결함 0, nit 4건. 사용량 토큰 221,378, 도구 28회, 416초. 새 규칙의 병합 조건(최신 head 미해결 정확성 지적 0)을 충족한다.
- 리뷰마다 새 nit가 나와 병목이 반복됐다. 사용자 지시의 취지("리뷰 병목")에 따라, 이번 4건은 코드를 바꾸지 않고 [사용법 문서의 알려진 제한](../../../../../../docs/reference-analysis.md#알려진-제한)으로 기록했다.
  1. 다른 Editor와 오래 경합하면 약 200ms 재시도 뒤 실행 단위로 래치된다.
  2. 다른 Editor가 수집한 기록은 '다시 읽기'를 눌러야 보인다.
  3. 정상 표 새로고침·카탈로그 변경 시 참고 표 페이지가 1로 돌아간다.
  4. 잠금이 Windows 파일 공유 규칙에 의존한다(정상 관측 저장소와 같은 방식).
- 앞선 재리뷰에서 기록만 하기로 한 비 Windows 도구 `NotApplied` 오탐도 같은 범주다.
- 이 기록 뒤의 변경은 문서뿐이다.

## 최종 판정

TODO 1~8은 통과했다. 검수 경로는 사용자 지시로 CodeRabbit에서 Claude Code `/code-review`로 바뀌었고, 마지막 리뷰의 정확성 지적은 0이다. TODO 9 중 문서는 완료했고, Notion은 병합 후에 갱신한다. **QA 통과, 병합 가능.**
