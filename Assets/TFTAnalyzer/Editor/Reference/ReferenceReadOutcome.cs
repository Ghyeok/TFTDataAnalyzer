using System.Collections.Generic;

namespace TFTAnalyzer.Editor.Reference
{
    /// <summary>Fixed reference rejection codes; reader order 1..15 plus the capture-level unreadable code.</summary>
    internal static class ReferenceRejectReason
    {
        internal const string PayloadInvalid = "reference_payload_invalid";
        internal const string IdentityMismatch = "reference_identity_mismatch";
        internal const string QueueMismatch = "reference_queue_mismatch";
        internal const string AugmentsPresent = "reference_augments_present";
        internal const string GameVersionInvalid = "reference_game_version_invalid";
        internal const string ReleaseExtractable = "reference_release_extractable";
        internal const string DataVersionUnsupported = "reference_data_version_unsupported";
        internal const string SetInvalid = "reference_set_invalid";
        internal const string ParticipantsInvalid = "reference_participants_invalid";
        internal const string BoardInvalid = "reference_board_invalid";
        internal const string LimitsExceeded = "reference_limits_exceeded";
        internal const string TierOutOfRange = "reference_tier_out_of_range";
        internal const string StaticIdInvalid = "reference_static_id_invalid";
        internal const string DateInvalid = "reference_date_invalid";
        internal const string RecordTooLarge = "reference_record_too_large";
        internal const string InputUnreadable = "reference_input_unreadable";

        internal static readonly IReadOnlyList<string> All = new[]
        {
            PayloadInvalid, IdentityMismatch, QueueMismatch, AugmentsPresent, GameVersionInvalid, ReleaseExtractable,
            DataVersionUnsupported, SetInvalid, ParticipantsInvalid, BoardInvalid, LimitsExceeded, TierOutOfRange,
            StaticIdInvalid, DateInvalid, RecordTooLarge, InputUnreadable
        };
    }

    /// <summary>Either one accepted keyless record or one fixed reason; never an exception message or raw fragment.</summary>
    internal sealed class ReferenceReadOutcome
    {
        internal ReferenceMatchRecord Record { get; }
        internal string ReasonCode { get; }
        internal bool IsAccepted => Record != null;

        private ReferenceReadOutcome(ReferenceMatchRecord record, string reasonCode) { Record = record; ReasonCode = reasonCode; }

        /// <summary>Wraps a validated record produced by the reader.</summary>
        internal static ReferenceReadOutcome Accepted(ReferenceMatchRecord record) =>
            new ReferenceReadOutcome(record ?? throw new System.ArgumentNullException(nameof(record)), null);

        /// <summary>Wraps one allowlisted reason code.</summary>
        internal static ReferenceReadOutcome Rejected(string reasonCode)
        {
            foreach (var code in ReferenceRejectReason.All)
                if (code == reasonCode) return new ReferenceReadOutcome(null, code);
            throw new System.ArgumentException("reference_reason_invalid");
        }
    }
}
