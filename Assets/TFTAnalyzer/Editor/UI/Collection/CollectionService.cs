using System;
using System.Threading;
using System.Threading.Tasks;
using TFTAnalyzer.Domain;
using TFTAnalyzer.Editor.Persistence;
using TFTAnalyzer.Editor.Reference;
using TFTAnalyzer.Editor.RiotApi;
using UnityEditor;

namespace TFTAnalyzer.Editor.UI.Collection
{
    public sealed class CollectionService : ICollectionService
    {
        private readonly ObservationStore _store;
        private readonly IRiotApiKeyProvider _keys;
        private readonly EnvironmentSeedPuuidProvider _seeds;
        private readonly RiotApiClient _client;
        private readonly ReferenceMatchStore _reference;

        public CollectionService(ObservationStore store, IRiotApiKeyProvider keys = null,
            EnvironmentSeedPuuidProvider seeds = null, RiotApiClient client = null)
            : this(store, keys, seeds, client, null) { }

        /// <summary>Injects the separate reference store for tests; by default it derives from the observation store root.</summary>
        internal CollectionService(ObservationStore store, IRiotApiKeyProvider keys, EnvironmentSeedPuuidProvider seeds,
            RiotApiClient client, ReferenceMatchStore reference)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _keys = keys ?? new EnvironmentRiotApiKeyProvider();
            _seeds = seeds ?? new EnvironmentSeedPuuidProvider();
            // One client retains quota state across repeated, manually approved collection runs.
            _client = client ?? new RiotApiClient(_keys);
            _reference = reference ?? new ReferenceMatchStore(_store.Paths);
        }

        public bool ApiKeyConfigured
        {
            get { try { return _keys.IsConfigured; } catch { return false; } }
        }

        public bool SeedConfigured
        {
            get { try { return _seeds.GetSeeds().Count > 0; } catch { return false; } }
        }

        public Task<MatchCollectionSummary> CollectAsync(StaticCatalog catalog, MatchCollectionRequest request,
            IProgress<CollectionProgress> progress, CancellationToken token)
        {
            var index = AssetDatabase.LoadAssetAtPath<CatalogIndex>(StaticCatalogPaths.CatalogIndexAssetPath);
            var incomplete = new IncompleteMatchStore(_store.Paths);
            return AnalyzerStoreOperations.Shared.RunAsync(() => RunAsync(catalog, request, progress, index, incomplete, token), token);
        }

        /// <summary>
        /// Runs inside the already held store gate. The reference session is opened on a worker thread (bounded recovery
        /// must not block the Editor) and is always closed when the run ends, is cancelled or throws.
        /// </summary>
        private async Task<MatchCollectionSummary> RunAsync(StaticCatalog catalog, MatchCollectionRequest request,
            IProgress<CollectionProgress> progress, CatalogIndex index, IncompleteMatchStore incomplete, CancellationToken token)
        {
            ReferenceWriteSession session = null;
            try
            {
                if (request != null && request.SaveReference)
                {
                    // A cancelled open leaves no session; the collection run below then reports the cancellation.
                    try { session = await Task.Run(() => _reference.OpenSession(token)); }
                    catch (OperationCanceledException) when (token.IsCancellationRequested) { session = null; }
                }
                return await new MatchCollectionService(catalog, _store, _client, _seeds, null,
                    (result, identity, cancellation) => incomplete.Save(result, index, identity, cancellation),
                    () => new ReferenceMatchReader(), session == null ? null :
                        (Func<ReferenceMatchRecord, string, CancellationToken, ReferenceSaveResult>)session.Save)
                    .CollectAsync(request, progress, token);
            }
            finally { session?.Dispose(); }
        }
    }
}
