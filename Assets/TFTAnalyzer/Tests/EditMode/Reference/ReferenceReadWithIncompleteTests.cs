using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using TFTAnalyzer.Analytics;
using TFTAnalyzer.Domain;
using TFTAnalyzer.Editor.Persistence;
using TFTAnalyzer.Editor.Reference;
using TFTAnalyzer.Editor.RiotApi;
using static TFTAnalyzer.Tests.Reference.ReferenceTestSupport;

namespace TFTAnalyzer.Tests.Reference
{
    /// <summary>TODO 3: the reference reader joins ReadWithIncomplete without changing any existing result.</summary>
    public sealed class ReferenceReadWithIncompleteTests
    {
        private static byte[] Bytes(JObject json) => Encoding.UTF8.GetBytes(json.ToString(Formatting.None));

        private static MatchReadWithIncompleteResult Read(byte[] bytes, ReferenceMatchReader reader, bool omit = false,
            string id = RawId, int failAfter = int.MaxValue, string region = "asia", StaticCatalog catalog = null)
        {
            catalog = catalog ?? Catalog();
            var parser = new MatchAnonymizer(catalog, catalog.Manifest.Identity);
            using (var stream = new OnePassStream(bytes, 127, failAfter))
                return omit ? parser.ReadWithIncomplete(stream, region, "MASTER+", 1100, id)
                    : parser.ReadWithIncomplete(stream, region, "MASTER+", 1100, id, CancellationToken.None, reader);
        }

        /// <summary>Every existing output value, excluding exception stack traces.</summary>
        private static string Existing(MatchReadWithIncompleteResult result) => JsonConvert.SerializeObject(new
        {
            Accepted = result.NormalResult?.IsAccepted,
            Observation = result.NormalResult?.Observation == null ? null : ObservationJson.Serialize(result.NormalResult.Observation),
            Unknown = result.NormalResult?.UnknownStaticIds,
            Failure = result.Failure?.Code, Reason = result.Failure?.ReasonCode,
            Candidate = result.IncompleteCandidate,
            result.IncompleteMatchHash, result.ReferenceCatalogHash, Identity = result.ReferenceCatalogIdentity?.ToString()
        });

        private static IEnumerable<TestCaseData> Inputs()
        {
            var unknown = NormalFixture(); unknown["info"]["participants"][0]["units"][0]["character_id"] = "OTHER_UNIT";
            var missing = NormalFixture();
            ((JObject)missing["info"]["participants"][1]).Property("augments").Remove();
            var unsupported = NormalFixture(); unsupported["metadata"]["data_version"] = "999";
            var padded = Fixture(); padded["ignored"] = new string('x', 8 * 1024 * 1024);
            yield return new TestCaseData(Bytes(NormalFixture()), int.MaxValue).SetName("Off_NormalAccepted");
            yield return new TestCaseData(Bytes(unknown), int.MaxValue).SetName("Off_UnknownStaticId");
            yield return new TestCaseData(Bytes(missing), int.MaxValue).SetName("Off_AugmentsMissing");
            yield return new TestCaseData(Bytes(unsupported), int.MaxValue).SetName("Off_IncompleteCandidate");
            yield return new TestCaseData(Bytes(Fixture()), int.MaxValue).SetName("Off_MeasuredReferenceShape");
            yield return new TestCaseData(Bytes(Fixture()), 1000).SetName("Off_CaptureFailed");
            yield return new TestCaseData(Bytes(padded), int.MaxValue).SetName("Off_Oversized");
            yield return new TestCaseData(Encoding.UTF8.GetBytes("{\"metadata\":"), int.MaxValue).SetName("Off_Truncated");
        }

        [TestCaseSource(nameof(Inputs))]
        public void ExistingResultsAreIdenticalWithoutWithNullAndWithAReader(byte[] bytes, int failAfter)
        {
            var omitted = Read(bytes, null, omit: true, failAfter: failAfter);
            var none = Read(bytes, null, failAfter: failAfter);
            var on = Read(bytes, new ReferenceMatchReader(), failAfter: failAfter);
            Assert.That(Existing(none), Is.EqualTo(Existing(omitted)));
            Assert.That(Existing(on), Is.EqualTo(Existing(omitted)), "The reference reader never changes existing values.");
            Assert.That(omitted.Reference, Is.Null);
            Assert.That(none.Reference, Is.Null);
            if (on.NormalResult?.IsAccepted == true) Assert.That(on.Reference, Is.Null, "Accepted normal responses are not reference candidates.");
            else Assert.That(on.Reference, Is.Not.Null, "Exactly one reference outcome for every non-accepted response.");
        }

        [Test]
        public void MeasuredShapeYieldsAnAcceptedOutcomeAlongsideTheIncompleteCandidate()
        {
            var result = Read(Bytes(Fixture()), new ReferenceMatchReader());
            Assert.That(result.Failure.ReasonCode, Is.EqualTo("missing_match_augments"));
            Assert.That(result.IncompleteCandidate, Is.Not.Null);
            Assert.That(result.Reference.IsAccepted, Is.True, result.Reference.ReasonCode);
            Assert.That(result.Reference.Record.Region, Is.EqualTo("asia"));
            Assert.That(result.Reference.Record.TierBucket, Is.EqualTo("MASTER+"));
            Assert.That(JsonConvert.SerializeObject(result), Does.Not.Contain("TEST_UNIT\",\"tier\""), "The outcome is not serialized.");
        }

        [Test]
        public void CaptureFailureAndOversizedInputAreUnreadable()
        {
            var failed = Read(Bytes(Fixture()), new ReferenceMatchReader(), failAfter: 1000);
            Assert.That(failed.Reference.ReasonCode, Is.EqualTo("reference_input_unreadable"));
            var padded = Fixture();
            padded["ignored"] = new string('x', 8 * 1024 * 1024);
            Assert.That(Read(Bytes(padded), new ReferenceMatchReader()).Reference.ReasonCode, Is.EqualTo("reference_input_unreadable"));
        }

        [Test]
        public void CompleteFailureAfterAnEarlyNormalErrorIsUnreadable()
        {
            var json = Fixture();
            json["metadata"]["data_version"] = 6;
            json["ignored_padding"] = new string('x', 20000);
            var bytes = Bytes(json);
            var parser = new MatchAnonymizer(Catalog(), Identity());
            using (var stream = new OnePassStream(bytes, 128, 12000))
            {
                var result = parser.ReadWithIncomplete(stream, "asia", "MASTER+", 1100, RawId, CancellationToken.None, new ReferenceMatchReader());
                Assert.That(stream.FailedReads, Is.EqualTo(1), "The failure happened while completing the capture.");
                Assert.That(result.Failure, Is.Not.Null);
                Assert.That(result.Reference.ReasonCode, Is.EqualTo("reference_input_unreadable"));
            }
            Assert.That(Read(bytes, new ReferenceMatchReader()).Reference.ReasonCode, Is.EqualTo("reference_data_version_unsupported"),
                "Without the I/O failure the same bytes are read and judged.");
        }

        [Test]
        public void BlankExpectedIdIsJudgedByTheReader()
        {
            foreach (var id in new[] { "", " ", null })
            {
                var result = Read(Bytes(Fixture()), new ReferenceMatchReader(), id: id);
                Assert.That(result.Reference.ReasonCode, Is.EqualTo("reference_identity_mismatch"));
                Assert.That(result.IncompleteCandidate, Is.Null);
            }
        }

        [Test]
        public void IncompleteExtractionFailureDoesNotBlockTheReferenceOutcome()
        {
            var invalid = Catalog(named: false);
            Assert.Throws<ArgumentException>(() => new IncompleteCandidateFactory(invalid, IncompleteCandidateContext.UnsupportedVersion, 1100),
                "Precondition: this catalog makes incomplete extraction throw.");
            var result = Read(Bytes(Fixture()), new ReferenceMatchReader(), catalog: invalid);
            Assert.That(result.IncompleteCandidate, Is.Null);
            Assert.That(result.Failure.ReasonCode, Is.EqualTo("missing_match_augments"));
            Assert.That(result.Reference.IsAccepted, Is.True, result.Reference.ReasonCode);
        }

        [Test]
        public void ReferenceReaderFailureDoesNotBlockIncompleteExtraction()
        {
            var plain = Read(Bytes(Fixture()), null, region: "ASIA");
            var result = Read(Bytes(Fixture()), new ReferenceMatchReader(), region: "ASIA");
            Assert.That(result.Reference.ReasonCode, Is.EqualTo("reference_payload_invalid"), "Reader exceptions become payload_invalid.");
            Assert.That(result.IncompleteCandidate, Is.Not.Null);
            Assert.That(Existing(result), Is.EqualTo(Existing(plain)));
        }

        [Test]
        public void ExternalCancellationPropagatesWithoutAnOutcome()
        {
            using (var cancellation = new CancellationTokenSource())
            {
                var stream = new OnePassStream(Bytes(Fixture()), 128) { AfterRead = () => cancellation.Cancel() };
                var parser = new MatchAnonymizer(Catalog(), Identity());
                Assert.Throws<OperationCanceledException>(() => parser.ReadWithIncomplete(stream, "asia", "MASTER+", 1100, RawId,
                    cancellation.Token, new ReferenceMatchReader()));
            }
        }
    }
}
