# 2단계 구현 기록

- 실행: Master 세션과 분리된 Claude Code 서브에이전트(`general-purpose`), 요청 모델 별칭 `opus`, effort `high`. 해석된 모델 ID는 하네스가 보고하지 않아 미확인이다. 1·2차 모두 같은 에이전트를 썼다(2차는 SendMessage로 재개).
- 작업트리: `Library/wt/ki003`, 브랜치 `claude/ki003-phase2-reference`, 기준 `e0b74a9`(main `e40b06a` + 단계 전환 체크포인트).
- 금지 조건: 네트워크·실제 Riot API, 환경 변수·비밀값 읽기, 실제 저장소 접근, `Assets/Plan/**`·문서 수정, 새 asmdef, 위임, GUI Editor 실행.
- 테스트 규칙: batch `unity test`를 매번 `env -u RIOT_API_KEY -u RIOT_TFT_SEED_PUUIDS`로 실행하고, 정확한 클래스 필터만 썼다. `MatchCollectionServiceTests`는 `[Explicit]` 1건을 정규식으로 제외했다. 각 XML에서 `runstate=Explicit` 0을 확인했다.

## 1차 (TODO 1·2·3·4·6)

- 사용량(하네스 보고): 토큰 417,589, 도구 140회, 2,449초(약 41분). batch 실행 14회, 그중 컴파일 오류 1회.

| TODO | 커밋 | RED (실패/전체) | GREEN |
|---|---|---|---|
| 1 판독기·기록 | `e6cb925` | 69/78 | 78/78 |
| 2 저장소 | `4cfd212` | 49/49 | 49/49 |
| 3 수집 연결 | `06dc6f3` | 23/27 | 27/27 |
| 4 집계·평가 | `dd410fc` | 10/10 | 10/10 |
| 6 분리 보장 | `d05ecf5` | 4/11(검사기 재귀를 일시로 끈 대조) | 11/11 |

- 1차 최종 묶음 실행 `phase2-batch1-final.xml`(HEAD `d05ecf5`): 543/543. 회귀 클래스 `MatchAnonymizerTests` 61, `IncompleteMatchExtractionTests` 39, `MatchCollectionServiceTests` 40, `RiotApiClientTests` 60, `IncompleteMatchStoreTests` 17, `ObservationStoreTests` 35, `MatchShapeStoreInvarianceTests` 6과 수집·분석 UI 클래스가 포함된다.
- 보고된 이탈 9건(검수자가 모두 수용)
  1. `ReferenceMatchReader`는 public이다(멤버는 internal).
  2. 판정 순서의 세부 해석을 정했다.
  3. 하한 미달이면 Top4·1위 개수도 숨긴다.
  4. "카탈로그 없음" 경우를 더했다.
  5. 대리자 예외는 `io_failed`로 래치한다.
  6. 참고 처리 직전에 취소를 확인한다.
  7. `OpenSession`은 토큰을 받지 않는다. 2차에서 토큰을 받도록 고쳤다.
  8. 모두 삭제 정리 실패는 무시한다. 2차에서 결과를 구분하도록 고쳤다.
  9. IL 검사기를 테스트 공용 `IlReferenceScanner`로 추출했다.
- 남긴 문제: 같은 길이로 교체되면 키 변경을 감지하지 못한다. 개발 리드가 "추가마다 키 재확인"으로 보강을 승인했다.

## 2차 (키 재확인, TODO 5, 검수 P3 반영, TODO 7)

- 사용량(하네스 보고, 1·2차 누적): 토큰 659,142, 도구 97회(2차 회차 기준 표시), 2차 약 1시간 40분. batch 실행 9회와 전체 실행 1회.

| 커밋 | 내용 | RED | GREEN |
|---|---|---|---|
| `a18064b` | 추가마다 키 재확인 | 1/50 | 62/62 |
| `aef0556` | TODO 5: `TryRunAsync`, 참고 분석 화면 모델·탭, 창 주입, 수집 체크박스·결과 줄·확인 대화 표시 | 28/47 | 150/151 → 테스트 버그 수정 후 VM 19/19 |
| `1621090` | 독립 검수 P3 9건과 확인 항목 2건 | 13/186(의도한 실패 12, 테스트 버그 1) | 207/207 |
| `e8b1d2e` | 화면 검증 도구 참고 모드(실행 안 함, 임시 컴파일 확인 10/10·오류 0) | — | — |

- 보고된 이탈
  1. 범위 선택을 드롭다운 하나로 했다.
  2. 검증 스크립트용으로 일부 타입을 public으로 했다(멤버는 internal).
  3. 기존 테스트 2건(`CollectionViewModelTests` 허용 타입 목록, `MatchShapeStoreInvarianceTests` 검사기 추출)을 고쳤다.
  4. 1차 생성자 확장으로 깨진 수집 검증 도구의 반사 생성을 고쳤다.
  5. 다시 펼쳐도 다시 읽지 않고 버튼으로 다시 읽는다. 잠금 파일 삭제 실패도 정리 실패로 본다. 테스트용 `Entered`·`IsHeld`를 `AnalyzerStoreOperations`에 두었다.
- TODO 7 전체 EditMode: 에이전트를 감싼 셸이 메모리 부족으로 종료됐다. batch Unity(16:13 시작)는 계속 돌아 16:16에 끝났고, Master가 결과를 확인했다.
  - `phase2-full.xml`(HEAD `e8b1d2e`): 전체 1,676, 통과 1,672, 실패 0, 건너뜀 4, 158초.
  - 건너뛴 4건: `[Explicit]` 2건(`DataDragonNetworkSmokeTests.VersionsEndpoint_ReturnsAtLeastOneSemanticVersion`, `MatchCollectionServiceTests.ConfiguredSeedCanCallOneIdPage`, 둘 다 미실행)과 링크 권한 때문에 Ignored된 2건. 1단계 전체 실행의 구성과 같다.
  - 테스트 이름 대조: 2026-11-16 전체 실행(`official-duplicate-boundary-full2.xml`, 1,350건)과 이번 부분 실행 XML 4개의 이름이 모두 이번 결과에 있다(누락 0).
- 부작용: batch 실행이 `%LOCALAPPDATA%\Unity\Editor\Editor.log`를 덮어썼다. 당시 이 프로젝트의 사용자 Editor는 열려 있지 않았다.

## 3차 (2차 독립 검수 P3-A~F)

- 사용량(하네스 보고, 누적): 토큰 680,154. 이 회차 약 5분.
- 커밋: `2131ff9`(제품: P3-A 접힌 채 수집이 끝나면 다음 펼칠 때 다시 읽기, P3-E 주석, P3-F 재복구 분기에서 유효 키 채택), `66d40f1`(도구: P3-B 증거 필드 분리, P3-C 수집 도구 합성 참고 소스 주입, P3-D 포커스 재설정).
- RED `phase3-red.xml` 2/81(의도한 2건). GREEN `phase3-green.xml` 323/323. 대상은 Reference 클래스 9개, `AnalyzerStoreOperationsTests`, `CollectionViewModelTests`, `CollectionTabTests`, `TftDataAnalyzerWindowTests`, `MatchShapeStoreInvarianceTests`이고, `[Explicit]` 실행은 0이다.
- 도구 C# 두 파일은 임시로 `Assets/Editor/__Ki003ToolCompileCheck/`에 복사해 함께 컴파일했다. 오류는 0이었고, 실행 직후 흔적까지 지웠다.

## 4차 (화면 검증 도구 정렬·가시성 판정)

- 계기: Master가 GUI Editor에서 도구를 실행했다. 분석 940px의 collapsed·expanded-table과 수집 500px 결과 줄에서 대상이 화면 밖에 있었다.
- 커밋 `fc4e392`: 캡처 직전에 대상을 viewport 상단에 두 번 정렬하고, 캡처별 `TargetVisible`을 판정한다(하나라도 false면 Passed=false). 수집 500px 결과 줄 캡처를 추가했다. 분석 `-Reference` 기한은 20초에서 45초로 늘렸다.
- Unity는 실행하지 않았다(GUI Editor가 같은 작업트리를 열고 있었다). 사용량(누적) 토큰 699,098.

## 5차 (수집 도구 소유 프레임 최상위 표시)

- 계기: 수집 500px 결과 캡처에 다른 프로세스의 Unity Editor 화면이 찍혔다. JSON은 Passed였다. Master가 그 PNG를 지우고 결과를 폐기했다.
- 커밋 `b994430`: 분석 도구와 같은 방식을 수집 도구의 모든 모드에 적용했다. PID별 HWND 기준선과 비교해 새 창이 정확히 1개이고 이번 실행 접두사일 때만 `SetWindowPos(HWND_TOPMOST)`를 건다. 적용하지 못하면 Passed=false다.
- Unity는 실행하지 않았다. 사용량(누적) 토큰 712,654.

## 6차 (최종 검수 P3: 최상위 해제·판정 근거·가시성 기준 통일)

- 커밋 `ed6db17`. 바꾼 파일은 `AgentScripts/` C# 두 개다.
  - finally에서 같은 소유 HWND에만 `HWND_NOTOPMOST`를 적용하고, 결과에 `TopmostRelease`를 남긴다.
  - 결과에 `TargetVisibilityBasis`("not pixel-verified")와 수집 도구 `PixelVisualReviewRequired`를 넣었다.
  - 수집 도구 `InViewport`에 가로 기준을 더했다.
- 임시 복사 컴파일 확인: batch 1회(`tool-compile-check-6.xml`, `ReferenceAggregatorTests` 10/10), `error CS` 0, 흔적 제거. 사용량(누적) 토큰 726,490.
- 이 batch import가 Master의 새 문서 3개에 `.meta`를 만들었다. 에이전트는 그 문서를 커밋하지 않았다.

## 7차 (PR #46 CodeRabbit 10건)

- 커밋 `e6b19fc`(제품: 세대 표식, 모두 삭제 시 잠금·디렉터리 유지, 삭제 후 `_loaded` 무효화), `c8f58c0`(테스트: catch 절, 금지 목록, 필드 허용목록, junction 환경 변수), `14ed25b`(도구: 오른쪽 경계, 접힘 읽기 판정).
- RED `pr46-red.xml` 10/104(의도한 실패). GREEN `pr46-green.xml` 255/255(12개 클래스). 도구 임시 복사 컴파일 오류 0. 사용량(누적) 토큰 778,478.
- 메모: 제품 커밋 `e6b19fc`에는 junction 수정을 뺀 판의 테스트 파일을 넣었고, 다음 커밋에서 전체 판으로 바꿨다. 실행 확인은 최종 트리에서만 했다.

## 8차 (독립 검수 4차 P3 2건)

- 커밋 `7af01e1`: `OpenSession`에서 세대를 세션 생성 전에 읽고, 실패하면 키 바이트를 지운 뒤 Failed 세션 하나만 반환한다(테스트용 `openGeneration` 훅). 시나리오 테스트에 같은 길이 전제 단언을 더했다.
- RED `pr46-p3-red.xml` 1/64, GREEN `pr46-p3-green.xml` 99/99. 사용량(누적) 토큰 787,937.

## 9차 (Claude Code `/code-review high` nit 5건)

- 계기: 사용자 지시로 검수 경로가 CodeRabbit에서 Claude Code `/code-review`로 바뀌었다(PR #47). PR #46 `5689a32` 리뷰에서 nit 5건이 나왔다.
- 커밋 `8e7e2ef`(저장소: 키 없는 세션의 유효 키 채택, 잠금 위반 재시도), `80fee58`(수집·화면 모델: 참고 저장 작업 스레드 실행, 대리자 없음 즉시 실패, 일시적 결과 재읽기).
- 3차의 `RecoveredRecordsWithAKeyTheSessionNeverHadStayKeyUnavailable`은 새 기대와 반대여서 `KeylessSessionAdoptsTheValidKeyOfRecordsWrittenMeanwhile`로 바꿨다. 반대 방향 회귀 `SessionWithAKeyStillRefusesRecordsWrittenUnderAnotherKey`를 더했다.
- RED `review9-red.xml` 8/110, GREEN `review9-green.xml` 461/461(15개 클래스). 사용량(누적) 토큰 812,073.

## 10차 (`/code-review high` 재리뷰 nit 3건)

- 재리뷰(`90cfa68`): 차단 정확성 결함 0, nit 4건. 사용량 토큰 224,623, 도구 30회, 387초.
- 개발 리드는 3건만 반영하기로 했다. 커밋 `be1a3eb`:
  - 참고 결과 줄은 실행 시작 때 고정된 플래그(`ReferenceEnabled`)가 켜졌을 때만 보인다.
  - 참고 하한은 정상 표에 **적용된** 기준을 따른다.
  - `_lifetime`을 안전한 시점에 Dispose한다.
- 반영하지 않은 1건: 비 Windows에서 도구가 `NotApplied`를 실패로 보는 문제. 이 프로젝트 환경과 무관해 기록만 한다.
- RED `review10-red.xml` 4/35, GREEN `review10-green.xml` 165/165.

## 11차 (분석 화면 검증 도구의 하한 미달 상태)

- 10차 뒤 GUI 실행에서 분석 `-Reference`가 below-floor 단계에서 실패했다. 도구가 입력값만 200으로 바꿨는데, 이제 참고 하한은 적용된 기준을 따르기 때문이다. 정리는 정상이었다.
- 커밋 `dd43ee7`: 상태별 목표 기준을 정상 표 새로고침으로 적용한 뒤 캡처한다. `AppliedNormalMinimum`과 `NormalMinimumApplications`를 기록한다. 판정은 `LoadCalls == normalApplications`다. 사용량(누적) 토큰 843,021.
