using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using TFTAnalyzer.Analytics;
using TFTAnalyzer.Domain;
using TFTAnalyzer.Editor.Reference;
using TFTAnalyzer.Editor.RiotApi;
using TFTAnalyzer.Editor.UI;
using TFTAnalyzer.Editor.UI.Collection;
using TFTAnalyzer.Editor.UI.Data;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.UIElements;

public static class CollectionScopedVisualValidation
{
    private const string Prefix = "TftAnalyzerValidation_";
    // Same mechanism as the analysis tool: the process's native frames before this run, then exactly one new frame.
    private static IntPtr[] _nativeBaseline = Array.Empty<IntPtr>();
    private static int _nativeRaiseAttempts, _nativeTopmostApplied, _nativeAddedCount = -1;
    // The exact frame this run raised to HWND_TOPMOST; cleared again before Close.
    private static IntPtr _topmostHandle = IntPtr.Zero;
    public static Task<object> Run() => Execute(false);
    public static Task<object> RunFailureProbe() => Execute(true);
    public static Task<object> RunInitializationFailureProbe() => Execute(true, true);
    public static Task<object> RunQuarantine() => Execute(false, false, true);
    /// <summary>Captures six fabricated failure categories at both supported widths without calling the API.</summary>
    public static Task<object> RunFailures() => Execute(false, false, false, true);
    public static Task<object> RunIncompleteDetails() => Execute(false, false, false, false, true);
    /// <summary>Captures the reference checkbox, guidance and reference result line after one synthetic run at 940/500px.</summary>
    public static Task<object> RunReferenceOption() => Execute(false, false, false, false, false, true);

    public static object CleanupLastOwned()
    {
        var path=Path.Combine(Path.GetDirectoryName(Application.dataPath),
            "Library/TftAnalyzerValidation/collection-visual-owned.json");
        if (!File.Exists(path)) return new {Closed=0,OwnedRemaining=0};
        var record=Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(path));
        var id=(int)record["Id"];
        var name=(string)record["Name"];
        var owned=Resources.FindObjectsOfTypeAll<EditorWindow>().FirstOrDefault(value =>
            value.GetInstanceID()==id && value.name==name && name.StartsWith("TftAnalyzerValidation_",StringComparison.Ordinal));
        var closed=owned==null ? 0 : 1;
        if (owned!=null) ReleaseOwned(owned, true);
        return new {Closed=closed,OwnedRemaining=Resources.FindObjectsOfTypeAll<EditorWindow>().Count(value =>
            value.GetInstanceID()==id && value.name==name)};
    }

    /// <summary>Owns one bounded capture run, closes its exact window, and verifies existing windows, frames and focus.</summary>
    private static async Task<object> Execute(bool failAfterOpen, bool failBeforeShow=false, bool quarantine=false, bool failures=false, bool details=false, bool reference=false)
    {
        var previousFocus = EditorWindow.focusedWindow;
        _nativeBaseline = NativeEditorWindows();
        _nativeRaiseAttempts = 0; _nativeTopmostApplied = 0; _nativeAddedCount = -1;
        _topmostHandle = IntPtr.Zero;
        var topmostRelease = "NotApplied";
        var existing = Resources.FindObjectsOfTypeAll<EditorWindow>();
        var beforeIds = existing.Select(value => value.GetInstanceID()).ToArray();
        var containerType=typeof(EditorWindow).Assembly.GetType("UnityEditor.ContainerWindow",true);
        var beforeContainerIds=Resources.FindObjectsOfTypeAll(containerType).Select(value=>value.GetInstanceID()).ToArray();
        var ownedId = 0;
        var shown=false;
        TftDataAnalyzerWindow owned = null;
        var failure = "";
        var stage = "Opening";
        var captures = new System.Collections.Generic.List<object>();
        var root = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Library/TftAnalyzerValidation");
        var ownershipPath = Path.Combine(root, "collection-visual-owned.json");
        var service = new OfflineStatus(quarantine, failures, reference);
        var referenceSource = new NoReferenceStore();
        var referenceSourceIsSynthetic = false;
        var targetVisibility = new System.Collections.Generic.List<bool>();
        using (var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(quarantine || failures || details || reference ? 12 : 5)))
        {
            try
            {
                owned = ScriptableObject.CreateInstance<TftDataAnalyzerWindow>();
                ownedId = owned.GetInstanceID();
                owned.name = Prefix + Guid.NewGuid().ToString("N");
                File.WriteAllText(ownershipPath, JsonConvert.SerializeObject(new { Id=ownedId, Name=owned.name }));
                typeof(TftDataAnalyzerWindow).GetField("_collection", BindingFlags.NonPublic | BindingFlags.Instance)
                    .SetValue(owned, new CollectionViewModel(service));
                // The window builds its reference model from this synthetic source; no ReferenceStoreSource is created.
                typeof(TftDataAnalyzerWindow).GetField("_referenceSource", BindingFlags.NonPublic | BindingFlags.Instance)
                    .SetValue(owned, referenceSource);
                owned.titleContent = new GUIContent("TFT Data Analyzer");
                if (failBeforeShow) throw new InvalidOperationException("Expected initialization cleanup probe.");
                owned.Show();
                shown=true;
                if (failAfterOpen) throw new InvalidOperationException("Expected cleanup probe.");
                owned.position = new Rect(80, 80, 940, 700);
                owned.Focus(); RaiseOwned(owned);
                await Task.Delay(200, deadline.Token);
                owned.CreateGUI();
                var referenceModel=typeof(TftDataAnalyzerWindow).GetField("_reference",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(owned);
                referenceSourceIsSynthetic=referenceModel!=null && ReferenceEquals(referenceModel.GetType()
                    .GetField("_source",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(referenceModel),referenceSource);
                if (!referenceSourceIsSynthetic) throw new InvalidOperationException("Reference source was not injected.");
                stage="SelectingVerifiedCatalog";
                // UI input events are covered by the real-event tests; this command only verifies rendering.
                var data=(DataManagerViewModel)typeof(TftDataAnalyzerWindow)
                    .GetField("_dataManager",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(owned);
                var selected=data.Rows.First(value=>value.IsSelectable);
                if (!data.SelectActiveCatalog(selected.Identity)) throw new InvalidOperationException("Catalog selection failed.");
                stage="RebuildingCollection";
                typeof(TftDataAnalyzerWindow).GetField("selectedTab",BindingFlags.NonPublic|BindingFlags.Instance)
                    .SetValue(owned,"collection-tab");
                owned.CreateGUI();
                if (details)
                {
                    stage="PreparingSyntheticDetails";
                    var catalog=selected.Catalog;
                    var unit=catalog.Units.First();
                    var factory=new IncompleteCandidateFactory(catalog,IncompleteCandidateContext.UnsupportedVersion,1100);
                    var candidateUnit=factory.Unit(factory.Id(CandidateIdKind.Unit,unit.StableId),factory.Number(CandidateNumberKind.UnitTier,2),factory.Items(Array.Empty<CandidateIdField>()));
                    var participant=factory.Participant(1,factory.Number(CandidateNumberKind.Placement,3),factory.Number(CandidateNumberKind.LastRound,20),factory.Units(new[]{candidateUnit}),factory.TraitsState(CandidateFieldState.Missing),factory.AugmentsState(CandidateFieldState.Missing));
                    var candidate=factory.Match(factory.Number(CandidateNumberKind.SetNumber,18),factory.Number(CandidateNumberKind.QueueId,1100),factory.Participants(new[]{participant}));
                    var editorAssembly=typeof(TftDataAnalyzerWindow).Assembly;
                    var recordType=editorAssembly.GetType("TFTAnalyzer.Editor.Persistence.IncompleteStoredRecord",true);
                    var record=Activator.CreateInstance(recordType,BindingFlags.Instance|BindingFlags.NonPublic,null,new object[]{"synthetic",candidate,catalog},null);
                    var rendererType=editorAssembly.GetType("TFTAnalyzer.Editor.UI.Collection.IncompleteSyntheticCandidateTab",true);
                    var host=owned.rootVisualElement.Q("incomplete-detail");
                    var renderer=Activator.CreateInstance(rendererType,new object[]{host});
                    rendererType.GetMethod("ShowRecord",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(renderer,new[]{record});
                    owned.rootVisualElement.Q<Foldout>("collection-incomplete-records").value=true;
                    owned.rootVisualElement.Q<Label>("incomplete-status").text="검증용 합성 기록";
                    foreach(var width in new[]{940,500})
                    {
                        owned.position=new Rect(80,80,width,700);
                        owned.Focus(); RaiseOwned(owned); owned.Repaint();
                        await Task.Delay(250,deadline.Token);
                        owned.rootVisualElement.Q<ScrollView>("collection-scroll").ScrollTo(host);
                        await Task.Delay(250,deadline.Token);
                        stage="Details-"+width;
                        captures.Add(Capture(owned,root,"details"));
                    }
                }
                else if (reference)
                {
                    var model = (CollectionViewModel)typeof(TftDataAnalyzerWindow)
                        .GetField("_collection", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(owned);
                    var toggle = owned.rootVisualElement.Q<Toggle>("collection-save-reference");
                    if (toggle == null || toggle.value) throw new InvalidOperationException("Reference checkbox must start off.");
                    toggle.value = true;
                    stage="RunningSyntheticReference";
                    await model.StartAsync(summary => summary.Contains("참고 기록 저장(패치 미확인, 확정 통계와 분리): 켜짐"));
                    if (!model.SaveReference || model.Progress.ReferenceSaved != 2 || model.Progress.ReferenceRejected != 3)
                        throw new InvalidOperationException("Synthetic reference run did not settle.");
                    var resultLine = owned.rootVisualElement.Q<Label>("collection-reference-counts");
                    foreach (var width in new[] { 940, 500 })
                    {
                        owned.position = new Rect(80, 80, width, 700);
                        owned.Focus(); RaiseOwned(owned); owned.Repaint();
                        await Task.Delay(250, deadline.Token);
                        var scroll = owned.rootVisualElement.Q<ScrollView>("collection-scroll");
                        scroll.ScrollTo(toggle);
                        await Task.Delay(250, deadline.Token);
                        stage="Reference-" + width;
                        captures.Add(Capture(owned, root, "reference", targetVisibility));
                        if (width == 500)
                        {
                            // The narrow layout pushes the result line below the checkbox capture; align it separately.
                            for (var pass = 0; pass < 2; pass++)
                            {
                                AlignTop(scroll, resultLine);
                                owned.Focus(); RaiseOwned(owned); owned.Repaint();
                                await Task.Delay(250, deadline.Token);
                            }
                            stage="ReferenceResult-" + width;
                            captures.Add(Capture(owned, root, "reference-result", targetVisibility));
                        }
                    }
                }
                else if (quarantine || failures)
                {
                    var model = (CollectionViewModel)typeof(TftDataAnalyzerWindow)
                        .GetField("_collection", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(owned);
                    foreach (var width in new[] { 940, 500 })
                    {
                        owned.position = new Rect(80, 80, width, 700);
                        foreach (var scenario in failures ? new[] { "reasons" } : new[] { "saved", "failed", "truncated" })
                        {
                            service.Scenario = scenario;
                            stage="RunningSynthetic-" + scenario;
                            await model.StartAsync(summary => true);
                            if (failures ? model.Progress.Failed != 6 : model.Progress.Quarantined != 2)
                                throw new InvalidOperationException("Synthetic run did not settle.");
                            owned.Focus(); RaiseOwned(owned); owned.Repaint();
                            await Task.Delay(200, deadline.Token);
                            if (failures)
                            {
                                stage="ScrollingFailureReasons";
                                owned.rootVisualElement.Q<ScrollView>("collection-scroll")
                                    .ScrollTo(owned.rootVisualElement.Q<Label>("collection-failure-reasons"));
                                await Task.Delay(200, deadline.Token);
                            }
                            stage = (failures ? "Failures-" : "Quarantine-") + width + "-" + scenario;
                            captures.Add(Capture(owned, root, scenario));
                        }
                    }
                }
                else
                {
                    owned.Focus(); RaiseOwned(owned);
                    owned.Repaint();
                    await Task.Delay(200, deadline.Token);
                    stage="Capture940";
                    captures.Add(Capture(owned, root));
                    owned.position = new Rect(80, 80, 500, 300);
                    owned.Focus(); RaiseOwned(owned);
                    owned.Repaint();
                    await Task.Delay(200, deadline.Token);
                    stage="Capture500";
                    captures.Add(Capture(owned, root));
                }
            }
            catch (OperationCanceledException) { failure = "ValidationDeadlineExceeded"; }
            catch { failure = failAfterOpen ? "ExpectedFailure" : "VisualValidationFailed"; }
            finally
            {
                topmostRelease = ReleaseTopmost();
                try { ReleaseOwned(owned,shown); }
                finally { if (previousFocus != null) previousFocus.Focus(); }
            }
        }
        var afterIds = Resources.FindObjectsOfTypeAll<EditorWindow>().Select(value => value.GetInstanceID()).ToArray();
        var afterContainerIds=Resources.FindObjectsOfTypeAll(containerType).Select(value=>value.GetInstanceID()).ToArray();
        var addedContainers=afterContainerIds.Except(beforeContainerIds).ToArray();
        var missingContainers=beforeContainerIds.Except(afterContainerIds).ToArray();
        var leaked = afterIds.Contains(ownedId);
        var preserved = existing.All(value => value != null);
        var restored = previousFocus == null || EditorWindow.focusedWindow == previousFocus;
        var report = new {
            Passed = !leaked && preserved && restored && addedContainers.Length==0 && missingContainers.Length==0 &&
                (failBeforeShow || failAfterOpen || (referenceSourceIsSynthetic && referenceSource.Reads==0)) &&
                (failBeforeShow || failAfterOpen || (_nativeRaiseAttempts > 0 && _nativeTopmostApplied == _nativeRaiseAttempts)) &&
                (topmostRelease == "Released" || topmostRelease == "NotApplied") &&
                (!reference || (captures.Count==3 && targetVisibility.Count==3 && targetVisibility.All(value => value))) &&
                (failAfterOpen ? failure == "ExpectedFailure" : failure == ""),
            Failure = failure, Stage=stage, OfflineCredentials=true, BeforeIds=beforeIds, OwnedIds=new[] {ownedId}, AfterIds=afterIds,
            BeforeContainerIds=beforeContainerIds,AfterContainerIds=afterContainerIds,
            AddedContainers=addedContainers,MissingContainers=missingContainers,
            OwnedWindowsRemaining=leaked ? 1 : 0, ExistingWindowsPreserved=preserved, OriginalFocusRestored=restored,
            Captures=captures.ToArray(), QuarantineMode=quarantine, FailureReasonsMode=failures, ReferenceOptionMode=reference,
            SyntheticCollectionCalls=service.Calls, ActualApiCalls=0,
            ReferenceSourceIsSynthetic=referenceSourceIsSynthetic, ReferenceSourceReads=referenceSource.Reads,
            ReferenceSourceDeletes=referenceSource.Deletes,
            AllTargetsVisible=targetVisibility.All(value => value), TargetVisibilityChecks=targetVisibility.Count,
            // Owned-frame visibility evidence: applied only when exactly one native frame was added by this run.
            NativeBaselineCount=_nativeBaseline.Length, NativeAddedCount=_nativeAddedCount,
            NativeRaiseAttempts=_nativeRaiseAttempts, NativeTopmostApplied=_nativeTopmostApplied,
            OwnedNativeVisibilityApplied=_nativeRaiseAttempts > 0 && _nativeTopmostApplied == _nativeRaiseAttempts,
            TopmostRelease=topmostRelease,
            TargetVisibilityBasis="layout bounds within ScrollView viewport; not pixel-verified",
            PixelVisualReviewRequired=true
        };
        var reportName=failBeforeShow ? "collection-visual-initialization-failure-cleanup.json" :
            failAfterOpen ? "collection-visual-failure-cleanup.json" : quarantine ? "collection-quarantine-visual-final.json" :
            failures ? "collection-failure-reasons-visual-final.json" : details ? "collection-incomplete-details-visual-final.json" :
            reference ? "collection-reference-option-visual-final.json" : "collection-visual-final.json";
        File.WriteAllText(Path.Combine(root, reportName),
            JsonConvert.SerializeObject(report, Formatting.Indented));
        return report;
    }

    /// <summary>
    /// Keeps the exact owned frame above other applications so ReadScreenPixel captures it. Applies HWND_TOPMOST only
    /// when exactly one native frame of this process was added after the run's baseline; never matches by title or type,
    /// so user frames are never changed. The frame is removed with the owned window when it closes.
    /// </summary>
    private static void RaiseOwned(EditorWindow window)
    {
        _nativeRaiseAttempts++;
        if (Application.platform != RuntimePlatform.WindowsEditor)
            throw new InvalidOperationException("OwnedNativeVisibilityUnavailable");
        var added = NativeEditorWindows().Except(_nativeBaseline).ToArray();
        _nativeAddedCount = added.Length;
        if (added.Length != 1 || window == null || !window.name.StartsWith(Prefix, StringComparison.Ordinal))
            throw new InvalidOperationException("OwnedNativeIdentityAmbiguous");
        if (!SetWindowPos(added[0], new IntPtr(-1), 0, 0, 0, 0, 0x0013))
            throw new InvalidOperationException("OwnedNativeVisibilityUnavailable");
        _topmostHandle = added[0];
        _nativeTopmostApplied++;
    }

    /// <summary>
    /// Clears HWND_TOPMOST (HWND_NOTOPMOST = -2, SWP_NOMOVE|SWP_NOSIZE|SWP_NOACTIVATE) before Close, only on the handle
    /// this run raised and only while it is still the single frame added after the baseline. Returns "NotApplied",
    /// "Released", "SkippedNotOwned" or "Failed".
    /// </summary>
    private static string ReleaseTopmost()
    {
        if (_topmostHandle == IntPtr.Zero) return "NotApplied";
        try
        {
            var added = NativeEditorWindows().Except(_nativeBaseline).ToArray();
            if (added.Length != 1 || added[0] != _topmostHandle) return "SkippedNotOwned";
            return SetWindowPos(_topmostHandle, new IntPtr(-2), 0, 0, 0, 0, 0x0013) ? "Released" : "Failed";
        }
        catch { return "Failed"; }
        finally { _topmostHandle = IntPtr.Zero; }
    }

    private static IntPtr[] NativeEditorWindows()
    {
        if (Application.platform != RuntimePlatform.WindowsEditor) return Array.Empty<IntPtr>();
        var process = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        var handles = new System.Collections.Generic.List<IntPtr>();
        NativeWindowCallback callback = (handle, _) =>
        {
            uint owner;
            GetWindowThreadProcessId(handle, out owner);
            if (owner == process) handles.Add(handle);
            return true;
        };
        EnumWindows(callback, IntPtr.Zero);
        return handles.ToArray();
    }

    private delegate bool NativeWindowCallback(IntPtr handle, IntPtr parameter);
    [DllImport("user32.dll")] private static extern bool EnumWindows(NativeWindowCallback callback, IntPtr parameter);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr handle, out uint process);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr handle, IntPtr after, int x, int y, int width, int height, uint flags);

    private static void ReleaseOwned(EditorWindow owned,bool shown)
    {
        if (owned==null) return;
        if (!shown) { UnityEngine.Object.DestroyImmediate(owned); return; }
        try { owned.Close(); }
        finally { if (owned!=null) UnityEngine.Object.DestroyImmediate(owned); }
    }

    /// <summary>Aligns the target's top with the viewport top; ScrollTo only makes it minimally visible.</summary>
    private static void AlignTop(ScrollView scroll, VisualElement target)
    {
        var desired = scroll.scrollOffset.y + target.worldBound.yMin - scroll.contentViewport.worldBound.yMin;
        scroll.scrollOffset = new Vector2(0, Mathf.Clamp(desired, 0, scroll.verticalScroller.highValue));
    }

    /// <summary>Displayed, laid out and fully inside the ScrollView's content viewport (1px tolerance).</summary>
    private static bool InViewport(ScrollView scroll, VisualElement target)
    {
        if (target == null || target.resolvedStyle.display == DisplayStyle.None) return false;
        var viewport = scroll.contentViewport.worldBound;
        var bounds = target.worldBound;
        return bounds.height > 0 && bounds.yMin >= viewport.yMin - 1 && bounds.yMax <= viewport.yMax + 1 &&
               bounds.xMin >= viewport.xMin - 1 && bounds.xMin < viewport.xMax && bounds.xMax <= viewport.xMax + 1;
    }

    /// <summary>Saves current window pixels and checks catalog text plus visibility of the requested diagnostic labels.</summary>
    private static object Capture(TftDataAnalyzerWindow window, string root, string scenario=null,
        System.Collections.Generic.List<bool> visibility=null)
    {
        var rect=window.position;
        var width=(int)rect.width;
        var height=(int)window.rootVisualElement.panel.visualTree.worldBound.height;
        File.WriteAllText(Path.Combine(root,"collection-visual-capture-state.json"),JsonConvert.SerializeObject(new {
            Width=width,Height=height,RootBounds=window.rootVisualElement.worldBound.ToString(),
            PanelBounds=window.rootVisualElement.panel.visualTree.worldBound.ToString(),
            CatalogLabel=window.rootVisualElement.Q<Label>("collection-catalog").text
        },Formatting.Indented));
        var image = new Texture2D(width, height, TextureFormat.RGB24, false);
        try
        {
            image.SetPixels(InternalEditorUtility.ReadScreenPixel(new Vector2(rect.x, rect.y), width, height));
            image.Apply();
            var path=Path.Combine(root, "collection-window-"+width+
                (scenario==null ? "" : scenario=="reasons" ? "-failure-reasons" : scenario=="details" ? "-incomplete-details" :
                 scenario=="reference" ? "-reference-option" : scenario=="reference-result" ? "-reference-result" :
                 "-quarantine-"+scenario)+".png");
            File.WriteAllBytes(path,image.EncodeToPNG());
            var footer=window.rootVisualElement.Q<Label>("historical-data-disclaimer");
            var scroll=window.rootVisualElement.Q<ScrollView>("collection-scroll");
            // Reference captures record whether their target lies inside the ScrollView viewport.
            var targetElements=scenario=="reference" ? new VisualElement[] {
                    window.rootVisualElement.Q<Toggle>("collection-save-reference"),
                    window.rootVisualElement.Q<Label>("collection-reference-guidance") } :
                scenario=="reference-result" ? new VisualElement[] { window.rootVisualElement.Q<Label>("collection-reference-counts") } :
                new VisualElement[0];
            bool? targetVisible=targetElements.Length==0 ? (bool?)null : targetElements.All(element => InViewport(scroll, element));
            var targetBounds=targetElements.Select(element => element==null ? null : element.worldBound.ToString()).ToArray();
            if (visibility!=null && targetVisible.HasValue) visibility.Add(targetVisible.Value);
            var catalogText=window.rootVisualElement.Q<Label>("collection-catalog").text;
            if (!catalogText.Contains("원본 게임 버전"))
                throw new InvalidOperationException("The selected catalog was not rendered.");
            var diagnostic=window.rootVisualElement.Q<Label>("collection-scan-limit");
            var reasons=window.rootVisualElement.Q<Label>("collection-failure-reasons");
            if (scenario=="reasons")
            {
                foreach (var expected in new[] {"지원하지 않는 데이터 버전 1", "게임 버전 확인 불가 1", "증강 정보 확인 실패 1",
                    "기타 경기 형식 오류 1", "API 오류 1", "저장·처리 오류 1"})
                    if (!reasons.text.Contains(expected)) throw new InvalidOperationException("Failure category was not rendered.");
                if (reasons.worldBound.yMin<0 || reasons.worldBound.yMax>height)
                    throw new InvalidOperationException("Failure categories were not visible.");
            }
            else if (scenario=="reference-result")
            {
                var line=window.rootVisualElement.Q<Label>("collection-reference-counts");
                if (!line.text.Contains("저장 2") || !line.text.Contains("reference_augments_present 3"))
                    throw new InvalidOperationException("Reference result line was not rendered.");
            }
            else if (scenario=="reference")
            {
                var toggle=window.rootVisualElement.Q<Toggle>("collection-save-reference");
                var guidance=window.rootVisualElement.Q<Label>("collection-reference-guidance");
                var line=window.rootVisualElement.Q<Label>("collection-reference-counts");
                if (!toggle.value || toggle.label!="패치 미확인 경기를 참고 기록으로 저장(확정 통계와 분리)" ||
                    !guidance.text.Contains("사전 중복 제외") || !line.text.Contains("저장 2") || !line.text.Contains("reference_augments_present 3") ||
                    toggle.worldBound.yMin<0 || toggle.worldBound.yMax>height)
                    throw new InvalidOperationException("Reference option was not rendered.");
            }
            else if (scenario!=null && scenario!="details")
            {
                var expected=scenario=="saved" ? "보고서 저장됨" : scenario=="failed" ? "보고서 저장 실패" : "상한 도달로 일부 누락";
                if (!diagnostic.text.Contains("격리 2") || !diagnostic.text.Contains(expected) || diagnostic.worldBound.yMax>height)
                    throw new InvalidOperationException("Quarantine state was not visible.");
            }
            return new { Path=path, Width=width, Height=height,
                CatalogLabel=catalogText,
                QuarantineLabel=diagnostic.text, QuarantineBounds=diagnostic.worldBound.ToString(),
                FailureReasonsLabel=reasons.text, FailureReasonsBounds=reasons.worldBound.ToString(),
                TargetVisible=targetVisible, TargetBounds=targetBounds,
                ViewportBounds=scroll.contentViewport.worldBound.ToString(), ScrollOffset=scroll.scrollOffset.ToString(),
                ReferenceOption=window.rootVisualElement.Q<Toggle>("collection-save-reference").value,
                ReferenceLine=window.rootVisualElement.Q<Label>("collection-reference-counts").text,
                ReferenceLineBounds=window.rootVisualElement.Q<Label>("collection-reference-counts").worldBound.ToString(),
                FooterBounds=footer.worldBound.ToString(), ScrollMaximum=scroll.verticalScroller.highValue,
                FooterVisible=footer.worldBound.yMax<=height };
        }
        finally { UnityEngine.Object.DestroyImmediate(image); }
    }

    /// <summary>Synthetic reference source for the window; the collection tab never expands the reference section.</summary>
    private sealed class NoReferenceStore : IReferenceSource
    {
        internal int Reads, Deletes;
        public ReferenceReadResult Read(CancellationToken token)
        { Reads++; throw new InvalidOperationException("Collection visual validation never reads reference records."); }
        public ReferenceDeleteResult DeleteAll(CancellationToken token)
        { Deletes++; throw new InvalidOperationException("Collection visual validation never deletes reference records."); }
    }

    private sealed class OfflineStatus : ICollectionService
    {
        private readonly bool _quarantine;
        private readonly bool _failures;
        private readonly bool _reference;
        internal string Scenario;
        internal int Calls;
        /// <summary>Enables only the synthetic collection mode selected for this isolated validation host.</summary>
        internal OfflineStatus(bool quarantine=false, bool failures=false, bool reference=false)
        { _quarantine=quarantine; _failures=failures; _reference=reference; }
        public bool ApiKeyConfigured=>_quarantine || _failures || _reference;
        public bool SeedConfigured=>_quarantine || _failures || _reference;
        /// <summary>Returns fabricated numeric failure or quarantine outcomes without reading credentials or sending requests.</summary>
        public Task<MatchCollectionSummary> CollectAsync(StaticCatalog catalog,MatchCollectionRequest request,
            IProgress<CollectionProgress> progress,CancellationToken token)
        {
            if (!_quarantine && !_failures && !_reference) throw new InvalidOperationException("Visual validation never collects.");
            if (_reference && !request.SaveReference) throw new InvalidOperationException("Reference flag was not forwarded.");
            Calls++;
            // The summary constructor is internal; reflection supplies only fabricated numeric status to this isolated UI host.
            // Reflection does not apply optional defaults, so the six reference arguments are always passed explicitly.
            var noReference = new object[] {0,0,0,null,0,ReferenceLatchReason.None};
            var arguments = _failures ? new object[] {6,5,0,0,0,6,false,1,false,0,null,0,false,false,false,1,1,1,1,1,0,0,0,0} :
                _reference ? new object[] {5,5,1,0,0,4,false,1,false,0,null,0,false,false,false,0,0,4,0,0,0,0,0,0} :
                new object[] {3,3,1,0,2,0,false,1,false,0,null,2,Scenario!="failed",Scenario=="failed",Scenario=="truncated",0,0,0,0,0,0,0,0,0};
            var reference = _reference ? new object[] {2,1,0,new System.Collections.Generic.Dictionary<string,int>
                { ["reference_augments_present"]=3 },0,ReferenceLatchReason.None} : noReference;
            var result = (MatchCollectionSummary)Activator.CreateInstance(typeof(MatchCollectionSummary),
                BindingFlags.Instance | BindingFlags.NonPublic, null, arguments.Concat(reference).ToArray(), null);
            return Task.FromResult(result);
        }
    }
}
