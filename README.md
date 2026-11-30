# TFTDataAnalyzer

Unity Editor에서 **Teamfight Tactics(TFT)의 시즌·패치별 정적 데이터를 관리하고, 과거 경기 결과의 익명 집계 통계를 분석하기 위한 도구**입니다.

첫 지원 대상은 Set 18이며, 이후 다른 시즌도 동일한 데이터 팩 구조로 추가할 수 있도록 설계했습니다. 전투 시뮬레이션이나 미래 승패 예측은 포함하지 않습니다.

## 개발 현황

2026-11-12 확인 기준, 정적 카탈로그 탐색·비교와 경기 수집 실패 이유 표시를 사용할 수 있습니다. [정적 변경 요약](docs/static-change-summary.md)은 [PR #28](https://github.com/Ghyeok/TFTDataAnalyzer/pull/28), [경기 종료 조합 기준과 조건별 재집계](docs/relaxed-composition.md)는 [PR #29](https://github.com/Ghyeok/TFTDataAnalyzer/pull/29)로 병합됐습니다. 불완전 경기 별도 보관은 로컬에서 개발 중이며 병합된 기능이 아닙니다. 최초 실제 수집 실패 5건의 개별 원인과 실제 저장 성공은 확인되지 않았으며 [알려진 문제](docs/known-issues.md)를 참고하세요.

### 이전 작업 이력

아래 문단의 검증 건수·커밋·‘최신’ 표현은 각 작업 당시의 기록입니다. 현재 상태나 새 실행 결과로 해석하지 않습니다.

<details>
<summary>2026년 10월 작업 이력 보기</summary>

[보완 자료 형식 호환](Assets/Plan/Workflow/Cycles/2026-10-22-community-shape-compatibility/Checkpoint.md)은 최신 CodeRabbit·미해결0·실행 증거 확인 후 [PR #22](https://github.com/Ghyeok/TFTDataAnalyzer/pull/22)로 main f997472에 병합했습니다. 다음 [구조화 정적 데이터 계획](Assets/Plan/Workflow/Cycles/2026-10-26-structured-static-data/refined/ImplementationPlan.md)은 기물 능력치·스킬 수치·시너지 구간·아이템 제한과 비실행 확장 자료를 다룹니다. 사용자 승인 후 실제 어댑터부터 schema4 저장·차이 비교·구조화 탐색까지 구현·독립 코드검수·QA를 통과했습니다. 최신939개 중937통과·실패0·호스트2제외, 관련113건·UI227건·최신8PNG 및 창 정리를 확인했고 최신head6acc2a0의 CodeRabbit·미해결0·실행증거를 확인해 [PR23](https://github.com/Ghyeok/TFTDataAnalyzer/pull/23)/main7922fa6에 병합했습니다. [사용법과 제한](Assets/Plan/Workflow/Cycles/2026-10-26-structured-static-data/refined/FinalDocumentation.md)을 확인하세요. 원본에 없는 성급/장착 규칙은 추정하지 않습니다. [현지화 분리 저장 작업](Assets/Plan/Workflow/Cycles/2026-10-27-localized-catalog-storage/Checkpoint.md)은 사용자 승인 후 구현·독립 QA를 통과했고 전체 EditMode 999건 중 997건 통과, 환경 제한으로 2건을 건너뛰었습니다. 최신 head 검수 후 [PR #24](https://github.com/Ghyeok/TFTDataAnalyzer/pull/24)로 main 6a6f787에 병합했습니다.

[필드별 출처 기록](Assets/Plan/Workflow/Cycles/2026-10-22-field-provenance/Checkpoint.md)은 사용자 승인 후 구현·코드검수를 마쳤고 최신 전체797개 중795통과·실패0·호스트제약2제외와 실제4PNG를 확인했습니다. 새 가져오기는 schema3에 값별 공식/보완 출처를 보존하고 탐색 상세에 표시합니다. 기존schema1/2의 파일·해시는 유지하며 같은 내용의 구 팩을 재사용하면 실제 구 형식을 반환하고 ‘필드별 출처 정보 없음’을 안내합니다. 독립 최종QA와 최신 커밋 검수 통과 후 PR #21/main5a67afb에 병합됐습니다.

[정적 가져오기 보고서](Assets/Plan/Workflow/Cycles/2026-10-21-static-import-report/Checkpoint.md)는 사용자 승인 후 구현·코드검수·전체 765개 중 763개 통과/실패 0개/호스트 제약 2개 제외와 실제 PNG 4장 검증을 마쳤고, 최종 QA와 최신 커밋 검수 통과 후 [PR #20](https://github.com/Ghyeok/TFTDataAnalyzer/pull/20)으로 main에 병합됐습니다. 데이터 관리의 ‘최근 가져오기 보고서’에서 요청 조건과 검증 오류·경고, 공식/보완 값과 선택 결과를 읽습니다. 각 상세는 200행까지 보유해 20행씩 넘기며 창을 닫으면 사라집니다. 실제 API 설정과 수집 검증은 사용자 요청으로 미뤘고, 실제 분류 등록과 n100 검증은 별도 미완료입니다.

[카탈로그 탐색](Assets/Plan/Workflow/Cycles/2026-10-20-service-completion/Checkpoint.md)은 [PR #17](https://github.com/Ghyeok/TFTDataAnalyzer/pull/17)로 main에 병합됐습니다. 데이터 관리에서 카탈로그를 선택하고 ‘카탈로그 내용 탐색’을 펼치면 기물·시너지·아이템·증강의 한영 이름/ID 검색과 상세·관계·효과·출처·기존 아이콘을 읽습니다. 결과는50개씩 넘깁니다. 수록 여부는 실제 패치 등장이나 증강 통계 허용을 인증하지 않으며 기존 분류 차단은 유지합니다. [최소 표본 설정](Assets/Plan/Workflow/Cycles/2026-10-20-minimum-samples/Checkpoint.md)은 PR18/main3484b13, [수집 격리 보고서](Assets/Plan/Workflow/Cycles/2026-10-21-collection-quarantine/Checkpoint.md)는 PR19/main1a90059에 병합됐습니다.

| 단계 | 주요 내용 | 현재 상태 |
|---|---|---|
| 1. 정적 데이터 파이프라인 | 공식 데이터 수집, 선택형 보완 소스, 정규화·검증·패치 비교, 불변 카탈로그 저장 | 구현됨 |
| 1-1. 카탈로그 식별자 강화 | 세트·패치·원본 버전·출처 프로필 분리, 기존 데이터 호환, 무결성 검증 | 구현됨 |
| 2. 익명 경기 통계 | Match API 수집, 메모리 내 익명화, 중복 제거, 집계와 신뢰구간 | 상한 있는 수집·익명화·저장·집계·정책 필터 구현, 실제 API 검증 별도 |
| 3. 통합 Editor UI | 데이터 관리·경기 수집·분석·정책 안내 화면 | 네 탭·로컬 CSV·정책 안내·빌드 gate·24시간 시작 확인 구현, PR14 병합·KI-001 기록 유지 |

통합 창에서 로컬 카탈로그 검증·선택, 명시적 버전 확인, 확인창을 거치는 가져오기·취소, 두 카탈로그의 변경 비교와 상한 있는 경기 수집을 사용할 수 있습니다. 분석 탭은 저장된 익명 관측을 명시적으로 새로고침한 뒤 조건별 집계·상대 배치 우위율과 정책이 허용한 신뢰구간을 표시하고, 현재 필터 결과를 개인 연구용 CSV로 저장합니다. 정책 안내와 Project Settings에서 로컬 확인 상태를 관리하며 미확인 Player 빌드를 차단합니다. 개인 연구용 Editor·로컬 CSV 사용은 이 빌드 차단과 구분합니다.

Editor 시작 후 유휴 시점의 원본 버전 자동 확인은24시간에 한 번 시도하며 새 카탈로그를 자동으로 가져오지 않습니다. 마지막 성공 가져오기와 원본 버전이 다르면 기존 데이터 탭에 수동 가져오기 안내가 나타납니다. 원본 게임 버전을 TFT 패치 번호로 추정하지 않습니다. 시작 확인 상태의 두 필드는 `Library/TftAnalyzerStore/version-check.json`, 가져오기 완료 UTC는 인덱스에 저장하며 기존 카탈로그는 변경하지 않습니다.

2026-10-20 증강 분류 공급 경로 구현 후 기본 EditMode는680개 중679통과·실패0·호스트 링크 권한으로1개 제외입니다. 공급 경로45개와 분석 서비스7개 테스트도 통과했습니다. 이전 PR14에서는 공개 버전 목록 확인과 전송만 가짜인 가져오기→AssetDatabase→수집→익명 저장→집계→분석 흐름,940/500px 화면을 검증했습니다. 이번 수정에서 수동 PNG·실제 네트워크 카탈로그 import·Match API 호출·네이티브 확인창 직접 클릭은 미실행입니다. 신뢰 분류를 주입한 합성 비율 표시를 기본 실데이터 분류 공급 증거로 쓰지 않습니다.

수동 가짜 E2E의 마지막 가져오기에서 두 차례 발생한 간헐 실패는 [KI-001](docs/known-issues.md)로 남겼습니다. 2026-10-20 사용자 지시에 따라 이 문제의 원인 규명을 다음 개발의 선행 조건에서 제외하고 작업을 계속합니다. 후속 진단3회 정상으로 해결을 주장하지 않으며, 종합 QA·최신 PR 검수·병합·최종 승인은 별도로 관리합니다([최신 수정 보고](Assets/Plan/Workflow/Cycles/2026-10-19-startup-e2e/refined/PR14RevisionReport.md)).

[수집 준비 상태 안내 수정](Assets/Plan/Workflow/Cycles/2026-10-20-collection-readiness/Checkpoint.md)은 기획 A/B 검토·사용자 승인 후 구현·코드 검수·QA를 통과했습니다. 최초 수집 전에는 카탈로그·입력·API 키·수집 대상 중 부족한 조건을 안내하고, 이전 실행 결과는 보존합니다. 검증 전후 기존 창·프레임과 보호 파일은 같았습니다. Unity 연결 도구의 통신 오류2건은 별도 기록했으며 해결을 주장하지 않습니다. PR15의 최신 head 검수·main 병합과 사용자 최종 승인을 완료했습니다([결과와 사용법](Assets/Plan/Workflow/Cycles/2026-10-20-collection-readiness/refined/FinalDocumentation.md)).

해당 시기의 증거와 한계는 [Task6 체크포인트](Assets/Plan/Workflow/Cycles/2026-10-19-startup-e2e/Checkpoint.md)와 [개발 보고](Assets/Plan/Workflow/Cycles/2026-10-19-startup-e2e/refined/DevelopmentReport.md), 이전 이력은 [분석](Assets/Plan/Workflow/Cycles/2026-10-18-historical-analysis/Checkpoint.md)·[경기 수집](Assets/Plan/Workflow/Cycles/2026-10-16-collection-tab/Checkpoint.md)·[데이터 관리](Assets/Plan/Workflow/Cycles/2026-10-16-static-data-management/Checkpoint.md)를 확인합니다. 기획 검수는 [Antigravity A·GPT B](AntigravityCollab/README.md)로 적용했습니다. Hermes의 CodeRabbit 5분 확인 예약은 2026-10-20 사용자 요청으로 삭제했습니다([운영 지침](docs/coderabbit-monitoring.md)).

</details>

## 핵심 설계

[보완 자료 형식 호환](Assets/Plan/Workflow/Cycles/2026-10-22-community-shape-compatibility/Checkpoint.md)은 승인 후 구현·독립 코드검수·전체826개 중824통과/실패0/호스트제약2제외와 최종QA 통과를 확인했고 PR22로 병합했습니다. 선택 세트의 기물·시너지를 읽고, 전역 아이템·증강은 같은 요청의 공식 ID 범위로 제한합니다. 중첩 설명과 관계를 기존 탐색에 공급하고, 제외·미지원 구조·손상은 최근 가져오기 보고서에 표시합니다. 해당 사이클에서 제외했던 기물 능력치·스킬 변수와 시너지 구간은 승인된 구조화 자료 사이클에서 후속 구현했습니다. 기존 같은 식별자의 팩과 새 값이 다르면 덮어쓰지 않습니다. 실제 다운로드나 통계 분류 허용은 추가하지 않았습니다.

### 데이터 출처와 병합

- **Riot Data Dragon**을 정적 데이터의 1차 출처로 사용합니다.
- **CommunityDragon**은 공식 데이터에 없는 필드를 보완할 때만 사용하며, 가져오기 실행마다 사용자가 명시적으로 선택합니다.
- 한국어와 영어 데이터를 안정 ID로 연결하고, 한국어가 없어 영어로 대체한 경우를 기록합니다.
- 공식 값이 있으면 우선하고, 충돌과 보완 내역은 출처와 함께 남깁니다.
- 과거 경기 결과는 공식 **Riot Match API**로 수집하도록 설계했습니다.

관리 대상은 기물, 시너지, 아이템, 증강과 패치 매니페스트입니다. 매니페스트에는 원본 URL, 수집 시각, ETag, SHA-256 등의 출처·무결성 정보를 기록합니다.

### 카탈로그 식별과 불변 저장

카탈로그는 패치 번호만으로 구분하지 않고 다음 네 필드를 함께 사용합니다.

```text
CatalogIdentity = (setId, patchId, sourceGameVersion, sourceProfile)
```

| 필드 | 의미 | 기준 데이터 예시 |
|---|---|---|
| `setId` | 시즌 식별자 | `TFTSet18` |
| `patchId` | TFT 패치 식별자 | `18.2` |
| `sourceGameVersion` | 원본 데이터의 게임 빌드 버전 | `16.18.1` |
| `sourceProfile` | 공식 전용 또는 보완 소스 포함 여부 | `official-only` |

출처 프로필은 `official-only`와 `official-plus-communitydragon` 두 가지입니다. 같은 패치라도 원본 버전이나 출처 프로필이 다르면 별도 카탈로그로 보관합니다.

- 동일 입력은 동일한 정규화 JSON과 콘텐츠 해시를 생성합니다.
- 같은 식별자의 기존 카탈로그를 다른 내용으로 덮어쓰지 않습니다.
- 검증 실패·취소·저장 오류가 발생하면 기존 카탈로그를 보존합니다.
- 패치 간 추가·변경·삭제 항목을 비교할 수 있도록 변경점 계산기를 제공합니다.
- 기존 schema 1 공식 전용 데이터는 출처와 해시를 확인한 뒤 기존 경로에서 읽으며, 파일을 이동하거나 수정하지 않습니다.

### 전체 데이터 흐름

```mermaid
flowchart TD
    A[Riot Data Dragon] --> C[정적 데이터 수집·정규화·검증]
    B[CommunityDragon: 실행별 선택] --> C
    C --> D[불변 정적 카탈로그]
    E[Riot Match API 클라이언트] --> F[메모리 내 익명화·검증]
    F --> G[익명 관측 저장·중복 제거·인덱스 복구]
    D --> H[전체 카탈로그 식별자로 분리한 과거 집계·Wilson 신뢰구간]
    G --> H
    H --> I[최소 표본·Legend 정책 필터]
    I --> J[과거 집계 분석 화면·개인 연구용 로컬 CSV]
```

## 경기 분석 설계와 구현 상태

경기 종료 시점의 기물 목록과 활성 시너지 종류를 **조합**의 기준으로 다룹니다. 같은 기물의 수량은 구분하지만 성급·아이템·증강·시너지 활성 구간은 조합을 구분하지 않습니다. 아이템과 증강은 필터로 적용해 조건에 맞는 관측만 다시 집계합니다. 이는 경기 전체에서 사용한 조합이나 마지막 전투에 실제 투입된 기물을 의미하지 않습니다. 자세한 내용은 [조합 분석 안내](docs/relaxed-composition.md)를 확인하세요.

| 지표 | 정의 |
|---|---|
| 평균 최종 순위 | 같은 조건의 관측 조합이 기록한 최종 순위의 평균 |
| Top 4 비율 | 최종 순위가 1~4위인 관측의 비율 |
| 1위 비율 | 최종 순위가 1위인 관측의 비율 |
| 상대 배치 우위율 | 같은 로비에 두 조합이 함께 관측됐을 때 한 조합의 최종 순위가 더 높았던 비율 |

통계는 카탈로그 전체 식별자, 지역, 큐, 티어 구간별로 구분합니다. 표시용 데이터는 표본 수와 관측 기간을 보존하고, 허용된 비율에 **95% Wilson 신뢰구간**을 함께 제공합니다. 기본 최소 표본은 **100건**이며 분석 탭의 ‘최소 표본 수’에서100이상으로 높일 수 있습니다. 값을 바꾸면 이전 결과와CSV저장이 무효화되므로 ‘로컬 집계 새로고침’을 직접 눌러 적용하세요.100미만은 입력값을 유지하며 안내하고 갱신·CSV를 차단합니다. 적용 기준은 결과 위에 표시되며 창을 닫으면 기본100으로 돌아갑니다. 미달하면 정책이 허용한 평균 순위·표본 수와 `표본 부족` 상태를 표시하고 비율·분자·분모·신뢰구간을 화면과 CSV에서 제거합니다. Legend·알 수 없는 증강처럼 평균도 차단하는 경우는 평균을 복원하지 않습니다.

검토된 증강 분류 자료의 공급 경로는 [현재 구현 사이클](Assets/Plan/Workflow/Cycles/2026-10-20-augment-policy-provider/Checkpoint.md)에서 구현·독립 검수·QA를 통과했습니다. 기본 승인 목록은 비어 있고 실제 분류 자료도 아직 확보·승인하지 않았으므로, 이 구현만으로 증강이 포함된 실사용 비율 지표의 차단이 해제되지는 않습니다. 자료 등록은 별도 근거 검토와 승인을 거칩니다.

내부 집계는 참가자 수·순위 합계·Top 4와 1위의 분자·분모, 관측 경기 기간과 데이터 버전을 보존합니다. 상대 배치는 조합 쌍마다 한 로비를 한 표본으로 계산하며, 같은 조합이 여러 참가자에게 나타나 비교가 모호한 로비는 제외 건수로 기록합니다. 입력에는 실제 수집 시각이 없어 현재 기간은 경기 시각의 범위입니다.

표시·로컬 CSV는 `MetricPolicy`가 만든 데이터만 사용합니다. Legend 기반 증강은 비율을 차단하며, 증강의 정책 분류가 없거나 카탈로그와 맞지 않아도 비율을 차단합니다. 실데이터 분류 목록은 이번에 생성하지 않았습니다. 분류 자료 공급 경로는 연결됐지만 기본 승인 목록이 비어 있으므로, 승인된 `MetricPolicyMetadata` 자료가 등록되기 전까지 증강이 있는 조합의 비율은 차단됩니다. 현재 조합 기준의 집계 캐시는 `aggregates/3/generations/`에 저장하며 기존 캐시와 관측은 자동 삭제하지 않습니다.

패치를 확인할 수 없고 증강 정보가 없는 현재 실제 경기 응답([KI-003](docs/known-issues.md))은 정상 저장 경로가 받지 않습니다. 이런 경기는 경기 수집 탭의 선택 옵션(기본 꺼짐)을 켜면 확정 통계와 분리된 **참고 기록**으로 저장됩니다. 저장된 기록은 과거 집계 분석 탭의 '참고 분석 — 패치 미확인'에서 기물·활성 시너지·아이템 단위의 참고 통계로 볼 수 있습니다. 참고 기록은 확정 통계·집계 캐시·CSV에 포함되지 않습니다. 하한 미달이면 평균 순위까지 숨겨 정상 통계보다 엄격하게 표시합니다. 자세한 내용은 [패치 미확인 참고 분석](docs/reference-analysis.md)을 확인하세요.

### 수집과 저장 원칙

- API 키는 `RIOT_API_KEY` 환경 변수 또는 OS 자격 증명 제공자에서만 읽습니다.
- 키를 프로젝트 파일, `EditorPrefs`, URL, 명령줄 인자나 로그에 저장하지 않습니다.
- 식별 정보가 포함된 원본 Match API 응답은 디스크나 로그에 기록하지 않습니다.
- 플레이어 이름과 PUUID는 메모리에서 제거하고, 원본 Match ID는 중복 제거용 SHA-256 해시로 변환합니다.
- 익명화기는 전체 카탈로그 식별자·세트·원본 게임 릴리스와 8인 로비의 순위 일관성을 확인합니다. 알 수 없는 정적 ID가 있으면 경기 전체를 격리하고, 진단에는 분류와 ID 해시만 남깁니다.
- 익명 관측과 집계 결과만 로컬 저장소에 보관합니다.
- 관측은 기본 `Library/TftAnalyzerStore/` 또는 지정한 프로젝트 외부 경로에 저장합니다. 관측 파일에서 해시 인덱스를 복구하며, 미완성 끝부분만 제거하고 손상된 완성 기록은 보존한 채 오류로 처리합니다. 저장소 전체에서 같은 경기 해시는 한 번만 저장하므로 다른 카탈로그·필터로 재수집하려면 별도 저장소가 필요합니다.
- 호출 제한과 `Retry-After`를 반영하고, 사용자가 수집량을 제한하거나 취소할 수 있도록 합니다.

수집 서비스는 `RIOT_TFT_SEED_PUUIDS`에 명시한 최대100개 seed만 사용하며 참가자를 새 seed로 탐색하지 않습니다. 실행당 고유 경기 상세 요청은 최대1,000건, ID 목록 요청은 전 seed를 합쳐 최대10페이지(페이지당100개)입니다. 승인된 관측 수가 아닌 시도 수가 상한이며, 불일치·격리·중복 때문에 실제 저장 수는 더 작을 수 있습니다. `ScanLimitReached`는 페이지 상한으로 탐색이 중단됐음을 뜻합니다. 재실행은 최신 페이지부터 시작하며 영속 커서나 전수 수집을 보장하지 않습니다. 티어 구간은 호출자가 지정한 수집 라벨이고 실제 참가자 티어를 조회·인증하지 않습니다.

알 수 없는 정적 ID로 격리한 경기가 있으면 실행 종료 시 종류와 ID 해시만 로컬 격리 보고서로 남깁니다. 수집 화면에서 격리 건수와 저장 성공·실패를 확인할 수 있습니다. 요청 context별 마지막 격리 실행은 저장소의 `diagnostics/quarantine/<contextHash>.json`에 있으며, 원문 ID·PUUID·키·Match ID/해시·경기별 연결은 포함하지 않습니다. 고유 진단4,096개를 넘으면 일부 누락을 표시하고 다음 요청 전에 중단합니다. 취소 전 진단도 저장을 시도하되 실패를 숨기지 않습니다. 격리0 실행은 과거 파일을 덮어쓰거나 이번 저장 성공으로 표시하지 않습니다. 보고서 저장 실패는 이미 저장한 익명 관측을 바꾸지 않습니다.

수집 진행 화면은 요청·응답·저장·중복·제외·실패 건수와 실패 이유별 건수, 취소·스캔상한 상태, HTTP 상태·다음 시각을 표시합니다. 실패마다 먼저 확인한 이유 하나만 집계하며 다른 원인은 미확인일 수 있습니다. 경기 수집 탭에서 조건 확인 후 수집과 취소를 실행합니다. 401/403/429·키 부재와 저장 오류는 중단하며, 취소·재시도는 이미 확정된 익명 관측을 보존합니다. 429는 수동 재시도 가능 UTC를 표시하고 자동 재개하지 않습니다. 집계는 별도 `AggregateBuilder`로 재생성하며 수집 후 자동 갱신은 구현하지 않았습니다.

## 제품 범위

패치별 데이터 탐색, 패치 비교, 과거 관측의 익명 집계가 대상입니다. 설계에서 다음 기능은 제외했습니다.

- 전투 규칙 재현, 가상 전투, 라운드별 전투 승률 및 미래 승패 예측
- 실시간 보드·상점·상대 정보 수집, Spectator API, 화면 인식, 클라이언트 메모리 접근, 인게임 오버레이
- 플레이 중 행동 추천, 플레이어 검색·프로필 및 식별 정보 표시
- Legends 및 Legend 기반 증강 승률 지표

전투 기술 연구가 필요하면 창작 데이터와 에셋을 사용하는 별도 프로젝트에서 진행한다는 것이 기존 설계의 경계입니다.

## 시작하기

프로젝트 표시 이름과 로컬 폴더 이름은 `TFTDataAnalyzer`로 통일합니다. 개발 기록의 문서 경로도 현재 명칭으로 정리했으며, 과거 실행 로그를 새로 실행한 결과로 바꾼 것은 아닙니다.

1. 저장소를 복제한 뒤 Unity Hub에서 프로젝트 폴더를 추가합니다.
2. **Unity 6000.3.8f1**로 열고 패키지 복원과 스크립트 컴파일을 기다립니다.
3. 상단 메뉴에서 **`TFT Analyzer > Data > Import Set 18 Patch...`**를 엽니다.
4. 세트·패치·원본 게임 버전을 확인하고, 필요한 경우에만 CommunityDragon 보완을 선택합니다.
5. 확인 창의 카탈로그 식별자와 저장 경로를 검토한 뒤 가져오기를 실행합니다.

저장소에 포함된 공식 전용 기준 카탈로그는 `TFTSet18 / 18.2 / 16.18.1`입니다. 이는 포함된 데이터의 식별자이며 최신 패치를 뜻하지 않습니다. 정적 데이터 가져오기에는 Riot Match API 키가 필요하지 않습니다.

통합 창은 **`TFT Analyzer > Open Data Analyzer`**에서 엽니다. 데이터 관리 탭에 세트 ID/번호·TFT패치·원본버전을 입력하고, 필요할 때만 CommunityDragon 보충을 선택한 뒤 가져오기를 실행합니다. 확인창의 전체 식별자와 저장위치를 승인해야 다운로드를 시작하며 동의는 실행마다 해제됩니다. 원본 버전 확인은 버전 목록만 조회하고 TFT패치를 자동 추정하지 않습니다. 로컬 행 선택은 활성 카탈로그를 설정하며, 검증된 행이2개 이상이면 이전/이후를 비교할 수 있습니다. 창닫기 후 선택을 영속복원하지는 않습니다. 기존 정적 가져오기 메뉴도 유지합니다. 창열기·탭전환은 네트워크나 저장을 시작하지 않으며 과거 관측 고지는 항상 표시합니다.

공식 증강 문서의 최상위 `augment-container`는 카탈로그에 사용하지 않는 부가 정보로, 가져올 때 제외하고 최근 가져오기 보고서에 경고를 남깁니다. 실제 증강 목록과 다른 원본의 중복 속성 및 잘못된 자료는 계속 검증합니다. 경고 상세는 현재 창에서 확인할 수 있고 게시 파일에는 경고 건수가 기록됩니다. [처리 방식과 검증 범위](docs/static-augment-metadata.md) 공식 원본의 ID 충돌이 발견되면 선택 범위에 영향을 주는지 확인한 뒤 가져오기를 중단하거나 경고합니다([ID 충돌 처리](docs/official-source-id-collisions.md)).


경기 수집은 데이터 관리 탭에서 검증된 카탈로그를 선택한 뒤 진행합니다. 환경에 `RIOT_API_KEY`와 `RIOT_TFT_SEED_PUUIDS`를 구성하고, 경기 수집 탭에서 플랫폼·큐·티어 기록 라벨·상세 시도 상한(1–1,000)을 확인합니다. 화면에는 키·seed의 설정 여부만 표시합니다. 확인창의 전체 카탈로그 식별자와 수집 조건을 승인하면 실행하며, 진행·취소 중에는 조건 변경을 막습니다. 창을 닫으면 취소를 요청하고 늦은 UI 알림을 차단합니다. 사용법과 제한은 [수집 탭 안내](Assets/Plan/Workflow/Cycles/2026-10-16-collection-tab/refined/FinalDocumentation.md), 검증 도구의 창 정리 절차는 [작업 지침 색인](docs/agent-guides.md)을 확인합니다.

분석 탭에서는 활성 카탈로그의 패치를 기준으로 **로컬 집계 새로고침**을 누릅니다. 이 작업은 기존 익명 관측에서 인덱스·미완성 끝부분을 복구하고 집계 캐시를 재생성할 수 있습니다. 화면 열기나 필터 변경만으로는 실행되지 않습니다. 지역·큐·티어 라벨·기물·활성 시너지·아이템·증강은 교집합이며, 전체 선택은 서로 다른 범위를 합산하지 않습니다. 상대 비교는 한쪽 조합이 모든 구성 조건을 만족하면 표시하고 원래 방향을 유지합니다. 표는20행씩 넘기며 CSV는 현재 필터의 모든 페이지를 저장합니다. API 키 없이 사용할 수 있고, 프로젝트 밖의 일반 `.csv` 경로만 허용합니다. 자세한 사용법과 제한은 [분석 안내](Assets/Plan/Workflow/Cycles/2026-10-18-historical-analysis/refined/FinalDocumentation.md)를 확인합니다.

정책 안내 탭에서는 데이터 출처·정책 원문·비공식 프로젝트 고지·지표 정의와 등록 확인 기록을 볼 수 있습니다. **`Project Settings > TFT Data Analyzer > Compliance`**에서 정책 검토일과 Portal에서 직접 확인한 상태를 입력하고 저장합니다. 로컬 기록은 Riot의 온라인 승인 검증이 아닙니다. 유효한 등록 확인 기록이 없으면 이 프로젝트의 Player 빌드를 차단하며, 기존 Editor 분석과 개인 연구용 CSV는 계속 사용할 수 있습니다. 자세한 절차와 검증 제한은 [정책 안내 사용법](Assets/Plan/Workflow/Cycles/2026-10-19-compliance-gate/refined/FinalDocumentation.md)을 확인합니다.

## 프로젝트 구조

| 경로 | 역할 |
|---|---|
| `Assets/TFTAnalyzer/Core/` | Unity 비의존 데이터 모델, 정규화 직렬화·해시, 검증, 패치 비교 |
| `Assets/TFTAnalyzer/Editor/` | 외부 데이터 어댑터, 수집 파이프라인, 저장·인덱스, 가져오기 창 |
| `Assets/TFTAnalyzer/Tests/` | EditMode 테스트와 축약 테스트 픽스처 |
| `Assets/TFTAnalyzer/Data/Generated/` | 정적 카탈로그, 매니페스트, 아이콘, 카탈로그 인덱스 |
| `Assets/Plan/` | 확정 설계, 단계별 구현 계획, 개발 인계 기록 |
| `Library/TftAnalyzerCache/` | 정적 원본·임시 다운로드 캐시. Git 제외 |
| `Library/TftAnalyzerStore/` | 익명 관측·해시 인덱스·버전별 집계 저장소. Git 제외 |

신규 카탈로그의 저장 경로는 다음과 같습니다.

```text
Assets/TFTAnalyzer/Data/Generated/{setId}/{patchId}/{sourceGameVersion}/{sourceProfile}/
```

기존 schema 1 기준 데이터는 `Assets/TFTAnalyzer/Data/Generated/TFTSet18/18.2/`에 유지합니다.

## 기술 환경과 검증

- Unity `6000.3.8f1`, C#
- Unity Test Framework `1.6.0`, Newtonsoft Json `3.2.2`
- 네트워크: UnityWebRequest
- 통합 UI 계획: UI Toolkit / UXML / USS
- 선택형 자동화: Unity CLI / Pipeline `0.7.0-exp.1`

Unity의 **`Window > General > Test Runner`**에서 EditMode 테스트를 실행할 수 있습니다. 테스트 어셈블리는 `TFTAnalyzer.Tests.EditMode`입니다.

기본 테스트는 네트워크나 Riot API 키 없이 픽스처를 사용합니다. 외부 네트워크 검증은 `[Explicit]` 테스트로 분리합니다. 소스 매핑, 공식 값 우선 병합, 참조 검증, 결정적 직렬화, 불변 저장, 버전·출처 프로필 공존과 오류 복구, 경기 익명화·중복 제거·저장 복구, 정확한 집계·Wilson 기준값·파일 재생성 일관성, 최소 표본·Legend 정책과 직렬화된 출력의 수치 차단을 검증합니다.

## 코드 리뷰

2026-11-30부터 코드 리뷰 병목을 줄이기 위해 CodeRabbit을 검수 경로에서 빼고 Claude Code의 내부 코드 리뷰로 대체했습니다. 판단 기준은 [AGENTS.md의 PR 검수 대기](AGENTS.md#pr-검수-대기)를 따릅니다.

1. 기능·데이터·설정 변경이 있는 PR은 병합 전에 최신 head를 대상으로 Claude Code `/code-review`를 실행합니다. 데이터 손상·비밀값·개인정보, 공통 파서·저장소·분석 계약, 보안·설정·배포 동작 변경처럼 중요한 PR은 effort `high`로 실행합니다.
2. 지적은 실제 코드에 대조해 반영하고, 바뀐 head에 다시 리뷰해 새 정확성 지적이 없을 때 병합합니다. 문서·주석만의 변경은 내용·링크·형식과 동작 불변을 직접 확인합니다.

- 변경 작업은 별도 브랜치에서 진행하고 `main`을 대상으로 PR을 생성합니다.
- CodeRabbit 자동 검수는 꺼져 있고([`.coderabbit.yaml`](.coderabbit.yaml)), 수동 요청도 하지 않습니다. 2026-11-16~11-30의 CodeRabbit 수동 검수 기록은 이력으로 남아 있습니다.
- 리뷰 지적은 코드와 실제 테스트 결과로 확인한 뒤 반영합니다. AI 리뷰가 Unity 컴파일이나 EditMode 테스트를 대체하지 않습니다.
- `main`에 직접 push하는 작업은 PR 리뷰를 거치지 않습니다.

## 상세 설계 문서

- [전체 제품·데이터 설계](Assets/Plan/TFTDataPipeline.md)
- [구현 계획 개요](Assets/Plan/Implementation/TFTDataAnalyzerImplementationPlan.md)
- [1단계: 정적 데이터 파이프라인](Assets/Plan/Implementation/2026-09-17-tft-static-data-pipeline.md)
- [2단계: 익명 경기 통계](Assets/Plan/Implementation/2026-09-17-tft-match-analytics.md)
- [3단계: Editor UI와 정책 경계](Assets/Plan/Implementation/2026-09-17-tft-analyzer-editor-ui.md)
- [카탈로그 식별자 강화 현재 상태·남은 검증](Assets/Plan/Workflow/Cycles/2026-09-23-source-profile-identity/Checkpoint.md)
- [카탈로그 식별자 강화 통합 실행 계획](Assets/Plan/Workflow/Cycles/2026-09-23-source-profile-identity/refined/ImplementationPlan.md)
- [익명 관측 모델 구현·다음 작업](Assets/Plan/Workflow/Cycles/2026-10-16-anonymous-observation-contracts/Checkpoint.md)
- [Riot API 클라이언트 구현·다음 작업](Assets/Plan/Workflow/Cycles/2026-10-16-riot-api-client/Checkpoint.md)
- [경기 익명화 구현·다음 작업](Assets/Plan/Workflow/Cycles/2026-10-16-match-anonymizer/Checkpoint.md)
- [익명 관측 저장·복구 구현·다음 작업](Assets/Plan/Workflow/Cycles/2026-10-16-anonymous-observation-store/Checkpoint.md)
- [과거 경기 집계·신뢰구간 구현·다음 작업](Assets/Plan/Workflow/Cycles/2026-10-16-historical-aggregate-metrics/Checkpoint.md)
- [표본·정책 필터 구현·다음 작업](Assets/Plan/Workflow/Cycles/2026-10-16-metric-policy-gates/Checkpoint.md)
- [2026-09-24 개발 인계 기록](Assets/Plan/Workflow/Cycles/2026-09-23-source-profile-identity/refined/DevelopmentReport.md)

## 데이터와 프로젝트 고지

이 프로젝트는 Riot Games의 공식 제품이 아닙니다. TFT 관련 명칭·데이터·이미지의 권리는 각 권리자에게 있습니다.

기존 설계는 원본 데이터·이미지를 별도 데이터 상품으로 재배포하지 않고, 외부 사용자에게 도구를 제공하기 전에 제품 등록 상태와 최신 정책·고지 요구 사항을 재검토하도록 정하고 있습니다. 이 README는 해당 설계를 요약하며, 등록이나 정책 검토의 완료를 의미하지 않습니다.
