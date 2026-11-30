# Code contract fact sheet (base commit 63403da, read-only survey)

Produced by a read-only Explore subagent for the Master on 2026-11-16. Paths are relative to `Assets/TFTAnalyzer/`.

## 1. Collection flow
- `Editor/RiotApi/MatchCollectionService.cs`: `PageSize = 100`, `MaximumIdPages = 10`. The per-run unique match cap `request.MaximumUniqueMatches` defaults to 100, range 1..1000. The UI defaults to queue 1100 and max 100.
- Dedupe: in-run raw-ID `HashSet`. `processed-match-hashes.json` is NOT consulted before fetching (every new ID is downloaded). At store time `ObservationStore.AppendIfNewAsync` deduplicates.
- `CollectOne` calls `anonymizer.ReadWithIncomplete(...)`:
  - `Failure.Code == "catalog_mismatch"` → counted as Filtered.
  - Other failures → `RecordFailure(ReasonCode)` (buckets unsupported_version, game_version, augments, payload, api, processing).
  - Not accepted (unknown static IDs) → Filtered + quarantine.
  - If `IncompleteCandidate != null` → the injected `_saveIncomplete` runs (Saved/Duplicate/Full/Failed).
  - On accept, it re-checks `MatchHash == Sha256("match-v1|"+id)` and the queue, then appends.
- Quarantine report: `diagnostics/quarantine/<ctx>.json`, `MaximumEntries = 4096`.
- Wiring: `UI/Collection/CollectionService.cs` creates `IncompleteMatchStore(_store.Paths)` and passes `incomplete.Save(...)` as a delegate.
- Validation order in `MatchAnonymizer.cs`:
  1. Strict JSON + DTO populate (`Required.Always` fields).
  2. The augments-presence loop runs right after populate, BEFORE `Project`.
  3. Inside `Project`: `data_version != "2"` → `NumericVersion(game_version)` → set/release must match the catalog (else CatalogMismatch) → placements → static-ID resolution (quarantine).
  - Therefore the real responses fail first on `missing_match_augments` (code `invalid_match_payload`). Data version, game version and unknown IDs are never evaluated, and the quarantine report never sees the unknown units.
- Incomplete-candidate path (`MatchAnonymizer.Incomplete.cs`):
  - It requires a complete capture and a matching `metadata.match_id`.
  - `data_version != "2"` → `UnsupportedVersion`, which wins over the set/version checks, so the real matches become UnsupportedVersion candidates.
  - Only accepted matches skip this path.

## 2. IncompleteMatchStore (`Editor/Persistence/IncompleteMatchStore.cs`)
- Location and caps: `<root>/incomplete-matches/`, lock `store.lock`, `MaxRecords = 128`, `MaxBytes = 256 KiB` per record. Save returns `Full` at 128 or more. Load throws above 128 files.
- Document format: `{schema:1, matchHash, catalogHash|null, candidate}`.
  - The candidate holds `meaning` (Confirmed/Unverified), `set`, `queue`, and `participants[ordinal, placement, round, units[id,tier,items], traits[id,tier], augments]`.
  - Each field is `[state, value|null]`. The states are Value, EmptyArray, Missing, Null, InvalidFormat, LimitExceeded, CatalogUnconfirmed, OutOfRange.
- Unknown IDs are stored as state CatalogUnconfirmed with a null value. No hash or raw string is kept, so the unknown units in the real matches cannot be recovered from these records.
- Context is lost: UnsupportedVersion and PatchUnconfirmed both map to Unverified.
- Dedupe hash: `Sha256Hex("incomplete-match-v1|"+matchId)`, unsalted. The normal path's `match-v1|` hash is also unsalted.
- The catalog hash is stored. On read, IDs are shown only when the record's catalog hash equals the active catalog's; otherwise they are redacted.
- The UI reads records via `ReadAll(index, ActiveIdentity)` and deletes by a 32-hex handle.
- Isolation from analysis and CSV is structural only. No guard or test-enforced barrier was found.

## 3. Normal observations
- Envelope `schemaVersion: 1`. The observation holds:
  - MatchHash
  - Scope{ActiveCatalog{Patch{SetId,SetNumber,PatchId,SourceGameVersion},SourceProfile}, Region, QueueId, TierBucket}
  - PlayedAt
  - Participants[Placement, LastRound, Units[StableId,Tier,ItemIds], Traits[StableId,TierCurrent], AugmentIds]
  - MatchDataVersion, MatchGameVersion
- Patch binding: a match is bound to the user-selected catalog identity. MatchGameVersion must match `\d+(\.\d+){2,3}`.
- Augments: null becomes an empty list (`AnonymousParticipant.cs`).
- Files: NDJSON per scope at `observations/<sha256("scope-v1|"+scope tuple)>.ndjson`. `processed-match-hashes.json` is a derived cache rebuilt from the NDJSON.

## 4. Analysis
- `UI/Analysis/AnalysisService.cs` keeps only observations with the same catalog identity. It builds with `AggregateBuilder.Build`, then `Present`, which applies `MetricPolicy.Evaluate` per metric and pair. It saves an aggregate generation. `Recalculate` applies the region/queue/tier filters and the unit/item/trait/augment participant filters.
- `Core/Analytics/AggregateBuilder.cs` (`CurrentSchemaVersion = 3`):
  - Per-composition `AggregateMetric`: count, placement sum, top4, first, and Wilson intervals.
  - Per-lobby `PairwiseMetric`.
  - Conflicting duplicate hashes throw.
- Wilson z = 1.959963984540054.
- Fingerprint v2 is `sha256("fingerprint-v2|"+[[sorted unit StableIds],[sorted distinct active trait IDs]])`, with no items, tiers or augments.
- `Core/Analytics/MetricPolicy.cs`: `MinimumSampleFloor = 100`. Decision order: catalog identity → scope validity → augment restriction → sample size. An empty augment set gives no restriction.
- Aggregate cache: `aggregates/3/…` plus generations, `MaximumGenerations = 32`.
- CSV (`UI/Analysis/AnalysisCsvExporter.cs`):
  - It serializes `MetricPresentation` only, with `purpose` constant `personal_research_local`.
  - The path must be outside the project.
- There is NO unit-level or item-level aggregation; units, items, traits and augments are filters only.

## 5. Editor UI
- Tabs: `data-tab`, `collection-tab`, `analysis-tab`, `about-tab`.
- The incomplete records foldout `collection-incomplete-records` is labelled "불완전 수신 · 추가 확인 필요 · 정상 통계 제외".
- Collection, Analysis and the catalog browser follow the Data tab's `ActiveIdentity`. Analysis has no separate patch picker.

## 6. Static catalog
- The catalog is not derived from game_version: the user selects it, and `MatchAnonymizer` checks the set number and `Release(game_version)` (major.minor) against the catalog's `SourceGameVersion`.
- Unknown IDs:
  - Normal path: `UnknownStaticId(kind, sha256("static-id-v1|kind|id"))` plus quarantine.
  - Incomplete path: CatalogUnconfirmed.
- Local catalog: only `Data/Generated/TFTSet18/18.2` (sourceGameVersion 16.18.1).

## 7. Tests
- Assembly `TFTAnalyzer.Tests.EditMode`. Folders: Analytics, Compliance, Diagnostics, Diff, Domain, Ingestion, Persistence, RiotApi, Serialization, UI, Validation.
- Fixtures: `Tests/Fixtures/Matches/fabricated-match-v2.json`. Helpers include `Body(id, queue)`, `IncompleteFixture()` (data_version 999), `MatchShapeTestSupport.Match(index, queue, gameVersion, dataVersion)`, `AggregateTestData`, and synthetic `TEST_UNIT`/`TEST_ITEM` catalogs.

## 8. Upper contracts in docs
- 2026-11-05 user decision: never merge patch-unconfirmed matches into confirmed-patch statistics (`StorageSupportOptions.md`).
- `docs/incomplete-match-records.md`: 128 records / 256 KiB caps. The catalog is a reference, not proof of patch, and the dedupe hash counts as limited local data.
