using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TFTAnalyzer.Domain;
using TFTAnalyzer.Editor.Reference;

namespace TFTAnalyzer.Tests.Reference
{
    /// <summary>TODO 4: board-presence counting, the stricter floor, summary values and display-name binding.</summary>
    public sealed class ReferenceAggregatorTests
    {
        private static readonly ReferenceSelection Selected = new ReferenceSelection(18, 1100, "asia", "MASTER+", "6");

        private static ReferenceUnit U(string id, params string[] items) => new ReferenceUnit(id, 1, items);

        /// <summary>Eight boards; <paramref name="board"/> receives the placement.</summary>
        private static ReferenceMatchRecord Match(Func<int, ReferenceParticipant> board, string day = "2026-11-10", int set = 18,
            int queue = 1100, string region = "asia", string tier = "MASTER+") =>
            new ReferenceMatchRecord(null, set, queue, region, tier, "6", day, Enumerable.Range(1, 8).Select(board));

        /// <summary>
        /// Hand-built fixture. Matches 0..11 (96 boards): units U9(I1,I1), U9(I1), U8(I2); traits T1 tier 1, T0 tier 0.
        /// Match 12: placements 1-3 U9(I1), U8 with T1 tier 2; placement 4 U9(I1) with T0 tier 0; 5-8 empty units, T0 tier 1.
        /// Expected: U9 100 boards (avg 4.42, top4 52, win 13), U8 99, I1 100 (same as U9), I2 96, T1 99, T0 4.
        /// Plus four out-of-scope matches (region, tier bucket, set, queue) whose every board has U9.
        /// </summary>
        private static List<ReferenceMatchRecord> Records()
        {
            var records = new List<ReferenceMatchRecord>();
            for (var m = 0; m < 12; m++)
            {
                var day = m == 0 ? null : m == 1 ? "2026-11-01" : "2026-11-10";
                records.Add(Match(p => new ReferenceParticipant(p, new[] { U("U9", "I1", "I1"), U("U9", "I1"), U("U8", "I2") },
                    new[] { new ReferenceTrait("T1", 1), new ReferenceTrait("T0", 0) }), day));
            }
            records.Add(Match(p => p <= 3
                ? new ReferenceParticipant(p, new[] { U("U9", "I1"), U("U8") }, new[] { new ReferenceTrait("T1", 2) })
                : p == 4 ? new ReferenceParticipant(p, new[] { U("U9", "I1") }, new[] { new ReferenceTrait("T0", 0) })
                : new ReferenceParticipant(p, new ReferenceUnit[0], new[] { new ReferenceTrait("T0", 1) }), "2026-11-20"));
            ReferenceParticipant All(int p) => new ReferenceParticipant(p, new[] { U("U9", "I1") }, new[] { new ReferenceTrait("T1", 1) });
            records.Add(Match(All, region: "americas"));
            records.Add(Match(All, tier: "ALL"));
            records.Add(Match(All, set: 17));
            records.Add(Match(All, queue: 1090));
            return records;
        }

        private static ReferenceRow Row(ReferenceAnalysis analysis, string id) => analysis.Rows.Single(r => r.Id == id);

        [Test]
        public void UnitRowsCountEachBoardOnceAndMatchTheHandComputedTable()
        {
            var analysis = ReferenceAggregator.Evaluate(Records(), Selected, ReferenceKind.Unit, 100);
            Assert.That(analysis.Rows.Select(r => r.Id), Is.EqualTo(new[] { "U9", "U8" }), "Sorted by boards, then ID.");
            var u9 = Row(analysis, "U9");
            Assert.That(u9.Boards, Is.EqualTo(100), "Duplicate units on one board count once.");
            Assert.That(u9.Matches, Is.EqualTo(13));
            Assert.That(u9.BelowFloor, Is.False);
            Assert.That(u9.AverageRank, Is.EqualTo(4.42).Within(1e-12));
            Assert.That(u9.Top4Count, Is.EqualTo(52));
            Assert.That(u9.Top4Rate, Is.EqualTo(0.52).Within(1e-12));
            Assert.That(u9.WinCount, Is.EqualTo(13));
            Assert.That(u9.WinRate, Is.EqualTo(0.13).Within(1e-12));
            Assert.That(u9.Top4Interval.Lower, Is.EqualTo(0.4231657776522397).Within(1e-9));
            Assert.That(u9.Top4Interval.Upper, Is.EqualTo(0.615354482419481).Within(1e-9));
            Assert.That(u9.WinInterval.Lower, Is.EqualTo(0.07757167427240512).Within(1e-9));
            Assert.That(u9.WinInterval.Upper, Is.EqualTo(0.20980351440076428).Within(1e-9));
            Assert.That(u9.Top4Interval.Lower, Is.EqualTo(TFTAnalyzer.Analytics.WilsonInterval.Calculate(52, 100).Lower), "Reuses WilsonInterval.");

            var u8 = Row(analysis, "U8");
            Assert.That(u8.Boards, Is.EqualTo(99));
            Assert.That(u8.Matches, Is.EqualTo(13), "Counts stay visible below the floor.");
            Assert.That(u8.BelowFloor, Is.True);
            Assert.That(new object[] { u8.AverageRank, u8.Top4Count, u8.Top4Rate, u8.Top4Interval, u8.WinCount, u8.WinRate, u8.WinInterval },
                Is.All.Null, "Below the floor the average, rates and intervals are hidden (stricter than the normal policy).");
        }

        [Test]
        public void ItemsCountOncePerBoardAcrossAllUnits()
        {
            var analysis = ReferenceAggregator.Evaluate(Records(), Selected, ReferenceKind.Item, 100);
            Assert.That(analysis.Rows.Select(r => (r.Id, r.Boards, r.Matches)),
                Is.EqualTo(new[] { ("I1", 100, 13), ("I2", 96, 12) }));
            Assert.That(Row(analysis, "I1").AverageRank, Is.EqualTo(4.42).Within(1e-12));
            Assert.That(Row(analysis, "I2").AverageRank, Is.Null);
        }

        [Test]
        public void OnlyActiveTraitsCountAndTierZeroIsIgnored()
        {
            var analysis = ReferenceAggregator.Evaluate(Records(), Selected, ReferenceKind.Trait, 100);
            Assert.That(analysis.Rows.Select(r => (r.Id, r.Boards, r.Matches)),
                Is.EqualTo(new[] { ("T1", 99, 13), ("T0", 4, 1) }));
            Assert.That(analysis.Rows.All(r => r.BelowFloor && r.AverageRank == null), Is.True);
            Assert.That(analysis.Summary.BelowFloorRows, Is.EqualTo(2));
            Assert.That(analysis.Summary.TotalRows, Is.EqualTo(2));
        }

        [Test]
        public void SummaryReportsRecordsDatesUndatedVersionFloorAndBaseline()
        {
            var summary = ReferenceAggregator.Evaluate(Records(), Selected, ReferenceKind.Unit, 100).Summary;
            Assert.That(summary.Records, Is.EqualTo(13), "Out-of-scope region, tier bucket, set and queue are excluded.");
            Assert.That(summary.EarliestDayUtc, Is.EqualTo("2026-11-01"));
            Assert.That(summary.LatestDayUtc, Is.EqualTo("2026-11-20"));
            Assert.That(summary.UndatedRecords, Is.EqualTo(1));
            Assert.That(summary.DataVersion, Is.EqualTo("6"));
            Assert.That(summary.BelowFloorRows, Is.EqualTo(1));
            Assert.That(summary.TotalRows, Is.EqualTo(2));
            Assert.That(summary.BaselineAverageRank, Is.EqualTo(4.5));
            Assert.That(summary.EffectiveMinimum, Is.EqualTo(100));
        }

        [Test]
        public void ScopesNeverMixRegionsTierBucketsOrDataVersions()
        {
            var americas = ReferenceAggregator.Evaluate(Records(), new ReferenceSelection(18, 1100, "americas", "MASTER+", "6"), ReferenceKind.Unit, 100);
            Assert.That(americas.Summary.Records, Is.EqualTo(1));
            Assert.That(americas.Rows.Select(r => (r.Id, r.Boards)), Is.EqualTo(new[] { ("U9", 8) }));
            var all = ReferenceAggregator.Evaluate(Records(), new ReferenceSelection(18, 1100, "asia", "ALL", "6"), ReferenceKind.Unit, 100);
            Assert.That(all.Summary.Records, Is.EqualTo(1));
            var otherVersion = ReferenceAggregator.Evaluate(Records(), new ReferenceSelection(18, 1100, "asia", "MASTER+", "7"), ReferenceKind.Unit, 100);
            Assert.That(otherVersion.Summary.Records, Is.Zero);
            Assert.That(otherVersion.Rows, Is.Empty);
            Assert.That(otherVersion.Summary.EarliestDayUtc, Is.Null);
            Assert.That(otherVersion.Summary.LatestDayUtc, Is.Null);
            Assert.That(otherVersion.Summary.DataVersion, Is.EqualTo("7"));
        }

        [TestCase(0, 100)]
        [TestCase(99, 100)]
        [TestCase(100, 100)]
        [TestCase(101, 101)]
        public void EffectiveFloorIsTheLargerOfOneHundredAndTheInput(int input, int effective)
        {
            Assert.That(ReferenceAggregator.EffectiveMinimum(input), Is.EqualTo(effective));
            var u9 = Row(ReferenceAggregator.Evaluate(Records(), Selected, ReferenceKind.Unit, input), "U9");
            Assert.That(u9.BelowFloor, Is.EqualTo(effective > 100));
            Assert.That(u9.AverageRank.HasValue, Is.EqualTo(effective <= 100));
            Assert.That(u9.Boards, Is.EqualTo(100));
        }

        private static StaticCatalog Catalog(int set)
        {
            var identity = new CatalogIdentity(new PatchKey("TFTSet" + set, set, "18.2", "16.18.1"), CatalogSourceProfile.OfficialOnly);
            return new StaticCatalog(new PatchManifest(2, identity, "Test", DateTime.UnixEpoch, "", null, DateTime.UnixEpoch, null, 0, 0, "", ""),
                new[] { new UnitRecord("U9", new LocalizedText("아홉", "Nine"), 1, null, "", null),
                        new UnitRecord("U7", new LocalizedText("", "Seven"), 1, null, "", null) },
                new[] { new TraitRecord("T1", new LocalizedText("특성", "Trait"), null, null, "", null) },
                new[] { new ItemRecord("I1", new LocalizedText("아이템", "Item"), null, null, null, "", null) },
                new AugmentRecord[0]);
        }

        [Test]
        public void NamesBindOnlyToACatalogOfTheSelectedSet()
        {
            var bound = new ReferenceNameBinder(Catalog(18), 18);
            Assert.That(bound.Caption, Is.EqualTo("(이름: 카탈로그 16.18 기준, 실제 패치 미확인)"));
            Assert.That(bound.Bind(ReferenceKind.Unit, "U9").Label, Is.EqualTo("아홉"));
            Assert.That(bound.Bind(ReferenceKind.Unit, "U9").Note, Is.Null);
            Assert.That(bound.Bind(ReferenceKind.Unit, "U7").Label, Is.EqualTo("Seven"), "English fallback.");
            Assert.That(bound.Bind(ReferenceKind.Trait, "T1").Label, Is.EqualTo("특성"));
            Assert.That(bound.Bind(ReferenceKind.Item, "I1").Label, Is.EqualTo("아이템"));
            var unknown = bound.Bind(ReferenceKind.Unit, "U8");
            Assert.That((unknown.Label, unknown.Note), Is.EqualTo(("U8", "카탈로그 미등록")));
            Assert.That(bound.Bind(ReferenceKind.Item, "U9").Note, Is.EqualTo("카탈로그 미등록"), "IDs are looked up per kind.");

            var mismatch = new ReferenceNameBinder(Catalog(18), 17);
            Assert.That(mismatch.Caption, Is.Null);
            foreach (var kind in new[] { ReferenceKind.Unit, ReferenceKind.Trait, ReferenceKind.Item })
            {
                var id = kind == ReferenceKind.Unit ? "U9" : kind == ReferenceKind.Trait ? "T1" : "I1";
                var name = mismatch.Bind(kind, id);
                Assert.That((name.Label, name.Note), Is.EqualTo((id, "카탈로그 세트 불일치")));
            }

            var none = new ReferenceNameBinder(null, 18);
            Assert.That(none.Caption, Is.Null);
            Assert.That((none.Bind(ReferenceKind.Unit, "U9").Label, none.Bind(ReferenceKind.Unit, "U9").Note), Is.EqualTo(("U9", "카탈로그 없음")));
        }
    }
}
