using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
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

        /// <summary>A valid accepted record for store and aggregation tests.</summary>
        internal static ReferenceMatchRecord Record(JObject json = null, string region = "asia", string tier = "MASTER+")
        {
            var outcome = Read(json ?? Fixture(), region: region, tier: tier);
            if (!outcome.IsAccepted) throw new InvalidDataException(outcome.ReasonCode);
            return outcome.Record;
        }
    }
}
