using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using TFTAnalyzer.Analytics;
using TFTAnalyzer.Editor.Persistence;
using TFTAnalyzer.Editor.Reference;
using TFTAnalyzer.Editor.RiotApi;
using TFTAnalyzer.Editor.UI.Analysis;
using TFTAnalyzer.Tests.Reference.SeparationControls;
using UnityEngine;

namespace TFTAnalyzer.Tests.Reference
{
    /// <summary>TODO 6: two-way IL separation between the normal statistics path and the reference path.</summary>
    public sealed class ReferenceSeparationTests
    {
        private const string ReferenceNamespace = "TFTAnalyzer.Editor.Reference";

        private static readonly Type[] NormalTypes =
        {
            typeof(AnalysisService), typeof(AnalysisViewModel), typeof(AggregateBuilder), typeof(AggregateStore),
            typeof(AnalysisCsvExporter), typeof(ObservationStore), typeof(ObservationJson), typeof(IncompleteMatchStore)
        };

        private static readonly Type[] ForbiddenForReference =
        {
            typeof(ObservationStore), typeof(ObservationJson), typeof(AggregateStore), typeof(AggregateBuilder),
            typeof(AnalysisCsvExporter), typeof(IncompleteMatchStore), typeof(AnonymousMatchObservation),
            typeof(MetricPresentation), typeof(MetricPolicy), typeof(MetricRowViewModel), typeof(AnalysisFilters),
            typeof(AggregateSnapshot), typeof(ScopeAggregate), typeof(PresentedRatio), typeof(MetricVisibility), typeof(AnalysisSnapshot),
            typeof(AggregateGenerationLimitException), typeof(AggregateMetric), typeof(PairwiseMetric)
        };

        private static readonly Func<MemberInfo, bool> ReferenceRule = IlReferenceScanner.Rule(type => ForbiddenForReference.Contains(type));
        private static readonly Func<MemberInfo, bool> NormalRule = IlReferenceScanner.Rule(type => type.Namespace == ReferenceNamespace);

        private static Type[] ReferenceTypes() => typeof(ReferenceMatchReader).Assembly.GetTypes()
            .Where(type => type.Namespace == ReferenceNamespace).SelectMany(IlReferenceScanner.WithNested).Distinct().ToArray();

        private static string[] Scan(IEnumerable<Type> roots, Func<MemberInfo, bool> rule) => roots
            .SelectMany(IlReferenceScanner.WithNested).Distinct().SelectMany(type => IlReferenceScanner.Violations(type, rule)).ToArray();

        [Test]
        public void NormalPathTypesNeverReferenceAnyReferenceType()
        {
            var scanned = NormalTypes.SelectMany(IlReferenceScanner.WithNested).ToArray();
            Assert.That(scanned.Any(type => type.Name.Contains(">d__")), Is.True, "Async state machines are scanned.");
            Assert.That(scanned.Any(type => type.Name.Contains("<>c")), Is.True, "Lambda closures are scanned.");
            Assert.That(Scan(NormalTypes, NormalRule), Is.Empty);
        }

        [Test]
        public void ReferenceTypesNeverReferenceNormalStoresAggregatesOrCsvInputs()
        {
            var types = ReferenceTypes();
            foreach (var expected in new[] { typeof(ReferenceMatchReader), typeof(ReferenceMatchRecord), typeof(ReferenceMatchJson),
                         typeof(ReferenceMatchStore), typeof(ReferenceWriteSession), typeof(ReferenceAggregator), typeof(ReferenceNameBinder) })
                Assert.That(types, Does.Contain(expected));
            Assert.That(types.Any(type => type.Name.Contains("<>c")), Is.True, "Compiler-generated closures are scanned.");
            Assert.That(types.SelectMany(type => IlReferenceScanner.Violations(type, ReferenceRule)).ToArray(), Is.Empty);
        }

        [Test]
        public void StoreAndSessionNeverTakeTheSharedGate()
        {
            var gateRule = IlReferenceScanner.Rule(type => type == typeof(TFTAnalyzer.Editor.UI.AnalyzerStoreOperations));
            Assert.That(Scan(new[] { typeof(ReferenceMatchStore), typeof(ReferenceWriteSession), typeof(ReferenceStoreSource) }, gateRule), Is.Empty,
                "The gate is taken once by the caller; the store itself never acquires it.");
            Assert.That(Scan(new[] { typeof(ReferenceAnalysisViewModel) }, gateRule), Is.Not.Empty, "Positive control: the view model owns the gate call.");
        }

        [Test]
        public void RecordTypesHaveOnlyAllowlistedMembers()
        {
            const BindingFlags all = IlReferenceScanner.All;
            Assert.That(typeof(ReferenceMatchRecord).GetProperties(all).Select(p => p.Name),
                Is.EquivalentTo(new[] { "Key", "Set", "Queue", "Region", "TierBucket", "DataVersion", "PlayedDayUtc", "Participants" }));
            Assert.That(typeof(ReferenceParticipant).GetProperties(all).Select(p => p.Name), Is.EquivalentTo(new[] { "Placement", "Units", "Traits" }));
            Assert.That(typeof(ReferenceUnit).GetProperties(all).Select(p => p.Name), Is.EquivalentTo(new[] { "Id", "Tier", "Items" }));
            Assert.That(typeof(ReferenceTrait).GetProperties(all).Select(p => p.Name), Is.EquivalentTo(new[] { "Id", "Tier" }));
            foreach (var type in new[] { typeof(ReferenceMatchRecord), typeof(ReferenceParticipant), typeof(ReferenceUnit), typeof(ReferenceTrait) })
                foreach (var member in type.GetMembers(all))
                {
                    var name = member.Name.ToLowerInvariant().Replace("_", "");
                    foreach (var forbidden in new[] { "augment", "gameversion", "matchid", "puuid", "lastround", "catalog", "riotid" })
                        Assert.That(name, Does.Not.Contain(forbidden), type.Name + "." + member.Name);
                }
            Assert.That(UnapprovedFields(typeof(ReferenceMatchRecord), "SchemaVersion", "MaxUnits", "MaxTraits", "MaxItems",
                "EarliestDayUtc", "EndDayUtc", "StaticId", "KeyPattern", "DayPattern"), Is.Empty);
            Assert.That(UnapprovedFields(typeof(ReferenceParticipant)), Is.Empty);
            Assert.That(UnapprovedFields(typeof(ReferenceUnit)), Is.Empty);
            Assert.That(UnapprovedFields(typeof(ReferenceTrait)), Is.Empty);
        }

        /// <summary>
        /// Fields other than the compiler backing fields of the type's own properties and the explicitly approved
        /// storage fields (constants, limits, validation patterns).
        /// </summary>
        private static string[] UnapprovedFields(Type type, params string[] approved)
        {
            var backing = new HashSet<string>(type.GetProperties(IlReferenceScanner.All).Select(p => "<" + p.Name + ">k__BackingField"),
                StringComparer.Ordinal);
            return type.GetFields(IlReferenceScanner.All).Select(f => f.Name)
                .Where(name => !backing.Contains(name) && !approved.Contains(name, StringComparer.Ordinal))
                .OrderBy(name => name, StringComparer.Ordinal).ToArray();
        }

        [Test]
        public void FieldAllowlistRejectsAnUnapprovedDataField()
        {
            Assert.That(UnapprovedFields(typeof(RecordWithExtraField)), Is.EqualTo(new[] { "_playerName" }));
            Assert.That(UnapprovedFields(typeof(RecordWithExtraField), "_playerName"), Is.Empty, "Explicit approval is honored.");
        }

        [Test]
        public void ReferenceTypesLiveOnlyInTheEditorOnlyAssembly()
        {
            var assembly = typeof(MatchCollectionService).Assembly;
            Assert.That(assembly.GetName().Name, Is.EqualTo("TFTAnalyzer.Editor"));
            Assert.That(ReferenceTypes().All(type => type.Assembly == assembly), Is.True);
            Assert.That(typeof(AnonymousMatchObservation).Assembly.GetTypes().Any(type => type.Namespace == ReferenceNamespace), Is.False,
                "Core never contains reference types.");
            var asmdef = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "TFTAnalyzer/Editor/TFTAnalyzer.Editor.asmdef")));
            Assert.That(asmdef["includePlatforms"].Select(value => (string)value), Is.EqualTo(new[] { "Editor" }));
        }

        [TestCase(typeof(ConstructsObservationStore), false)]
        [TestCase(typeof(CallsObservationJson), false)]
        [TestCase(typeof(BuildsCsvInputRows), false)]
        [TestCase(typeof(ConstructsMetricPolicy), false)]
        [TestCase(typeof(ClosureReferencesAggregateBuilder), true)]
        [TestCase(typeof(AsyncConstructsIncompleteStore), true)]
        [TestCase(typeof(GenericArgumentOnly), false)]
        [TestCase(typeof(LocalVariableOnly), false)]
        [TestCase(typeof(GenericArgumentOnlyInClosure), true)]
        [TestCase(typeof(CatchClauseOnly), false)]
        [TestCase(typeof(UsesAggregateMetricOnly), false)]
        [TestCase(typeof(UsesPairwiseMetricOnly), false)]
        public void ScannerCatchesEachForbiddenReferenceShape(Type control, bool onlyInGeneratedTypes)
        {
            Assert.That(Scan(new[] { control }, ReferenceRule), Is.Not.Empty, control.Name);
            if (onlyInGeneratedTypes)
                Assert.That(IlReferenceScanner.Violations(control, ReferenceRule), Is.Empty,
                    "The reference lives only in a compiler-generated nested type, so recursion is what finds it.");
        }

        [Test]
        public void ScannerCatchesNormalToReferenceInsideAsyncAndHasNoFalsePositive()
        {
            Assert.That(Scan(new[] { typeof(AsyncOpensReferenceStore) }, NormalRule), Is.Not.Empty);
            Assert.That(IlReferenceScanner.Violations(typeof(AsyncOpensReferenceStore), NormalRule), Is.Empty);
            Assert.That(Scan(new[] { typeof(CleanControl) }, ReferenceRule), Is.Empty);
            Assert.That(Scan(new[] { typeof(CleanControl) }, NormalRule), Is.Empty);
        }
    }
}

namespace TFTAnalyzer.Tests.Reference.SeparationControls
{
    // Test-only violators; never executed. Each shows one way a forbidden dependency could appear.
    internal sealed class ConstructsObservationStore { internal object Make(AnalyzerStorePaths paths) => new ObservationStore(paths); }
    internal static class CallsObservationJson { internal static string Encode() => ObservationJson.Serialize(null); }
    internal sealed class BuildsCsvInputRows { internal object Make() => new List<MetricRowViewModel>(); }
    internal sealed class ConstructsMetricPolicy { internal object Make() => new MetricPolicy(); }
    internal sealed class ClosureReferencesAggregateBuilder { internal Func<Type> Make(int seed) => () => seed > 0 ? typeof(AggregateBuilder) : null; }
    internal sealed class AsyncConstructsIncompleteStore
    {
        internal async Task<object> Make(AnalyzerStorePaths paths) { await Task.Yield(); return new IncompleteMatchStore(paths); }
    }
    internal sealed class AsyncOpensReferenceStore
    {
        internal async Task<object> Make(AnalyzerStorePaths paths) { await Task.Yield(); return new ReferenceMatchStore(paths); }
    }
    internal sealed class CleanControl { internal int Add(int left, int right) => left + right; }
    // The forbidden type appears only as a catch clause type (no exception variable, so no local).
    internal sealed class CatchClauseOnly
    {
        internal int Make(string text)
        {
            try { return int.Parse(text); }
            catch (AggregateGenerationLimitException) { return 0; }
        }
    }
    internal sealed class UsesAggregateMetricOnly { internal Type Make() => typeof(AggregateMetric); }
    internal sealed class UsesPairwiseMetricOnly { internal Type Make() => typeof(PairwiseMetric); }
    // A record-shaped type with an allowlisted property plus an unapproved data field.
    internal sealed class RecordWithExtraField
    {
#pragma warning disable 0169, 0649
        private string _playerName;
#pragma warning restore 0169, 0649
        internal string Id { get; }
    }
    // The forbidden type appears only as a generic method argument (not in its return or parameter types).
    internal sealed class GenericArgumentOnly
    {
        internal int Make() => Count<MetricRowViewModel>();
        private static int Count<T>() => 0;
    }
    // The forbidden type appears only in a local variable signature.
    internal sealed class LocalVariableOnly
    {
        internal object Make()
        {
            AnalysisSnapshot snapshot = null;
            return snapshot;
        }
    }
    internal sealed class GenericArgumentOnlyInClosure
    {
        internal Func<int> Make(int seed) => () => seed + Count<MetricVisibility>();
        private static int Count<T>() => 0;
    }
}
