using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TFTAnalyzer.Domain;
using TFTAnalyzer.Editor.Reference;
using UnityEngine;

namespace TFTAnalyzer.Tests.Reference
{
    /// <summary>Fabricated responses shaped like the phase-1 measurement; no real match data.</summary>
    internal static class ReferenceTestSupport
    {
        internal const string RawId = "KR1_123456";
        // Signature aaa_{x:6-8}_{x:6-8}_?.?.?.? (measured phase-1 shape); never release-extractable.
        internal const string MeasuredGameVersion = "Rel Build01 Branch2 #.#.#.#";

        /// <summary>The fabricated v2 fixture rewritten to the measured patch-unconfirmed shape.</summary>
        internal static JObject Fixture()
        {
            var json = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "TFTAnalyzer/Tests/Fixtures/Matches/fabricated-match-v2.json")));
            json["metadata"]["data_version"] = "6";
            json["info"]["game_version"] = MeasuredGameVersion;
            foreach (var participant in json["info"]["participants"].Cast<JObject>()) participant.Property("augments").Remove();
            return json;
        }

        internal static ReferenceReadOutcome Read(JObject json, string expectedId = RawId, int queue = 1100,
            string region = "asia", string tier = "MASTER+") => ReadText(json.ToString(Formatting.None), expectedId, queue, region, tier);

        internal static ReferenceReadOutcome ReadText(string text, string expectedId = RawId, int queue = 1100,
            string region = "asia", string tier = "MASTER+")
        {
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(text), false))
                return new ReferenceMatchReader().Read(stream, expectedId, queue, region, tier, CancellationToken.None);
        }

        /// <summary>The unmodified fabricated v2 fixture accepted by the normal path.</summary>
        internal static JObject NormalFixture() => JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
            "TFTAnalyzer/Tests/Fixtures/Matches/fabricated-match-v2.json")));

        internal static CatalogIdentity Identity(string version = "16.18.1") =>
            new CatalogIdentity(new PatchKey("TFTSet18", 18, "18.2", version), CatalogSourceProfile.OfficialOnly);

        /// <summary>A publishable catalog for the fixture; <paramref name="named"/> false fails candidate-factory validation.</summary>
        internal static StaticCatalog Catalog(bool named = true)
        {
            var name = named ? new LocalizedText("", "Synthetic") : null;
            return new StaticCatalog(new PatchManifest(2, Identity(), "Test", DateTime.UnixEpoch, "", null,
                    DateTime.UnixEpoch, null, 0, 0, "", ""),
                new[] { new UnitRecord("TEST_UNIT", name, 1, null, "", null) },
                new[] { new TraitRecord("TEST_TRAIT", name, null, null, "", null) },
                new[] { new ItemRecord("TEST_ITEM", name, null, null, null, "", null) },
                new[] { new AugmentRecord("TEST_AUGMENT", name, "", null, null, null, "", null) });
        }

        /// <summary>A valid accepted record for store and aggregation tests.</summary>
        internal static ReferenceMatchRecord Record(JObject json = null, string region = "asia", string tier = "MASTER+")
        {
            var outcome = Read(json ?? Fixture(), region: region, tier: tier);
            if (!outcome.IsAccepted) throw new InvalidDataException(outcome.ReasonCode);
            return outcome.Record;
        }
    }

    /// <summary>Fabricated records for view-model tests: every board has U9 and active T1; only placement 1 has I1.</summary>
    internal static class ReferenceLobbies
    {
        internal static ReferenceMatchRecord[] Build(int count, string region = "asia")
        {
            var result = new ReferenceMatchRecord[count];
            for (var m = 0; m < count; m++)
            {
                var day = m == 0 ? null : "2026-11-" + (10 + m % 10).ToString("00", System.Globalization.CultureInfo.InvariantCulture);
                result[m] = new ReferenceMatchRecord(null, 18, 1100, region, "MASTER+", "6", day,
                    Enumerable.Range(1, 8).Select(p => new ReferenceParticipant(p,
                        new[] { new ReferenceUnit("U9", 2, p == 1 ? new[] { "I1" } : new string[0]) },
                        new[] { new ReferenceTrait("T1", 1) })));
            }
            return result;
        }

        internal static ReferenceReadResult Result(ReferenceReadStatus status, bool keyAvailable = true, params ReferenceMatchRecord[] records) =>
            new ReferenceReadResult(status, keyAvailable, records);
    }

    /// <summary>Counts source calls and records whether the shared gate was held during each call.</summary>
    internal sealed class FakeReferenceSource : IReferenceSource
    {
        internal int Reads, Deletes;
        internal Func<ReferenceReadResult> Next = () => ReferenceLobbies.Result(ReferenceReadStatus.Ready, true, ReferenceLobbies.Build(13));
        internal ReferenceDeleteResult DeleteResult = ReferenceDeleteResult.Deleted;
        internal Editor.UI.AnalyzerStoreOperations Gate;
        internal bool? GateHeldDuringRead, GateHeldDuringDelete;
        /// <summary>When set, DeleteAll blocks (on its worker thread) until the event is set.</summary>
        internal ManualResetEventSlim DeleteGate;
        /// <summary>When set, Read blocks (on its worker thread) until the event is set.</summary>
        internal ManualResetEventSlim ReadGate;

        public ReferenceReadResult Read(CancellationToken token)
        {
            Interlocked.Increment(ref Reads);
            GateHeldDuringRead = Gate?.IsHeld;
            ReadGate?.Wait(TimeSpan.FromSeconds(10));
            return Next();
        }

        public ReferenceDeleteResult DeleteAll(CancellationToken token)
        {
            Interlocked.Increment(ref Deletes);
            GateHeldDuringDelete = Gate?.IsHeld;
            DeleteGate?.Wait(TimeSpan.FromSeconds(10));
            return DeleteResult;
        }
    }

    /// <summary>Nonseekable fabricated response with optional I/O failure and per-read callback.</summary>
    internal sealed class OnePassStream : Stream
    {
        private readonly byte[] _bytes;
        private readonly int _chunk, _failAfter;
        private int _position;
        internal int FailedReads { get; private set; }
        internal Action AfterRead;
        internal OnePassStream(byte[] bytes, int chunk = 127, int failAfter = int.MaxValue)
        { _bytes = bytes; _chunk = chunk; _failAfter = failAfter; }
        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_position >= _failAfter) { FailedReads++; throw new IOException("SYNTHETIC_REFERENCE_SENTINEL"); }
            var size = Math.Min(Math.Min(count, _chunk), _bytes.Length - _position);
            Array.Copy(_bytes, _position, buffer, offset, size);
            _position += size;
            AfterRead?.Invoke();
            return size;
        }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override long Length => throw new NotSupportedException();
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
