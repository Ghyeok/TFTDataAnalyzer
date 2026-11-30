using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using TFTAnalyzer.Domain;
using TFTAnalyzer.Editor.Reference;
using TFTAnalyzer.Editor.UI;

namespace TFTAnalyzer.Tests.Reference
{
    /// <summary>TODO 5: reference view model (lazy read, gate order, warnings, error states, collection signal).</summary>
    public sealed class ReferenceAnalysisViewModelTests
    {
        private AnalyzerStoreOperations _gate;
        private FakeReferenceSource _source;
        private ReferenceAnalysisViewModel _vm;

        [SetUp]
        public void SetUp()
        {
            _gate = new AnalyzerStoreOperations();
            _source = new FakeReferenceSource { Gate = _gate };
            _vm = new ReferenceAnalysisViewModel(_source, _gate);
        }

        [TearDown]
        public void TearDown() => _vm?.Dispose();

        private async Task ExpandAsync()
        {
            _vm.SetExpanded(true);
            await _vm.Pending;
        }

        [Test]
        public void StartsCollapsedAndNeverReadsWhileCollapsed()
        {
            Assert.That(_vm.Expanded, Is.False);
            Assert.That(_vm.State, Is.EqualTo(ReferenceViewState.Collapsed));
            _vm.SetCatalog(null);
            _vm.SetMinimumSamples(150);
            _vm.SelectKind(ReferenceKind.Trait);
            _vm.SetCollectionRunning(true);
            _vm.SetCollectionRunning(false);
            _vm.SetExpanded(false);
            Assert.That(_source.Reads, Is.Zero, "A collapsed section never opens the store.");
            Assert.That(_gate.Entered, Is.Zero);
            Assert.That(_vm.CanRefresh, Is.False);
            Assert.That(_vm.CanDeleteAll, Is.False);
        }

        [Test]
        public void SevenFixedWarningsAreAlwaysAvailable()
        {
            Assert.That(ReferenceAnalysisViewModel.Warnings, Has.Count.EqualTo(7));
            var expected = new[] { "패치 미확인", "data_version", "증강 정보 없음", "CSV", "여러 패치", "seed", "같은 로비" };
            for (var i = 0; i < expected.Length; i++)
                Assert.That(ReferenceAnalysisViewModel.Warnings[i], Does.Contain(expected[i]), "warning " + (i + 1));
        }

        [Test]
        public async Task ExpandingReadsOnceInsideTheGateAndBuildsRows()
        {
            await ExpandAsync();
            Assert.That(_source.Reads, Is.EqualTo(1));
            Assert.That(_gate.Entered, Is.EqualTo(1), "The view model takes the gate exactly once per read.");
            Assert.That(_source.GateHeldDuringRead, Is.True, "The store runs inside the caller's gate and does not take it itself.");
            Assert.That(_gate.IsHeld, Is.False);
            Assert.That(_vm.State, Is.EqualTo(ReferenceViewState.Ready));
            Assert.That(_vm.Scopes, Has.Count.EqualTo(1));
            Assert.That(_vm.Rows.Select(r => r.Id), Is.EqualTo(new[] { "U9" }));
            var row = _vm.Rows[0];
            Assert.That(row.Row.Boards, Is.EqualTo(104));
            Assert.That(row.MetricsText, Does.Contain("평균 순위 4.50"));
            _vm.SetExpanded(false);
            _vm.SetExpanded(true);
            Assert.That(_source.Reads, Is.EqualTo(1), "Re-expanding keeps the loaded result; reading again is explicit.");
            await _vm.RefreshAsync();
            Assert.That(_source.Reads, Is.EqualTo(2));
        }

        [Test]
        public async Task BelowTheFloorOnlyCountsRemain()
        {
            await ExpandAsync();
            _vm.SelectKind(ReferenceKind.Item);
            var item = _vm.Rows.Single();
            Assert.That(item.Id, Is.EqualTo("I1"));
            Assert.That(new object[] { item.Row.AverageRank, item.Row.Top4Rate, item.Row.Top4Interval, item.Row.WinRate, item.Row.WinInterval },
                Is.All.Null);
            Assert.That(item.CountText, Does.Contain("포함 보드 13").And.Contain("포함 경기 13"));
            Assert.That(item.MetricsText, Does.Contain("숨김").And.Not.Contain("평균 순위 "));
            _vm.SelectKind(ReferenceKind.Unit);
            _vm.SetMinimumSamples(200);
            Assert.That(_vm.Rows.Single().Row.AverageRank, Is.Null, "The effective floor follows the analysis minimum.");
            Assert.That(_vm.Rows.Single().CountText, Does.Contain("포함 보드 104"));
            Assert.That(_source.Reads, Is.EqualTo(1), "Selection and floor changes recompute in memory.");
        }

        [Test]
        public async Task SummaryShowsRangeUndatedCountVersionFloorAndBaseline()
        {
            await ExpandAsync();
            Assert.That(_vm.SummaryText, Does.Contain("기록 13경기").And.Contain("날짜 미제공 1건").And.Contain("data_version 6")
                .And.Contain("하한 미달 0/1").And.Contain("기준선 평균 순위 4.5").And.Contain("2026-11-10 ~ 2026-11-19"));
            Assert.That(_vm.ScopeLabels.Single(), Does.Contain("세트 18").And.Contain("1100").And.Contain("asia").And.Contain("MASTER+").And.Contain("6"));
        }

        [Test]
        public async Task ScopesAndNamesFollowSelectionAndCatalogSet()
        {
            _source.Next = () => ReferenceLobbies.Result(ReferenceReadStatus.Ready, true,
                ReferenceLobbies.Build(13).Concat(ReferenceLobbies.Build(2, "americas")).ToArray());
            await ExpandAsync();
            Assert.That(_vm.Scopes, Has.Count.EqualTo(2));
            _vm.SelectScope(_vm.Scopes.ToList().FindIndex(s => s.Region == "asia"));
            var asia = _vm.SummaryText;
            Assert.That(asia, Does.Contain("기록 13경기"));
            _vm.SelectScope(_vm.Scopes.ToList().FindIndex(s => s.Region == "americas"));
            Assert.That(_vm.SummaryText, Does.Contain("기록 2경기"));
            Assert.That(_vm.SummaryText, Is.Not.EqualTo(asia));
            _vm.SetCatalog(Catalog(18));
            Assert.That(_vm.Rows.Single().Label, Is.EqualTo("아홉"));
            Assert.That(_vm.NamesCaption, Does.Contain("실제 패치 미확인"));
            _vm.SetCatalog(Catalog(17));
            Assert.That(_vm.Rows.Single().Label, Is.EqualTo("U9"));
            Assert.That(_vm.Rows.Single().Note, Is.EqualTo("카탈로그 세트 불일치"));
        }

        private static StaticCatalog Catalog(int set)
        {
            var identity = new CatalogIdentity(new PatchKey("TFTSet" + set, set, "18.2", "16.18.1"), CatalogSourceProfile.OfficialOnly);
            return new StaticCatalog(new PatchManifest(2, identity, "Test", DateTime.UnixEpoch, "", null, DateTime.UnixEpoch, null, 0, 0, "", ""),
                new[] { new UnitRecord("U9", new LocalizedText("아홉", "Nine"), 1, null, "", null) },
                new TraitRecord[0], new ItemRecord[0], new AugmentRecord[0]);
        }

        [TestCase("Empty", "참고 기록이 없습니다")]
        [TestCase("Corrupt", "손상")]
        [TestCase("Keyless", "중복 판정 키가 없어")]
        [TestCase("Unavailable", "다른 Editor")]
        [TestCase("Failed", "읽지 못했습니다")]
        public async Task ErrorStatesHaveFixedGuidance(string state, string phrase)
        {
            _source.Next = () => state == "Empty" ? ReferenceLobbies.Result(ReferenceReadStatus.Empty)
                : state == "Corrupt" ? ReferenceLobbies.Result(ReferenceReadStatus.Corrupt, false)
                : state == "Keyless" ? ReferenceLobbies.Result(ReferenceReadStatus.Ready, false, ReferenceLobbies.Build(13))
                : state == "Unavailable" ? ReferenceLobbies.Result(ReferenceReadStatus.Unavailable, false)
                : ReferenceLobbies.Result(ReferenceReadStatus.Failed, false);
            await ExpandAsync();
            Assert.That(_vm.StatusText, Does.Contain(phrase));
            if (state == "Corrupt" || state == "Keyless") Assert.That(_vm.StatusText, Does.Contain("모두 삭제"));
            Assert.That(_vm.Rows.Count > 0, Is.EqualTo(state == "Keyless"), "Keyless records stay readable; other states show no partial rows.");
            Assert.That(_vm.CanDeleteAll, Is.True, "Every state can be reset.");
        }

        [Test]
        public async Task CollectionInThisWindowDisablesReadAndDelete()
        {
            _vm.SetCollectionRunning(true);
            _vm.SetExpanded(true);
            if (_vm.Pending != null) await _vm.Pending;
            Assert.That(_source.Reads, Is.Zero);
            Assert.That(_vm.CanRefresh, Is.False);
            Assert.That(_vm.CanDeleteAll, Is.False);
            Assert.That(_vm.CollectionNotice, Is.EqualTo("수집 중에는 참고 기록을 읽거나 지울 수 없음"));
            var confirmations = 0;
            await _vm.DeleteAllAsync(text => { confirmations++; return true; });
            Assert.That(confirmations, Is.Zero);
            Assert.That(_source.Deletes, Is.Zero);
            _vm.SetCollectionRunning(false);
            Assert.That(_vm.CollectionNotice, Is.Empty);
            await _vm.Pending;
            Assert.That(_source.Reads, Is.EqualTo(1), "An expanded section reads once collection ends.");
        }

        [Test]
        public async Task CollectionEndingWhileCollapsedMakesTheNextExpansionReadAgain()
        {
            await ExpandAsync();
            _vm.SetExpanded(false);
            _vm.SetCollectionRunning(true);
            _vm.SetCollectionRunning(false);
            Assert.That(_source.Reads, Is.EqualTo(1), "A collapsed section still never reads.");
            _vm.SetExpanded(true);
            await _vm.Pending;
            Assert.That(_source.Reads, Is.EqualTo(2), "Records a collection may have added are read on the next expansion.");
            _vm.SetExpanded(false);
            _vm.SetExpanded(true);
            Assert.That(_source.Reads, Is.EqualTo(2), "Without a collection in between, the loaded result is kept.");
        }

        [TestCase("Unavailable")]
        [TestCase("Failed")]
        public async Task TransientReadResultsAreReadAgainOnTheNextExpansion(string transient)
        {
            var status = (ReferenceReadStatus)Enum.Parse(typeof(ReferenceReadStatus), transient);
            _source.Next = () => ReferenceLobbies.Result(status, false);
            await ExpandAsync();
            Assert.That(_vm.State.ToString(), Is.EqualTo(transient));
            _source.Next = () => ReferenceLobbies.Result(ReferenceReadStatus.Ready, true, ReferenceLobbies.Build(13));
            _vm.SetExpanded(false);
            _vm.SetExpanded(true);
            await _vm.Pending;
            Assert.That(_source.Reads, Is.EqualTo(2), "A transient result is not kept.");
            Assert.That(_vm.State, Is.EqualTo(ReferenceViewState.Ready));
            _vm.SetExpanded(false);
            _vm.SetExpanded(true);
            Assert.That(_source.Reads, Is.EqualTo(2), "A stable result is kept until something changes.");
        }

        [TestCase("Empty")]
        [TestCase("Corrupt")]
        [TestCase("Keyless")]
        public async Task StableReadResultsAreKeptAcrossExpansion(string stable)
        {
            _source.Next = () => stable == "Empty" ? ReferenceLobbies.Result(ReferenceReadStatus.Empty)
                : stable == "Corrupt" ? ReferenceLobbies.Result(ReferenceReadStatus.Corrupt, false)
                : ReferenceLobbies.Result(ReferenceReadStatus.Ready, false, ReferenceLobbies.Build(13));
            await ExpandAsync();
            _vm.SetExpanded(false);
            _vm.SetExpanded(true);
            Assert.That(_source.Reads, Is.EqualTo(1));
        }

        [Test]
        public void DisposingWhileIdleDisposesTheLifetimeImmediately()
        {
            Assert.DoesNotThrow(() => _vm.Dispose());
            Assert.That(_vm.LifetimeDisposed, Is.True);
            Assert.DoesNotThrow(() => _vm.Dispose());
        }

        [Test]
        public async Task DisposingDuringAReadDisposesTheLifetimeAfterTheReadEnds()
        {
            using (var release = new ManualResetEventSlim(false))
            {
                _source.ReadGate = release;
                _vm.SetExpanded(true);
                var deadline = DateTime.UtcNow.AddSeconds(5);
                while (Volatile.Read(ref _source.Reads) == 0)
                {
                    Assert.That(DateTime.UtcNow, Is.LessThan(deadline), "The read did not start.");
                    await Task.Delay(10);
                }
                Assert.DoesNotThrow(() => _vm.Dispose());
                Assert.That(_vm.LifetimeDisposed, Is.False, "The running read may still observe the token.");
                release.Set();
                await _vm.Pending; // completes without throwing (a throw would fail the test)
            }
            Assert.That(_vm.LifetimeDisposed, Is.True, "Disposed once the in-flight work ended.");
        }

        [Test]
        public async Task ReadWaitsForAnotherOperationAndShowsReading()
        {
            var release = new TaskCompletionSource<int>();
            var other = _gate.RunAsync(() => release.Task, CancellationToken.None);
            try
            {
                _vm.SetExpanded(true);
                Assert.That(_vm.State, Is.EqualTo(ReferenceViewState.Loading));
                Assert.That(_vm.StatusText, Does.Contain("읽는 중"));
                Assert.That(_source.Reads, Is.Zero);
            }
            finally { release.TrySetResult(1); await other; }
            await _vm.Pending;
            Assert.That(_source.Reads, Is.EqualTo(1));
            Assert.That(_vm.State, Is.EqualTo(ReferenceViewState.Ready));
        }

        [Test]
        public async Task RefusedConfirmationDeletesNothing()
        {
            await ExpandAsync();
            await _vm.DeleteAllAsync(text => false);
            Assert.That(_source.Deletes, Is.Zero);
            Assert.That(_gate.Entered, Is.EqualTo(1), "Only the earlier read took the gate.");
            Assert.That(_vm.DeleteStatusText, Does.Contain("삭제하지 않았습니다"));
        }

        [Test]
        public async Task ConfirmationRunsWithTheGateFreeThenDeleteTakesItOnce()
        {
            await ExpandAsync();
            var enteredBefore = _gate.Entered;
            bool? heldAtConfirm = null;
            string text = null;
            await _vm.DeleteAllAsync(summary => { heldAtConfirm = _gate.IsHeld; text = summary; return true; });
            Assert.That(heldAtConfirm, Is.False, "The confirmation dialog never holds the gate.");
            Assert.That(text, Does.Contain("모두 삭제").And.Contain("확정 통계"));
            Assert.That(_source.Deletes, Is.EqualTo(1));
            Assert.That(_source.GateHeldDuringDelete, Is.True);
            Assert.That(_gate.Entered - enteredBefore, Is.EqualTo(2), "One acquisition for the delete, one for the following read.");
            Assert.That(_source.Reads, Is.EqualTo(2));
            Assert.That(_vm.DeleteStatusText, Does.Contain("모두 삭제했습니다"));
        }

        [Test]
        public async Task CollapsingDuringADeletionMakesTheNextExpansionReadAgain()
        {
            await ExpandAsync();
            using (var release = new ManualResetEventSlim(false))
            {
                _source.DeleteGate = release;
                var deleting = _vm.DeleteAllAsync(text => true);
                var deadline = DateTime.UtcNow.AddSeconds(5);
                while (Volatile.Read(ref _source.Deletes) == 0)
                {
                    Assert.That(DateTime.UtcNow, Is.LessThan(deadline), "The deletion did not start.");
                    await Task.Delay(10);
                }
                _vm.SetExpanded(false);
                release.Set();
                await deleting;
            }
            Assert.That(_source.Reads, Is.EqualTo(1), "A collapsed section does not read after the deletion.");
            _vm.SetExpanded(true);
            Assert.That(_vm.Pending, Is.Not.Null);
            await _vm.Pending;
            Assert.That(_source.Reads, Is.EqualTo(2), "The deleted records are not shown from the stale result.");
        }

        [Test]
        public async Task DeleteNeverWaitsForABusyGate()
        {
            await ExpandAsync();
            var release = new TaskCompletionSource<int>();
            var other = _gate.RunAsync(() => release.Task, CancellationToken.None);
            try
            {
                await _vm.DeleteAllAsync(text => true);
                Assert.That(_source.Deletes, Is.Zero, "A confirmed deletion is never queued behind another operation.");
                Assert.That(_vm.DeleteStatusText, Is.EqualTo("다른 작업(수집·분석) 중이라 삭제하지 않았습니다. 끝난 뒤 다시 시도해 주세요."));
            }
            finally { release.TrySetResult(1); await other; }
            Assert.That(_source.Deletes, Is.Zero, "Nothing runs later when the gate is released.");
        }

        [Test]
        public async Task EmptyStoreWithAnInvalidKeyCanStillBeDeleted()
        {
            _source.Next = () => ReferenceLobbies.Result(ReferenceReadStatus.Empty, false);
            await ExpandAsync();
            Assert.That(_vm.CanDeleteAll, Is.True);
            await _vm.DeleteAllAsync(text => true);
            Assert.That(_source.Deletes, Is.EqualTo(1));
        }

        [TestCase("Unavailable", "다른 Editor")]
        [TestCase("Failed", "삭제하지 못했습니다")]
        [TestCase("DeletedWithCleanupFailure", "기록은 지웠지만 일부 정리에 실패했습니다")]
        public async Task DeleteFailuresAreReported(string result, string phrase)
        {
            _source.DeleteResult = (ReferenceDeleteResult)Enum.Parse(typeof(ReferenceDeleteResult), result);
            await ExpandAsync();
            await _vm.DeleteAllAsync(text => true);
            Assert.That(_vm.DeleteStatusText, Does.Contain(phrase));
            Assert.That(_source.Reads, Is.EqualTo(2),
                "The section re-reads after any completed attempt so the screen matches the store.");
        }
    }
}
