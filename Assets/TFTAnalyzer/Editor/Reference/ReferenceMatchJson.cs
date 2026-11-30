using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace TFTAnalyzer.Editor.Reference
{
    /// <summary>Canonical one-line encoding of allowlisted reference fields only.</summary>
    internal static class ReferenceMatchJson
    {
        /// <summary>Encodes a keyed record in a fixed property order.</summary>
        internal static string Serialize(ReferenceMatchRecord record)
        {
            if (record?.Key == null) throw new InvalidOperationException("reference_record_unkeyed");
            return Encode(record, record.Key);
        }

        /// <summary>Encodes with a caller-supplied key; used to bound size before the store binds the real key.</summary>
        internal static string Encode(ReferenceMatchRecord record, string key) => new JObject
        {
            ["schema"] = ReferenceMatchRecord.SchemaVersion,
            ["key"] = key,
            ["set"] = record.Set,
            ["queue"] = record.Queue,
            ["region"] = record.Region,
            ["tierBucket"] = record.TierBucket,
            ["dataVersion"] = record.DataVersion,
            ["playedDayUtc"] = record.PlayedDayUtc == null ? JValue.CreateNull() : new JValue(record.PlayedDayUtc),
            ["participants"] = new JArray(record.Participants.Select(p => new JObject
            {
                ["placement"] = p.Placement,
                ["units"] = new JArray(p.Units.Select(u => new JObject
                {
                    ["id"] = u.Id, ["tier"] = u.Tier, ["items"] = new JArray(u.Items)
                })),
                ["traits"] = new JArray(p.Traits.Select(t => new JObject { ["id"] = t.Id, ["tier"] = t.Tier }))
            }))
        }.ToString(Formatting.None);

        /// <summary>Restores a keyed record only when allowlisted keys and exact canonical bytes match.</summary>
        internal static ReferenceMatchRecord Deserialize(string line)
        {
            try
            {
                JObject root;
                using (var text = new StringReader(line))
                using (var reader = new JsonTextReader(text) { DateParseHandling = DateParseHandling.None, MaxDepth = 32 })
                {
                    root = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                    if (reader.Read()) throw new InvalidDataException();
                }
                Fields(root, "schema", "key", "set", "queue", "region", "tierBucket", "dataVersion", "playedDayUtc", "participants");
                if (Integer(root["schema"]) != ReferenceMatchRecord.SchemaVersion) throw new InvalidDataException();
                var day = root["playedDayUtc"].Type == JTokenType.Null ? null : Text(root["playedDayUtc"]);
                var record = new ReferenceMatchRecord(Text(root["key"]), Integer(root["set"]), Integer(root["queue"]),
                    Text(root["region"]), Text(root["tierBucket"]), Text(root["dataVersion"]), day,
                    Array(root["participants"]).Select(Participant));
                if (!string.Equals(Serialize(record), line, StringComparison.Ordinal)) throw new InvalidDataException();
                return record;
            }
            catch { throw new InvalidDataException("reference_record_invalid"); }
        }

        private static ReferenceParticipant Participant(JToken token)
        {
            var value = Fields(token, "placement", "units", "traits");
            return new ReferenceParticipant(Integer(value["placement"]),
                Array(value["units"]).Select(unit =>
                {
                    var u = Fields(unit, "id", "tier", "items");
                    return new ReferenceUnit(Text(u["id"]), Integer(u["tier"]), Array(u["items"]).Select(Text));
                }),
                Array(value["traits"]).Select(trait =>
                {
                    var t = Fields(trait, "id", "tier");
                    return new ReferenceTrait(Text(t["id"]), Integer(t["tier"]));
                }));
        }

        private static JObject Fields(JToken token, params string[] names)
        {
            if (!(token is JObject value) || !value.Properties().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal)
                    .SequenceEqual(names.OrderBy(n => n, StringComparer.Ordinal), StringComparer.Ordinal)) throw new InvalidDataException();
            return value;
        }
        private static IEnumerable<JToken> Array(JToken token) => token is JArray array ? array.ToArray() : throw new InvalidDataException();
        private static string Text(JToken token) => token != null && token.Type == JTokenType.String ? (string)token : throw new InvalidDataException();
        private static int Integer(JToken token) => token != null && token.Type == JTokenType.Integer ? checked((int)(long)token) : throw new InvalidDataException();
    }
}
