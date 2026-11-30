using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TFTAnalyzer.Domain;
using TFTAnalyzer.Editor.UI;

namespace TFTAnalyzer.Editor.Reference
{
    /// <summary>Read/delete access to reference records; implementations never take the shared store gate themselves.</summary>
    public interface IReferenceSource
    {
        ReferenceReadResult Read(CancellationToken token);
        ReferenceDeleteResult DeleteAll(CancellationToken token);
    }

    /// <summary>The production source over the separate reference store.</summary>
    internal sealed class ReferenceStoreSource : IReferenceSource
    {
        private readonly ReferenceMatchStore _store;
        internal ReferenceStoreSource(ReferenceMatchStore store) { _store = store ?? throw new ArgumentNullException(nameof(store)); }
        public ReferenceReadResult Read(CancellationToken token) => _store.ReadAll(token);
        public ReferenceDeleteResult DeleteAll(CancellationToken token) => _store.DeleteAll(token);
    }

    internal enum ReferenceViewState { Collapsed, Loading, Empty, Ready, Corrupt, Unavailable, Failed }

    /// <summary>One displayed row: bound label, fixed note, counts and (only at or above the floor) metrics.</summary>
    internal sealed class ReferenceRowView
    {
        internal string Id { get; }
        internal string Label { get; }
        internal string Note { get; }
        internal ReferenceRow Row { get; }
        internal string CountText { get; }
        internal string MetricsText { get; }

        internal ReferenceRowView(ReferenceRow row, ReferenceName name, int minimum)
        {
            Id = row.Id; Row = row; Label = name.Label; Note = name.Note;
            CountText = $"포함 보드 {row.Boards} · 포함 경기 {row.Matches}";
            MetricsText = row.BelowFloor
                ? $"표본 부족(하한 {minimum}): 평균 순위·비율·구간 숨김"
                : "평균 순위 " + row.AverageRank.Value.ToString("0.00", CultureInfo.InvariantCulture) +
                  " · Top4 " + Rate(row.Top4Count.Value, row.Boards, row.Top4Rate.Value, row.Top4Interval) +
                  " · 1위 " + Rate(row.WinCount.Value, row.Boards, row.WinRate.Value, row.WinInterval);
        }

        private static string Rate(int count, int boards, double rate, TFTAnalyzer.Analytics.ConfidenceInterval interval) =>
            $"{count}/{boards} ({Percent(rate)}, 95% {Percent(interval.Lower)}–{Percent(interval.Upper)})";
        private static string Percent(double value) => (value * 100).ToString("0.0", CultureInfo.InvariantCulture) + "%";
    }

    /// <summary>
    /// Reference-only screen model, separate from the normal analysis model. It reads only while expanded, takes the
    /// shared gate exactly once per read (waiting) or deletion (never waiting), and asks for confirmation before the gate.
    /// </summary>
    internal sealed class ReferenceAnalysisViewModel : IDisposable
    {
        internal const string CollectingText = "수집 중에는 참고 기록을 읽거나 지울 수 없음";
        internal const string GateBusyText = "다른 작업(수집·분석) 중이라 삭제하지 않았습니다. 끝난 뒤 다시 시도해 주세요.";
        internal const string DeleteConfirmText = "참고 기록(패치 미확인 경기)을 모두 삭제합니다. 확정 통계와 불완전 수신 기록에는 영향이 없으며 되돌릴 수 없습니다.";

        internal static readonly IReadOnlyList<string> Warnings = Array.AsReadOnly(new[]
        {
            "패치 미확인: 실제 게임 패치를 확인하지 못한 경기입니다.",
            "data_version 의미 미검증: 값 \"6\"의 필드 의미가 정상 경로와 같은지 확인하지 않았습니다.",
            "증강 정보 없음: 증강 지표와 필터를 제공하지 않습니다.",
            "확정 통계와 합치지 않으며 CSV 내보내기가 없습니다.",
            "여러 패치가 섞였을 수 있습니다.",
            "seed 플레이어 보드 편향: 모든 경기에 seed 플레이어의 보드가 포함됩니다.",
            "같은 로비 보드끼리 상관되어 구간이 불확실성을 과소평가할 수 있습니다."
        });

        private static readonly ReferenceKind[] Kinds = { ReferenceKind.Unit, ReferenceKind.Trait, ReferenceKind.Item };
        private readonly IReferenceSource _source;
        private readonly AnalyzerStoreOperations _gate;
        private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();
        private IReadOnlyList<ReferenceMatchRecord> _records = Array.Empty<ReferenceMatchRecord>();
        private StaticCatalog _catalog;
        private bool _loaded, _disposed;

        internal event Action Changed;
        internal bool Expanded { get; private set; }
        internal bool CollectionRunning { get; private set; }
        internal bool IsBusy { get; private set; }
        internal ReferenceViewState State { get; private set; } = ReferenceViewState.Collapsed;
        internal bool KeyAvailable { get; private set; }
        internal string StatusText { get; private set; } = "펼치면 참고 기록을 읽습니다.";
        internal string CollectionNotice => CollectionRunning ? CollectingText : "";
        internal string DeleteStatusText { get; private set; } = "";
        internal IReadOnlyList<ReferenceSelection> Scopes { get; private set; } = Array.Empty<ReferenceSelection>();
        internal IReadOnlyList<string> ScopeLabels => Scopes.Select(Describe).ToList().AsReadOnly();
        internal int SelectedScopeIndex { get; private set; } = -1;
        internal ReferenceKind Kind { get; private set; } = ReferenceKind.Unit;
        internal int MinimumSamples { get; private set; } = ReferenceAggregator.MinimumSampleFloor;
        internal ReferenceAnalysis Analysis { get; private set; }
        internal IReadOnlyList<ReferenceRowView> Rows { get; private set; } = Array.Empty<ReferenceRowView>();
        internal string SummaryText { get; private set; } = "";
        internal string NamesCaption { get; private set; } = "";
        /// <summary>The latest read or delete task; tests and the binding may await it.</summary>
        internal Task Pending { get; private set; }
        internal bool CanRefresh => !_disposed && Expanded && !IsBusy && !CollectionRunning;
        internal bool CanDeleteAll => CanRefresh;
        /// <summary>Whether the lifetime token source has been disposed (only after no work can still read it).</summary>
        internal bool LifetimeDisposed { get; private set; }

        internal ReferenceAnalysisViewModel(IReferenceSource source, AnalyzerStoreOperations gate = null)
        {
            _source = source ?? throw new ArgumentNullException(nameof(source));
            _gate = gate ?? AnalyzerStoreOperations.Shared;
        }

        /// <summary>The first expansion starts one asynchronous read; a collapsed section never opens the store.</summary>
        internal void SetExpanded(bool expanded)
        {
            if (_disposed || Expanded == expanded) return;
            Expanded = expanded;
            if (expanded && !_loaded && !IsBusy && !CollectionRunning) Pending = RefreshAsync();
            else Notify();
        }

        /// <summary>The window forwards its own collection state; an expanded section re-reads once collection ends.</summary>
        internal void SetCollectionRunning(bool running)
        {
            if (_disposed || CollectionRunning == running) return;
            CollectionRunning = running;
            // A finished run may have added records: read now if expanded, otherwise on the next expansion.
            if (!running && !Expanded) _loaded = false;
            if (!running && Expanded && !IsBusy) Pending = RefreshAsync();
            else Notify();
        }

        internal void SetCatalog(StaticCatalog catalog)
        {
            if (_disposed || ReferenceEquals(_catalog, catalog)) return;
            _catalog = catalog;
            Recompute();
            Notify();
        }

        internal void SetMinimumSamples(int minimum)
        {
            if (_disposed || MinimumSamples == minimum) return;
            MinimumSamples = minimum;
            Recompute();
            Notify();
        }

        internal void SelectScope(int index)
        {
            if (_disposed || index < 0 || index >= Scopes.Count || index == SelectedScopeIndex) return;
            SelectedScopeIndex = index;
            Recompute();
            Notify();
        }

        internal void SelectKind(ReferenceKind kind)
        {
            if (_disposed || !Kinds.Contains(kind) || kind == Kind) return;
            Kind = kind;
            Recompute();
            Notify();
        }

        /// <summary>Reads on a worker thread inside one gate acquisition; while waiting for the gate it shows "읽는 중".</summary>
        internal async Task RefreshAsync()
        {
            if (_disposed || !Expanded || IsBusy || CollectionRunning) return;
            IsBusy = true;
            State = ReferenceViewState.Loading;
            StatusText = "참고 기록을 읽는 중입니다. 다른 작업(수집·분석)이 끝날 때까지 기다릴 수 있습니다.";
            Notify();
            var token = _lifetime.Token;
            ReferenceReadResult result;
            try { result = await _gate.RunAsync(() => Task.Run(() => _source.Read(token), token), token); }
            catch (OperationCanceledException) when (_disposed) { return; }
            catch { result = new ReferenceReadResult(ReferenceReadStatus.Failed, false, null); }
            finally { IsBusy = false; DisposeLifetimeIfIdle(); }
            if (_disposed) return;
            Apply(result ?? new ReferenceReadResult(ReferenceReadStatus.Failed, false, null));
            Notify();
        }

        /// <summary>Order: confirm (gate free) → TryRunAsync (never waits) → store lock → delete → re-read.</summary>
        internal async Task DeleteAllAsync(Func<string, bool> confirm)
        {
            if (!CanDeleteAll || confirm == null) return;
            bool approved;
            try { approved = confirm(DeleteConfirmText); } catch { approved = false; }
            if (_disposed) return;
            if (!approved) { DeleteStatusText = "참고 기록을 삭제하지 않았습니다."; Notify(); return; }
            if (!CanDeleteAll) { DeleteStatusText = CollectionRunning ? CollectingText : GateBusyText; Notify(); return; }
            IsBusy = true;
            Notify();
            var token = _lifetime.Token;
            var ran = false;
            try
            {
                var attempt = await _gate.TryRunAsync(() => Task.Run(() => _source.DeleteAll(token), token), token);
                ran = attempt.Ran;
                DeleteStatusText = !attempt.Ran ? GateBusyText :
                    attempt.Result == ReferenceDeleteResult.Deleted ? "참고 기록을 모두 삭제했습니다." :
                    attempt.Result == ReferenceDeleteResult.Unavailable ? "다른 Editor가 참고 기록을 사용 중이라 삭제하지 않았습니다. 그 작업이 끝난 뒤 다시 시도해 주세요." :
                    attempt.Result == ReferenceDeleteResult.DeletedWithCleanupFailure ? "기록은 지웠지만 일부 정리에 실패했습니다(키·임시 파일). 다시 모두 삭제하면 정리됩니다." :
                    "참고 기록을 삭제하지 못했습니다. 기록을 지우지 못하면 키는 남겨 둡니다. 다시 시도해 주세요.";
            }
            catch (OperationCanceledException) when (_disposed) { return; }
            catch { DeleteStatusText = "참고 기록을 삭제하지 못했습니다. 다시 시도해 주세요."; }
            finally { IsBusy = false; DisposeLifetimeIfIdle(); }
            if (_disposed) return;
            if (ran)
            {
                // The loaded result is stale once a deletion ran: read now if expanded, otherwise on the next expansion.
                _loaded = false;
                if (Expanded) { Pending = RefreshAsync(); await Pending; }
                else Notify();
            }
            else Notify();
        }

        private void Apply(ReferenceReadResult result)
        {
            // Only stable results are kept across collapse/expand; Unavailable and Failed are read again next time.
            _loaded = result.Status == ReferenceReadStatus.Ready || result.Status == ReferenceReadStatus.Empty ||
                      result.Status == ReferenceReadStatus.Corrupt;
            KeyAvailable = result.KeyAvailable;
            _records = result.Status == ReferenceReadStatus.Ready ? result.Records : Array.Empty<ReferenceMatchRecord>();
            switch (result.Status)
            {
                case ReferenceReadStatus.Ready:
                    State = ReferenceViewState.Ready;
                    StatusText = result.KeyAvailable
                        ? $"참고 기록 {_records.Count}경기를 읽었습니다. 확정 통계와 합치지 않습니다."
                        : "중복 판정 키가 없어 새 참고 기록을 저장할 수 없습니다. 기존 기록은 읽을 수 있습니다. '참고 기록 모두 삭제'로 초기화하면 다시 저장할 수 있습니다.";
                    break;
                case ReferenceReadStatus.Empty:
                    State = ReferenceViewState.Empty;
                    StatusText = "참고 기록이 없습니다. 수집 탭에서 참고 기록 저장을 켜고 수집하면 확정 통계와 분리해 보관합니다.";
                    break;
                case ReferenceReadStatus.Corrupt:
                    State = ReferenceViewState.Corrupt;
                    StatusText = "참고 기록 파일이 손상되어 읽을 수 없습니다(부분 결과 없음). '참고 기록 모두 삭제'로 초기화할 수 있습니다.";
                    break;
                case ReferenceReadStatus.Unavailable:
                    State = ReferenceViewState.Unavailable;
                    StatusText = "다른 Editor가 참고 기록을 사용 중입니다. 그 작업이 끝난 뒤 다시 읽어 주세요.";
                    break;
                default:
                    State = ReferenceViewState.Failed;
                    StatusText = "참고 기록을 읽지 못했습니다. 저장 위치를 확인한 뒤 다시 시도해 주세요.";
                    break;
            }
            var previous = SelectedScopeIndex >= 0 && SelectedScopeIndex < Scopes.Count ? Scopes[SelectedScopeIndex] : null;
            Scopes = _records.Select(r => new ReferenceSelection(r.Set, r.Queue, r.Region, r.TierBucket, r.DataVersion))
                .GroupBy(Describe, StringComparer.Ordinal).Select(g => g.First())
                .OrderBy(s => s.Set).ThenBy(s => s.Queue).ThenBy(s => s.Region, StringComparer.Ordinal)
                .ThenBy(s => s.TierBucket, StringComparer.Ordinal).ThenBy(s => s.DataVersion, StringComparer.Ordinal).ToList().AsReadOnly();
            var kept = previous == null ? -1 : Scopes.ToList().FindIndex(s => Describe(s) == Describe(previous));
            SelectedScopeIndex = kept >= 0 ? kept : Scopes.Count > 0 ? 0 : -1;
            Recompute();
        }

        private void Recompute()
        {
            var scope = SelectedScopeIndex >= 0 && SelectedScopeIndex < Scopes.Count ? Scopes[SelectedScopeIndex] : null;
            if (scope == null)
            {
                Analysis = null; Rows = Array.Empty<ReferenceRowView>(); SummaryText = ""; NamesCaption = "";
                return;
            }
            Analysis = ReferenceAggregator.Evaluate(_records, scope, Kind, MinimumSamples);
            var binder = new ReferenceNameBinder(_catalog, scope.Set);
            var minimum = Analysis.Summary.EffectiveMinimum;
            Rows = Analysis.Rows.Select(row => new ReferenceRowView(row, binder.Bind(Kind, row.Id), minimum)).ToList().AsReadOnly();
            NamesCaption = binder.Caption ?? "(이름: 선택한 세트와 같은 활성 카탈로그가 없어 ID를 표시합니다. 실제 패치 미확인)";
            var s = Analysis.Summary;
            var range = s.EarliestDayUtc == null ? "날짜 없음" : s.EarliestDayUtc + " ~ " + s.LatestDayUtc + " (UTC 날짜)";
            SummaryText = $"기록 {s.Records}경기 · 기간 {range} · 날짜 미제공 {s.UndatedRecords}건 · data_version {s.DataVersion}\n" +
                $"하한 미달 {s.BelowFloorRows}/{s.TotalRows}항목 · 유효 하한 {s.EffectiveMinimum} · 기준선 평균 순위 " +
                s.BaselineAverageRank.ToString("0.0", CultureInfo.InvariantCulture);
        }

        private static string Describe(ReferenceSelection s) =>
            $"세트 {s.Set} · 큐 {s.Queue} · {s.Region} · {s.TierBucket} · data_version {s.DataVersion}";

        private void Notify() { if (!_disposed) Changed?.Invoke(); }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Changed = null;
            try { _lifetime.Cancel(); } catch { }
            DisposeLifetimeIfIdle();
        }

        /// <summary>After Dispose, releases the token source once no read or delete can still observe its token.</summary>
        private void DisposeLifetimeIfIdle()
        {
            if (!_disposed || IsBusy || LifetimeDisposed) return;
            LifetimeDisposed = true;
            _lifetime.Dispose();
        }
    }
}
