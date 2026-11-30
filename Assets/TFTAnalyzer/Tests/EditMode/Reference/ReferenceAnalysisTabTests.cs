using System.Collections;
using System.Linq;
using NUnit.Framework;
using TFTAnalyzer.Editor.Reference;
using TFTAnalyzer.Editor.UI;
using TFTAnalyzer.Tests.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace TFTAnalyzer.Tests.Reference
{
    /// <summary>TODO 5: the collapsed reference section in the analysis tab, bound to real UXML.</summary>
    public sealed class ReferenceAnalysisTabTests
    {
        private OwnedEditorWindowScope _windows;
        private EditorWindow _host;
        private VisualElement _tree;
        private FakeReferenceSource _source;
        private ReferenceAnalysisViewModel _vm;
        private ReferenceAnalysisTab _binding;
        private int _confirmations;
        private bool _approve;

        [SetUp]
        public void SetUp()
        {
            _windows = new OwnedEditorWindowScope();
            try
            {
                var gate = new AnalyzerStoreOperations();
                _source = new FakeReferenceSource { Gate = gate };
                _vm = new ReferenceAnalysisViewModel(_source, gate);
                _host = _windows.Create<EditorWindow>();
                _tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/TFTAnalyzer/Editor/UI/TftDataAnalyzerWindow.uxml").CloneTree();
                _tree.Q("analysis-tab").RemoveFromClassList("tft-tab-hidden");
                _host.rootVisualElement.Add(_tree);
                _binding = new ReferenceAnalysisTab(_tree.Q("reference-analysis"), _vm, text => { _confirmations++; return _approve; });
            }
            catch { TearDown(); throw; }
        }

        [TearDown]
        public void TearDown()
        {
            try { _binding?.Dispose(); }
            finally
            {
                try { _vm?.Dispose(); }
                finally { _windows?.Dispose(); }
            }
        }

        private IEnumerator Settle()
        {
            var deadline = EditorApplication.timeSinceStartup + 5;
            while (_vm.IsBusy)
            {
                Assert.That(EditorApplication.timeSinceStartup, Is.LessThan(deadline), "Reference work did not settle.");
                yield return null;
            }
            yield return EditorWindowTestSupport.WaitForRender();
        }

        [UnityTest]
        public IEnumerator SectionIsCollapsedByDefaultAndOpensNothing()
        {
            yield return EditorWindowTestSupport.WaitForRender();
            var foldout = _tree.Q<Foldout>("reference-analysis");
            Assert.That(foldout, Is.Not.Null);
            Assert.That(foldout.text, Is.EqualTo("참고 분석 — 패치 미확인"));
            Assert.That(foldout.value, Is.False);
            Assert.That(_source.Reads, Is.Zero);
            var warnings = _tree.Q<Label>("reference-warnings").text.Split('\n');
            Assert.That(warnings, Has.Length.EqualTo(7));
            Assert.That(warnings[0], Does.StartWith("1.").And.Contain("패치 미확인"));
        }

        [UnityTest]
        public IEnumerator ExpandingReadsAndRendersRowsSummaryAndSelectors()
        {
            _tree.Q<Foldout>("reference-analysis").value = true;
            yield return Settle();
            Assert.That(_source.Reads, Is.EqualTo(1));
            Assert.That(_tree.Q<Label>("reference-summary").text, Does.Contain("날짜 미제공 1건"));
            Assert.That(_tree.Q<DropdownField>("reference-scope").choices, Has.Count.EqualTo(1));
            Assert.That(_tree.Q<DropdownField>("reference-kind").choices, Is.EqualTo(new[] { "기물", "활성 시너지", "아이템" }));
            var rows = _tree.Q("reference-rows").Children().ToList();
            Assert.That(rows, Has.Count.EqualTo(1));
            Assert.That(rows[0].Query<Label>().ToList().Select(l => l.text), Has.Some.Contains("평균 순위 4.50"));
            _tree.Q<DropdownField>("reference-kind").value = "아이템";
            yield return EditorWindowTestSupport.WaitForRender();
            var itemRow = _tree.Q("reference-rows").Children().Single();
            Assert.That(itemRow.Query<Label>().ToList().Select(l => l.text), Has.Some.Contains("포함 보드 13"));
            Assert.That(itemRow.Query<Label>().ToList().Select(l => l.text), Has.Some.Contains("숨김"));
            Assert.That(_source.Reads, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator DeleteAllAsksFirstAndRespectsRefusal()
        {
            _tree.Q<Foldout>("reference-analysis").value = true;
            yield return Settle();
            CollectionUITestSupport.Submit(_tree, "reference-delete-all");
            yield return Settle();
            Assert.That(_confirmations, Is.EqualTo(1));
            Assert.That(_source.Deletes, Is.Zero);
            _approve = true;
            CollectionUITestSupport.Submit(_tree, "reference-delete-all");
            yield return Settle();
            Assert.That(_source.Deletes, Is.EqualTo(1));
            Assert.That(_tree.Q<Label>("reference-delete-status").text, Does.Contain("모두 삭제했습니다"));
        }

        [UnityTest]
        public IEnumerator CollectionRunningDisablesButtonsAndShowsTheNotice()
        {
            _tree.Q<Foldout>("reference-analysis").value = true;
            yield return Settle();
            _vm.SetCollectionRunning(true);
            yield return EditorWindowTestSupport.WaitForRender();
            Assert.That(_tree.Q<Button>("reference-refresh").enabledInHierarchy, Is.False);
            Assert.That(_tree.Q<Button>("reference-delete-all").enabledInHierarchy, Is.False);
            Assert.That(_tree.Q<Label>("reference-collection-notice").text, Is.EqualTo("수집 중에는 참고 기록을 읽거나 지울 수 없음"));
            CollectionUITestSupport.Submit(_tree, "reference-delete-all");
            yield return EditorWindowTestSupport.WaitForRender();
            Assert.That(_confirmations, Is.Zero);
            _vm.SetCollectionRunning(false);
            yield return Settle();
            Assert.That(_tree.Q<Button>("reference-delete-all").enabledInHierarchy, Is.True);
            Assert.That(_tree.Q<Label>("reference-collection-notice").text, Is.Empty);
        }
    }
}
