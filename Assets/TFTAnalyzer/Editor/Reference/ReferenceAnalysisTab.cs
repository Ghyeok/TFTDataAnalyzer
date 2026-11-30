using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine.UIElements;

namespace TFTAnalyzer.Editor.Reference
{
    /// <summary>Binds the collapsed "참고 분석 — 패치 미확인" section; it never touches the normal analysis model.</summary>
    internal sealed class ReferenceAnalysisTab : IDisposable
    {
        private const int PageSize = 20;
        private static readonly string[] KindLabels = { "기물", "활성 시너지", "아이템" };
        private static readonly ReferenceKind[] KindValues = { ReferenceKind.Unit, ReferenceKind.Trait, ReferenceKind.Item };
        private readonly Foldout _root;
        private readonly ReferenceAnalysisViewModel _vm;
        private readonly Func<string, bool> _confirmDelete;
        private readonly DropdownField _scope, _kind;
        private readonly Button _refresh, _delete, _previous, _next;
        private int _page;
        private IReadOnlyList<ReferenceRowView> _renderedRows;
        private bool _disposed, _queued;

        internal ReferenceAnalysisTab(VisualElement root, ReferenceAnalysisViewModel model, Func<string, bool> confirmDelete)
        {
            _root = root as Foldout ?? throw new ArgumentException("reference_section_missing");
            _vm = model ?? throw new ArgumentNullException(nameof(model));
            _confirmDelete = confirmDelete ?? throw new ArgumentNullException(nameof(confirmDelete));
            _scope = root.Q<DropdownField>("reference-scope");
            _kind = root.Q<DropdownField>("reference-kind");
            _refresh = root.Q<Button>("reference-refresh");
            _delete = root.Q<Button>("reference-delete-all");
            _previous = root.Q<Button>("reference-rows-previous");
            _next = root.Q<Button>("reference-rows-next");
            _kind.choices = KindLabels.ToList();
            _root.Q<Label>("reference-warnings").text = string.Join("\n",
                ReferenceAnalysisViewModel.Warnings.Select((text, index) => (index + 1) + ". " + text));
            _root.RegisterValueChangedCallback(OnExpanded);
            _scope.RegisterValueChangedCallback(OnScope);
            _kind.RegisterValueChangedCallback(OnKind);
            _refresh.clicked += Refresh;
            _delete.clicked += DeleteAll;
            _previous.clicked += Previous;
            _next.clicked += Next;
            _vm.Changed += QueueRender;
            // A rebuilt GUI keeps the model's state; the foldout itself starts from the model, collapsed by default.
            _root.SetValueWithoutNotify(_vm.Expanded);
            Render();
        }

        private void OnExpanded(ChangeEvent<bool> evt)
        {
            if (_disposed || evt.target != _root) return;
            _vm.SetExpanded(evt.newValue);
        }

        private void OnScope(ChangeEvent<string> evt)
        {
            if (_disposed) return;
            _vm.SelectScope(_vm.ScopeLabels.ToList().IndexOf(evt.newValue));
        }

        private void OnKind(ChangeEvent<string> evt)
        {
            if (_disposed) return;
            var index = Array.IndexOf(KindLabels, evt.newValue);
            if (index >= 0) _vm.SelectKind(KindValues[index]);
        }

        private async void Refresh() { if (!_disposed && _vm.CanRefresh) await _vm.RefreshAsync(); }
        private async void DeleteAll() { if (!_disposed && _vm.CanDeleteAll) await _vm.DeleteAllAsync(_confirmDelete); }
        private void Previous() { _page--; Render(); }
        private void Next() { _page++; Render(); }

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

        private void Render()
        {
            _root.Q<Label>("reference-collection-notice").text = _vm.CollectionNotice;
            _root.Q<Label>("reference-status").text = _vm.StatusText;
            _root.Q<Label>("reference-summary").text = _vm.SummaryText;
            _root.Q<Label>("reference-names").text = _vm.NamesCaption;
            _root.Q<Label>("reference-delete-status").text = _vm.DeleteStatusText;
            _refresh.SetEnabled(_vm.CanRefresh);
            _delete.SetEnabled(_vm.CanDeleteAll);
            _root.Q("reference-controls").SetEnabled(!_vm.IsBusy);
            var labels = _vm.ScopeLabels.ToList();
            _scope.choices = labels;
            _scope.SetValueWithoutNotify(_vm.SelectedScopeIndex >= 0 && _vm.SelectedScopeIndex < labels.Count ? labels[_vm.SelectedScopeIndex] : "");
            _kind.SetValueWithoutNotify(KindLabels[Array.IndexOf(KindValues, _vm.Kind)]);
            if (!ReferenceEquals(_renderedRows, _vm.Rows)) _page = 0;
            _renderedRows = _vm.Rows;
            var rows = _vm.Rows;
            var pages = Math.Max(1, (rows.Count + PageSize - 1) / PageSize);
            _page = Math.Max(0, Math.Min(_page, pages - 1));
            var table = _root.Q("reference-rows");
            table.Clear();
            foreach (var row in rows.Skip(_page * PageSize).Take(PageSize))
            {
                var card = new VisualElement();
                card.AddToClassList("tft-analysis-row");
                Add(card, "name", row.Note == null ? row.Label + " · " + row.Id : row.Label + " · " + row.Note);
                Add(card, "counts", row.CountText);
                Add(card, "metrics", row.MetricsText);
                table.Add(card);
            }
            _root.Q<Label>("reference-rows-page").text = $"{_page + 1} / {pages} 페이지 · 전체 {rows.Count}행";
            _previous.SetEnabled(_page > 0);
            _next.SetEnabled(_page + 1 < pages);
        }

        private static void Add(VisualElement parent, string name, string text)
        {
            var label = new Label(text) { name = "reference-row-" + name };
            label.AddToClassList("tft-wrapped-text");
            parent.Add(label);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _vm.Changed -= QueueRender;
            EditorApplication.update -= Flush;
            _queued = false;
            _root.UnregisterValueChangedCallback(OnExpanded);
            _scope.UnregisterValueChangedCallback(OnScope);
            _kind.UnregisterValueChangedCallback(OnKind);
            _refresh.clicked -= Refresh;
            _delete.clicked -= DeleteAll;
            _previous.clicked -= Previous;
            _next.clicked -= Next;
        }
    }
}
