using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using TFTAnalyzer.Editor.Diagnostics;
using TFTAnalyzer.Editor.Reference;
using static TFTAnalyzer.Tests.Reference.ReferenceTestSupport;

namespace TFTAnalyzer.Tests.Reference
{
    /// <summary>TODO 1: reference reader admission order and canonical record contract.</summary>
    public sealed class ReferenceMatchReaderTests
    {
        private const string Sentinel = "SYNTHETIC_REFERENCE_SENTINEL";
        private static readonly string Key = new string('a', 64);

        [Test]
        public void MeasuredShapeIsAcceptedAndStoredKeysEqualTheAllowlist()
        {
            Assert.That(VersionShapeSignature.Describe("string", MeasuredGameVersion).Signature,
                Is.EqualTo("aaa_{x:6-8}_{x:6-8}_?.?.?.?"), "Fixture must keep the phase-1 measured signature.");
            var outcome = Read(Fixture());
            Assert.That(outcome.IsAccepted, Is.True, outcome.ReasonCode);
            Assert.That(outcome.ReasonCode, Is.Null);
            var record = outcome.Record;
            Assert.That(record.Key, Is.Null, "The reader never computes the duplicate key.");
            Assert.That(record.Set, Is.EqualTo(18));
            Assert.That(record.Queue, Is.EqualTo(1100));
            Assert.That(record.Region, Is.EqualTo("asia"));
            Assert.That(record.TierBucket, Is.EqualTo("MASTER+"));
            Assert.That(record.DataVersion, Is.EqualTo("6"));
            Assert.That(record.PlayedDayUtc, Is.EqualTo("2026-01-01"));
            Assert.That(record.Participants.Select(p => p.Placement), Is.EqualTo(Enumerable.Range(1, 8)));

            var json = JObject.Parse(ReferenceMatchJson.Serialize(record.WithKey(Key)));
            Assert.That(Names(json), Is.EquivalentTo(new[] { "schema", "key", "set", "queue", "region", "tierBucket",
                "dataVersion", "playedDayUtc", "participants" }));
            foreach (JObject participant in json["participants"])
            {
                Assert.That(Names(participant), Is.EquivalentTo(new[] { "placement", "units", "traits" }));
                foreach (JObject unit in participant["units"]) Assert.That(Names(unit), Is.EquivalentTo(new[] { "id", "tier", "items" }));
                foreach (JObject trait in participant["traits"]) Assert.That(Names(trait), Is.EquivalentTo(new[] { "id", "tier" }));
            }
            Assert.That((int)json["schema"], Is.EqualTo(1));
            Assert.That((string)json["key"], Is.EqualTo(Key));
        }

        [Test]
        public void RequestLabelsAreRecordedAndParticipantsAreSortedWhileBoardOrderIsKept()
        {
            var json = Fixture();
            var participants = (JArray)json["info"]["participants"];
            var reversed = new JArray(participants.Reverse());
            json["info"]["participants"] = reversed;
            var first = (JObject)reversed.Single(p => (int)p["placement"] == 1);
            first["units"] = JArray.Parse("[{\"character_id\":\"B_UNIT\",\"tier\":3,\"itemNames\":[\"Z_ITEM\",\"A_ITEM\",\"Z_ITEM\"]}," +
                "{\"character_id\":\"A_UNIT\",\"tier\":1,\"itemNames\":[]}]");
            first["traits"] = JArray.Parse("[{\"name\":\"Z_TRAIT\",\"tier_current\":0},{\"name\":\"A_TRAIT\",\"tier_current\":2}]");
            var record = Read(json, region: "americas", tier: "ALL").Record;
            Assert.That(record.Region, Is.EqualTo("americas"));
            Assert.That(record.TierBucket, Is.EqualTo("ALL"));
            Assert.That(record.Participants.Select(p => p.Placement), Is.EqualTo(Enumerable.Range(1, 8)));
            var top = record.Participants[0];
            Assert.That(top.Units.Select(u => u.Id), Is.EqualTo(new[] { "B_UNIT", "A_UNIT" }));
            Assert.That(top.Units[0].Tier, Is.EqualTo(3));
            Assert.That(top.Units[0].Items, Is.EqualTo(new[] { "Z_ITEM", "A_ITEM", "Z_ITEM" }));
            Assert.That(top.Traits.Select(t => t.Id), Is.EqualTo(new[] { "Z_TRAIT", "A_TRAIT" }));
            Assert.That(top.Traits.Select(t => t.Tier), Is.EqualTo(new[] { 0, 2 }), "tier_current 0 is kept as stored.");
        }

        private static IEnumerable<TestCaseData> SingleViolations()
        {
            TestCaseData Case(string reason, string name, Action<JObject> mutate) =>
                new TestCaseData(reason, mutate).SetName("Violation_" + reason + "_" + name);
            yield return Case("reference_payload_invalid", "MetadataNotObject", j => j["metadata"] = new JArray());
            yield return Case("reference_payload_invalid", "InfoMissing", j => j.Property("info").Remove());
            yield return Case("reference_payload_invalid", "InfoNull", j => j["info"] = JValue.CreateNull());
            yield return Case("reference_identity_mismatch", "OtherId", j => j["metadata"]["match_id"] = "KR1_999");
            yield return Case("reference_identity_mismatch", "IdMissing", j => ((JObject)j["metadata"]).Property("match_id").Remove());
            yield return Case("reference_identity_mismatch", "IdNumber", j => j["metadata"]["match_id"] = 123456);
            yield return Case("reference_queue_mismatch", "OtherQueue", j => j["info"]["queue_id"] = 1090);
            yield return Case("reference_queue_mismatch", "StringQueue", j => j["info"]["queue_id"] = "1100");
            yield return Case("reference_queue_mismatch", "QueueMissing", j => ((JObject)j["info"]).Property("queue_id").Remove());
            yield return Case("reference_augments_present", "OneArray", j => j["info"]["participants"][3]["augments"] = new JArray("TEST_AUGMENT"));
            yield return Case("reference_game_version_invalid", "Blank", j => j["info"]["game_version"] = "   ");
            yield return Case("reference_game_version_invalid", "Missing", j => ((JObject)j["info"]).Property("game_version").Remove());
            yield return Case("reference_game_version_invalid", "Number", j => j["info"]["game_version"] = 16);
            yield return Case("reference_game_version_invalid", "TooLong", j => j["info"]["game_version"] = new string('a', 257));
            yield return Case("reference_release_extractable", "Normal", j => j["info"]["game_version"] = "Version 16.18.123.456 (x)");
            yield return Case("reference_data_version_unsupported", "Two", j => j["metadata"]["data_version"] = "2");
            yield return Case("reference_data_version_unsupported", "Integer", j => j["metadata"]["data_version"] = 6);
            yield return Case("reference_data_version_unsupported", "Missing", j => ((JObject)j["metadata"]).Property("data_version").Remove());
            yield return Case("reference_set_invalid", "Zero", j => j["info"]["tft_set_number"] = 0);
            yield return Case("reference_set_invalid", "Hundred", j => j["info"]["tft_set_number"] = 100);
            yield return Case("reference_set_invalid", "String", j => j["info"]["tft_set_number"] = "18");
            yield return Case("reference_set_invalid", "Fraction", j => j["info"]["tft_set_number"] = 18.5);
            yield return Case("reference_participants_invalid", "Seven", j => ((JArray)j["info"]["participants"]).RemoveAt(7));
            yield return Case("reference_participants_invalid", "DuplicatePlacement", j => j["info"]["participants"][1]["placement"] = 1);
            yield return Case("reference_participants_invalid", "PlacementNine", j => j["info"]["participants"][7]["placement"] = 9);
            yield return Case("reference_participants_invalid", "PlacementString", j => j["info"]["participants"][7]["placement"] = "8");
            yield return Case("reference_participants_invalid", "ElementNotObject", j => j["info"]["participants"][7] = "x");
            yield return Case("reference_participants_invalid", "NotArray", j => j["info"]["participants"] = new JObject());
            yield return Case("reference_board_invalid", "UnitsNotArray", j => j["info"]["participants"][0]["units"] = new JObject());
            yield return Case("reference_board_invalid", "TraitsMissing", j => ((JObject)j["info"]["participants"][0]).Property("traits").Remove());
            yield return Case("reference_board_invalid", "UnitElementString", j => ((JArray)j["info"]["participants"][0]["units"]).Add("TEST_UNIT"));
            yield return Case("reference_board_invalid", "ItemNotString", j => ((JArray)j["info"]["participants"][0]["units"][0]["itemNames"]).Add(7));
            yield return Case("reference_board_invalid", "ItemNamesMissing", j => ((JObject)j["info"]["participants"][0]["units"][0]).Property("itemNames").Remove());
            yield return Case("reference_board_invalid", "TierString", j => j["info"]["participants"][0]["units"][0]["tier"] = "2");
            yield return Case("reference_board_invalid", "TierMissing", j => ((JObject)j["info"]["participants"][0]["units"][0]).Property("tier").Remove());
            yield return Case("reference_board_invalid", "TraitTierFraction", j => j["info"]["participants"][0]["traits"][0]["tier_current"] = 1.5);
            yield return Case("reference_limits_exceeded", "Units65", j => j["info"]["participants"][0]["units"] = Repeat(65, "{\"character_id\":\"TEST_UNIT\",\"tier\":1,\"itemNames\":[]}"));
            yield return Case("reference_limits_exceeded", "Traits65", j => j["info"]["participants"][0]["traits"] = Repeat(65, "{\"name\":\"TEST_TRAIT\",\"tier_current\":1}"));
            yield return Case("reference_limits_exceeded", "Items17", j => j["info"]["participants"][0]["units"][0]["itemNames"] = new JArray(Enumerable.Repeat("TEST_ITEM", 17)));
            yield return Case("reference_tier_out_of_range", "TierZero", j => j["info"]["participants"][0]["units"][0]["tier"] = 0);
            yield return Case("reference_tier_out_of_range", "TierTen", j => j["info"]["participants"][0]["units"][0]["tier"] = 10);
            yield return Case("reference_tier_out_of_range", "TraitSeventeen", j => j["info"]["participants"][0]["traits"][0]["tier_current"] = 17);
            yield return Case("reference_tier_out_of_range", "TraitNegative", j => j["info"]["participants"][0]["traits"][0]["tier_current"] = -1);
            yield return Case("reference_static_id_invalid", "UnitHyphen", j => j["info"]["participants"][0]["units"][0]["character_id"] = "TEST-UNIT");
            yield return Case("reference_static_id_invalid", "Unit97", j => j["info"]["participants"][0]["units"][0]["character_id"] = new string('A', 97));
            yield return Case("reference_static_id_invalid", "UnitMissing", j => ((JObject)j["info"]["participants"][0]["units"][0]).Property("character_id").Remove());
            yield return Case("reference_static_id_invalid", "ItemEmpty", j => j["info"]["participants"][0]["units"][0]["itemNames"][0] = "");
            yield return Case("reference_static_id_invalid", "TraitSpace", j => j["info"]["participants"][0]["traits"][0]["name"] = "TEST TRAIT");
            yield return Case("reference_static_id_invalid", "TraitNull", j => j["info"]["participants"][0]["traits"][0]["name"] = JValue.CreateNull());
            yield return Case("reference_date_invalid", "Null", j => j["info"]["game_datetime"] = JValue.CreateNull());
            yield return Case("reference_date_invalid", "String", j => j["info"]["game_datetime"] = "1767225600000");
            yield return Case("reference_date_invalid", "Fraction", j => j["info"]["game_datetime"] = 1767225600000.5);
            yield return Case("reference_date_invalid", "Before2019", j => j["info"]["game_datetime"] = 1546300799999L);
            yield return Case("reference_date_invalid", "From2100", j => j["info"]["game_datetime"] = 4102444800000L);
            yield return Case("reference_record_too_large", "Board", j => j["info"]["participants"][0]["units"] = Repeat(64,
                "{\"character_id\":\"" + new string('U', 96) + "\",\"tier\":1,\"itemNames\":" +
                new JArray(Enumerable.Repeat(new string('I', 96), 16)).ToString(Formatting.None) + "}"));
        }

        [TestCaseSource(nameof(SingleViolations))]
        public void EachSingleViolationReturnsItsOwnReason(string reason, Action<JObject> mutate)
        {
            var json = Fixture();
            mutate(json);
            var outcome = Read(json);
            Assert.That(outcome.IsAccepted, Is.False);
            Assert.That(outcome.Record, Is.Null);
            Assert.That(outcome.ReasonCode, Is.EqualTo(reason));
        }

        [TestCase("{\"metadata\":{},\"info\":{},}")]
        [TestCase("{\"metadata\":{\"match_id\":\"KR1_123456\",\"MATCH_ID\":\"KR1_123456\"},\"info\":{}}")]
        [TestCase("[]")]
        [TestCase("")]
        [TestCase("{\"metadata\":{},\"info\":{}} {}")]
        [TestCase("{\"metadata\":{},\"info\":{},\"x\":0x10}")]
        public void SyntaxAndRootFailuresArePayloadInvalid(string text)
        {
            Assert.That(ReadText(text).ReasonCode, Is.EqualTo("reference_payload_invalid"));
        }

        [Test]
        public void GameVersionOf256CharactersIsAcceptedAnd257Rejected()
        {
            var json = Fixture();
            json["info"]["game_version"] = "Rel " + new string('a', 252);
            Assert.That(((string)json["info"]["game_version"]).Length, Is.EqualTo(256));
            Assert.That(Read(json).IsAccepted, Is.True, Read(json).ReasonCode);
            json["info"]["game_version"] = "Rel " + new string('a', 253);
            Assert.That(Read(json).ReasonCode, Is.EqualTo("reference_game_version_invalid"));
        }

        [Test]
        public void ReaderCannotBeConstructedOutsideTheEditorAssembly()
        {
            Assert.That(typeof(ReferenceMatchReader).GetConstructors(), Is.Empty, "No public constructor.");
            Assert.That(typeof(ReferenceMatchReader).GetConstructors(System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic).Single().IsAssembly, Is.True);
        }

        [Test]
        public void BlankRequestedIdIsAnIdentityMismatch()
        {
            var json = Fixture();
            json["metadata"]["match_id"] = " ";
            Assert.That(Read(json, " ").ReasonCode, Is.EqualTo("reference_identity_mismatch"));
            Assert.That(Read(Fixture(), "").ReasonCode, Is.EqualTo("reference_identity_mismatch"));
            Assert.That(Read(Fixture(), null).ReasonCode, Is.EqualTo("reference_identity_mismatch"));
        }

        [Test]
        public void TheEarliestTableReasonWinsForMultipleViolations()
        {
            var json = Fixture();
            json["info"]["queue_id"] = 1090;
            json["info"]["participants"][0]["augments"] = new JArray();
            json["metadata"]["data_version"] = "2";
            json["info"]["game_datetime"] = JValue.CreateNull();
            Assert.That(Read(json).ReasonCode, Is.EqualTo("reference_queue_mismatch"));
            json["info"]["queue_id"] = 1100;
            Assert.That(Read(json).ReasonCode, Is.EqualTo("reference_augments_present"));
            ((JObject)json["info"]["participants"][0]).Property("augments").Remove();
            json["info"]["tft_set_number"] = 0;
            Assert.That(Read(json).ReasonCode, Is.EqualTo("reference_data_version_unsupported"));
            json["metadata"]["data_version"] = "6";
            json["info"]["participants"][0]["units"][0]["tier"] = 99;
            Assert.That(Read(json).ReasonCode, Is.EqualTo("reference_set_invalid"));
            json["info"]["tft_set_number"] = 18;
            json["info"]["participants"][0]["units"][0]["character_id"] = "BAD-ID";
            Assert.That(Read(json).ReasonCode, Is.EqualTo("reference_tier_out_of_range"));
            json["info"]["participants"][0]["units"][0]["tier"] = 2;
            Assert.That(Read(json).ReasonCode, Is.EqualTo("reference_static_id_invalid"));
        }

        [TestCase("null")]
        [TestCase("[]")]
        [TestCase("[\"TEST_AUGMENT\"]")]
        [TestCase("\"TEST_AUGMENT\"")]
        public void AnyAugmentsPropertyOnAnyParticipantIsRejected(string value)
        {
            for (var index = 0; index < 8; index += 7)
            {
                var json = Fixture();
                json["info"]["participants"][index]["augments"] = JToken.Parse(value);
                Assert.That(Read(json).ReasonCode, Is.EqualTo("reference_augments_present"), "participant " + index);
            }
            var all = Fixture();
            foreach (JObject participant in all["info"]["participants"]) participant["augments"] = JToken.Parse(value);
            Assert.That(Read(all).ReasonCode, Is.EqualTo("reference_augments_present"));
        }

        [Test]
        public void MissingGameDatetimeIsAcceptedWithoutADay()
        {
            var json = Fixture();
            ((JObject)json["info"]).Property("game_datetime").Remove();
            var outcome = Read(json);
            Assert.That(outcome.IsAccepted, Is.True, outcome.ReasonCode);
            Assert.That(outcome.Record.PlayedDayUtc, Is.Null);
            Assert.That(JObject.Parse(ReferenceMatchJson.Serialize(outcome.Record.WithKey(Key)))["playedDayUtc"].Type, Is.EqualTo(JTokenType.Null));
        }

        [TestCase(1546300799999L, null)]
        [TestCase(1546300800000L, "2019-01-01")]
        [TestCase(4102444799999L, "2099-12-31")]
        [TestCase(4102444800000L, null)]
        public void GameDatetimeBoundariesUseUtcDays(long milliseconds, string day)
        {
            var json = Fixture();
            json["info"]["game_datetime"] = milliseconds;
            var outcome = Read(json);
            if (day == null) Assert.That(outcome.ReasonCode, Is.EqualTo("reference_date_invalid"));
            else Assert.That(outcome.Record.PlayedDayUtc, Is.EqualTo(day));
        }

        [TestCase("9223372036854775808")]
        [TestCase("-9223372036854775809")]
        public void IntegerOverflowIsNeverCoerced(string number)
        {
            var text = Fixture().ToString(Formatting.None).Replace("\"queue_id\":1100", "\"queue_id\":" + number);
            Assert.That(ReadText(text).ReasonCode, Is.EqualTo("reference_queue_mismatch"));
        }

        [Test]
        public void PrivateValuesNeverReachRecordBytesOrMessages()
        {
            var json = Fixture();
            json["metadata"]["match_id"] = Sentinel + "_ID";
            json["metadata"]["participants"] = new JArray(Sentinel + "_PUUID_META");
            json["info"]["game_version"] = Sentinel + "_GV_#.#";
            foreach (JObject participant in json["info"]["participants"])
            {
                participant["puuid"] = Sentinel + "_PUUID";
                participant["riotIdGameName"] = Sentinel + "_NAME";
                participant["companion"] = new JObject { ["species"] = Sentinel + "_PET" };
            }
            var outcome = Read(json, Sentinel + "_ID");
            Assert.That(outcome.IsAccepted, Is.True, outcome.ReasonCode);
            var bytes = Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(ReferenceMatchJson.Serialize(outcome.Record.WithKey(Key))));
            Assert.That(bytes, Does.Not.Contain(Sentinel).And.Not.Contain("FAKE-PUUID").And.Not.Contain("FakePlayer").And.Not.Contain("40"),
                "No identifier, version text or last_round may be retained.");
            Assert.That(JsonConvert.SerializeObject(outcome), Does.Not.Contain(Sentinel));

            json["info"]["queue_id"] = 1;
            var rejected = Read(json, Sentinel + "_ID");
            Assert.That(JsonConvert.SerializeObject(rejected), Does.Not.Contain(Sentinel));
            Assert.That(rejected.ReasonCode, Is.EqualTo("reference_queue_mismatch"));

            var leaking = ReferenceMatchJson.Serialize(outcome.Record.WithKey(Key)).Replace("\"schema\":1", "\"schema\":1,\"x\":\"" + Sentinel + "\"");
            var error = Assert.Throws<InvalidDataException>(() => ReferenceMatchJson.Deserialize(leaking));
            Assert.That(error.Message, Does.Not.Contain(Sentinel));
            Assert.That(error.InnerException, Is.Null);
        }

        [Test]
        public void CanonicalRoundTripIsExactAndAnythingElseIsRejected()
        {
            var line = ReferenceMatchJson.Serialize(Record().WithKey(Key));
            var restored = ReferenceMatchJson.Deserialize(line);
            Assert.That(ReferenceMatchJson.Serialize(restored), Is.EqualTo(line));
            Assert.That(restored.Key, Is.EqualTo(Key));
            var reordered = JObject.Parse(line);
            var region = reordered.Property("region"); region.Remove(); reordered.Add(region);
            foreach (var bad in new[]
            {
                line.Replace("{\"schema\":1,", "{ \"schema\":1,"),
                reordered.ToString(Formatting.None),
                line.Replace("\"schema\":1", "\"schema\":2"),
                line.Replace("\"key\":\"" + Key + "\"", "\"key\":null"),
                line.Replace(Key, Key.ToUpperInvariant()),
                line.Replace("\"placement\":1,", "\"placement\":1,\"extra\":1,"),
                line.Replace("\"tier\":2,\"items\"", "\"tier\":2,\"lastRound\":40,\"items\""),
                line.Replace("\"set\":18", "\"set\":18.0"),
                line.Replace("\"dataVersion\":\"6\"", "\"dataVersion\":\"2\""),
                line.Replace("\"playedDayUtc\":\"2026-01-01\"", "\"playedDayUtc\":\"2026-13-01\""),
                line.Replace("{\"placement\":8,", "{\"placement\":7,"),
                line + "\n",
                line.Substring(0, line.Length - 1)
            })
            {
                Assert.That(bad, Is.Not.EqualTo(line));
                Assert.Throws<InvalidDataException>(() => ReferenceMatchJson.Deserialize(bad), bad.Length > 120 ? bad.Substring(0, 120) : bad);
            }
            Assert.Throws<InvalidOperationException>(() => ReferenceMatchJson.Serialize(Record()), "A keyless record cannot be persisted.");
        }

        private static JArray Repeat(int count, string element) => new JArray(Enumerable.Range(0, count).Select(_ => JToken.Parse(element)));
        private static IEnumerable<string> Names(JObject value) => value.Properties().Select(p => p.Name);
    }
}
