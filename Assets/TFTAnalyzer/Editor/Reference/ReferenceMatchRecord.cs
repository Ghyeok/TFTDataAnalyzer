using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using TFTAnalyzer.Editor.RiotApi;

namespace TFTAnalyzer.Editor.Reference
{
    /// <summary>
    /// One patch-unconfirmed lobby. It has no members for augments, game_version, catalog, last_round,
    /// match identifiers or player identifiers; only request labels, static IDs and placements.
    /// </summary>
    internal sealed class ReferenceMatchRecord
    {
        internal const int SchemaVersion = 1;
        internal const int MaxUnits = 64, MaxTraits = 64, MaxItems = 16;
        internal static readonly DateTime EarliestDayUtc = new DateTime(2019, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        internal static readonly DateTime EndDayUtc = new DateTime(2100, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        private static readonly Regex StaticId = new Regex("\\A[A-Za-z0-9_]{1,96}\\z", RegexOptions.CultureInvariant);
        private static readonly Regex KeyPattern = new Regex("\\A[0-9a-f]{64}\\z", RegexOptions.CultureInvariant);
        private static readonly Regex DayPattern = new Regex("\\A[0-9]{4}-[0-9]{2}-[0-9]{2}\\z", RegexOptions.CultureInvariant);

        /// <summary>HMAC duplicate key; null until the store binds it.</summary>
        internal string Key { get; }
        internal int Set { get; }
        internal int Queue { get; }
        internal string Region { get; }
        internal string TierBucket { get; }
        internal string DataVersion { get; }
        internal string PlayedDayUtc { get; }
        internal IReadOnlyList<ReferenceParticipant> Participants { get; }

        /// <summary>Validates every field against the same allowlists used on write and read.</summary>
        internal ReferenceMatchRecord(string key, int set, int queue, string region, string tierBucket, string dataVersion,
            string playedDayUtc, IEnumerable<ReferenceParticipant> participants)
        {
            var copy = participants?.ToArray();
            if ((key != null && !KeyPattern.IsMatch(key)) || set < 1 || set > 99 || queue < 1 || queue > 999999 ||
                !IsRegion(region) || !MatchCollectionRequest.IsSupportedTierBucket(tierBucket) || !IsDataVersion(dataVersion) ||
                (playedDayUtc != null && !IsDay(playedDayUtc)) || copy == null || copy.Length != 8 ||
                copy.Where((p, index) => p == null || p.Placement != index + 1).Any()) throw Invalid();
            Key = key; Set = set; Queue = queue; Region = region; TierBucket = tierBucket;
            DataVersion = dataVersion; PlayedDayUtc = playedDayUtc; Participants = Array.AsReadOnly(copy);
        }

        /// <summary>Binds the store-computed duplicate key without changing any other value.</summary>
        internal ReferenceMatchRecord WithKey(string key) =>
            new ReferenceMatchRecord(key ?? throw Invalid(), Set, Queue, Region, TierBucket, DataVersion, PlayedDayUtc, Participants);

        /// <summary>Case-sensitive routed region labels only.</summary>
        internal static bool IsRegion(string value) => value == "asia" || value == "americas" || value == "europe";
        /// <summary>The data_version allowlist; widening it requires a new plan.</summary>
        internal static bool IsDataVersion(string value) => value == "6";
        internal static bool IsStaticId(string value) => value != null && StaticId.IsMatch(value);

        /// <summary>Accepts only canonical yyyy-MM-dd UTC days inside the supported range.</summary>
        internal static bool IsDay(string value) => value != null && DayPattern.IsMatch(value) &&
            DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var day) &&
            day >= EarliestDayUtc && day < EndDayUtc;

        internal static ArgumentException Invalid() => new ArgumentException("reference_record_invalid");
    }

    /// <summary>One final board; placement is the only outcome value.</summary>
    internal sealed class ReferenceParticipant
    {
        internal int Placement { get; }
        internal IReadOnlyList<ReferenceUnit> Units { get; }
        internal IReadOnlyList<ReferenceTrait> Traits { get; }

        internal ReferenceParticipant(int placement, IEnumerable<ReferenceUnit> units, IEnumerable<ReferenceTrait> traits)
        {
            var unitCopy = units?.ToArray();
            var traitCopy = traits?.ToArray();
            if (placement < 1 || placement > 8 || unitCopy == null || unitCopy.Length > ReferenceMatchRecord.MaxUnits ||
                unitCopy.Any(u => u == null) || traitCopy == null || traitCopy.Length > ReferenceMatchRecord.MaxTraits ||
                traitCopy.Any(t => t == null)) throw ReferenceMatchRecord.Invalid();
            Placement = placement; Units = Array.AsReadOnly(unitCopy); Traits = Array.AsReadOnly(traitCopy);
        }
    }

    /// <summary>A static unit ID, its star tier and its item IDs in source order.</summary>
    internal sealed class ReferenceUnit
    {
        internal string Id { get; }
        internal int Tier { get; }
        internal IReadOnlyList<string> Items { get; }

        internal ReferenceUnit(string id, int tier, IEnumerable<string> items)
        {
            var copy = items?.ToArray();
            if (!ReferenceMatchRecord.IsStaticId(id) || tier < 1 || tier > 9 || copy == null ||
                copy.Length > ReferenceMatchRecord.MaxItems || !copy.All(ReferenceMatchRecord.IsStaticId)) throw ReferenceMatchRecord.Invalid();
            Id = id; Tier = tier; Items = Array.AsReadOnly(copy);
        }
    }

    /// <summary>A static trait ID with the raw tier_current value (0 included).</summary>
    internal sealed class ReferenceTrait
    {
        internal string Id { get; }
        internal int Tier { get; }

        internal ReferenceTrait(string id, int tier)
        {
            if (!ReferenceMatchRecord.IsStaticId(id) || tier < 0 || tier > 16) throw ReferenceMatchRecord.Invalid();
            Id = id; Tier = tier;
        }
    }
}
