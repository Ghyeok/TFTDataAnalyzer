# 2단계 구현 계획: 패치 미확인 참고 분석(C-1)

상태: **완료**(2026-11-30 사용자 최종 승인, PR #46 main `6f3f324`). 이전 상태: **승인됨**(2026-11-30 사용자 승인, 수정안 5판). 사용자는 처음에 "승인만 기록"을 선택했고, 같은 날 "지금 개발 시작"을 지시했다.

2026-11-30 진행 상태: TODO 1~7은 구현·독립 검수·QA를 통과했다. TODO 8은 CodeRabbit만 남았고, TODO 9는 문서를 PR에 넣었으며 Notion은 병합 후에 한다. 결과는 [개발 보고](Phase2DevelopmentReport.md)와 [QA 보고](Phase2QAReport.md)에 있다.

승인까지의 경과는 다음과 같다.

- 2판 재검토: A pass, B revise(P1 1·P2 5·P3 4) → 3판에 반영했다.
- 3판 확인: B revise(P2 1·P3 3) → 4판에 반영했다.
- 4판 확인: B pass(새 지적 0).
- 사용자 요청(2026-11-30)으로 4판을 A에 재확인했다. A pass(P3 2, 미확인 3) → 5판에 반영했다.
- 5판 확인: B pass(P3 1). 그 P3(모두 삭제의 확인·게이트 순서)도 반영했다.

기준 `63403da`(4판까지의 기록은 `05ce85a`에 병합). 작성: Master(Claude Opus 5.5), 2026-11-30.

근거: [통합 검토](Phase2PlanningReview.md), [초안](Phase2PlanningDraft.md), [기획 A](../raw/Phase2PlanningAgentA.md), [기획 B](../raw/Phase2PlanningAgentB.md). 실제 Riot API 호출은 이 계획의 범위가 아니다. 수집은 사용자가 UI로 직접 한다.

## 목표

정상 경로가 받지 못하는 "패치 미확인·증강 미제공" 경기를 확정 통계와 물리적으로 분리해 보관한다. 그리고 세트·큐·`data_version` 단위로 기물·활성 시너지·아이템의 포함 보드 참고 통계를 보여 준다.

## 범위

- **포함**: 참고 판독기, 참고 기록, 참고 저장소, 수집 연결(플래그, 기본 꺼짐), 참고 집계·평가, 표시 이름 바인딩, 분석 탭 접이식 영역, 수집 탭 체크박스, 분리 보장 테스트, 화면 검증 도구 확장, 문서.
- **제외**
  - B(정상 경로 확장), 날짜·세트 기반 패치 추정
  - 조합·쌍·증강 지표, CSV, 날짜 필터, 세트별 부분 삭제
  - 실행 간 사전 중복 제외
  - 정상 관측·불완전 기록 스키마 변경
  - `MatchAnonymizer.Read`·`Project`·불완전 추출 로직 변경
  - 실제 Riot API 실행, Player 빌드 노출

## 설계

### 1. 위치

- 코드는 `Assets/TFTAnalyzer/Editor/Reference/`에 둔다. 네임스페이스는 `TFTAnalyzer.Editor.Reference`, 어셈블리는 `TFTAnalyzer.Editor`(`includePlatforms: ["Editor"]`)다. Core는 바꾸지 않는다.
- 별도 asmdef는 쓰지 않는다. 수집 서비스와 창이 `TFTAnalyzer.Editor`에 있어 순환 참조가 되기 때문이다. 분리는 §8의 IL 검사로 보장한다.

### 2. 참고 판독기 `ReferenceMatchReader`

- **입력**: `ReadWithIncomplete`의 완결 캡처 메모리다. 크기는 이미 `CapturedInput`이 8MiB로 제한한다.
- **재사용**
  - `MatchAnonymizer.StrictSyntaxReader`
  - `MatchAnonymizer.StrictReader`: MaxDepth 32, `DateParseHandling.None`, 중복 속성·주석·확장 거부
  - 릴리스 판정: `VersionShapeSignature.TryExtractRelease`(정상 정규식과의 동등성 테스트로 고정)
  - 속성 이름은 기존과 같이 대소문자를 무시하고 비교한다.
- **토큰 규칙**: 정수 필드는 `JsonToken.Integer`만 받는다. 문자열 숫자, 실수, `long` 변환 오버플로는 거부한다. 문자열 필드는 `JsonToken.String`만 받는다.
- **읽는 필드**
  - `metadata.match_id`, `metadata.data_version`
  - `info.game_version`, `info.game_datetime`, `info.queue_id`, `info.tft_set_number`
  - `info.participants[]`의 `placement`, `augments`(존재 여부만), `units[].{character_id, tier, itemNames}`, `traits[].{name, tier_current}`
  - 그 밖의 값(PUUID·이름·companion·`last_round` 등)은 보관하지 않고 건너뛴다.
- **판정**: 모든 필드를 읽은 뒤 아래 순서로 평가하고, 처음 위반한 사유 하나를 반환한다. 필드가 없거나 타입이 다르면 그 순서의 위반으로 본다. 예외는 순서 14의 `game_datetime` 하나다. 이 필드는 없으면 통과하고, 값이 `null`이면 위반이다.

| 순서 | 통과 조건 | 위반 사유 |
|---|---|---|
| 1 | 구문 유효, 루트·`metadata`·`info`가 객체 | `reference_payload_invalid` |
| 2 | `match_id` 문자열이 요청 ID와 같음 | `reference_identity_mismatch` |
| 3 | `queue_id` 정수가 요청 큐와 같음 | `reference_queue_mismatch` |
| 4 | 어떤 참가자에도 `augments` 속성이 없음(`null`·`[]`도 속성이 있으면 위반) | `reference_augments_present` |
| 5 | `game_version` 문자열, 공백 제거 후 비어 있지 않음, 256자 이하 | `reference_game_version_invalid` |
| 6 | 정상 규칙으로 릴리스를 추출할 수 없음 | `reference_release_extractable` |
| 7 | `data_version` 문자열이 허용목록 {"6"}에 있음 | `reference_data_version_unsupported` |
| 8 | `tft_set_number` 정수 1..99 | `reference_set_invalid` |
| 9 | 참가자 배열 원소가 정확히 8개 객체, `placement` 정수 1..8, 중복 없음 | `reference_participants_invalid` |
| 10 | `units`·`traits`·`itemNames`는 배열, 원소는 객체·문자열, `tier`·`tier_current`는 정수 | `reference_board_invalid` |
| 11 | 기물 0..64, 시너지 0..64, 기물당 아이템 0..16(정상 경로는 기물 1개 이상을 요구하지만, 빈 보드는 어떤 대상의 포함 보드도 되지 않아 집계에 영향이 없으므로 받는다) | `reference_limits_exceeded` |
| 12 | `tier` 1..9, `tier_current` 0..16 | `reference_tier_out_of_range` |
| 13 | 정적 ID(기물·아이템·시너지)가 `^[A-Za-z0-9_]{1,96}$` | `reference_static_id_invalid` |
| 14 | `game_datetime`이 없으면 날짜 없음으로 통과. 있으면 정수 Unix ms, 2019-01-01 이상 2100-01-01 미만(`null`·문자열·실수는 위반) | `reference_date_invalid` |
| 15 | 정규 직렬화 결과 64KiB 이하 | `reference_record_too_large` |

- **결과**: `ReferenceReadOutcome`은 `Accepted(기록)` 또는 `Rejected(사유)`다. 예외 메시지·원문 조각은 담지 않는다.
- 판독기 밖에서 정하는 사유가 하나 더 있다. 캡처 실패나 크기 초과로 판독 자체를 할 수 없으면 `reference_input_unreadable`이다(§5). 사유 코드는 모두 16개다.

### 3. 참고 기록 `ReferenceMatchRecord`

- 정규 JSON 한 줄이다: `{"schema":1,"key":"<hex64>","set":18,"queue":1100,"region":"asia","tierBucket":"ALL","dataVersion":"6","playedDayUtc":"2026-11-15"|null,"participants":[{"placement":1,"units":[{"id":"…","tier":2,"items":["…"]}],"traits":[{"id":"…","tier":1}]}]}`
- `region`·`tierBucket`은 응답 값이 아니라 수집 요청의 라벨이다(`MatchCollectionRequest.Region`·`TierBucket`). 정상 관측의 `MetricScope`와 같은 범위 구분을 유지해, 다른 지역·티어로 모은 경기가 한 표에 섞이지 않게 한다. 정상 관측 저장소도 이미 저장하는 값이며 플레이어 식별자가 아니다.
  - 쓰기 때는 이미 제한돼 있다. `region`은 `RiotRouting.ForPlatform`이 `asia`·`americas`·`europe`만 내고, `tierBucket`은 `MatchCollectionRequest`의 허용목록을 통과한 값만 온다.
  - 역직렬화 때도 같은 허용목록으로 검사한다(대소문자 구분, 공백 불허, `tierBucket` 목록은 `MatchCollectionRequest`의 것을 internal로 공유). 어긋나면 `Corrupt`다. 같은 범위가 표기 차이로 쪼개지거나, 검증되지 않은 문자열이 저장소에 남지 않게 하기 위해서다(A 4판 P3).
- 참가자는 placement 순으로 정렬한다. 기물·시너지·아이템은 원문 순서를 유지한다.
- 증강, `game_version`, 카탈로그 해시, `last_round`, 경기 ID, PUUID는 **타입에 멤버가 없다**.
- 정적 ID는 검증된 원문을 저장한다. 게임 데이터 ID이며 플레이어 식별자가 아니다. 시너지는 `tier_current` 원값(0 포함)을 저장한다.
- **키**: `key = HMAC-SHA256(참고 키, "reference-match-v1|" + matchId)`의 소문자 hex다. 판독 결과에는 키가 없고, 저장소가 `Save(record, matchId)`에서 계산한다. 경기 ID는 메모리에서만 쓰며 기록·로그·예외에 남기지 않는다.
- 역직렬화는 허용목록 키만 받는다. 정규 재직렬화가 원문과 바이트 단위로 같을 때만 받는다(`ObservationJson`과 같은 방식).

### 4. 참고 저장소 `ReferenceMatchStore`

- **경로**: `AnalyzerStorePaths.RootDirectory/reference/`에서 유도한다(`rootOverride` 포함).
  - 파일은 `reference-matches.ndjson`, `reference.key`, `reference.lock`이다.
  - 모든 파일 경계에서 루트, 디렉터리, 각 파일에 `RejectReparsePoints`를 적용한다.
  - `reference.key.tmp`도 같은 검사 대상이다.
- **잠금**: 모든 파일 작업(세션 열기·추가·읽기·모두 삭제)은 그 작업 동안만 `reference.lock`을 `FileShare.None`으로 연다. 실행 내내 잡지 않는다. 그래서 창 닫기, 도메인 리로드, 취소가 있어도 잠금이 오래 남지 않는다. 잠금을 얻지 못하면 `Unavailable`이다. 이 상태는 다른 Editor 프로세스가 작업 중일 때만 생긴다. 같은 프로세스 안의 경합은 아래 게이트가 막는다.
- **프로세스 내 직렬화**: 참고 저장소의 작업은 수집·분석과 같은 `AnalyzerStoreOperations.Shared` 게이트 안에서 실행한다. 이 게이트는 재진입이 되지 않는 `SemaphoreSlim(1,1)`이므로 **게이트는 호출자가 한 번만 잡는다.**
  - `ReferenceMatchStore`는 게이트를 직접 잡지 않는다.
  - 세션 열기·추가·닫기는 `CollectionService.CollectAsync`가 이미 잡은 게이트 안에서 실행한다.
  - 분석 탭의 읽기는 `Shared.RunAsync`로 한 번 잡는다.
  - 모두 삭제는 기다리지 않는다. 순서는 **확인 → `TryRunAsync` → 잠금 → 삭제**로 고정한다. 확인 대화가 떠 있는 동안에는 게이트를 잡지 않는다(B 5판 P3). 새 `AnalyzerStoreOperations.TryRunAsync`(`WaitAsync(0)`)로 게이트를 즉시 얻을 때만 실행한다. 얻지 못하면 삭제는 0회이고 "다른 작업(수집·분석) 중이라 삭제하지 않았습니다. 끝난 뒤 다시 시도해 주세요"를 표시한다. 확인을 받은 파괴적 작업이 대기열에 남았다가, 사용자가 보지 못한 새 기록까지 나중에 지우는 일을 막기 위해서다(A 4판 미확인 3).
  - 같은 창에서 수집 중이면 참고 읽기·삭제를 UI에서 비활성으로 둔다(§7). 다른 창에서 수집 중이면 이 창의 읽기는 수집이 끝날 때까지 게이트에서 비동기로 기다린다. 창은 멈추지 않고 "읽는 중"을 표시한다.
- **쓰기 세션**: 메모리 상태다. 키 집합, 기록 수, 커밋된 파일 길이, 키 바이트를 담는다. 파일 핸들은 갖지 않는다.
  - 소유자는 `CollectionService.CollectAsync`다. 플래그가 켜져 있으면 게이트 안의 작업을 시작할 때 백그라운드 스레드(`Task.Run`)에서 연다. 64MiB 복구 읽기가 Editor 메인 스레드를 막지 않게 하기 위해서다. 실행이 끝나거나 취소·예외로 끝나면 `finally`에서 닫고, 키 바이트를 지운다.
  - `reference/` 디렉터리가 없으면 잠금 없이 빈 세션(기록 0, 키 없음)으로 연다. 디렉터리·잠금 파일·키는 첫 저장의 잠금 안에서 만든다. 그래서 세션 열기는 디렉터리나 파일을 만들지 않는다.
- **복구**(세션 열기·읽기 때 1회)
  - "기록 있음"은 완결 행이 1개 이상이라는 뜻이다.
  - 완결 행은 비어 있지 않아야 하고, 정규 역직렬화가 되고, 키가 중복되지 않아야 한다. 하나라도 어긋나면 `Corrupt`다. 저장과 분석을 모두 거부하고 부분 결과를 내지 않는다.
  - 마지막 미종결 꼬리는 64KiB 이하일 때만 잘라낸다(충돌 복구). 그보다 길면 `Corrupt`다.
- **키**: 32바이트 난수를 잠금 안에서 `reference.key.tmp`에 `FileMode.Create`로 쓰고, `Flush(true)` 후 이동해 만든다. 남은 tmp 파일은 덮어쓴다. 길이가 정확히 32바이트일 때만 유효하다. 키 파일 읽기의 IO 오류는 `Failed`다. 키 바이트는 출력·로그·예외에 넣지 않는다.

| 기록 | 키 | 저장·중복 판정 | 분석 읽기 |
|---|---|---|---|
| 없음 | 없음·무효 | 키를 (다시) 만든 뒤 저장. 중복 이력이 없어 안전하다 | 빈 상태 |
| 있음·없음 | 유효 | 허용 | 허용 |
| 있음 | 없음·무효 | `KeyUnavailable`로 거부 | 허용(경고, 모두 삭제 안내) |

- **추가**(잠금 안에서)
  1. 실제 파일 길이가 세션의 커밋 길이와 다르면 다시 복구한다. 다른 프로세스가 썼거나 꼬리가 남은 경우다. 복구 결과가 `Corrupt`면 그 결과를 반환한다. 다시 복구할 때는 키 파일도 다시 읽는다. 키가 세션의 키와 다르거나 없어졌으면(다른 프로세스의 모두 삭제·재생성) `KeyUnavailable`을 반환한다. 옛 키로 중복 판정을 계속하지 않기 위해서다.
     - **2026-11-30 구현 이탈(개발 리드 승인, PR #46 CodeRabbit Major 반영)**: 외부 변경 감지를 길이 비교 대신 세션의 "세대 표식"으로 한다. 표식은 길이, `LastWriteTimeUtc`, 마지막 완결 행과 꼬리의 SHA-256이며, 세션 열기·재복구·자기 커밋 직후에 기록한다. 길이가 같은 교체(외부 모두 삭제에서 키만 남고, 새 세션이 같은 키로 같은 길이의 기록을 씀)를 잡지 못하면 중복 행이 추가돼 저장소가 `Corrupt`가 되기 때문이다. 생성 시각은 Windows 파일 터널링 때문에 쓰지 않는다.
  2. 판정 순서: `Duplicate`(키가 집합에 있음)를 먼저 보고, 그다음 `Full`(2,000경기에 도달했거나, 쓰면 파일이 64MiB를 넘음)을 본다. 자동 삭제는 없다.
  3. 파일 끝에 쓰고 `Flush(true)`한다. 성공하면 키 집합·기록 수·커밋 길이를 갱신한다.
  4. 쓰기가 실패하면 원래 길이로 자르고 다시 `Flush(true)`한다. 결과는 `Failed`이고, 복원 성공 여부와 관계없이 세션을 오염 상태로 표시한다. 오염된 세션은 더 쓰지 않는다. 남은 조각은 다음 세션의 복구가 처리한다.
  5. 내구 쓰기가 끝난 뒤의 취소는 `Saved`로 집계한다.
- **결과 열거**: `Saved`, `Duplicate`, `Full`, `Unavailable`, `Corrupt`, `KeyUnavailable`, `Failed`. 예외는 경로·내용이 없는 고정 메시지로 감싼다.
- **모두 삭제**: 잠금 → 기록 파일 → 키 → 잠금 해제 → 잠금 파일·빈 디렉터리 순서로 지운다.
  - **2026-11-30 구현 이탈(개발 리드 승인, PR #46 CodeRabbit 반영)**: 기록·키·임시 키만 지우고 잠금 파일과 디렉터리는 남긴다. 다른 프로세스의 저장이 디렉터리를 확인한 직후 삭제되면 그 저장이 실패하는 경합을 피하기 위해서다. `reference/`가 처음부터 없으면 여전히 아무것도 만들지 않는다. "기록 있음"은 완결 행 기준이라 남은 잠금 파일과 디렉터리는 빈 상태로 판정된다.
  - `Corrupt`·`KeyUnavailable` 상태에서도 동작한다.
  - 기록 삭제가 실패하면 키를 남기고 실패를 반환한다. 키만 사라진 영구 차단 상태를 만들지 않기 위해서다.

### 5. 수집 연결

- **플래그**: `MatchCollectionRequest`에 `SaveReference`(생성자 선택 인자, 기본 false)를 더한다. 수집 확인 대화의 요약에 참고 저장 켜짐·꺼짐을 표시한다.
- **판독 지점**: `MatchAnonymizer.ReadWithIncomplete`에 선택 인자 `ReferenceMatchReader reference = null`을 더하고, 결과 `MatchReadWithIncompleteResult`에 `Reference`를 더한다. 판독기는 주입된 팩터리가 만든다. 플래그가 꺼져 있으면 팩터리를 부르지 않는다.
  - `null`이면 판독기를 부르지 않고 `Reference`도 `null`이다. 기존 결과는 완전히 같다.
  - 판독기가 있고 정상 경로가 받지 않았으면, 지역 변수 `reference`를 `Rejected(reference_input_unreadable)`로 초기화한다. `capture.Failed` 반환(현재 36행), `Complete()` 실패로 catch-all에 가는 반환(현재 61행), 그 밖의 모든 반환(현재 40·43·52행)에 이 변수를 넣는다. 그래서 어느 경로로 끝나도 참고 결과가 하나 나온다.
  - 실행 시점: `capture.Complete()` 성공 직후(현재 37~38행 다음), 공백 `expectedMatchId` 검사(현재 39행)와 기존 불완전 추출보다 먼저, 별도 `try`에서 실행한다. 공백 경기 ID는 판독기가 `reference_identity_mismatch`로 판정한다.
  - 참고 `try`의 catch는 기존 56행과 같은 `when (cancellationToken.IsCancellationRequested)` 필터로 취소만 전파한다. 그 밖의 예외는 `reference_payload_invalid`로 바꾼다.
  - 기존 불완전 추출의 순서와 예외 처리, `normal`·`failure`·불완전 후보 값은 바꾸지 않는다.
- **`CollectOne`**: 기존 불완전 저장 다음에, 별도 `try`에서 참고 결과를 처리한다.
  - `Accepted`면 주입된 저장 대리자를 부르고, `Rejected`면 사유별 카운터를 올린다. `reference_input_unreadable`도 `Rejected`의 한 사유로 센다.
  - 참고 처리는 실행을 멈추지 않는다. `Failed`·`Filtered`·불완전 카운터에 섞이지 않는다.
  - **래치**: 저장 결과가 `Corrupt`, `KeyUnavailable`, `Unavailable`, `Failed`면 래치를 건다. 그 실행의 남은 참고 후보는 저장을 시도하지 않고 `ReferenceFailed`로 센다. 처음 래치를 건 원인은 고정 열거값 `ReferenceLatchReason`(`none`, `corrupt`, `key_unavailable`, `unavailable`, `io_failed`)으로 남긴다. `io_failed`는 쓰기 실패와 키 읽기 등 그 밖의 IO 실패를 모두 뜻한다. 세션 열기 자체가 실패해도 같은 원인으로 래치한다.
- **요약**: `MatchCollectionSummary` 생성자 끝에 선택 인자를 더한다. `ReferenceSaved`, `ReferenceDuplicate`, `ReferenceFull`, `ReferenceRejected`(사유 코드별 읽기 전용 개수 포함), `ReferenceFailed`, `ReferenceLatchReason`이다. 기존 호출과 테스트는 그대로 컴파일된다.
- **불변식**: 플래그가 켜져 있으면 `ReferenceSaved + ReferenceDuplicate + ReferenceFull + ReferenceRejected + ReferenceFailed`는, `Fetched`이고 `NormalResult?.IsAccepted != true`이며 취소로 끝나지 않은 응답 수와 같다. `CollectOne`에서 참고 처리 전에 취소된 응답은 세지 않는다.
- **안내**(A-P3-4): 수집 탭과 사용법 문서에 아래를 적는다.
  - 플래그를 켜도 정상 경로 실패(증강 누락)는 그대로 집계된다.
  - 불완전 기록 저장도 그대로 일어나며, 128건 상한에 도달하면 `IncompleteFull`이 늘어난다.
  - 실행 간 사전 중복 제외가 없어, 반복 수집하면 같은 최신 경기를 다시 요청해 상세 요청 예산을 쓴다.

### 6. 참고 집계와 평가

- **입력**: 선택한 (세트, 큐, `region`, `tierBucket`, `dataVersion`)의 기록이다. 결과는 메모리에서만 계산하고 집계 캐시(`AggregateStore`)를 쓰지 않는다.
- **종류**
  - 기물: `character_id`
  - 활성 시너지: `tier_current ≥ 1`, 단계 무관
  - 아이템: 보드의 모든 기물이 가진 `itemNames`
- **계수**: 보드 단위로 존재 여부만 센다. 한 보드에 같은 기물이 여럿 있거나, 같은 아이템이 여러 기물 또는 한 기물에 여러 개 있어도 1이다.
- **지표**: 포함 보드 수 n, 포함 경기 수, 평균 순위, Top4·1위 개수와 비율, 비율의 Wilson 95% 구간이다. 구간 계산은 기존 `WilsonInterval`을 재사용한다.
- **하한**: 유효 하한은 max(`MetricPolicy.MinimumSampleFloor`, 분석 탭 최소 표본 입력값)이다.
  - n이 하한보다 작으면 개수(n, 포함 경기 수)만 보이고, 평균·비율·구간은 숨긴다.
  - **정상 정책(하한 미달에도 평균 표시)보다 엄격하며, 의도된 차이다.**
- **요약 표시**: 기록 수, 날짜 범위와 날짜 미제공 수, `dataVersion` 값, 하한 미달 항목 수/전체 항목 수, 기준선 평균 순위 4.5.

### 7. 표시 이름과 UI

- **이름 바인딩**
  - 활성 카탈로그가 유효하고 `SetNumber`가 선택 세트와 같을 때만 이름을 붙이고 "(이름: 카탈로그 {릴리스} 기준, 실제 패치 미확인)"을 표시한다.
  - 세트가 다르면 모든 ID를 원문과 "카탈로그 세트 불일치"로 표시한다.
  - 카탈로그에 없는 ID는 원문과 "카탈로그 미등록"으로 표시한다.
  - 기록에는 카탈로그 정보를 남기지 않는다.
- **분석 탭**: 기본으로 접힌 영역 "참고 분석 — 패치 미확인"을 둔다. 펼칠 때만 비동기로 읽고, 접혀 있으면 파일을 열지 않는다. 화면 모델은 정상 `AnalysisViewModel`과 분리한다.
- **주입**: 참고 화면 모델과 저장소 소스는 창 필드와 `Configure` 인자로 주입받는다(`if (_x == null)`이면 기본값 생성). 검증 도구가 합성 소스를 넣으면 실제 Library 경로를 열지 않는다.
- **수집 중 신호**: 창이 `CollectionViewModel`의 실행 상태를 참고 화면 모델에 전달한다. 수집 중에는 새로 읽기와 모두 삭제를 비활성으로 두고 "수집 중에는 참고 기록을 읽거나 지울 수 없음"을 표시한다.
- **고정 경고 7개**
  1. 패치 미확인
  2. `data_version` 의미 미검증
  3. 증강 정보 없음
  4. 확정 통계와 합치지 않으며 CSV가 없음
  5. 여러 패치가 섞였을 수 있음
  6. seed 플레이어 보드 편향(모든 경기에 포함됨)
  7. 같은 로비 보드끼리 상관돼 구간이 불확실성을 과소평가할 수 있음
- **컨트롤**: 세트·큐·지역·티어 구간·`dataVersion` 선택, 종류 선택, 표, 요약, "참고 기록 모두 삭제" 버튼.
  - 삭제 버튼은 수집 중에는 비활성이다.
  - 확인은 주입 가능한 `Func<string,bool>`로 받는다. 거절하면 삭제는 0회다.
- **오류 상태**: 빈 저장소, `Corrupt`(모두 삭제 안내), 키 없음(저장 불가 경고, 모두 삭제 안내), 잠금 중(다른 Editor가 사용 중).
- **수집 탭**
  - 체크박스 "패치 미확인 경기를 참고 기록으로 저장(확정 통계와 분리)"(기본 꺼짐)
  - 결과 줄: 참고 저장·중복·가득 참·거부(사유별)·실패와 래치 원인
  - §5 안내 문구

### 8. 분리 보장

- **검사 방식**
  - 메서드 본문 IL 토큰 스캔(`GetMethodBody().GetILAsByteArray()` + `Module.Resolve*`)
  - 필드·속성·메서드 시그니처, 기반 타입, 인터페이스 검사
  - 대상 타입은 모든 바인딩의 중첩 타입과 컴파일러 생성 타입(async 상태 기계, 람다 클로저)까지 재귀로 포함한다.
  - 1단계 `MatchShapeStoreInvarianceTests`의 IL 검사를 재사용하고 확장한다.
- **정상 → 참고 금지**: 아래 타입은 `TFTAnalyzer.Editor.Reference`의 어떤 타입도 참조하지 않는다.
  - `AnalysisService`, `AnalysisViewModel`, `AggregateBuilder`, `AggregateStore`
  - `AnalysisCsvExporter`, `ObservationStore`, `ObservationJson`, `IncompleteMatchStore`
- **참고 → 정상 금지**: 네임스페이스로 열거한 모든 참고 타입은 아래 타입을 참조하지 않는다.
  - `ObservationStore`, `ObservationJson`, `AggregateStore`, `AggregateBuilder`
  - `AnalysisCsvExporter`, `IncompleteMatchStore`, `AnonymousMatchObservation`
  - CSV 내보내기의 입력과 화면 행 타입: `MetricPresentation`, `MetricPolicy`, `MetricRowViewModel`, `AnalysisFilters`. 참고 행이 내보내기 입력으로 만들어지는 경로를 구조적으로 막기 위해서다. 하한 상수 `MetricPolicy.MinimumSampleFloor`는 컴파일 때 값으로 들어가므로 이 금지와 충돌하지 않는다.
- **구조 검사**
  - 기록 타입에 증강·버전·경기 ID 멤버가 없다.
  - 참고 타입은 모두 `TFTAnalyzer.Editor` 어셈블리에 있고, 그 asmdef의 `includePlatforms`는 `["Editor"]`뿐이다.

### 9. 화면 검증

- 분석 검증 도구에 합성 참고 소스 주입을 추가한다. `NoReferenceStore`로 실제 Library 저장소를 열지 않고, 실제 경로 열기가 0회였다는 증거(파일 트리 해시 또는 소스 호출 수)를 결과에 남긴다. "잠금 중" 상태는 VM 테스트로만 확인한다.
- 캡처 상태 6개(접힘, 펼침과 표, 하한 미달, 빈 저장소, 손상, 키 없음)를 940/500px로 추가한다. 창 정리는 [검증 절차](../../../../../../docs/unity-editor-validation.md)를 따른다.
- 수집 탭 체크박스와 결과 줄은 기존 수집 검증 도구로 캡처한다.

## 표본 규모

보드 하나는 참가자 한 명의 최종 보드다. 경기당 8개다. 대상의 보드 포함률이 p이면, 포함 보드 100개에 필요한 경기 수는 `100 / (8p)`다.

| 포함률 p | 25% | 10% | 5% | 2% | 0.66% |
|---|---|---|---|---|---|
| 필요 경기 수 | 50 | 125 | 250 | 625 | 1,894 |

- **정확한 조합 단위는 제공하지 않는다.** 1단계의 가장 흔한 조합(6/152)도 100에 도달하려면 약 320경기가 필요하다. 고유 조합 137개 중 130개는 한 번만 나왔다.
- **2,000경기는 저장 상한이며, 도달 목표가 아니다.** 실제로 모을 수 있는 수는 seed 수와 seed별 세트 18 이력 깊이에 달려 있다.
  - 한 실행은 최신 ID부터 최대 1,000개를 훑는다.
  - 반복 실행은 대부분 이미 본 경기를 다시 받는다.
  - 단일 seed로 얼마나 모을 수 있는지는 미검증이다.
- 모든 경기에 seed 플레이어의 보드가 들어 있다. 그래서 보드의 1/8 이상이 같은 플레이어의 선택이다. 이 편향은 화면 경고 6번으로 알린다.

## 상위·하위 계약 대응

| 상위 계약 | C-1 하위 계약 |
|---|---|
| 2026-11-05 결정: 패치 미확인 경기를 확정 패치 통계에 합치지 않는다 | 별도 루트·타입·집계를 쓴다. 양방향 IL 분리 검사를 둔다. 정상 `Read`·`Project`·불완전 추출은 바꾸지 않는다 |
| `MetricPolicy` 하한 100 | 같은 상수와 사용자 입력의 최댓값을 쓴다. 표본 단위는 포함 보드다. 하한 미달 시 평균까지 숨겨 정상보다 엄격하다 |
| 증강 미제공 ≠ 빈 목록 | 기록 타입에 증강이 없다. `augments` 속성이 있으면 값과 무관하게 거부한다. 증강 지표·필터는 없다 |
| `data_version` other를 무조건 받지 않는다 | 허용목록 {"6"}만 받고, 기록·집계 키에 `dataVersion`을 넣는다 |
| 정상 집계 범위 `MetricScope`(카탈로그·지역·큐·티어 구간) | 카탈로그 대신 세트를 쓰고(패치 미확인), 지역·큐·티어 구간은 같게 나눈다 |
| 저장소 상태 파일의 reparse point 거부와 손상 시 비차단 | 모든 파일과 tmp에 `RejectReparsePoints`. 손상·키 없음·잠금 실패는 래치로 참고 저장만 멈추고 수집은 계속한다 |
| 원본 응답·경기 ID·플레이어 식별자를 저장하지 않는다 | 필드 허용목록, HMAC 중복 키, 일 단위 날짜, sentinel 누출 테스트로 보장한다 |
| 개인 연구용 Editor 한정 | `TFTAnalyzer.Editor`(Editor 전용)에만 둔다. Core는 바꾸지 않는다 |
| 실제 호출은 사용자 승인 | 이 계획에는 실제 호출이 없다 |

## TODO와 완료 조건

| TODO | 완료·검수 조건 |
|---|---|
| 1. 판독기·기록 | (a) 1단계 실측 형태의 합성 응답(`game_version` 서명 `aaa_{x:6-8}_{x:6-8}_?.?.?.?`, `data_version` "6", 전 참가자 `augments` 없음)을 받고, 저장 JSON 키 집합이 허용목록과 정확히 같다. (b) §2 사유 15개마다 단일 위반 테스트가 있고, 복수 위반이면 표의 첫 사유가 나온다. (c) `augments`가 `null`·`[]`이거나 일부 참가자에게만 있으면 모두 `reference_augments_present`다. (d) `game_datetime`이 없으면 `playedDayUtc`가 null인 채 수락된다. `null`·문자열·실수, 경계값 2019-01-01 직전·당일과 2100-01-01 직전·당일을 검사한다. (e) PUUID·이름·경기 ID·`game_version` 원문 sentinel이 기록 바이트와 예외 메시지에 없다. (f) 정규 재직렬화 불일치와 미지 키를 거부한다 |
| 2. 저장소 | 각각 테스트한다: 상한(2,000경기·64MiB·64KiB), `Duplicate`가 `Full`보다 먼저, 키 상태표 3행(기록 없음·키 무효면 재생성), 키 길이 0·31·33, 남은 tmp 덮어쓰기, 키 읽기 IO 오류 시 `Failed`, 미종결 꼬리 복구, 64KiB보다 긴 꼬리·빈 완결 행·완결 행 손상, 허용목록 밖의 `region`·`tierBucket`(대소문자 변형·공백 포함) 시 `Corrupt`(저장·읽기 거부), 다른 프로세스 잠금 시 `Unavailable`, 쓰기 실패 주입 시 원래 길이 복원과 세션 오염, **쓰기 실패와 복원 실패를 함께 주입하면 다음 추가를 하지 않고, 다음 세션의 읽기가 기존 기록을 손상 없이 반환**, 커밋 길이 불일치 시 재복구, 재복구 때 키가 바뀌었거나 없어졌으면 `KeyUnavailable`, 내구 쓰기 후 취소 시 `Saved`, `reference/`가 없을 때 세션 열기가 디렉터리·잠금 파일을 만들지 않고 첫 저장이 잠금 안에서 만듦, 작업이 끝나면 잠금 파일 핸들이 닫힘, reparse point 거부(루트·디렉터리·파일·tmp), 모두 삭제(정상·손상·키 없음 상태, 기록 삭제 실패 시 키 유지), `rootOverride` 경로 유도 |
| 3. 수집 연결 | **꺼짐**: 기존 `MatchCollectionServiceTests`·`MatchAnonymizerTests`·`IncompleteMatchExtractionTests`가 통과한다. 판독기 `null`과 인자 생략의 결과(`NormalResult`·`Failure`·`IncompleteCandidate`)와 요약 필드가 같다. 판독기 팩터리 호출 수가 0이다. 같은 입력으로 꺼짐 실행과 기존 실행의 저장소 루트 파일 트리 해시가 같고, `reference/`가 존재하지 않는다. 이 비교는 격리 보고서가 생기지 않는 입력(카탈로그에 없는 ID가 없는 응답)을 쓰거나 `saveReport`를 주입해, 보고서의 완료 시각 차이로 해시가 흔들리지 않게 한다. **켜짐**: §5 불변식이 성립한다. `capture.Failed`, 8MiB 초과, `Complete()` 실패, 불완전 추출 예외, 공백 경기 ID, 외부 취소 각각에서 참고 결과가 정확히 1개다(취소는 0개). 앞의 두 경우는 `reference_input_unreadable`이다. 불완전 추출 예외가 참고 처리를 막지 않고, 그 반대도 같다. 래치(원인 5종)가 동작한다. 참고 저장 예외가 실행을 멈추지 않는다. 세션은 실행이 끝나거나 취소·예외로 끝나도 닫힌다. 취소 의미가 §4와 같다. **실제 `CollectionService`와 `Shared` 게이트를 거치는 켜짐 실행에서 참고 저장이 일어나고, 제한 시간 안에 실행이 끝난다**(게이트 재진입 교착 없음) |
| 4. 집계·평가 | 손계산 고정 데이터(중복 기물, 같은 아이템 여러 개, tier 0 시너지, 하한 경계 99/100, 다른 `dataVersion`·지역·티어 구간, `playedDayUtc` null 포함)의 기대값 표와 같다. 하한 미달이면 평균·비율·구간이 null이고, 포함 보드 수와 포함 경기 수는 그대로 남는다. 요약의 날짜 범위·날짜 미제공 수·기준선 4.5가 기대값과 같다. 유효 하한이 max(100, 입력값)이다. 이름 바인딩 3경우(세트 일치·불일치·미등록)를 검사한다 |
| 5. UI | VM 테스트: 기본 접힘, 접힘 중 저장소 열기 0회, 경고 7개 문구, 하한 미달 시 평균·비율·구간 null과 개수 표시, "날짜 미제공 n건" 문구, 게이트를 즉시 얻지 못하면 모두 삭제 0회와 안내 문구, 확인자 호출 시점에 게이트가 비어 있음, 수집 중 읽기·삭제 비활성과 안내 문구, 확인 거절 시 삭제 0회, 오류 상태 4종 문구, 기록 없음·키 무효 상태에서도 모두 삭제 가능, 읽기·모두 삭제가 게이트를 한 번만 잡음(저장소는 게이트를 잡지 않음). 분석 검증 도구로 6개 상태 × 940/500px 실제 PNG를 확인하고, 수집 검증 도구로 체크박스를 캡처한다. 실행 전후 창·프레임·포커스를 대조해 소유 창 잔류가 0이다 |
| 6. 분리 보장 | §8 IL 검사가 GREEN이다. 테스트 전용 위반 타입으로 검사기가 금지 참조(본문의 `new`, 정적 호출, 람다·async 내부 참조, CSV 입력 타입 포함)를 실제로 잡는지 RED를 확인한다 |
| 7. 회귀 | 관련 테스트에 더해, 공용 파서(`MatchAnonymizer`)와 수집 서비스를 바꾸므로 전체 EditMode를 실행한다. 기준 커밋의 통과 수 대비 결과를 기록한다. 모든 실행에서 `RIOT_API_KEY`·`RIOT_TFT_SEED_PUUIDS`를 제거한 증거를 남기고, `[Explicit]` 실행이 0이다 |
| 8. 검수 | 독립 코드검수(Claude 서브에이전트)의 P1·P2 미해결이 0이다. 공용 파서·저장소·개인정보에 관련된 중요 PR이므로 로컬 검토 후 CodeRabbit을 수동 요청하고, 최신 head의 미해결 의견 0과 필수 CI 통과를 확인한다 |
| 9. 문서·Notion | 사용법 문서(참고 분석, 첫 수집은 적은 경기 수로 거부 사유를 확인하도록 권장, §5 안내), README와 known-issues의 KI-003을 갱신한다. Notion 개발 일지를 갱신하고 링크를 확인한다 |

## 미확인

구현만으로는 해결되지 않는다.

- 실제 응답의 `game_datetime` 존재·형식, 기물·시너지·아이템 최대 개수, 성급·단계 범위, 카탈로그에 없는 실제 ID의 문자 집합. 사용자가 플래그를 켜고 수집한 뒤 사유별 거부 개수로만 확인할 수 있다. 그래서 처음에는 적은 경기 수로 수집하도록 안내한다.
- `data_version` "6"의 의미, 그리고 그 아래 필드의 의미가 "2"와 같은지.
- seed별 세트 18 이력 깊이와 2,000경기 도달 가능성.
- 2,000경기·64MiB 규모의 실제 읽기 시간. 세션 열기와 화면 읽기는 백그라운드에서 해 창을 막지 않는다.
- 도메인 리로드 중 진행 중이던 작업의 잠금 파일 핸들 해제. 잠금은 작업 동안만 잡으므로 영향 범위는 작업 하나로 줄었지만, 리로드 시점의 해제는 실행으로 확인하지 않았다.
