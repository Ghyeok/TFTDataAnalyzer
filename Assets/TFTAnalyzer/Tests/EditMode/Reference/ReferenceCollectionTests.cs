using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using TFTAnalyzer.Editor.Persistence;
using TFTAnalyzer.Editor.Reference;
using TFTAnalyzer.Editor.RiotApi;
using TFTAnalyzer.Editor.UI.Collection;
using TFTAnalyzer.Serialization;
using TFTAnalyzer.Validation;
using UnityEngine;
using static TFTAnalyzer.Tests.Reference.ReferenceTestSupport;

namespace TFTAnalyzer.Tests.Reference
{
    /// <summary>TODO 3: collection wiring, separate counters, latch, session ownership and the off-path invariance.</summary>
    public sealed class ReferenceCollectionTests
    {
        private string _root;

        [SetUp]
        public void SetUp() => _root = Path.Combine(Path.GetTempPath(), "TftReferenceCollection-" + Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown() { if (Directory.Exists(_root)) Directory.Delete(_root, true); }

        private AnalyzerStorePaths Paths(string name = "A") => new AnalyzerStorePaths(Path.Combine(_root, name));

        /// <summary>N* normal accepted, Q* accepted but other queue, R* measured reference shape, X* release extractable,
        /// U* unknown static ID (augments present), V* unsupported version with incomplete candidate, B* oversized.</summary>
        private static string Body(string id)
        {
            JObject json;
            switch (id[0])
            {
                case 'N': json = NormalFixture(); break;
                case 'Q': json = NormalFixture(); json["info"]["queue_id"] = 1090; break;
                case 'R': json = Fixture(); break;
                case 'X':
                    json = Fixture();
                    json["info"]["game_version"] = "Version 16.18.123.456";
                    break;
                case 'U': json = NormalFixture(); json["info"]["participants"][0]["units"][0]["character_id"] = "OTHER_UNIT"; break;
                case 'V': json = NormalFixture(); json["metadata"]["data_version"] = "999"; break;
                case 'B': json = Fixture(); json["ignored"] = new string('x', 8 * 1024 * 1024 + 16); break;
                default: throw new ArgumentException(id);
            }
            json["metadata"]["match_id"] = id;
            return json.ToString(Formatting.None);
        }

        private static MatchCollectionRequest Request(bool reference, int limit = 100) =>
            new MatchCollectionRequest("KR", Identity(), 1100, "MASTER+", limit, reference);

        private static MatchCollectionService Service(AnalyzerStorePaths paths, Transport transport,
            Func<ReferenceMatchReader> reader = null,
            Func<ReferenceMatchRecord, string, CancellationToken, ReferenceSaveResult> save = null,
            Func<MatchReadWithIncompleteResult, TFTAnalyzer.Domain.CatalogIdentity, CancellationToken, IncompleteSaveResult> incomplete = null,
            bool legacyConstructor = false)
        {
            var client = new RiotApiClient(new EnvironmentRiotApiKeyProvider(() => "fabricated-key"), transport);
            var seeds = new EnvironmentSeedPuuidProvider(() => "seed-a");
            return legacyConstructor
                ? new MatchCollectionService(Catalog(), new ObservationStore(paths), client, seeds, report => { }, incomplete)
                : new MatchCollectionService(Catalog(), new ObservationStore(paths), client, seeds, report => { }, incomplete, reader, save);
        }

        private static int ReferenceTotal(MatchCollectionSummary s) =>
            s.ReferenceSaved + s.ReferenceDuplicate + s.ReferenceFull + s.ReferenceRejected + s.ReferenceFailed;

        /// <summary>Every summary value that existed before the reference fields.</summary>
        private static string ExistingSummary(MatchCollectionSummary s) => JsonConvert.SerializeObject(new
        {
            s.Requested, s.Fetched, s.Stored, s.Duplicate, s.Filtered, s.Failed, s.FailedUnsupportedVersion, s.FailedGameVersion,
            s.FailedAugments, s.FailedPayload, s.FailedApi, s.FailedProcessing, s.IncompleteSaved, s.IncompleteDuplicate,
            s.IncompleteFailed, s.IncompleteFull, s.Cancelled, s.IdPages, s.ScanLimitReached, s.StatusCode, s.RetryAfterUtc,
            s.Quarantined, s.QuarantineReportSaved, s.QuarantineReportFailed, s.QuarantineReportTruncated
        });

        /// <summary>Relative paths with content hashes; incomplete-record file names are random and are compared by content only.</summary>
        private static string Tree(string root) => string.Join("\n", Directory.GetFileSystemEntries(root, "*", SearchOption.AllDirectories)
            .Select(p =>
            {
                var relative = p.Substring(root.Length);
                if (File.Exists(p) && Path.GetFileName(Path.GetDirectoryName(p)) == "incomplete-matches" && p.EndsWith(".json", StringComparison.Ordinal))
                    relative = Path.GetDirectoryName(relative) + Path.DirectorySeparatorChar + "(record).json";
                return relative + (File.Exists(p) ? ":" + ContentHasher.Sha256Hex(File.ReadAllBytes(p)) : "/");
            })
            .OrderBy(p => p, StringComparer.Ordinal));

        /// <summary>Publishes the fixture catalog under the run's project root so real incomplete-record writes succeed.</summary>
        private static CatalogIndex Publish(AnalyzerStorePaths paths)
        {
            var catalogPaths = new StaticCatalogPaths(paths.ProjectRoot);
            var catalog = Catalog();
            var writer = new CatalogAssetWriter(catalogPaths);
            var staging = catalogPaths.CreateStagingDirectory();
            var staged = writer.WriteStagedCatalog(catalog, new CatalogValidator().Validate(catalog), staging);
            writer.Publish(staged, catalogPaths.CanonicalFinalDirectory(Identity()));
            writer.CleanupStaging(staging);
            var index = ScriptableObject.CreateInstance<CatalogIndex>();
            index.Upsert(Identity(), staged.ContentHash, catalogPaths.CatalogAssetPath(Identity()), false, "2026-11-01T00:00:00.0000000Z");
            return index;
        }

        [Test]
        public async Task OffNeverCallsTheFactoryAndMatchesTheLegacyRunOnDisk()
        {
            var ids = new[] { "N1", "R1", "X1", "V1", "Q1" };
            var legacyPaths = Paths("Legacy");
            var offPaths = Paths("Off");
            var legacyIndex = Publish(legacyPaths);
            var offIndex = Publish(offPaths);
            MatchCollectionSummary legacy, off;
            int factory = 0, saves = 0;
            try
            {
                // Both runs use the same real incomplete-record writer, so its files join the tree comparison.
                var legacyIncomplete = new IncompleteMatchStore(legacyPaths);
                var offIncomplete = new IncompleteMatchStore(offPaths);
                legacy = await Service(legacyPaths, new Transport(ids), incomplete: (r, i, t) => legacyIncomplete.Save(r, legacyIndex, i, t),
                    legacyConstructor: true).CollectAsync(Request(false), null, default);
                off = await Service(offPaths, new Transport(ids), () => { factory++; return new ReferenceMatchReader(); },
                    (record, id, token) => { saves++; return ReferenceSaveResult.Saved; },
                    (r, i, t) => offIncomplete.Save(r, offIndex, i, t)).CollectAsync(Request(false), null, default);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(legacyIndex);
                UnityEngine.Object.DestroyImmediate(offIndex);
            }
            Assert.That(legacy.IncompleteSaved, Is.EqualTo(3), "Fixture sanity: R1, X1 and V1 are written as incomplete records.");
            Assert.That(Directory.GetFiles(Path.Combine(offPaths.RootDirectory, "incomplete-matches"), "*.json"), Has.Length.EqualTo(3));
            Assert.That(factory, Is.Zero);
            Assert.That(saves, Is.Zero);
            Assert.That(JsonConvert.SerializeObject(off), Is.EqualTo(JsonConvert.SerializeObject(legacy)));
            Assert.That(ReferenceTotal(off), Is.Zero);
            Assert.That(off.ReferenceRejectedByReason, Is.Empty);
            Assert.That(off.ReferenceLatchReason, Is.EqualTo(ReferenceLatchReason.None));
            Assert.That(legacy.Stored, Is.EqualTo(1), "Fixture sanity: one normal observation.");
            Assert.That(Tree(offPaths.RootDirectory), Is.EqualTo(Tree(legacyPaths.RootDirectory)));
            Assert.That(Directory.Exists(Path.Combine(offPaths.RootDirectory, "reference")), Is.False);
        }

        [Test]
        public async Task OnKeepsExistingCountersAndTheInvariantAcrossMixedResponses()
        {
            var ids = new[] { "N1", "R1", "R2", "X1", "U1", "Q1", "V1", "B1" };
            var off = await Service(Paths("Off"), new Transport(ids)).CollectAsync(Request(false), null, default);
            var store = new ReferenceMatchStore(Paths("On"));
            var transport = new Transport(ids);
            MatchCollectionSummary on;
            int factory = 0;
            using (var session = store.OpenSession())
                on = await Service(Paths("On"), transport, () => { factory++; return new ReferenceMatchReader(); }, session.Save)
                    .CollectAsync(Request(true), null, default);
            Assert.That(factory, Is.EqualTo(1));
            Assert.That(ExistingSummary(on), Is.EqualTo(ExistingSummary(off)), "Reference processing never changes existing counters.");
            var candidates = transport.Bodies.Count(pair => pair.Key[0] != 'N' && pair.Key[0] != 'Q');
            Assert.That(on.Fetched, Is.EqualTo(ids.Length));
            Assert.That(ReferenceTotal(on), Is.EqualTo(candidates), "Saved+Duplicate+Full+Rejected+Failed = non-accepted fetched responses.");
            Assert.That(on.ReferenceSaved, Is.EqualTo(2));
            Assert.That(on.ReferenceRejectedByReason, Is.EqualTo(new Dictionary<string, int>
            {
                ["reference_augments_present"] = 2, ["reference_input_unreadable"] = 1, ["reference_release_extractable"] = 1
            }), "U1 and V1 carry augments, B1 is oversized, X1 has a normal release.");
            Assert.That(on.ReferenceRejected, Is.EqualTo(4));
            Assert.That(on.ReferenceLatchReason, Is.EqualTo(ReferenceLatchReason.None));
            Assert.That(store.ReadAll(default).Records, Has.Count.EqualTo(2));

            using (var session = store.OpenSession())
                on = await Service(Paths("On"), new Transport(ids), null, session.Save).CollectAsync(Request(true), null, default);
            Assert.That(on.ReferenceDuplicate, Is.EqualTo(2), "Repeat runs re-request the same matches; the HMAC key deduplicates.");
            Assert.That(ReferenceTotal(on), Is.EqualTo(candidates));
            // The random 32-byte key file is binary and is excluded from the text search.
            foreach (var file in Directory.GetFiles(Path.Combine(_root, "On"), "*", SearchOption.AllDirectories)
                         .Where(path => Path.GetFileName(path) != "reference.key"))
                foreach (var forbidden in new[] { "R1", "R2", "seed-a", "fabricated-key", "FAKE-PUUID", "FakePlayer", "Rel Build01" })
                    Assert.That(File.ReadAllText(file), Does.Not.Contain(forbidden), file);
        }

        [Test]
        public async Task IncompleteAndReferenceSavingFailIndependently()
        {
            var ids = new[] { "R1", "R2", "V1", "X1", "N1" };
            Func<MatchReadWithIncompleteResult, TFTAnalyzer.Domain.CatalogIdentity, CancellationToken, IncompleteSaveResult> savedIncomplete =
                (r, i, t) => IncompleteSaveResult.Saved;
            Func<MatchReadWithIncompleteResult, TFTAnalyzer.Domain.CatalogIdentity, CancellationToken, IncompleteSaveResult> brokenIncomplete =
                (r, i, t) => throw new IOException("synthetic incomplete failure");
            Func<ReferenceMatchRecord, string, CancellationToken, ReferenceSaveResult> savedReference = (r, i, t) => ReferenceSaveResult.Saved;
            Func<ReferenceMatchRecord, string, CancellationToken, ReferenceSaveResult> brokenReference =
                (r, i, t) => throw new IOException("synthetic reference failure");
            var baseline = await Service(Paths("Base"), new Transport(ids), null, savedReference, savedIncomplete).CollectAsync(Request(true), null, default);
            var noIncomplete = await Service(Paths("NoIncomplete"), new Transport(ids), null, savedReference, brokenIncomplete).CollectAsync(Request(true), null, default);
            var noReference = await Service(Paths("NoReference"), new Transport(ids), null, brokenReference, savedIncomplete).CollectAsync(Request(true), null, default);
            string ReferenceOnly(MatchCollectionSummary s) => JsonConvert.SerializeObject(new
                { s.ReferenceSaved, s.ReferenceDuplicate, s.ReferenceFull, s.ReferenceRejectedByReason, s.ReferenceFailed, s.ReferenceLatchReason });
            Assert.That(baseline.IncompleteSaved, Is.EqualTo(4), "R1, R2, V1 and X1 are incomplete candidates.");
            Assert.That(baseline.ReferenceSaved, Is.EqualTo(2));
            Assert.That(noIncomplete.IncompleteFailed, Is.EqualTo(4));
            Assert.That(ReferenceOnly(noIncomplete), Is.EqualTo(ReferenceOnly(baseline)), "Incomplete-save failures do not change reference counts.");
            Assert.That(noReference.ReferenceFailed, Is.EqualTo(2));
            Assert.That(noReference.ReferenceLatchReason, Is.EqualTo(ReferenceLatchReason.IoFailed));
            Assert.That(ExistingSummary(noReference), Is.EqualTo(ExistingSummary(baseline)),
                "Reference-save failures do not change incomplete or normal counts.");
        }

        [TestCase("Corrupt", ReferenceLatchReason.Corrupt)]
        [TestCase("KeyUnavailable", ReferenceLatchReason.KeyUnavailable)]
        [TestCase("Unavailable", ReferenceLatchReason.Unavailable)]
        [TestCase("Failed", ReferenceLatchReason.IoFailed)]
        public async Task StoreFailureLatchesTheRestOfTheRunWithItsFirstCause(string failureName, ReferenceLatchReason reason)
        {
            var failure = (ReferenceSaveResult)Enum.Parse(typeof(ReferenceSaveResult), failureName);
            var calls = 0;
            var results = new Queue<ReferenceSaveResult>(new[] { failure, ReferenceSaveResult.Corrupt });
            var summary = await Service(Paths(), new Transport("R1", "X1", "R2", "N1", "R3"), null,
                (record, id, token) => { calls++; return results.Dequeue(); }).CollectAsync(Request(true), null, default);
            Assert.That(calls, Is.EqualTo(1), "Later candidates are not attempted.");
            Assert.That(summary.ReferenceFailed, Is.EqualTo(3));
            Assert.That(summary.ReferenceRejected, Is.EqualTo(1), "Rejected responses are still counted by reason.");
            Assert.That(summary.ReferenceLatchReason, Is.EqualTo(reason));
            Assert.That(summary.Stored, Is.EqualTo(1), "The run continues.");
            Assert.That(summary.FailedAugments, Is.EqualTo(4), "Normal failures (missing augments) are still counted.");
        }

        [Test]
        public async Task SaveExceptionsAndFullNeverStopTheRun()
        {
            var calls = 0;
            var thrown = await Service(Paths("Throw"), new Transport("R1", "R2", "N1"), null,
                (record, id, token) => { calls++; throw new IOException("SYNTHETIC_REFERENCE_SENTINEL"); }).CollectAsync(Request(true), null, default);
            Assert.That(calls, Is.EqualTo(1));
            Assert.That(thrown.ReferenceFailed, Is.EqualTo(2));
            Assert.That(thrown.ReferenceLatchReason, Is.EqualTo(ReferenceLatchReason.IoFailed));
            Assert.That(thrown.Stored, Is.EqualTo(1));
            Assert.That(JsonConvert.SerializeObject(thrown), Does.Not.Contain("SENTINEL"));

            calls = 0;
            var full = await Service(Paths("Full"), new Transport("R1", "R2", "R3"), null,
                (record, id, token) => { calls++; return ReferenceSaveResult.Full; }).CollectAsync(Request(true), null, default);
            Assert.That(calls, Is.EqualTo(3), "Full is not a latch: no deletion, each candidate is reported.");
            Assert.That(full.ReferenceFull, Is.EqualTo(3));
            Assert.That(full.ReferenceLatchReason, Is.EqualTo(ReferenceLatchReason.None));

        }

        [Test]
        public async Task SaveReferenceWithoutASaveDelegateFailsBeforeAnyAccess()
        {
            int keyReads = 0, seedReads = 0;
            var transport = new Transport("R1");
            var keys = new EnvironmentRiotApiKeyProvider(() => { keyReads++; return "fabricated-key"; });
            var service = new MatchCollectionService(Catalog(), new ObservationStore(Paths()), new RiotApiClient(keys, transport),
                new EnvironmentSeedPuuidProvider(() => { seedReads++; return "seed-a"; }));
            try
            {
                await service.CollectAsync(Request(true), null, default);
                Assert.Fail("The public constructor does not support reference saving.");
            }
            catch (InvalidOperationException) { }
            Assert.That(transport.Sends, Is.Zero);
            Assert.That(keyReads, Is.Zero);
            Assert.That(seedReads, Is.Zero);
            Assert.That((await service.CollectAsync(Request(false), null, default)).Fetched, Is.EqualTo(1), "Without the flag it collects as before.");
        }

        [Test]
        public async Task ReferenceSavesRunOffTheCallingThreadInOrder()
        {
            var caller = Thread.CurrentThread.ManagedThreadId;
            var threads = new List<int>();
            var order = new List<string>();
            var summary = await Service(Paths(), new Transport("R1", "N1", "R2"), null, (record, id, token) =>
            {
                lock (threads) { threads.Add(Thread.CurrentThread.ManagedThreadId); order.Add(id); }
                return ReferenceSaveResult.Saved;
            }).CollectAsync(Request(true), null, default);
            Assert.That(summary.ReferenceSaved, Is.EqualTo(2));
            Assert.That(order, Is.EqualTo(new[] { "R1", "R2" }), "Saves stay sequential in response order.");
            Assert.That(threads, Has.All.Not.EqualTo(caller), "A store recovery of up to 64MiB never runs on the calling (Editor) thread.");
        }

        [Test]
        public async Task DurableSaveThenCancellationCountsAsSavedAndLaterResponsesAreNotCounted()
        {
            var store = new ReferenceMatchStore(Paths());
            using (var cancellation = new CancellationTokenSource())
            using (var session = store.OpenSession())
            {
                var summary = await Service(Paths(), new Transport("R1", "R2"), null, (record, id, token) =>
                {
                    var result = session.Save(record, id, token);
                    cancellation.Cancel();
                    return result;
                }).CollectAsync(Request(true), null, cancellation.Token);
                Assert.That(summary.Cancelled, Is.True);
                Assert.That(summary.ReferenceSaved, Is.EqualTo(1));
                Assert.That(ReferenceTotal(summary), Is.EqualTo(1));
            }
            Assert.That(store.ReadAll(default).Records, Has.Count.EqualTo(1));
        }

        [Test]
        public async Task ResponseCancelledBeforeReferenceProcessingIsNotCounted()
        {
            using (var cancellation = new CancellationTokenSource())
            {
                var saves = 0;
                var summary = await Service(Paths(), new Transport("V1"), null, (record, id, token) => { saves++; return ReferenceSaveResult.Saved; },
                    (result, identity, token) => { cancellation.Cancel(); return IncompleteSaveResult.Saved; })
                    .CollectAsync(Request(true), null, cancellation.Token);
                Assert.That(summary.Cancelled, Is.True);
                Assert.That(summary.IncompleteSaved, Is.EqualTo(1));
                Assert.That(ReferenceTotal(summary), Is.Zero);
                Assert.That(saves, Is.Zero);
            }
        }

        private static CollectionService Adapter(AnalyzerStorePaths paths, Transport transport, ReferenceMatchStore store)
        {
            var keys = new EnvironmentRiotApiKeyProvider(() => "fabricated-key");
            return new CollectionService(new ObservationStore(paths), keys, new EnvironmentSeedPuuidProvider(() => "seed-a"),
                new RiotApiClient(keys, transport), store);
        }

        [Test]
        public async Task RealAdapterAndSharedGateSaveReferenceRecordsWithoutDeadlock()
        {
            var paths = Paths();
            var store = new ReferenceMatchStore(paths);
            var run = Adapter(paths, new Transport("R1", "N1"), store).CollectAsync(Catalog(), Request(true), null, CancellationToken.None);
            var finished = await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(60)));
            Assert.That(finished, Is.SameAs(run), "Session work inside the held gate must not wait on the gate again.");
            var summary = await run;
            Assert.That(summary.ReferenceSaved, Is.EqualTo(1));
            Assert.That(summary.Stored, Is.EqualTo(1));
            Assert.That(store.ActiveSessions, Is.Zero, "The run closes its session.");
            Assert.That(store.ReadAll(default).Records, Has.Count.EqualTo(1));

            var offPaths = Paths("Off");
            var offStore = new ReferenceMatchStore(offPaths);
            var off = await Adapter(offPaths, new Transport("R1", "N1"), offStore).CollectAsync(Catalog(), Request(false), null, CancellationToken.None);
            Assert.That(ReferenceTotal(off), Is.Zero);
            Assert.That(Directory.Exists(offStore.DirectoryPath), Is.False);
        }

        [Test]
        public async Task SessionIsClosedAfterCancellationAndAfterAnException()
        {
            var paths = Paths();
            var store = new ReferenceMatchStore(paths);
            using (var cancellation = new CancellationTokenSource())
            {
                var transport = new Transport("R1", "R2") { OnDetail = id => { if (id == "R2") cancellation.Cancel(); } };
                MatchCollectionSummary summary = null;
                try { summary = await Adapter(paths, transport, store).CollectAsync(Catalog(), Request(true), null, cancellation.Token); }
                catch (OperationCanceledException) { }
                Assert.That(summary == null || summary.Cancelled, Is.True);
                Assert.That(store.ActiveSessions, Is.Zero);
            }
            var mismatched = new MatchCollectionRequest("KR", Identity("16.19.1"), 1100, "MASTER+", 10, true);
            try
            {
                await Adapter(paths, new Transport("R3"), store).CollectAsync(Catalog(), mismatched, null, CancellationToken.None);
                Assert.Fail("A mismatched catalog must fail the run.");
            }
            catch (ArgumentException) { }
            Assert.That(store.ActiveSessions, Is.Zero);
            Assert.That(store.ReadAll(default).Records, Has.Count.EqualTo(1));
        }

        [Test]
        public async Task SessionOpenFailureLatchesWithTheSameCause()
        {
            var paths = Paths();
            var store = new ReferenceMatchStore(paths);
            Directory.CreateDirectory(store.DirectoryPath);
            var records = Path.Combine(store.DirectoryPath, "reference-matches.ndjson");
            File.WriteAllText(records, "not a record\n");
            var summary = await Adapter(paths, new Transport("R1", "R2"), store).CollectAsync(Catalog(), Request(true), null, CancellationToken.None);
            Assert.That(summary.ReferenceFailed, Is.EqualTo(2));
            Assert.That(summary.ReferenceLatchReason, Is.EqualTo(ReferenceLatchReason.Corrupt));
            Assert.That(File.ReadAllText(records), Is.EqualTo("not a record\n"));
            Assert.That(store.ActiveSessions, Is.Zero);
        }

        private sealed class Transport : IRiotApiTransport
        {
            private readonly string[] _ids;
            internal readonly Dictionary<string, int> Bodies = new Dictionary<string, int>();
            internal Action<string> OnDetail;
            internal int Sends;
            internal Transport(params string[] ids) { _ids = ids; }
            public Task<RiotApiResponse> SendAsync(Uri uri, IReadOnlyDictionary<string, string> headers, CancellationToken token)
            {
                Sends++;
                token.ThrowIfCancellationRequested();
                string body;
                if (uri.AbsolutePath.Contains("/by-puuid/"))
                    body = uri.Query.Contains("start=0") ? JsonConvert.SerializeObject(_ids) : "[]";
                else
                {
                    var id = Uri.UnescapeDataString(uri.Segments.Last());
                    Bodies[id] = Bodies.TryGetValue(id, out var n) ? n + 1 : 1;
                    OnDetail?.Invoke(id);
                    body = Body(id);
                }
                return Task.FromResult(new RiotApiResponse(200, new MemoryStream(Encoding.UTF8.GetBytes(body)),
                    new Dictionary<string, string>()));
            }
        }
    }
}
