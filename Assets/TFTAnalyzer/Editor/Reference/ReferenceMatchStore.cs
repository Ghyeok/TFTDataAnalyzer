using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using TFTAnalyzer.Editor.Persistence;

namespace TFTAnalyzer.Editor.Reference
{
    internal enum ReferenceSaveResult { Saved, Duplicate, Full, Unavailable, Corrupt, KeyUnavailable, Failed }
    public enum ReferenceReadStatus { Empty, Ready, Corrupt, Unavailable, Failed }
    public enum ReferenceDeleteResult { Deleted, Unavailable, Failed, DeletedWithCleanupFailure }

    /// <summary>All complete records, or a status without partial results. Public only as an opaque source result.</summary>
    public sealed class ReferenceReadResult
    {
        internal ReferenceReadStatus Status { get; }
        /// <summary>False when records exist without a valid key: readable, but saving is refused.</summary>
        internal bool KeyAvailable { get; }
        internal IReadOnlyList<ReferenceMatchRecord> Records { get; }

        internal ReferenceReadResult(ReferenceReadStatus status, bool keyAvailable, IReadOnlyList<ReferenceMatchRecord> records)
        {
            Status = status; KeyAvailable = keyAvailable;
            Records = Array.AsReadOnly(records == null ? Array.Empty<ReferenceMatchRecord>() : System.Linq.Enumerable.ToArray(records));
        }
    }

    /// <summary>
    /// Physically separate NDJSON store under the analyzer root. Every file operation holds reference.lock only
    /// for its own duration; the caller serializes in-process access through the shared store gate.
    /// </summary>
    internal sealed class ReferenceMatchStore
    {
        internal const int MaxRecords = 2000;
        internal const long MaxFileBytes = 64L * 1024 * 1024;
        internal const int MaxTailBytes = 64 * 1024;
        private const int KeyLength = 32;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private readonly AnalyzerStorePaths _paths;
        private readonly Action<Stream, byte[]> _write;
        private readonly Action<Stream, long> _restore;
        private readonly Func<string, FileStream> _openLock;
        private readonly Func<string, Stream> _openGeneration;
        private int _activeSessions;

        internal string DirectoryPath => Path.Combine(_paths.RootDirectory, "reference");
        private string RecordsPath => Path.Combine(DirectoryPath, "reference-matches.ndjson");
        private string KeyPath => Path.Combine(DirectoryPath, "reference.key");
        private string KeyTempPath => Path.Combine(DirectoryPath, "reference.key.tmp");
        private string LockPath => Path.Combine(DirectoryPath, "reference.lock");
        /// <summary>Open write sessions; closing a session decrements it.</summary>
        internal int ActiveSessions => Volatile.Read(ref _activeSessions);

        /// <summary>Write/restore/lock-open/generation-read hooks exist only for deterministic failure tests.</summary>
        internal ReferenceMatchStore(AnalyzerStorePaths paths, Action<Stream, byte[]> write = null, Action<Stream, long> restore = null,
            Func<string, FileStream> openLock = null, Func<string, Stream> openGeneration = null)
        {
            _paths = paths ?? throw new ArgumentNullException(nameof(paths));
            _write = write ?? ((stream, bytes) => stream.Write(bytes, 0, bytes.Length));
            _restore = restore ?? ((stream, length) => { stream.SetLength(length); stream.Flush(); ((FileStream)stream).Flush(true); });
            _openLock = openLock ?? (path => new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None));
            _openGeneration = openGeneration ?? (path => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read));
        }

        /// <summary>Lowercase hex HMAC-SHA256 of the match ID; the ID itself never leaves memory.</summary>
        internal static string MatchKey(byte[] key, string matchId)
        {
            using (var hmac = new HMACSHA256(key))
            {
                var digest = hmac.ComputeHash(Utf8.GetBytes("reference-match-v1|" + matchId));
                var text = new StringBuilder(digest.Length * 2);
                foreach (var value in digest) text.Append(value.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
                return text.ToString();
            }
        }

        /// <summary>
        /// Recovers once into memory. Without a reference directory it opens an empty session and creates nothing.
        /// Throws only <see cref="OperationCanceledException"/> when <paramref name="token"/> is cancelled (no session is
        /// left open); every other failure yields a session whose every save returns that status.
        /// </summary>
        internal ReferenceWriteSession OpenSession(CancellationToken token = default(CancellationToken))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if (!PrepareExisting()) return new ReferenceWriteSession(this, null, new Recovered(), null);
                using (var lease = Lease())
                {
                    if (lease == null) return new ReferenceWriteSession(this, ReferenceSaveResult.Unavailable, null, null);
                    var recovered = Recover(true, false, token);
                    if (recovered == null) return new ReferenceWriteSession(this, ReferenceSaveResult.Corrupt, null, null);
                    var key = ReadKey();
                    if (recovered.Count > 0 && key == null) return new ReferenceWriteSession(this, ReferenceSaveResult.KeyUnavailable, null, null);
                    // Read the generation before creating the session: a failure here must not leave an open session
                    // (ActiveSessions) or uncleared key bytes behind the Failed session returned below.
                    FileGeneration generation;
                    try { generation = ReadGeneration(); }
                    catch { if (key != null) Array.Clear(key, 0, key.Length); throw; }
                    var session = new ReferenceWriteSession(this, null, recovered, key);
                    session.Generation = generation;
                    return session;
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch { return new ReferenceWriteSession(this, ReferenceSaveResult.Failed, null, null); }
        }

        /// <summary>Reads every complete record after tail recovery; corrupt complete lines reject the whole read.</summary>
        internal ReferenceReadResult ReadAll(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if (!PrepareExisting()) return new ReferenceReadResult(ReferenceReadStatus.Empty, false, null);
                using (var lease = Lease())
                {
                    if (lease == null) return new ReferenceReadResult(ReferenceReadStatus.Unavailable, false, null);
                    var recovered = Recover(true, true, token);
                    if (recovered == null) return new ReferenceReadResult(ReferenceReadStatus.Corrupt, false, null);
                    var key = ReadKey();
                    var available = key != null;
                    if (key != null) Array.Clear(key, 0, key.Length);
                    return new ReferenceReadResult(recovered.Count == 0 ? ReferenceReadStatus.Empty : ReferenceReadStatus.Ready,
                        available, recovered.Records);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch { return new ReferenceReadResult(ReferenceReadStatus.Failed, false, null); }
        }

        /// <summary>
        /// Deletes records, then the key and its temporary file. The lock file and directory stay, so a concurrent saver
        /// that already saw the directory can still take the lock. Works in corrupt and keyless states; a failed record
        /// deletion keeps the key so the store is never left key-only blocked. A key or temporary-file failure after the
        /// records are gone is <see cref="ReferenceDeleteResult.DeletedWithCleanupFailure"/>.
        /// </summary>
        internal ReferenceDeleteResult DeleteAll(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if (!PrepareExisting()) return ReferenceDeleteResult.Deleted;
                using (var lease = Lease())
                {
                    if (lease == null) return ReferenceDeleteResult.Unavailable;
                    foreach (var path in new[] { RecordsPath, KeyPath, KeyTempPath }) AnalyzerStorePaths.RejectReparsePoints(path);
                    try { if (File.Exists(RecordsPath)) File.Delete(RecordsPath); }
                    catch { return ReferenceDeleteResult.Failed; }
                    // Records are gone from here on; later cleanup failures are reported separately, never as a data failure.
                    try
                    {
                        if (File.Exists(KeyPath)) File.Delete(KeyPath);
                        if (File.Exists(KeyTempPath)) File.Delete(KeyTempPath);
                    }
                    catch { return ReferenceDeleteResult.DeletedWithCleanupFailure; }
                }
                return ReferenceDeleteResult.Deleted;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch { return ReferenceDeleteResult.Failed; }
        }

        /// <summary>Appends one keyed record under the lock; see the plan's §4 order for each decision.</summary>
        internal ReferenceSaveResult Save(ReferenceWriteSession session, ReferenceMatchRecord record, string matchId, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (session.Status.HasValue) return session.Status.Value;
            if (session.Tainted) return ReferenceSaveResult.Failed;
            try
            {
                _paths.EnsureSafe();
                AnalyzerStorePaths.RejectReparsePoints(DirectoryPath);
                Directory.CreateDirectory(DirectoryPath);
                using (var lease = Lease())
                {
                    if (lease == null) return ReferenceSaveResult.Unavailable;
                    // Another writer, a replacement of equal length or a leftover tail all change the generation.
                    if (!ReadGeneration().Equals(session.Generation))
                    {
                        // Recover again before the duplicate check and never continue with a stale key.
                        var recovered = Recover(true, false, token);
                        if (recovered == null) return ReferenceSaveResult.Corrupt;
                        var current = ReadKey();
                        if (session.Key == null && current != null)
                        {
                            // A keyless session adopts the valid key on disk whatever the record count (key table:
                            // records + valid key -> allowed). A session that already holds a key never switches keys.
                            session.Replace(recovered);
                            session.SetKey(current);
                        }
                        else
                        {
                            var same = session.Key == null ? current == null : current != null && Same(current, session.Key);
                            if (current != null) Array.Clear(current, 0, current.Length);
                            if (!same || (recovered.Count > 0 && session.Key == null)) return ReferenceSaveResult.KeyUnavailable;
                            session.Replace(recovered);
                        }
                        session.Generation = ReadGeneration();
                    }
                    else if (session.Key != null)
                    {
                        // A same-length replacement is invisible to the length check; the key bytes are not.
                        var current = ReadKey();
                        var same = current != null && Same(current, session.Key);
                        if (current != null) Array.Clear(current, 0, current.Length);
                        if (!same) return ReferenceSaveResult.KeyUnavailable;
                    }
                    // Zero records here; a valid key another writer created meanwhile is adopted, never overwritten.
                    if (session.Key == null) session.SetKey(ReadKey() ?? CreateKey());
                    var hash = MatchKey(session.Key, matchId);
                    if (session.Contains(hash)) return ReferenceSaveResult.Duplicate;
                    var bytes = Utf8.GetBytes(ReferenceMatchJson.Serialize(record.WithKey(hash)) + "\n");
                    if (session.Count >= MaxRecords || session.Committed + bytes.Length > MaxFileBytes) return ReferenceSaveResult.Full;
                    token.ThrowIfCancellationRequested();
                    using (var file = new FileStream(RecordsPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
                    {
                        var original = session.Committed;
                        try
                        {
                            file.Position = original;
                            _write(file, bytes);
                            file.Flush(true);
                        }
                        catch
                        {
                            session.Taint();
                            try { _restore(file, original); } catch { } // The next recovery trims any remaining fragment.
                            return ReferenceSaveResult.Failed;
                        }
                    }
                    // Durable from here: a later cancellation still counts as saved.
                    session.Add(hash, bytes.Length);
                    // An unreadable generation only forces a recovery before the next save; the write itself succeeded.
                    try { session.Generation = ReadGeneration(); } catch { session.Generation = FileGeneration.Unknown; }
                    return ReferenceSaveResult.Saved;
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch { return ReferenceSaveResult.Failed; }
        }

        internal void SessionOpened() => Interlocked.Increment(ref _activeSessions);
        internal void SessionClosed() => Interlocked.Decrement(ref _activeSessions);

        /// <summary>Checks links on the root and directory; false when the reference directory does not exist.</summary>
        private bool PrepareExisting()
        {
            _paths.EnsureSafe();
            AnalyzerStorePaths.RejectReparsePoints(DirectoryPath);
            return Directory.Exists(DirectoryPath);
        }

        private const int LeaseAttempts = 5;
        private const int LeaseRetryMilliseconds = 50;

        /// <summary>
        /// Opens the operation lock exclusively. A Win32 sharing (32) or lock (33) violation, i.e. another holder, is
        /// retried briefly (5 attempts, 50ms apart, 200ms of waiting); null when it persists. Every other I/O error
        /// propagates and becomes Failed.
        /// </summary>
        private FileStream Lease()
        {
            AnalyzerStorePaths.RejectReparsePoints(LockPath);
            for (var attempt = 1; ; attempt++)
            {
                try { return _openLock(LockPath); }
                catch (IOException error) when ((error.HResult & 0xFFFF) == 32 || (error.HResult & 0xFFFF) == 33)
                {
                    if (attempt >= LeaseAttempts) return null;
                }
                Thread.Sleep(LeaseRetryMilliseconds);
            }
        }

        /// <summary>Returns the 32-byte key, or null when missing or of any other length; I/O errors propagate.</summary>
        private byte[] ReadKey()
        {
            AnalyzerStorePaths.RejectReparsePoints(KeyPath);
            if (!File.Exists(KeyPath)) return null;
            using (var file = new FileStream(KeyPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (file.Length != KeyLength) return null;
                var key = new byte[KeyLength];
                var read = 0;
                while (read < KeyLength)
                {
                    var size = file.Read(key, read, KeyLength - read);
                    if (size == 0) { Array.Clear(key, 0, key.Length); return null; }
                    read += size;
                }
                return key;
            }
        }

        /// <summary>Writes a fresh random key through a flushed temporary file, overwriting any leftover temporary.</summary>
        private byte[] CreateKey()
        {
            var key = new byte[KeyLength];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(key);
            AnalyzerStorePaths.RejectReparsePoints(KeyTempPath);
            AnalyzerStorePaths.RejectReparsePoints(KeyPath);
            using (var file = new FileStream(KeyTempPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                file.Write(key, 0, key.Length);
                file.Flush(true);
            }
            if (File.Exists(KeyPath)) File.Delete(KeyPath);
            File.Move(KeyTempPath, KeyPath);
            return key;
        }

        /// <summary>
        /// Validates every complete line, then trims an unterminated tail of at most 64KiB. Returns null for corruption
        /// (empty or non-canonical complete line, duplicate key, oversized tail or file) without modifying the file.
        /// </summary>
        private Recovered Recover(bool truncate, bool keepRecords, CancellationToken token)
        {
            var result = new Recovered();
            AnalyzerStorePaths.RejectReparsePoints(RecordsPath);
            if (!File.Exists(RecordsPath)) return result;
            using (var file = new FileStream(RecordsPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                if (file.Length > MaxFileBytes) return null;
                var bytes = new byte[file.Length];
                var read = 0;
                while (read < bytes.Length)
                {
                    var size = file.Read(bytes, read, bytes.Length - read);
                    if (size == 0) throw new IOException("reference_store_failed");
                    read += size;
                }
                var start = 0;
                for (var i = 0; i < bytes.Length; i++)
                {
                    if (bytes[i] != (byte)'\n') continue;
                    token.ThrowIfCancellationRequested();
                    if (i == start) return null;
                    ReferenceMatchRecord record;
                    try { record = ReferenceMatchJson.Deserialize(Utf8.GetString(bytes, start, i - start)); }
                    catch { return null; }
                    if (!result.Keys.Add(record.Key)) return null;
                    if (keepRecords) result.Records.Add(record);
                    start = i + 1;
                }
                if (bytes.Length - start > MaxTailBytes) return null;
                result.Committed = start;
                if (truncate && start < bytes.Length)
                {
                    file.SetLength(start);
                    file.Flush(true);
                }
            }
            return result;
        }

        /// <summary>
        /// Records-file generation: length, last write time and a digest of the last complete line (plus any tail).
        /// Creation time is not used because Windows file tunneling can restore it for a recreated file.
        /// </summary>
        private FileGeneration ReadGeneration()
        {
            AnalyzerStorePaths.RejectReparsePoints(RecordsPath);
            if (!File.Exists(RecordsPath)) return FileGeneration.Absent;
            long length;
            byte[] window;
            using (var file = _openGeneration(RecordsPath))
            {
                length = file.Length;
                // One record line (at most 64KiB plus newline) and one tail (at most 64KiB) fit in this window.
                window = new byte[(int)Math.Min(length, 2L * MaxTailBytes + 2)];
                file.Position = length - window.Length;
                var read = 0;
                while (read < window.Length)
                {
                    var size = file.Read(window, read, window.Length - read);
                    if (size == 0) throw new IOException("reference_store_failed");
                    read += size;
                }
            }
            var last = Array.LastIndexOf(window, (byte)'\n');
            var start = last <= 0 ? 0 : Array.LastIndexOf(window, (byte)'\n', last - 1) + 1;
            string digest;
            using (var sha = SHA256.Create())
                digest = Convert.ToBase64String(sha.ComputeHash(window, start, window.Length - start));
            return new FileGeneration(length, File.GetLastWriteTimeUtc(RecordsPath).Ticks, digest);
        }

        private static bool Same(byte[] left, byte[] right)
        {
            if (left.Length != right.Length) return false;
            var difference = 0;
            for (var i = 0; i < left.Length; i++) difference |= left[i] ^ right[i];
            return difference == 0;
        }

        internal sealed class Recovered
        {
            internal readonly HashSet<string> Keys = new HashSet<string>(StringComparer.Ordinal);
            internal readonly List<ReferenceMatchRecord> Records = new List<ReferenceMatchRecord>();
            internal long Committed;
            internal int Count => Keys.Count;
        }
    }

    /// <summary>Identity of one state of the records file as seen under the lock.</summary>
    internal struct FileGeneration : IEquatable<FileGeneration>
    {
        internal static readonly FileGeneration Absent = new FileGeneration(0, 0, null);
        /// <summary>Never equal to a real generation; forces a recovery before the next save.</summary>
        internal static readonly FileGeneration Unknown = new FileGeneration(-1, -1, null);
        private readonly long _length, _writeTicks;
        private readonly string _lastLine;
        internal FileGeneration(long length, long writeTicks, string lastLine) { _length = length; _writeTicks = writeTicks; _lastLine = lastLine; }
        public bool Equals(FileGeneration other) => _length >= 0 && _length == other._length && _writeTicks == other._writeTicks &&
            string.Equals(_lastLine, other._lastLine, StringComparison.Ordinal);
        public override bool Equals(object obj) => obj is FileGeneration other && Equals(other);
        public override int GetHashCode() => _length.GetHashCode() ^ _writeTicks.GetHashCode();
    }

    /// <summary>
    /// In-memory write state for one collection run: key set, count, committed length and key bytes. It holds no
    /// file handle; Dispose clears the key bytes.
    /// </summary>
    internal sealed class ReferenceWriteSession : IDisposable
    {
        private readonly ReferenceMatchStore _store;
        private HashSet<string> _keys;
        private bool _closed;
        internal ReferenceSaveResult? Status { get; }
        internal bool Tainted { get; private set; }
        internal long Committed { get; private set; }
        /// <summary>The records-file generation after this session's last recovery or commit.</summary>
        internal FileGeneration Generation { get; set; } = FileGeneration.Absent;
        internal int Count => _keys?.Count ?? 0;
        internal byte[] Key { get; private set; }
        internal bool HasKeyMaterial => Key != null;

        internal ReferenceWriteSession(ReferenceMatchStore store, ReferenceSaveResult? status,
            ReferenceMatchStore.Recovered recovered, byte[] key)
        {
            _store = store;
            _store.SessionOpened();
            Status = status;
            if (recovered != null) Replace(recovered);
            Key = key;
        }

        /// <summary>Saves one keyless accepted record; the store binds the HMAC key from the in-memory match ID.</summary>
        internal ReferenceSaveResult Save(ReferenceMatchRecord record, string matchId, CancellationToken token)
        {
            if (_closed) throw new ObjectDisposedException(nameof(ReferenceWriteSession));
            if (record == null || record.Key != null || string.IsNullOrWhiteSpace(matchId)) throw new ArgumentException("reference_save_invalid");
            return _store.Save(this, record, matchId, token);
        }

        internal bool Contains(string hash) => _keys != null && _keys.Contains(hash);
        internal void Taint() => Tainted = true;
        internal void SetKey(byte[] key) => Key = key;
        internal void Add(string hash, int length) { _keys.Add(hash); Committed += length; }
        internal void Replace(ReferenceMatchStore.Recovered recovered) { _keys = recovered.Keys; Committed = recovered.Committed; }

        public void Dispose()
        {
            if (_closed) return;
            _closed = true;
            if (Key != null) Array.Clear(Key, 0, Key.Length);
            Key = null;
            _keys = null;
            _store.SessionClosed();
        }
    }
}
