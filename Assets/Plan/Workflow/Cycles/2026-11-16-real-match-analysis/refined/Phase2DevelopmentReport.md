# 2단계 개발 보고: 패치 미확인 참고 분석(C-1)

상태: **완료**(2026-11-30 PR #46 병합·사용자 최종 승인). 작성 당시: 개발·독립 검수 완료, PR 검수 대기. 2026-11-30. 기준 main `e40b06a`, 작업트리 `Library/wt/ki003`, 브랜치 `claude/ki003-phase2-reference`. 계약은 [승인된 계획 5판](Phase2ImplementationPlan.md)이다.

## 역할과 실행

| 역할 | 실행 | 사용량(하네스 보고) |
|---|---|---|
| 개발 리드·QA | Master(Claude Opus 5.5) | — |
| 구현 | Claude 서브에이전트 `opus`·high, 1~6차를 같은 에이전트로 진행 | 누적 토큰 726,490. 1차 41분, 2차 약 1시간 40분, 3~6차 각 수 분 |
| 독립 코드검수 | 별도 Claude 서브에이전트 `opus`·high, 읽기 전용, 3회 | 누적 토큰 397,039 |

상세는 [구현 기록](../raw/Phase2Implementer.md)과 [검수 기록](../raw/Phase2Reviewer.md)에 있다.

## 구현 결과

| TODO | 내용 | 주요 파일 |
|---|---|---|
| 1 판독기·기록 | §2 판정 15단계와 사유 코드, 정규 한 줄 기록, 바이트 동일 역직렬화 | `Editor/Reference/ReferenceMatchReader.cs`, `ReferenceMatchRecord.cs`, `ReferenceMatchJson.cs`, `ReferenceReadOutcome.cs` |
| 2 저장소 | 작업 단위 잠금, 복구, 키 상태표, `Duplicate` 다음 `Full`, 쓰기 실패 시 세션 오염, 추가마다 키 재확인, 모두 삭제 | `Editor/Reference/ReferenceMatchStore.cs` |
| 3 수집 연결 | `SaveReference`(기본 false), `ReadWithIncomplete` 선택 인자, 별도 카운터·래치, `CollectionService`의 세션 소유 | `Editor/RiotApi/MatchAnonymizer.Incomplete.cs`, `MatchCollectionService.cs`, `MatchCollectionSummary.cs`, `MatchCollectionRequest.cs`, `UI/Collection/CollectionService.cs` |
| 4 집계·평가 | 보드 단위 계수, 유효 하한, 하한 미달 시 개수만 표시, 이름 바인딩 | `Editor/Reference/ReferenceAggregator.cs` |
| 5 UI | `TryRunAsync`, 참고 분석 영역, 창 주입, 수집 체크박스·결과 줄, 화면 검증 도구 참고 모드 | `Editor/Reference/ReferenceAnalysisViewModel.cs`, `ReferenceAnalysisTab.cs`, `UI/AnalyzerStoreOperations.cs`, `UI/TftDataAnalyzerWindow.*`, `UI/Collection/*`, `AgentScripts/*VisualValidation*` |
| 6 분리 보장 | IL 토큰 검사(본문·제네릭 인자·지역 변수·중첩·컴파일러 생성 타입), 양방향 금지 목록 | `Tests/EditMode/IlReferenceScanner.cs`, `Reference/ReferenceSeparationTests.cs` |
| 7 회귀 | 전체 EditMode | — |

변경 규모: `e0b74a9..ed6db17` 구간에 구현 커밋 14개가 있다. 새 테스트는 전체 실행 시점(`e8b1d2e`)에 Reference 네임스페이스 219건이었고, 3차에서 몇 건이 더 늘었다.

## 계획과 다르게 한 점

모두 독립 검수자가 수용했다.

- **타입 공개 범위**
  - `ReferenceMatchReader`는 public이다. public 메서드의 선택 인자 타입이기 때문이며, 생성자와 멤버는 internal이다.
  - 검증 스크립트가 합성 소스를 구현할 수 있도록 `IReferenceSource` 등 5개 타입을 public으로 했다. 멤버는 internal이다.
- **표시 규칙**
  - 하한 미달이면 Top4·1위 개수도 숨긴다. 비율을 역산할 수 있기 때문이다.
  - 이름 바인딩에 "카탈로그 없음" 경우를 더했다.
  - 범위 선택은 존재하는 조합만 보여 주는 드롭다운 하나다.
- **저장소 보강**
  - 추가할 때마다 키를 다시 확인한다. 같은 길이로 교체되는 경우까지 막기 위해 개발 리드가 승인했다.
  - 세션 키가 없을 때 디스크에 유효 키가 있으면 그 키를 채택한다. 처음에는 기록이 0일 때만 채택했지만, 9차(`/code-review` 반영)에서 복구된 기록 수와 관계없이 채택하도록 고쳤다. 계획 §4 키 상태표("기록 있음, 키 유효 → 허용")에 맞춘 것이다.
- 테스트 관찰용 `Entered`·`IsHeld`를 `AnalyzerStoreOperations`에 두었다. internal 읽기 전용이다.

## 검증

- **관련 테스트**: 1차 묶음 543/543, 2차 검수 반영 207/207, 3차 323/323. RED→GREEN 수치는 구현 기록에 있다.
- **전체 EditMode** `phase2-full.xml`(HEAD `e8b1d2e`): 1,676 중 통과 1,672, 실패 0, 건너뜀 4.
  - 건너뛴 4건은 `[Explicit]` 2건(미실행)과 링크 권한 Ignored 2건이다.
  - 2026-11-16 전체 실행(1,350건)의 테스트 이름이 모두 있다.
  - `e8b1d2e` 이후의 제품 변경(`2131ff9`)은 관련 14개 클래스 323/323으로 확인했다. 전체 실행은 다시 하지 않았다.
- **테스트 안전 규칙**: 모든 실행에서 `RIOT_API_KEY`·`RIOT_TFT_SEED_PUUIDS`를 제거했다. 각 XML에서 `[Explicit]` 실행 0을 확인했다. 네트워크·실제 API 호출은 없었다.
- **화면 검증**: Master가 작업트리 GUI Editor에서 실행했다(Editor 프로세스에서도 Riot 환경 변수를 제거했다). 상세는 [QA 보고](Phase2QAReport.md)에 있다.
- **독립 검수**: 1차 approve(P3 9건), 2차 approve(P3 6건), 3차 approve(P3 3건, 도구). 모두 반영했다(마지막은 `ed6db17`).

## PR #46 CodeRabbit 반영 (2026-11-30)

- CodeRabbit이 `d5f5384`에서 낸 의견 10건(Major 1, Minor 9)을 모두 반영했다.
  - 커밋: `e6b19fc`(제품), `c8f58c0`(테스트), `14ed25b`(도구)
  - 독립 검수 4차 P3 2건: `7af01e1`
- 계획 §4에 날짜를 붙인 이탈 두 건(개발 리드 승인)을 기록했다.
  - 세대 표식: 길이 비교를 대체해 같은 길이 교체로 인한 손상을 막는다.
  - 모두 삭제: 잠금 파일·디렉터리를 남겨 경합을 피한다.
- 사용량(누적): 구현 토큰 787,937, 독립 검수 토큰 424,180.
- 재검증 결과는 [QA 보고](Phase2QAReport.md#pr-46-coderabbit-반영-후-재검증-2026-11-30)에 있다.

## 검수 경로 변경과 Claude Code 코드 리뷰 (2026-11-30)

- CodeRabbit 재검수 요청(`5689a32`)이 무료 한도에 걸려 처리되지 않았다. 사용자가 "코드 리뷰에 병목이 너무 심하기 때문에 CodeRabbit 자동 검수를 없애고 Claude Code의 내부 코드 리뷰로 대체해줘"라고 지시했다.
- 규칙 변경은 [PR #47](https://github.com/Ghyeok/TFTDataAnalyzer/pull/47)로 main `979c245`에 병합했다.
- PR #46에 Claude Code `/code-review high`를 실행했다(사용량 토큰 225,533, 도구 28회, 387초). 차단 사유는 없고 nit 5건이 나왔다. 모두 유효하다고 판단해 9차(`8e7e2ef`, `80fee58`)에 반영했다.
  1. 키 없는 세션의 유효 키 채택
  2. 참고 저장을 작업 스레드에서 실행
  3. 잠금 위반 짧은 재시도(최대 5회·50ms)
  4. `SaveReference`인데 저장 대리자가 없으면 시작 즉시 `InvalidOperationException`
  5. 일시적 읽기 결과(Unavailable·Failed)는 다음 펼침에서 다시 읽기
- 9차 관련 테스트 `review9-green.xml` 461/461.
- 최종 전체 EditMode `phase2-full-final.xml`(HEAD `80fee58`): 1,699 중 통과 1,695, 실패 0, 건너뜀 4(Explicit 2 미실행, 링크 권한 2), 164초. 이전 1,350건·1,676건 이름 누락 0. 구현 누적 토큰 812,073.

## 부작용과 한계

- batch 테스트가 `%LOCALAPPDATA%\Unity\Editor\Editor.log`를 덮어썼다. 당시 이 프로젝트의 사용자 Editor는 닫혀 있었다.
- TODO 7 전체 실행 중, 이를 감싼 구현 에이전트의 셸이 메모리 부족으로 종료됐다. batch Unity는 끝까지 실행됐고 Master가 결과를 확인했다.
- 실제 응답으로 참고 저장이 성공하는지는 미확인이다. 경기 시각 필드, 카탈로그 밖 ID의 문자 집합, 성급·단계 범위도 마찬가지다. 사용자가 참고 저장을 켜고 수집해야 확인할 수 있다.
