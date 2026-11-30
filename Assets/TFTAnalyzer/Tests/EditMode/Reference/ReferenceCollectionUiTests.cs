using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using TFTAnalyzer.Editor.Compliance;
using TFTAnalyzer.Editor.Reference;
using TFTAnalyzer.Editor.RiotApi;
using TFTAnalyzer.Editor.UI;
using TFTAnalyzer.Editor.UI.About;
using TFTAnalyzer.Editor.UI.Analysis;
using TFTAnalyzer.Editor.UI.Collection;
using TFTAnalyzer.Editor.UI.Data;
using TFTAnalyzer.Tests.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace TFTAnalyzer.Tests.Reference
{
    /// <summary>TODO 5: collection checkbox, result line, confirmation flag and window wiring of the reference section.</summary>
    public sealed class ReferenceCollectionUiTests
    {
        private static MatchCollectionSummary ReferenceSummary(bool cancelled = false) => new MatchCollectionSummary(5, 5, 1, 0, 0, 4,
            cancelled, 1, false, 0, null, failedAugments: 4, referenceSaved: 2, referenceDuplicate: 1, referenceFull: 1,
            referenceRejected: new Dictionary<string, int> { ["reference_augments_present"] = 3, ["reference_input_unreadable"] = 1 },
            referenceFailed: 2, referenceLatchReason: ReferenceLatchReason.KeyUnavailable);

        [Test]
        public async Task SaveReferenceIsOffByDefaultAndReachesTheRequestAndConfirmation()
        {
            var service = new CollectionFakeService();
            using (var vm = new CollectionViewModel(service))
            {
                vm.SetCatalog(DataManagerTestSupport.Catalog(DataManagerTestSupport.Identity()));
                Assert.That(vm.SaveReference, Is.False);
                var summaries = new List<string>();
                await vm.StartAsync(text => { summaries.Add(text); return true; });
                Assert.That(service.Requests[0].SaveReference, Is.False);
                Assert.That(summaries[0], Does.Contain("참고 기록 저장(패치 미확인, 확정 통계와 분리): 꺼짐"));
                vm.SetSaveReference(true);
                Assert.That(vm.SaveReference, Is.True);
                await vm.StartAsync(text => { summaries.Add(text); return true; });
                Assert.That(service.Requests[1].SaveReference, Is.True);
                Assert.That(summaries[1], Does.Contain("참고 기록 저장(패치 미확인, 확정 통계와 분리): 켜짐"));
            }
        }

        [Test]
        public async Task FlagCannotChangeDuringARunAndProgressKeepsReferenceCounts()
        {
            var service = new CollectionFakeService();
            var release = new TaskCompletionSource<MatchCollectionSummary>();
            service.Run = token => release.Task;
            using (var vm = new CollectionViewModel(service))
            {
                vm.SetCatalog(DataManagerTestSupport.Catalog(DataManagerTestSupport.Identity()));
                var run = vm.StartAsync(text => true);
                Assert.That(vm.IsBusy, Is.True);
                vm.SetSaveReference(true);
                Assert.That(vm.SaveReference, Is.False, "The flag is fixed while a run is active.");
                service.LastProgress.Report(new CollectionProgress(ReferenceSummary()));
                Assert.That(vm.Progress.ReferenceSaved, Is.EqualTo(2));
                release.SetException(new OperationCanceledException());
                await run;
                Assert.That(vm.Progress.Cancelled, Is.True);
                Assert.That(vm.Progress.ReferenceSaved, Is.EqualTo(2), "The cancellation fallback keeps reported reference counts.");
                Assert.That(vm.Progress.ReferenceRejected, Is.EqualTo(4));
                Assert.That(vm.Progress.ReferenceRejectedByReason["reference_augments_present"], Is.EqualTo(3));
                Assert.That(vm.Progress.ReferenceLatchReason, Is.EqualTo(ReferenceLatchReason.KeyUnavailable));
            }
        }

        private static VisualElement CollectionTree(EditorWindow host)
        {
            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/TFTAnalyzer/Editor/UI/TftDataAnalyzerWindow.uxml").CloneTree();
            tree.Q("collection-tab").RemoveFromClassList("tft-tab-hidden");
            host.rootVisualElement.Add(tree);
            return tree;
        }

        [UnityTest]
        public IEnumerator CheckboxGuidanceAndResultLineRender()
        {
            var service = new CollectionFakeService { Run = token => Task.FromResult(ReferenceSummary()) };
            using (var windows = new OwnedEditorWindowScope())
            using (var vm = new CollectionViewModel(service))
            {
                vm.SetCatalog(DataManagerTestSupport.Catalog(DataManagerTestSupport.Identity()));
                var tree = CollectionTree(windows.Create<EditorWindow>());
                var binding = new CollectionTab(tree.Q("collection-tab"), vm, text => true);
                try
                {
                    yield return EditorWindowTestSupport.WaitForRender();
                    var toggle = tree.Q<Toggle>("collection-save-reference");
                    Assert.That(toggle, Is.Not.Null);
                    Assert.That(toggle.label, Is.EqualTo("패치 미확인 경기를 참고 기록으로 저장(확정 통계와 분리)"));
                    Assert.That(toggle.value, Is.False);
                    Assert.That(tree.Q<Label>("collection-reference-guidance").text,
                        Does.Contain("증강 누락").And.Contain("128건").And.Contain("사전 중복 제외").And.Contain("적은 경기 수"));
                    toggle.value = true;
                    yield return EditorWindowTestSupport.WaitForRender();
                    Assert.That(vm.SaveReference, Is.True);
                    CollectionUITestSupport.Submit(tree, "collection-start");
                    yield return CollectionUITestSupport.WaitForSettled(vm);
                    Assert.That(service.Requests[0].SaveReference, Is.True);
                    var line = tree.Q<Label>("collection-reference-counts").text;
                    Assert.That(line, Does.Contain("저장 2").And.Contain("중복 1").And.Contain("가득 참 1").And.Contain("거부 4").And.Contain("실패 2"));
                    Assert.That(line, Does.Contain("reference_augments_present 3").And.Contain("reference_input_unreadable 1"));
                    Assert.That(line, Does.Contain("중복 판정 키 없음"));
                    Assert.That(line, Does.Contain("2,000경기"));
                    Assert.That(tree.Q<Toggle>("collection-save-reference").value, Is.True);
                }
                finally { binding.Dispose(); }
            }
        }

        [UnityTest]
        public IEnumerator ResultLineFollowsTheFlagFixedWhenTheRunStarted()
        {
            var service = new CollectionFakeService { Run = token => Task.FromResult(ReferenceSummary()) };
            using (var windows = new OwnedEditorWindowScope())
            using (var vm = new CollectionViewModel(service))
            {
                vm.SetCatalog(DataManagerTestSupport.Catalog(DataManagerTestSupport.Identity()));
                var tree = CollectionTree(windows.Create<EditorWindow>());
                var binding = new CollectionTab(tree.Q("collection-tab"), vm, text => true);
                try
                {
                    var line = tree.Q<Label>("collection-reference-counts");
                    yield return EditorWindowTestSupport.WaitForRender();
                    Assert.That(line.text, Is.Empty, "No run yet: no reference line.");
                    Assert.That(line.ClassListContains("tft-tab-hidden"), Is.True);

                    CollectionUITestSupport.Submit(tree, "collection-start");
                    yield return CollectionUITestSupport.WaitForSettled(vm);
                    Assert.That(service.Requests[0].SaveReference, Is.False);
                    Assert.That(vm.Progress.ReferenceEnabled, Is.False);
                    Assert.That(line.text, Is.Empty, "A run without reference saving shows no reference line.");
                    Assert.That(line.ClassListContains("tft-tab-hidden"), Is.True);
                    tree.Q<Toggle>("collection-save-reference").value = true;
                    yield return EditorWindowTestSupport.WaitForRender();
                    Assert.That(line.text, Is.Empty, "Ticking the box afterwards does not relabel the finished run.");

                    CollectionUITestSupport.Submit(tree, "collection-start");
                    yield return CollectionUITestSupport.WaitForSettled(vm);
                    Assert.That(service.Requests[1].SaveReference, Is.True);
                    Assert.That(line.ClassListContains("tft-tab-hidden"), Is.False);
                    var shown = line.text;
                    Assert.That(shown, Does.Contain("저장 2").And.Contain("reference_augments_present 3").And.Contain("중복 판정 키 없음"));
                    tree.Q<Toggle>("collection-save-reference").value = false;
                    yield return EditorWindowTestSupport.WaitForRender();
                    Assert.That(line.text, Is.EqualTo(shown), "Clearing the box afterwards does not hide the finished run's line.");
                    Assert.That(line.ClassListContains("tft-tab-hidden"), Is.False);
                }
                finally { binding.Dispose(); }
            }
        }

        [UnityTest]
        public IEnumerator ReferenceFloorFollowsTheAppliedNormalMinimumNotTheDraft()
        {
            var root = Path.Combine(Path.GetTempPath(), "TftReferenceMinimum-" + Guid.NewGuid().ToString("N"));
            var source = new FakeReferenceSource();
            var data = new DataManagerViewModel(new DataManagerFakeService
                { Rows = new[] { DataManagerTestSupport.Row(DataManagerTestSupport.Identity()) } });
            var analysisService = new AnalysisFixture.Service();
            var analysis = new AnalysisViewModel(analysisService);
            try
            {
                using (var windows = new OwnedEditorWindowScope())
                {
                    var window = windows.Create<TftDataAnalyzerWindow>(value => value.Configure(data,
                        new CollectionViewModel(new CollectionFakeService()), analysis,
                        new AboutViewModel(new ComplianceSettingsStore(root)), text => false, text => false, referenceSource: source));
                    window.CreateGUI();
                    data.SelectActiveCatalog(DataManagerTestSupport.Identity());
                    var tree = window.rootVisualElement;
                    tree.Q<Foldout>("reference-analysis").value = true;
                    var deadline = EditorApplication.timeSinceStartup + 5;
                    while (tree.Q<Label>("reference-summary").text.Length == 0)
                    {
                        Assert.That(EditorApplication.timeSinceStartup, Is.LessThan(deadline));
                        yield return null;
                    }
                    Assert.That(tree.Q<Label>("reference-summary").text, Does.Contain("유효 하한 100"), "No applied normal result yet.");

                    tree.Q<IntegerField>("analysis-minimum-samples").value = 200;
                    yield return EditorWindowTestSupport.WaitForRender();
                    yield return EditorWindowTestSupport.WaitForRender();
                    Assert.That(tree.Q<Label>("reference-summary").text, Does.Contain("유효 하한 100"),
                        "A draft minimum that the normal table has not applied is not used.");

                    analysisService.Result = AnalysisFixture.Snapshot(1, minimumSamples: 200);
                    var refresh = analysis.RefreshAsync();
                    while (!refresh.IsCompleted) yield return null;
                    Assert.That(analysis.Snapshot?.MinimumSamples, Is.EqualTo(200), "Precondition: the normal table applied 200.");
                    yield return EditorWindowTestSupport.WaitForRender();
                    yield return EditorWindowTestSupport.WaitForRender();
                    Assert.That(tree.Q<Label>("reference-summary").text, Does.Contain("유효 하한 200"));

                    tree.Q<IntegerField>("analysis-minimum-samples").value = 99;
                    yield return EditorWindowTestSupport.WaitForRender();
                    yield return EditorWindowTestSupport.WaitForRender();
                    Assert.That(analysis.Snapshot, Is.Null, "Precondition: an invalid draft clears the normal result.");
                    Assert.That(tree.Q<Label>("reference-summary").text, Does.Contain("유효 하한 100"),
                        "Like the normal table, an invalid draft falls back to no applied result (floor 100).");
                }
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        [UnityTest]
        public IEnumerator WindowInjectsTheReferenceSourceAndForwardsCollectionAndMinimumState()
        {
            var root = Path.Combine(Path.GetTempPath(), "TftReferenceWindow-" + Guid.NewGuid().ToString("N"));
            var source = new FakeReferenceSource();
            var collectionService = new CollectionFakeService();
            var release = new TaskCompletionSource<MatchCollectionSummary>();
            collectionService.Run = token => release.Task;
            var data = new DataManagerViewModel(new DataManagerFakeService
                { Rows = new[] { DataManagerTestSupport.Row(DataManagerTestSupport.Identity()) } });
            var collection = new CollectionViewModel(collectionService);
            var analysis = new AnalysisViewModel(new AnalysisFixture.Service());
            var confirmations = 0;
            try
            {
                using (var windows = new OwnedEditorWindowScope())
                {
                    var window = windows.Create<TftDataAnalyzerWindow>(value => value.Configure(data, collection, analysis,
                        new AboutViewModel(new ComplianceSettingsStore(root)), text => false, text => true,
                        referenceSource: source, confirmReferenceDelete: text => { confirmations++; return false; }));
                    window.CreateGUI();
                    data.SelectActiveCatalog(DataManagerTestSupport.Identity());
                    yield return EditorWindowTestSupport.WaitForRender();
                    var tree = window.rootVisualElement;
                    var foldout = tree.Q<Foldout>("reference-analysis");
                    Assert.That(foldout.value, Is.False);
                    Assert.That(source.Reads, Is.Zero, "A collapsed section never opens the injected source.");
                    foldout.value = true;
                    var deadline = EditorApplication.timeSinceStartup + 5;
                    while (source.Reads == 0 || tree.Q("reference-rows").childCount == 0)
                    {
                        Assert.That(EditorApplication.timeSinceStartup, Is.LessThan(deadline));
                        yield return null;
                    }
                    Assert.That(tree.Q("reference-rows").Q<Label>().text, Does.Contain("Before").Or.Contain("U9"));
                    var run = collection.StartAsync(text => true);
                    yield return EditorWindowTestSupport.WaitForRender();
                    yield return EditorWindowTestSupport.WaitForRender();
                    Assert.That(tree.Q<Button>("reference-delete-all").enabledInHierarchy, Is.False);
                    Assert.That(tree.Q<Label>("reference-collection-notice").text, Is.EqualTo("수집 중에는 참고 기록을 읽거나 지울 수 없음"));
                    release.SetResult(CollectionFakeService.Summary());
                    while (!run.IsCompleted) yield return null;
                    deadline = EditorApplication.timeSinceStartup + 5;
                    while (!tree.Q<Button>("reference-delete-all").enabledInHierarchy)
                    {
                        Assert.That(EditorApplication.timeSinceStartup, Is.LessThan(deadline));
                        yield return null;
                    }
                    CollectionUITestSupport.Submit(tree, "reference-delete-all");
                    yield return EditorWindowTestSupport.WaitForRender();
                    Assert.That(confirmations, Is.EqualTo(1), "The injected delete confirmation is used.");
                    Assert.That(source.Deletes, Is.Zero);
                }
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }
    }
}
