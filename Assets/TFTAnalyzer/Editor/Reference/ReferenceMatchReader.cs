using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using TFTAnalyzer.Editor.Diagnostics;
using TFTAnalyzer.Editor.RiotApi;

namespace TFTAnalyzer.Editor.Reference
{
    /// <summary>
    /// Reads a complete, already size-bounded capture once and evaluates the fixed reference admission order.
    /// Only allowlisted fields are retained; identifiers, names and version text are skipped or discarded.
    /// </summary>
    public sealed class ReferenceMatchReader
    {
        private const int MaxRecordBytes = 64 * 1024;
        private const int MaxGameVersionLength = 256;
        private static readonly string PlaceholderKey = new string('0', 64);
        private static readonly long EarliestMs = new DateTimeOffset(ReferenceMatchRecord.EarliestDayUtc).ToUnixTimeMilliseconds();
        private static readonly long EndMs = new DateTimeOffset(ReferenceMatchRecord.EndDayUtc).ToUnixTimeMilliseconds();

        /// <summary>Created only by the collection path (or tests); the type is public solely as a ReadWithIncomplete argument.</summary>
        internal ReferenceMatchReader() { }

        /// <summary>Returns one outcome; syntax or structural failures become the first reason, cancellation propagates.</summary>
        internal ReferenceReadOutcome Read(Stream completeCapture, string expectedMatchId, int requestedQueueId,
            string region, string tierBucket, CancellationToken token)
        {
            if (completeCapture == null) throw new ArgumentNullException(nameof(completeCapture));
            if (!ReferenceMatchRecord.IsRegion(region) || !MatchCollectionRequest.IsSupportedTierBucket(tierBucket))
                throw new ArgumentException("reference_scope_invalid");
            Document document;
            try { document = Parse(completeCapture, token); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch { return ReferenceReadOutcome.Rejected(ReferenceRejectReason.PayloadInvalid); }
            token.ThrowIfCancellationRequested();
            return Evaluate(document, expectedMatchId, requestedQueueId, region, tierBucket);
        }

        private static ReferenceReadOutcome Evaluate(Document d, string expectedMatchId, int queue, string region, string tierBucket)
        {
            ReferenceReadOutcome Reject(string reason) => ReferenceReadOutcome.Rejected(reason);
            if (string.IsNullOrWhiteSpace(expectedMatchId) || d.MatchId.Kind != ScalarKind.String ||
                !string.Equals(d.MatchId.Text, expectedMatchId, StringComparison.Ordinal)) return Reject(ReferenceRejectReason.IdentityMismatch);
            if (!d.QueueId.IsInteger || d.QueueId.Number != queue) return Reject(ReferenceRejectReason.QueueMismatch);
            var participants = d.Participants.IsArray ? d.Participants.Values : new List<Participant>();
            if (participants.Any(p => p != null && p.HasAugments)) return Reject(ReferenceRejectReason.AugmentsPresent);
            if (d.GameVersion.Kind != ScalarKind.String || d.GameVersion.Text.Trim().Length == 0 ||
                d.GameVersion.Text.Length > MaxGameVersionLength) return Reject(ReferenceRejectReason.GameVersionInvalid);
            if (VersionShapeSignature.TryExtractRelease(d.GameVersion.Text, out _)) return Reject(ReferenceRejectReason.ReleaseExtractable);
            if (d.DataVersion.Kind != ScalarKind.String || !ReferenceMatchRecord.IsDataVersion(d.DataVersion.Text))
                return Reject(ReferenceRejectReason.DataVersionUnsupported);
            if (!InRange(d.SetNumber, 1, 99)) return Reject(ReferenceRejectReason.SetInvalid);
            if (!d.Participants.IsArray || participants.Count != 8 || participants.Any(p => p == null || !InRange(p.Placement, 1, 8)) ||
                participants.Select(p => p.Placement.Number).Distinct().Count() != 8) return Reject(ReferenceRejectReason.ParticipantsInvalid);
            if (participants.Any(p => !p.Units.IsArray || !p.Traits.IsArray || p.Units.Values.Any(u => u == null) ||
                    p.Traits.Values.Any(t => t == null) ||
                    p.Units.Values.Any(u => !u.Items.IsArray || !u.Tier.IsInteger || u.Items.Values.Any(i => i.Kind != ScalarKind.String)) ||
                    p.Traits.Values.Any(t => !t.Tier.IsInteger))) return Reject(ReferenceRejectReason.BoardInvalid);
            if (participants.Any(p => p.Units.Values.Count > ReferenceMatchRecord.MaxUnits || p.Traits.Values.Count > ReferenceMatchRecord.MaxTraits ||
                    p.Units.Values.Any(u => u.Items.Values.Count > ReferenceMatchRecord.MaxItems))) return Reject(ReferenceRejectReason.LimitsExceeded);
            if (participants.Any(p => p.Units.Values.Any(u => !InRange(u.Tier, 1, 9)) || p.Traits.Values.Any(t => !InRange(t.Tier, 0, 16))))
                return Reject(ReferenceRejectReason.TierOutOfRange);
            if (participants.Any(p => p.Units.Values.Any(u => !IsId(u.CharacterId) || u.Items.Values.Any(i => !IsId(i))) ||
                    p.Traits.Values.Any(t => !IsId(t.Name)))) return Reject(ReferenceRejectReason.StaticIdInvalid);
            string day = null;
            if (d.GameDatetime.Kind != ScalarKind.Missing)
            {
                if (!d.GameDatetime.IsInteger || d.GameDatetime.Number < EarliestMs || d.GameDatetime.Number >= EndMs)
                    return Reject(ReferenceRejectReason.DateInvalid);
                day = DateTimeOffset.FromUnixTimeMilliseconds(d.GameDatetime.Number).UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }
            var record = new ReferenceMatchRecord(null, (int)d.SetNumber.Number, queue, region, tierBucket, d.DataVersion.Text, day,
                participants.OrderBy(p => p.Placement.Number).Select(p => new ReferenceParticipant((int)p.Placement.Number,
                    p.Units.Values.Select(u => new ReferenceUnit(u.CharacterId.Text, (int)u.Tier.Number, u.Items.Values.Select(i => i.Text))),
                    p.Traits.Values.Select(t => new ReferenceTrait(t.Name.Text, (int)t.Tier.Number)))));
            if (Encoding.UTF8.GetByteCount(ReferenceMatchJson.Encode(record, PlaceholderKey)) > MaxRecordBytes)
                return Reject(ReferenceRejectReason.RecordTooLarge);
            return ReferenceReadOutcome.Accepted(record);
        }

        private static bool InRange(Scalar value, long min, long max) => value.IsInteger && value.Number >= min && value.Number <= max;
        private static bool IsId(Scalar value) => value.Kind == ScalarKind.String && ReferenceMatchRecord.IsStaticId(value.Text);

        private static Document Parse(Stream input, CancellationToken token)
        {
            var document = new Document();
            using (var text = new StreamReader(input, new UTF8Encoding(false, true), false, 4096, true))
            using (var syntax = new MatchAnonymizer.StrictSyntaxReader(text))
            using (var reader = new MatchAnonymizer.StrictReader(syntax)
                   { CloseInput = false, DateParseHandling = DateParseHandling.None, MaxDepth = 32 })
            {
                if (!Next(reader, token) || reader.TokenType != JsonToken.StartObject) throw new InvalidDataException();
                bool metadata = false, info = false;
                while (Next(reader, token) && reader.TokenType != JsonToken.EndObject)
                {
                    var name = Property(reader, token);
                    if (Same(name, "metadata") && reader.TokenType == JsonToken.StartObject)
                    {
                        metadata = true;
                        ReadObject(reader, token, field =>
                        {
                            if (Same(field, "match_id")) document.MatchId = ReadScalar(reader, token);
                            else if (Same(field, "data_version")) document.DataVersion = ReadScalar(reader, token);
                            else Skip(reader, token);
                        });
                    }
                    else if (Same(name, "info") && reader.TokenType == JsonToken.StartObject)
                    {
                        info = true;
                        ReadObject(reader, token, field =>
                        {
                            if (Same(field, "game_version")) document.GameVersion = ReadScalar(reader, token);
                            else if (Same(field, "game_datetime")) document.GameDatetime = ReadScalar(reader, token);
                            else if (Same(field, "queue_id")) document.QueueId = ReadScalar(reader, token);
                            else if (Same(field, "tft_set_number")) document.SetNumber = ReadScalar(reader, token);
                            else if (Same(field, "participants")) document.Participants = ReadArray(reader, token, () => ReadParticipant(reader, token));
                            else Skip(reader, token);
                        });
                    }
                    else Skip(reader, token);
                }
                if (reader.TokenType != JsonToken.EndObject || Next(reader, token) || !metadata || !info) throw new InvalidDataException();
            }
            return document;
        }

        private static Participant ReadParticipant(JsonReader reader, CancellationToken token)
        {
            var participant = new Participant();
            ReadObject(reader, token, field =>
            {
                if (Same(field, "augments")) { participant.HasAugments = true; Skip(reader, token); }
                else if (Same(field, "placement")) participant.Placement = ReadScalar(reader, token);
                else if (Same(field, "units")) participant.Units = ReadArray(reader, token, () =>
                {
                    var unit = new Unit();
                    ReadObject(reader, token, name =>
                    {
                        if (Same(name, "character_id")) unit.CharacterId = ReadScalar(reader, token);
                        else if (Same(name, "tier")) unit.Tier = ReadScalar(reader, token);
                        else if (Same(name, "itemNames")) unit.Items = ReadScalarArray(reader, token);
                        else Skip(reader, token);
                    });
                    return unit;
                });
                else if (Same(field, "traits")) participant.Traits = ReadArray(reader, token, () =>
                {
                    var trait = new Trait();
                    ReadObject(reader, token, name =>
                    {
                        if (Same(name, "name")) trait.Name = ReadScalar(reader, token);
                        else if (Same(name, "tier_current")) trait.Tier = ReadScalar(reader, token);
                        else Skip(reader, token);
                    });
                    return trait;
                });
                else Skip(reader, token);
            });
            return participant;
        }

        /// <summary>Visits each property of the current object; the visitor must consume the value.</summary>
        private static void ReadObject(JsonReader reader, CancellationToken token, Action<string> visit)
        {
            while (Next(reader, token) && reader.TokenType != JsonToken.EndObject) visit(Property(reader, token));
            if (reader.TokenType != JsonToken.EndObject) throw new InvalidDataException();
        }

        /// <summary>Object elements are read by the callback; any other element is skipped and recorded as null.</summary>
        private static ArrayField<T> ReadArray<T>(JsonReader reader, CancellationToken token, Func<T> readObject) where T : class
        {
            if (reader.TokenType != JsonToken.StartArray) { Skip(reader, token); return ArrayField<T>.NotArray; }
            var values = new List<T>();
            while (Next(reader, token) && reader.TokenType != JsonToken.EndArray)
            {
                if (reader.TokenType == JsonToken.StartObject) values.Add(readObject());
                else { Skip(reader, token); values.Add(null); }
            }
            if (reader.TokenType != JsonToken.EndArray) throw new InvalidDataException();
            return new ArrayField<T>(values);
        }

        private static ScalarArray ReadScalarArray(JsonReader reader, CancellationToken token)
        {
            if (reader.TokenType != JsonToken.StartArray) { Skip(reader, token); return ScalarArray.NotArray; }
            var values = new List<Scalar>();
            while (Next(reader, token) && reader.TokenType != JsonToken.EndArray) values.Add(ReadScalar(reader, token));
            if (reader.TokenType != JsonToken.EndArray) throw new InvalidDataException();
            return new ScalarArray(values);
        }

        /// <summary>Strings and integer tokens only; numeric strings, fractions and Int64 overflow are never coerced.</summary>
        private static Scalar ReadScalar(JsonReader reader, CancellationToken token)
        {
            switch (reader.TokenType)
            {
                case JsonToken.String: return new Scalar(ScalarKind.String, (string)reader.Value, 0);
                case JsonToken.Integer:
                    try { return new Scalar(ScalarKind.Integer, null, Convert.ToInt64(reader.Value, CultureInfo.InvariantCulture)); }
                    catch (Exception error) when (error is OverflowException || error is InvalidCastException || error is FormatException)
                    { return new Scalar(ScalarKind.Other, null, 0); }
                case JsonToken.Null: return new Scalar(ScalarKind.Null, null, 0);
                default: Skip(reader, token); return new Scalar(ScalarKind.Other, null, 0);
            }
        }

        private static bool Same(string value, string expected) => string.Equals(value, expected, StringComparison.OrdinalIgnoreCase);
        private static bool Next(JsonReader reader, CancellationToken token) { token.ThrowIfCancellationRequested(); return reader.Read(); }
        private static string Property(JsonReader reader, CancellationToken token)
        {
            if (reader.TokenType != JsonToken.PropertyName) throw new InvalidDataException();
            var name = (string)reader.Value;
            if (!Next(reader, token)) throw new InvalidDataException();
            return name;
        }
        private static void Skip(JsonReader reader, CancellationToken token) { token.ThrowIfCancellationRequested(); reader.Skip(); }

        private enum ScalarKind { Missing, String, Integer, Null, Other }

        private struct Scalar
        {
            internal readonly ScalarKind Kind;
            internal readonly string Text;
            internal readonly long Number;
            internal Scalar(ScalarKind kind, string text, long number) { Kind = kind; Text = text; Number = number; }
            internal bool IsInteger => Kind == ScalarKind.Integer;
        }

        private sealed class ArrayField<T> where T : class
        {
            internal static readonly ArrayField<T> Missing = new ArrayField<T>(null);
            internal static readonly ArrayField<T> NotArray = new ArrayField<T>(null);
            internal readonly List<T> Values;
            internal bool IsArray => Values != null;
            internal ArrayField(List<T> values) { Values = values; }
        }

        private sealed class ScalarArray
        {
            internal static readonly ScalarArray Missing = new ScalarArray(null);
            internal static readonly ScalarArray NotArray = new ScalarArray(null);
            internal readonly List<Scalar> Values;
            internal bool IsArray => Values != null;
            internal ScalarArray(List<Scalar> values) { Values = values; }
        }

        private sealed class Document
        {
            internal Scalar MatchId, DataVersion, GameVersion, GameDatetime, QueueId, SetNumber;
            internal ArrayField<Participant> Participants = ArrayField<Participant>.Missing;
        }

        private sealed class Participant
        {
            internal bool HasAugments;
            internal Scalar Placement;
            internal ArrayField<Unit> Units = ArrayField<Unit>.Missing;
            internal ArrayField<Trait> Traits = ArrayField<Trait>.Missing;
        }

        private sealed class Unit
        {
            internal Scalar CharacterId, Tier;
            internal ScalarArray Items = ScalarArray.Missing;
        }

        private sealed class Trait { internal Scalar Name, Tier; }
    }
}
