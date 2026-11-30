using System;
using System.Collections.Generic;
using System.Linq;
using TFTAnalyzer.Analytics;
using TFTAnalyzer.Domain;

namespace TFTAnalyzer.Editor.Reference
{
    internal enum ReferenceKind { Unit, Trait, Item }

    /// <summary>One reference scope; records from other scopes are never combined.</summary>
    internal sealed class ReferenceSelection
    {
        internal int Set { get; }
        internal int Queue { get; }
        internal string Region { get; }
        internal string TierBucket { get; }
        internal string DataVersion { get; }

        internal ReferenceSelection(int set, int queue, string region, string tierBucket, string dataVersion)
        { Set = set; Queue = queue; Region = region; TierBucket = tierBucket; DataVersion = dataVersion; }

        internal bool Contains(ReferenceMatchRecord record) => record.Set == Set && record.Queue == Queue &&
            string.Equals(record.Region, Region, StringComparison.Ordinal) &&
            string.Equals(record.TierBucket, TierBucket, StringComparison.Ordinal) &&
            string.Equals(record.DataVersion, DataVersion, StringComparison.Ordinal);
    }

    /// <summary>Included-board statistics for one static ID; below the floor only the counts remain.</summary>
    internal sealed class ReferenceRow
    {
        internal string Id { get; }
        internal int Boards { get; }
        internal int Matches { get; }
        internal bool BelowFloor { get; }
        internal double? AverageRank { get; }
        internal int? Top4Count { get; }
        internal double? Top4Rate { get; }
        internal ConfidenceInterval Top4Interval { get; }
        internal int? WinCount { get; }
        internal double? WinRate { get; }
        internal ConfidenceInterval WinInterval { get; }

        internal ReferenceRow(string id, int boards, int matches, int placementSum, int top4, int wins, int minimum)
        {
            Id = id; Boards = boards; Matches = matches;
            BelowFloor = boards < minimum;
            if (BelowFloor) return;
            AverageRank = (double)placementSum / boards;
            Top4Count = top4; Top4Rate = (double)top4 / boards; Top4Interval = WilsonInterval.Calculate(top4, boards);
            WinCount = wins; WinRate = (double)wins / boards; WinInterval = WilsonInterval.Calculate(wins, boards);
        }
    }

    internal sealed class ReferenceSummary
    {
        internal const double Baseline = 4.5;
        internal int Records { get; }
        internal string EarliestDayUtc { get; }
        internal string LatestDayUtc { get; }
        internal int UndatedRecords { get; }
        internal string DataVersion { get; }
        internal int BelowFloorRows { get; }
        internal int TotalRows { get; }
        internal double BaselineAverageRank => Baseline;
        internal int EffectiveMinimum { get; }

        internal ReferenceSummary(int records, string earliest, string latest, int undated, string dataVersion,
            int belowFloorRows, int totalRows, int effectiveMinimum)
        {
            Records = records; EarliestDayUtc = earliest; LatestDayUtc = latest; UndatedRecords = undated;
            DataVersion = dataVersion; BelowFloorRows = belowFloorRows; TotalRows = totalRows; EffectiveMinimum = effectiveMinimum;
        }
    }

    internal sealed class ReferenceAnalysis
    {
        internal ReferenceSummary Summary { get; }
        internal IReadOnlyList<ReferenceRow> Rows { get; }
        internal ReferenceAnalysis(ReferenceSummary summary, IEnumerable<ReferenceRow> rows) { Summary = summary; Rows = rows.ToArray(); }
    }

    /// <summary>
    /// In-memory reference evaluation only (no aggregate cache). A board counts once per ID it contains: duplicate units,
    /// repeated items and multiple holders are presence, not multiplicity. Only traits with tier_current ≥ 1 are active.
    /// </summary>
    internal static class ReferenceAggregator
    {
        // Compile-time copy of the normal floor; it is inlined, so no reference to the normal policy type remains.
        internal const int MinimumSampleFloor = MetricPolicy.MinimumSampleFloor;

        /// <summary>The larger of the policy floor and the user's minimum.</summary>
        internal static int EffectiveMinimum(int input) => Math.Max(MinimumSampleFloor, input);

        internal static ReferenceAnalysis Evaluate(IEnumerable<ReferenceMatchRecord> records, ReferenceSelection selection,
            ReferenceKind kind, int minimumSamples)
        {
            if (records == null) throw new ArgumentNullException(nameof(records));
            if (selection == null) throw new ArgumentNullException(nameof(selection));
            var minimum = EffectiveMinimum(minimumSamples);
            var selected = records.Where(selection.Contains).ToArray();
            var totals = new Dictionary<string, Tally>(StringComparer.Ordinal);
            foreach (var record in selected)
            {
                var inMatch = new HashSet<string>(StringComparer.Ordinal);
                foreach (var participant in record.Participants)
                {
                    foreach (var id in BoardIds(participant, kind))
                    {
                        if (!totals.TryGetValue(id, out var tally)) totals.Add(id, tally = new Tally());
                        tally.Boards++;
                        tally.PlacementSum += participant.Placement;
                        if (participant.Placement <= 4) tally.Top4++;
                        if (participant.Placement == 1) tally.Wins++;
                        if (inMatch.Add(id)) tally.Matches++;
                    }
                }
            }
            var rows = totals.Select(pair => new ReferenceRow(pair.Key, pair.Value.Boards, pair.Value.Matches,
                    pair.Value.PlacementSum, pair.Value.Top4, pair.Value.Wins, minimum))
                .OrderByDescending(row => row.Boards).ThenBy(row => row.Id, StringComparer.Ordinal).ToArray();
            var days = selected.Where(r => r.PlayedDayUtc != null).Select(r => r.PlayedDayUtc).OrderBy(d => d, StringComparer.Ordinal).ToArray();
            var summary = new ReferenceSummary(selected.Length, days.FirstOrDefault(), days.LastOrDefault(),
                selected.Length - days.Length, selection.DataVersion, rows.Count(r => r.BelowFloor), rows.Length, minimum);
            return new ReferenceAnalysis(summary, rows);
        }

        /// <summary>Distinct IDs of the chosen kind present on one board.</summary>
        private static IEnumerable<string> BoardIds(ReferenceParticipant participant, ReferenceKind kind)
        {
            switch (kind)
            {
                case ReferenceKind.Unit: return participant.Units.Select(u => u.Id).Distinct(StringComparer.Ordinal);
                case ReferenceKind.Trait: return participant.Traits.Where(t => t.Tier >= 1).Select(t => t.Id).Distinct(StringComparer.Ordinal);
                case ReferenceKind.Item: return participant.Units.SelectMany(u => u.Items).Distinct(StringComparer.Ordinal);
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        private sealed class Tally { internal int Boards, Matches, PlacementSum, Top4, Wins; }
    }

    /// <summary>A display label and an optional fixed note for one static ID.</summary>
    internal sealed class ReferenceName
    {
        internal string Label { get; }
        internal string Note { get; }
        internal ReferenceName(string label, string note) { Label = label; Note = note; }
    }

    /// <summary>
    /// Attaches names only from a catalog of the selected set; records never store catalog data.
    /// Other cases show the raw ID with a fixed note.
    /// </summary>
    internal sealed class ReferenceNameBinder
    {
        internal const string SetMismatch = "카탈로그 세트 불일치";
        internal const string Unregistered = "카탈로그 미등록";
        internal const string NoCatalog = "카탈로그 없음";
        private readonly StaticCatalog _catalog;
        private readonly Dictionary<ReferenceKind, Dictionary<string, LocalizedText>> _names;

        /// <summary>Null when names are not bound (no catalog or a different set).</summary>
        internal string Caption { get; }

        /// <summary>The caller passes only the active, validated catalog (or null).</summary>
        internal ReferenceNameBinder(StaticCatalog catalog, int selectedSet)
        {
            _catalog = catalog;
            if (catalog == null || catalog.Manifest.Patch.SetNumber != selectedSet) return;
            _names = new Dictionary<ReferenceKind, Dictionary<string, LocalizedText>>
            {
                [ReferenceKind.Unit] = Index(catalog.Units.Select(x => (x.StableId, x.Name))),
                [ReferenceKind.Trait] = Index(catalog.Traits.Select(x => (x.StableId, x.Name))),
                [ReferenceKind.Item] = Index(catalog.Items.Select(x => (x.StableId, x.Name)))
            };
            var version = catalog.Manifest.Patch.SourceGameVersion ?? "";
            Caption = "(이름: 카탈로그 " + string.Join(".", version.Split('.').Take(2)) + " 기준, 실제 패치 미확인)";
        }

        internal ReferenceName Bind(ReferenceKind kind, string id)
        {
            if (_catalog == null) return new ReferenceName(id, NoCatalog);
            if (_names == null) return new ReferenceName(id, SetMismatch);
            if (!_names[kind].TryGetValue(id, out var name)) return new ReferenceName(id, Unregistered);
            var label = name?.DisplayValue;
            return new ReferenceName(string.IsNullOrWhiteSpace(label) ? id : label, null);
        }

        private static Dictionary<string, LocalizedText> Index(IEnumerable<(string Id, LocalizedText Name)> values)
        {
            var result = new Dictionary<string, LocalizedText>(StringComparer.Ordinal);
            foreach (var value in values) result[value.Id] = value.Name;
            return result;
        }
    }
}
