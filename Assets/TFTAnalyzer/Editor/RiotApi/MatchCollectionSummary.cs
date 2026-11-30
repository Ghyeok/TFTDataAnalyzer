using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using TFTAnalyzer.Editor.Reference;

namespace TFTAnalyzer.Editor.RiotApi
{
    /// <summary>Immutable numeric outcome; no request identifiers, payloads, exceptions or credentials are retained.</summary>
    public sealed class MatchCollectionSummary
    {
        public int Requested { get; }
        public int Fetched { get; }
        public int Stored { get; }
        public int Duplicate { get; }
        public int Filtered { get; }
        public int Failed { get; }
        public int FailedUnsupportedVersion { get; }
        public int FailedGameVersion { get; }
        public int FailedAugments { get; }
        public int FailedPayload { get; }
        public int FailedApi { get; }
        public int FailedProcessing { get; }
        public int IncompleteSaved { get; }
        public int IncompleteDuplicate { get; }
        public int IncompleteFailed { get; }
        public int IncompleteFull { get; }
        public int ReferenceSaved { get; }
        public int ReferenceDuplicate { get; }
        public int ReferenceFull { get; }
        /// <summary>Total rejected reference candidates; per-code counts are in <see cref="ReferenceRejectedByReason"/>.</summary>
        public int ReferenceRejected { get; }
        public IReadOnlyDictionary<string, int> ReferenceRejectedByReason { get; }
        public int ReferenceFailed { get; }
        public ReferenceLatchReason ReferenceLatchReason { get; }
        public bool Cancelled { get; }
        public int IdPages { get; }
        public bool ScanLimitReached { get; }
        public int StatusCode { get; }
        public DateTimeOffset? RetryAfterUtc { get; }
        public int Quarantined { get; }
        public bool QuarantineReportSaved { get; }
        public bool QuarantineReportFailed { get; }
        public bool QuarantineReportTruncated { get; }

        /// <summary>Copies only counters and allowlisted HTTP status from private run state.</summary>
        internal MatchCollectionSummary(int requested, int fetched, int stored, int duplicate, int filtered, int failed,
            bool cancelled, int idPages, bool scanLimitReached, int statusCode, DateTimeOffset? retryAfterUtc,
            int quarantined = 0, bool quarantineReportSaved = false, bool quarantineReportFailed = false,
            bool quarantineReportTruncated = false, int failedUnsupportedVersion = 0, int failedGameVersion = 0,
            int failedAugments = 0, int failedPayload = 0, int failedApi = 0,
            int incompleteSaved = 0, int incompleteDuplicate = 0, int incompleteFailed = 0, int incompleteFull = 0,
            int referenceSaved = 0, int referenceDuplicate = 0, int referenceFull = 0,
            IReadOnlyDictionary<string, int> referenceRejected = null, int referenceFailed = 0,
            ReferenceLatchReason referenceLatchReason = ReferenceLatchReason.None)
        {
            var classified = (long)failedUnsupportedVersion + failedGameVersion + failedAugments + failedPayload + failedApi;
            if (failed < 0 || failedUnsupportedVersion < 0 || failedGameVersion < 0 || failedAugments < 0 ||
                failedPayload < 0 || failedApi < 0 || classified > failed) throw new ArgumentOutOfRangeException(nameof(failed));
            if (incompleteSaved < 0 || incompleteDuplicate < 0 || incompleteFailed < 0 || incompleteFull < 0)
                throw new ArgumentOutOfRangeException(nameof(incompleteSaved));
            var rejected = new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach (var pair in referenceRejected ?? new Dictionary<string, int>())
            {
                if (pair.Value < 0 || !ReferenceRejectReason.All.Contains(pair.Key)) throw new ArgumentOutOfRangeException(nameof(referenceRejected));
                if (pair.Value > 0) rejected.Add(pair.Key, pair.Value);
            }
            if (referenceSaved < 0 || referenceDuplicate < 0 || referenceFull < 0 || referenceFailed < 0 ||
                !Enum.IsDefined(typeof(ReferenceLatchReason), referenceLatchReason))
                throw new ArgumentOutOfRangeException(nameof(referenceSaved));
            ReferenceSaved = referenceSaved; ReferenceDuplicate = referenceDuplicate; ReferenceFull = referenceFull;
            ReferenceRejectedByReason = new ReadOnlyDictionary<string, int>(rejected);
            ReferenceRejected = rejected.Values.Sum();
            ReferenceFailed = referenceFailed; ReferenceLatchReason = referenceLatchReason;
            IncompleteSaved = incompleteSaved; IncompleteDuplicate = incompleteDuplicate;
            IncompleteFailed = incompleteFailed; IncompleteFull = incompleteFull;
            FailedUnsupportedVersion = failedUnsupportedVersion; FailedGameVersion = failedGameVersion;
            FailedAugments = failedAugments; FailedPayload = failedPayload; FailedApi = failedApi;
            FailedProcessing = failed - (int)classified;
            Requested = requested; Fetched = fetched; Stored = stored; Duplicate = duplicate;
            Filtered = filtered; Failed = failed; Cancelled = cancelled; IdPages = idPages;
            ScanLimitReached = scanLimitReached; StatusCode = statusCode; RetryAfterUtc = retryAfterUtc;
            Quarantined = quarantined; QuarantineReportSaved = quarantineReportSaved;
            QuarantineReportFailed = quarantineReportFailed; QuarantineReportTruncated = quarantineReportTruncated;
        }
    }

    /// <summary>Progress exposes only an immutable nonidentifying snapshot.</summary>
    public sealed class CollectionProgress
    {
        public MatchCollectionSummary Summary { get; }
        /// <summary>Captures one run-state snapshot without exposing mutable state.</summary>
        internal CollectionProgress(MatchCollectionSummary summary) { Summary = summary; }
    }
}
