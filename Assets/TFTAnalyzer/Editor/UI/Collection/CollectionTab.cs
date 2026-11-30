using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TFTAnalyzer.Domain;
using TFTAnalyzer.Editor.Reference;
using UnityEditor;
using UnityEngine.UIElements;

namespace TFTAnalyzer.Editor.UI.Collection
{
    public sealed class CollectionTab : IDisposable
    {
        private readonly VisualElement _tab;
        private readonly CollectionViewModel _vm;
        private readonly Func<string, bool> _confirm;
        private readonly DropdownField _platform, _tier;
        private readonly IntegerField _queue, _maximum;
        private readonly Button _start, _cancel, _configuration;
        private readonly Toggle _saveReference;
        private bool _disposed, _queued;

        public CollectionTab(VisualElement tab, CollectionViewModel vm, Func<string, bool> confirm)
        {
            _tab = tab ?? throw new ArgumentNullException(nameof(tab));
            _vm = vm ?? throw new ArgumentNullException(nameof(vm));
            _confirm = confirm ?? throw new ArgumentNullException(nameof(confirm));
            _platform = tab.Q<DropdownField>("collection-platform");
            _tier = tab.Q<DropdownField>("collection-tier");
            _queue = tab.Q<IntegerField>("collection-queue");
            _maximum = tab.Q<IntegerField>("collection-maximum");
            _start = tab.Q<Button>("collection-start");
            _cancel = tab.Q<Button>("collection-cancel");
            _configuration = tab.Q<Button>("collection-configuration-check");
            _saveReference = tab.Q<Toggle>("collection-save-reference");
            _platform.choices = new List<string> { "KR", "JP1", "NA1", "BR1", "LA1", "LA2", "OC1", "EUN1", "EUW1", "TR1", "RU", "PH2", "SG2", "TH2", "TW2", "VN2" };
            _tier.choices = new List<string> { "ALL", "UNKNOWN", "UNRANKED", "IRON", "BRONZE", "SILVER", "GOLD", "PLATINUM", "EMERALD", "DIAMOND", "MASTER", "GRANDMASTER", "CHALLENGER", "MASTER+", "DIAMOND+" };
            _platform.SetValueWithoutNotify(vm.GetDraftPlatform(_platform.choices));
            _tier.SetValueWithoutNotify(vm.GetDraftTier(_tier.choices));
            _queue.SetValueWithoutNotify(vm.DraftQueueId);
            _maximum.SetValueWithoutNotify(vm.DraftMaximumMatches);
            _platform.RegisterValueChangedCallback(OnTextChanged);
            _tier.RegisterValueChangedCallback(OnTextChanged);
            _queue.RegisterValueChangedCallback(OnNumberChanged);
            _maximum.RegisterValueChangedCallback(OnNumberChanged);
            _saveReference.SetValueWithoutNotify(vm.SaveReference);
            _saveReference.RegisterValueChangedCallback(OnSaveReferenceChanged);
            _start.clicked += Start;
            _cancel.clicked += Cancel;
            _configuration.clicked += Configuration;
            // Reconcile sanitized choices with the visible draft before rendering Start availability.
            CaptureInput();
            _vm.Changed += QueueRender;
            Render();
        }

        private void OnTextChanged(ChangeEvent<string> evt) => CaptureInput();
        private void OnNumberChanged(ChangeEvent<int> evt) => CaptureInput();
        private void OnSaveReferenceChanged(ChangeEvent<bool> evt)
        {
            if (!_disposed && evt.target == _saveReference) _vm.SetSaveReference(evt.newValue);
        }
        private void CaptureInput()
        {
            if (!_disposed && !_vm.IsBusy)
                _vm.TrySetInput(_platform.value, _queue.value, _tier.value, _maximum.value);
        }

        private async void Start()
        {
            if (_disposed || _vm.IsBusy) return;
            CaptureInput();
            await _vm.StartAsync(_confirm);
        }
        private void Cancel() { if (!_disposed) _vm.Cancel(); }
        private void Configuration() { if (!_disposed) _vm.RefreshConfiguration(); }
        private void QueueRender()
        {
            if (_disposed || _queued) return;
            _queued = true;
            EditorApplication.update += Flush;
        }
        private void Flush()
        {
            EditorApplication.update -= Flush;
            _queued = false;
            if (!_disposed) Render();
        }

        /// <summary>Renders current readiness, numeric outcomes, failure categories and terminal diagnostics without initiating collection.</summary>
        private void Render()
        {
            var busy = _vm.IsBusy;
            _tab.Q("collection-inputs").SetEnabled(!busy);
            _start.SetEnabled(_vm.CanStart);
            _cancel.SetEnabled(busy && _vm.State != CollectionState.Cancelling);
            _configuration.SetEnabled(!busy);
            _tab.Q<Label>("collection-catalog").text = DescribeCatalog(_vm.ActiveIdentity);
            _tab.Q<Label>("collection-credentials").text = "API 키: " + (_vm.ApiKeyConfigured ? "설정됨" : "설정 필요") +
                " · 사용자 제공 시드: " + (_vm.SeedConfigured ? "설정됨" : "설정 필요");
            _tab.Q<Label>("collection-status").text = _vm.StatusText;
            var progress = _vm.Progress;
            _tab.Q<Label>("collection-counts").text = $"상세 시도 {progress.Requested} · 가져옴 {progress.Fetched} · 저장 {progress.Stored}\n" +
                $"중복 {progress.Duplicate} · 필터 제외 {progress.Filtered} · 실패 {progress.Failed}\n" +
                $"별도 보관 성공 {progress.IncompleteSaved} · 중복 건너뜀 {progress.IncompleteDuplicate} · " +
                $"별도 보관 실패 {progress.IncompleteFailed} · 상한 도달 {progress.IncompleteFull}" +
                (progress.IncompleteFull > 0 ? "\n별도 보관은 최대 128건입니다. 불완전 수신 기록에서 필요한 기록을 선택해 삭제한 뒤 다시 시도해 주세요." : "");
            _tab.Q<Label>("collection-failure-reasons").text = DescribeFailures(progress);
            _tab.Q<Label>("collection-rate-limit").text = progress.RetryAfterUtc.HasValue
                ? "요청 제한: " + progress.RetryAfterUtc.Value.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture) + " 이후 수동 재시도"
                : "요청 제한 대기: 보고된 대기 없음";
            _tab.Q<Label>("collection-cancellation").text = _vm.State == CollectionState.Cancelling
                ? "취소: 요청됨 · 진행 중인 작업 종료 대기" : _vm.State == CollectionState.Cancelled ? "취소: 종료됨" : "취소: 요청 없음";
            _tab.Q<Label>("collection-scan-limit").text = $"ID 탐색: {progress.IdPages}페이지" +
                (progress.ScanLimitReached ? " · 탐색 상한 도달" : "") +
                $"\n격리 {progress.Quarantined} · " +
                (progress.QuarantineReportSaved ? "보고서 저장됨" : progress.QuarantineReportFailed ? "보고서 저장 실패" :
                    progress.Quarantined == 0 ? "이번 보고서 없음" : busy ? "보고서 저장 대기" : "보고서 저장 확인 안 됨") +
                (progress.QuarantineReportTruncated ? " · 격리 진단 상한 도달로 일부 누락 · 수집 중단" : "");
            _saveReference.SetValueWithoutNotify(_vm.SaveReference);
            // Shown only for a run that started with reference saving on; the checkbox state does not decide it.
            var referenceLine = _tab.Q<Label>("collection-reference-counts");
            referenceLine.text = progress.ReferenceEnabled ? DescribeReference(progress) : "";
            referenceLine.EnableInClassList("tft-tab-hidden", !progress.ReferenceEnabled);
        }

        /// <summary>Separate reference counters; they never change the normal or incomplete-record lines above.</summary>
        private static string DescribeReference(CollectionProgressViewModel progress)
        {
            var text = "참고 기록(패치 미확인, 확정 통계와 분리): " +
                $"저장 {progress.ReferenceSaved} · 중복 {progress.ReferenceDuplicate} · 가득 참 {progress.ReferenceFull} · " +
                $"거부 {progress.ReferenceRejected} · 실패 {progress.ReferenceFailed}";
            if (progress.ReferenceRejected > 0)
                text += "\n거부 사유: " + string.Join(" · ", progress.ReferenceRejectedByReason.Select(pair => pair.Key + " " + pair.Value));
            if (progress.ReferenceLatchReason != ReferenceLatchReason.None)
                text += "\n참고 저장 중단 원인: " + Latch(progress.ReferenceLatchReason) + " (이후 참고 후보는 실패로 셉니다)";
            if (progress.ReferenceFull > 0)
                text += "\n참고 기록은 최대 2,000경기·64MiB이며 자동 삭제하지 않습니다. 분석 탭의 '참고 기록 모두 삭제'로 비울 수 있습니다.";
            return text;
        }

        private static string Latch(ReferenceLatchReason reason)
        {
            switch (reason)
            {
                case ReferenceLatchReason.Corrupt: return "참고 기록 손상";
                case ReferenceLatchReason.KeyUnavailable: return "중복 판정 키 없음";
                case ReferenceLatchReason.Unavailable: return "다른 Editor가 사용 중";
                default: return "입출력 실패";
            }
        }

        /// <summary>Formats reported category counts and states that additional causes may remain unconfirmed.</summary>
        private static string DescribeFailures(CollectionProgressViewModel progress)
        {
            if (progress.Failed == 0) return "이번 수집에서 보고된 실패 없음";
            var reasons = new List<string>();
            if (progress.FailedUnsupportedVersion > 0) reasons.Add($"지원하지 않는 데이터 버전 {progress.FailedUnsupportedVersion}");
            if (progress.FailedGameVersion > 0) reasons.Add($"게임 버전 확인 불가 {progress.FailedGameVersion}");
            if (progress.FailedAugments > 0) reasons.Add($"증강 정보 확인 실패 {progress.FailedAugments}");
            if (progress.FailedPayload > 0) reasons.Add($"기타 경기 형식 오류 {progress.FailedPayload}");
            if (progress.FailedApi > 0) reasons.Add($"API 오류 {progress.FailedApi}");
            if (progress.FailedProcessing > 0) reasons.Add($"저장·처리 오류 {progress.FailedProcessing}");
            return "이번 수집에서 확인한 실패 이유(목록 요청·처리 포함)\n" + string.Join("\n", reasons) +
                "\n실패마다 먼저 확인한 이유 하나만 표시합니다. 다른 원인은 확인되지 않았을 수 있습니다.";
        }

        private static string DescribeCatalog(CatalogIdentity identity)
        {
            if (identity == null) return "활성 카탈로그: 데이터 관리 탭에서 검증된 행을 선택해 주세요.";
            var patch = identity.Patch;
            return $"활성 카탈로그: {patch.SetId} (번호 {patch.SetNumber}) · TFT 패치 {patch.PatchId}\n" +
                   $"원본 게임 버전 {patch.SourceGameVersion} · 출처 {identity.ProfileId}";
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _vm.Changed -= QueueRender;
            EditorApplication.update -= Flush;
            _queued = false;
            _platform.UnregisterValueChangedCallback(OnTextChanged);
            _tier.UnregisterValueChangedCallback(OnTextChanged);
            _queue.UnregisterValueChangedCallback(OnNumberChanged);
            _maximum.UnregisterValueChangedCallback(OnNumberChanged);
            _saveReference.UnregisterValueChangedCallback(OnSaveReferenceChanged);
            _start.clicked -= Start;
            _cancel.clicked -= Cancel;
            _configuration.clicked -= Configuration;
        }
    }
}
