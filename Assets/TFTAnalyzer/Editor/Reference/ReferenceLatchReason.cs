namespace TFTAnalyzer.Editor.Reference
{
    /// <summary>First cause that stopped reference saving for the rest of one collection run.</summary>
    public enum ReferenceLatchReason { None, Corrupt, KeyUnavailable, Unavailable, IoFailed }
}
