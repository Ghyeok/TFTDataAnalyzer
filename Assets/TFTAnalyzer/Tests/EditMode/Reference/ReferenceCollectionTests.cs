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
                ? new MatchCollectionService(Catalog(), new ObservationStore(paths), client, seeds, report => { })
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

        private static string Tree(string root) => string.Join("\n", Directory.GetFileSystemEntries(root, "*", SearchOption.AllDirectories)
            .OrderBy(p => p, StringComparer.Ordinal).Select(p => p.Substring(root.Length) +
                (File.Exists(p) ? ":" + ContentHasher.Sha256Hex(File.ReadAllBytes(p)) : "/")));

        [Test]
        public async Task OffNeverCallsTheFactoryAndMatchesTheLegacyRunOnDisk()
        {
            var ids = new[] { "N1", "R1", "X1", "V1", "Q1" };
            var legacyPaths = Paths("Legacy");
            var offPaths = Paths("Off");
            var legacy = await Service(legacyPaths, new Transport(ids), legacyConstructor: true).CollectAsync(Request(false), null, default);
            int factory = 0, saves = 0;
            var off = await Service(offPaths, new Transport(ids), () => { factory++; return new ReferenceMatchReader(); },
                (record, id, token) => { saves++; return ReferenceSaveResult.Saved; }).CollectAsync(Request(false), null, default);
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
            foreach (var file in Directory.GetFiles(Path.Combine(_root, "On"), "*", SearchOption.AllDirectories))
                foreach (var forbidden in new[] { "R1", "R2", "seed-a", "fabricated-key", "FAKE-PUUID", "FakePlayer", "Rel Build01" })
                    Assert.That(File.ReadAllText(file), Does.Not.Contain(forbidden), file);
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

            var missing = await Service(Paths("Missing"), new Transport("R1"), null, null).CollectAsync(Request(true), null, default);
            Assert.That(missing.ReferenceFailed, Is.EqualTo(1), "No save delegate counts as failed, like incomplete records.");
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
            internal Transport(params string[] ids) { _ids = ids; }
            public Task<RiotApiResponse> SendAsync(Uri uri, IReadOnlyDictionary<string, string> headers, CancellationToken token)
            {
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
