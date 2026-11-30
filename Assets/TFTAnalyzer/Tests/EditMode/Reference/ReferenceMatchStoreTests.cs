using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using TFTAnalyzer.Editor.Persistence;
using TFTAnalyzer.Editor.Reference;
using static TFTAnalyzer.Tests.Reference.ReferenceTestSupport;

namespace TFTAnalyzer.Tests.Reference
{
    /// <summary>TODO 2: separate reference store, key table, recovery, locking and deletion.</summary>
    public sealed class ReferenceMatchStoreTests
    {
        private string _root;
        private AnalyzerStorePaths _paths;
        private ReferenceMatchStore _store;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "TftReferenceStore-" + Guid.NewGuid().ToString("N"));
            _paths = new AnalyzerStorePaths(Path.Combine(_root, "Project"));
            _store = new ReferenceMatchStore(_paths);
        }

        [TearDown]
        public void TearDown() { if (Directory.Exists(_root)) Directory.Delete(_root, true); }

        private string Dir => Path.Combine(_paths.RootDirectory, "reference");
        private string RecordsPath => Path.Combine(Dir, "reference-matches.ndjson");
        private string KeyPath => Path.Combine(Dir, "reference.key");
        private string TempKeyPath => Path.Combine(Dir, "reference.key.tmp");
        private string LockPath => Path.Combine(Dir, "reference.lock");

        private ReferenceSaveResult SaveOnce(string matchId, ReferenceMatchStore store = null)
        {
            using (var session = (store ?? _store).OpenSession()) return session.Save(Record(), matchId, CancellationToken.None);
        }

        private static byte[] FixedKey() => Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();

        /// <summary>Writes a store directly with a known key and n canonical lines for limit tests.</summary>
        private void Seed(int count, ReferenceMatchRecord record = null, byte[] key = null)
        {
            key = key ?? FixedKey();
            Directory.CreateDirectory(Dir);
            File.WriteAllBytes(KeyPath, key);
            record = record ?? Record();
            using (var file = new FileStream(RecordsPath, FileMode.Create, FileAccess.Write))
            {
                for (var i = 0; i < count; i++)
                {
                    var bytes = Encoding.UTF8.GetBytes(ReferenceMatchJson.Serialize(record.WithKey(ReferenceMatchStore.MatchKey(key, "M" + i))) + "\n");
                    file.Write(bytes, 0, bytes.Length);
                }
            }
        }

        private static string Tree(string root) => !Directory.Exists(root) ? "" : string.Join("\n",
            Directory.GetFileSystemEntries(root, "*", SearchOption.AllDirectories).OrderBy(p => p, StringComparer.Ordinal)
                .Select(p => p.Substring(root.Length) + (File.Exists(p) ? ":" + new FileInfo(p).Length : "/")));

        private static FileStream Hold(string path) => new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

        [Test]
        public void PathsDeriveFromTheStoreRootIncludingAnOverride()
        {
            Assert.That(_store.DirectoryPath, Is.EqualTo(Path.Combine(_paths.RootDirectory, "reference")));
            var external = Path.Combine(_root, "External");
            var overridden = new ReferenceMatchStore(new AnalyzerStorePaths(Path.Combine(_root, "Project"), external));
            Assert.That(overridden.DirectoryPath, Is.EqualTo(Path.Combine(external, "reference")));
            Assert.That(SaveOnce("M1", overridden), Is.EqualTo(ReferenceSaveResult.Saved));
            Assert.That(File.Exists(Path.Combine(external, "reference", "reference-matches.ndjson")), Is.True);
            Assert.That(Directory.Exists(Dir), Is.False, "The default root is untouched.");
        }

        [Test]
        public void OpeningWithoutADirectoryCreatesNothingAndTheFirstSaveCreatesFilesInsideTheLock()
        {
            var probes = new List<string>();
            var store = new ReferenceMatchStore(_paths, write: (stream, bytes) =>
            {
                try { using (Hold(LockPath)) probes.Add("lock-free"); } catch (IOException) { probes.Add("lock-held"); }
                probes.Add(File.Exists(KeyPath) && new FileInfo(KeyPath).Length == 32 ? "key" : "no-key");
                stream.Write(bytes, 0, bytes.Length);
            });
            using (var session = store.OpenSession())
            {
                Assert.That(Directory.Exists(Dir), Is.False);
                Assert.That(Directory.Exists(_paths.RootDirectory), Is.False, "Opening never creates the store root.");
                Assert.That(session.Save(Record(), "M1", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.Saved));
            }
            Assert.That(probes, Is.EqualTo(new[] { "lock-held", "key" }));
            Assert.That(File.Exists(LockPath) && File.Exists(KeyPath) && File.Exists(RecordsPath), Is.True);
            Assert.That(File.Exists(TempKeyPath), Is.False);
            using (Hold(LockPath)) { }
            var read = store.ReadAll(CancellationToken.None);
            Assert.That(read.Status, Is.EqualTo(ReferenceReadStatus.Ready));
            Assert.That(read.KeyAvailable, Is.True);
            Assert.That(read.Records, Has.Count.EqualTo(1));
            Assert.That(ReferenceMatchJson.Serialize(read.Records[0]), Is.EqualTo(File.ReadAllText(RecordsPath).TrimEnd('\n')));
        }

        [Test]
        public void EmptyStoreReadDoesNotCreateAnything()
        {
            var read = _store.ReadAll(CancellationToken.None);
            Assert.That(read.Status, Is.EqualTo(ReferenceReadStatus.Empty));
            Assert.That(read.Records, Is.Empty);
            Assert.That(Directory.Exists(_paths.RootDirectory), Is.False);
        }

        [Test]
        public void KeyIsAnHmacOfTheMatchIdAndNeverTheIdItself()
        {
            Assert.That(SaveOnce("KR1_SENTINEL_ID"), Is.EqualTo(ReferenceSaveResult.Saved));
            var text = File.ReadAllText(RecordsPath);
            var key = File.ReadAllBytes(KeyPath);
            Assert.That((string)JObject.Parse(text)["key"], Is.EqualTo(ReferenceMatchStore.MatchKey(key, "KR1_SENTINEL_ID")));
            Assert.That(ReferenceMatchStore.MatchKey(key, "KR1_SENTINEL_ID"), Does.Match("^[0-9a-f]{64}$"));
            Assert.That(ReferenceMatchStore.MatchKey(FixedKey(), "A"), Is.Not.EqualTo(ReferenceMatchStore.MatchKey(FixedKey(), "B")));
            Assert.That(ReferenceMatchStore.MatchKey(FixedKey(), "A"), Is.Not.EqualTo(ReferenceMatchStore.MatchKey(new byte[32], "A")));
            foreach (var file in Directory.GetFiles(Dir)) Assert.That(File.ReadAllText(file), Does.Not.Contain("SENTINEL"));
        }

        [Test]
        public void DuplicateIsDecidedBeforeFullAndBothLimitsAreEnforced()
        {
            Seed(1999);
            using (var session = _store.OpenSession())
            {
                Assert.That(session.Save(Record(), "M5", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.Duplicate));
                Assert.That(session.Save(Record(), "NEW-1", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.Saved));
                Assert.That(session.Save(Record(), "M7", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.Duplicate), "Duplicate wins at 2,000.");
                Assert.That(session.Save(Record(), "NEW-1", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.Duplicate));
                Assert.That(session.Save(Record(), "NEW-2", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.Full));
            }
            Assert.That(File.ReadAllLines(RecordsPath).Length, Is.EqualTo(2000), "No automatic deletion.");
            Assert.That(SaveOnce("NEW-3"), Is.EqualTo(ReferenceSaveResult.Full));
        }

        [Test]
        public void FileSizeLimitRejectsAWriteThatWouldExceed64MiB()
        {
            var big = Record(BigBoard(36));
            var line = Encoding.UTF8.GetByteCount(ReferenceMatchJson.Serialize(big.WithKey(new string('0', 64)))) + 1;
            Assert.That(line, Is.LessThan(64 * 1024).And.GreaterThan(48 * 1024));
            var count = (int)(64L * 1024 * 1024 / line);
            Assert.That(count, Is.LessThan(2000));
            Seed(count, big);
            using (var session = _store.OpenSession())
            {
                Assert.That(session.Save(big, "M0", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.Duplicate));
                Assert.That(session.Save(big, "NEW", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.Full));
            }
            Assert.That(new FileInfo(RecordsPath).Length, Is.EqualTo((long)count * line));
        }

        [Test]
        public void KeyTableRegeneratesOnlyWithoutRecordsAndOtherwiseRefusesSaves()
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllBytes(KeyPath, new byte[31]);
            Assert.That(SaveOnce("M1"), Is.EqualTo(ReferenceSaveResult.Saved), "No records + invalid key: regenerate.");
            var generated = File.ReadAllBytes(KeyPath);
            Assert.That(generated.Length, Is.EqualTo(32));
            Assert.That(generated, Is.Not.EqualTo(new byte[32]));
            Assert.That(SaveOnce("M2"), Is.EqualTo(ReferenceSaveResult.Saved), "Records + valid key: allowed.");
            Assert.That(SaveOnce("M1"), Is.EqualTo(ReferenceSaveResult.Duplicate));
            Assert.That(File.ReadAllBytes(KeyPath), Is.EqualTo(generated));
            foreach (var length in new[] { -1, 0, 31, 33 })
            {
                if (length < 0) File.Delete(KeyPath); else File.WriteAllBytes(KeyPath, new byte[length]);
                var before = File.ReadAllBytes(RecordsPath);
                Assert.That(SaveOnce("M3"), Is.EqualTo(ReferenceSaveResult.KeyUnavailable), "length " + length);
                Assert.That(File.ReadAllBytes(RecordsPath), Is.EqualTo(before));
                var read = _store.ReadAll(CancellationToken.None);
                Assert.That(read.Status, Is.EqualTo(ReferenceReadStatus.Ready), "Records without a key remain readable.");
                Assert.That(read.KeyAvailable, Is.False);
                Assert.That(read.Records, Has.Count.EqualTo(2));
            }
        }

        [Test]
        public void LeftoverTemporaryKeyIsOverwritten()
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllBytes(TempKeyPath, Enumerable.Repeat((byte)7, 100).ToArray());
            Assert.That(SaveOnce("M1"), Is.EqualTo(ReferenceSaveResult.Saved));
            Assert.That(File.Exists(TempKeyPath), Is.False);
            Assert.That(File.ReadAllBytes(KeyPath).Length, Is.EqualTo(32));
        }

        [Test]
        public void KeyReadIoErrorIsFailed()
        {
            Assert.That(SaveOnce("M1"), Is.EqualTo(ReferenceSaveResult.Saved));
            using (new FileStream(KeyPath, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                using (var session = _store.OpenSession())
                    Assert.That(session.Save(Record(), "M2", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.Failed));
                Assert.That(_store.ReadAll(CancellationToken.None).Status, Is.EqualTo(ReferenceReadStatus.Failed));
            }
            Assert.That(File.ReadAllLines(RecordsPath).Length, Is.EqualTo(1));
        }

        [TestCase(0)]
        [TestCase(64 * 1024)]
        public void UnterminatedTailUpTo64KiBIsTruncated(int extra)
        {
            Assert.That(SaveOnce("M1"), Is.EqualTo(ReferenceSaveResult.Saved));
            var committed = new FileInfo(RecordsPath).Length;
            var tail = extra == 0 ? "{\"schema\":1,\"key\":\"ab" : new string('x', extra);
            File.AppendAllText(RecordsPath, tail);
            var read = _store.ReadAll(CancellationToken.None);
            Assert.That(read.Status, Is.EqualTo(ReferenceReadStatus.Ready));
            Assert.That(read.Records, Has.Count.EqualTo(1));
            Assert.That(new FileInfo(RecordsPath).Length, Is.EqualTo(committed));
            File.AppendAllText(RecordsPath, tail);
            Assert.That(SaveOnce("M2"), Is.EqualTo(ReferenceSaveResult.Saved));
            Assert.That(_store.ReadAll(CancellationToken.None).Records, Has.Count.EqualTo(2));
        }

        private static IEnumerable<TestCaseData> CorruptFiles()
        {
            TestCaseData Case(string name, Func<string, string> mutate) => new TestCaseData(mutate).SetName("Corrupt_" + name);
            yield return Case("TailOver64KiB", text => text + new string('x', 64 * 1024 + 1));
            yield return Case("EmptyCompleteLine", text => text + "\n");
            yield return Case("EmptyFirstLine", text => "\n" + text);
            yield return Case("DamagedLine", text => text.Replace("\"set\":18", "\"set\":\"18\""));
            yield return Case("NonCanonical", text => text.Replace("{\"schema\":1", "{ \"schema\":1"));
            yield return Case("UnknownKey", text => text.Replace("{\"schema\":1", "{\"schema\":1,\"matchId\":\"x\""));
            yield return Case("DuplicateKey", text => text + text);
            yield return Case("NonAsciiId", text => text.Replace("TEST_UNIT", "TESTÿUNIT"));
            var regions = new[] { "Asia", "ASIA", " asia", "asia ", "korea" };
            for (var i = 0; i < regions.Length; i++)
            {
                var region = regions[i];
                yield return Case("Region" + i, text => text.Replace("\"region\":\"asia\"", "\"region\":\"" + region + "\""));
            }
            var tiers = new[] { "master+", "Master+", " MASTER+", "MASTER+ ", "SUPER" };
            for (var i = 0; i < tiers.Length; i++)
            {
                var tier = tiers[i];
                yield return Case("Tier" + i, text => text.Replace("\"tierBucket\":\"MASTER+\"", "\"tierBucket\":\"" + tier + "\""));
            }
        }

        [TestCaseSource(nameof(CorruptFiles))]
        public void CorruptCompleteLinesRejectBothSavingAndReading(Func<string, string> mutate)
        {
            Assert.That(SaveOnce("M1"), Is.EqualTo(ReferenceSaveResult.Saved));
            File.WriteAllText(RecordsPath, mutate(File.ReadAllText(RecordsPath)), new UTF8Encoding(false));
            var before = File.ReadAllBytes(RecordsPath);
            using (var session = _store.OpenSession())
            {
                Assert.That(session.Save(Record(), "M2", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.Corrupt));
                Assert.That(session.Save(Record(), "M3", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.Corrupt));
            }
            var read = _store.ReadAll(CancellationToken.None);
            Assert.That(read.Status, Is.EqualTo(ReferenceReadStatus.Corrupt));
            Assert.That(read.Records, Is.Empty, "No partial result.");
            Assert.That(File.ReadAllBytes(RecordsPath), Is.EqualTo(before));
        }

        [Test]
        public void InvalidUtf8BytesAreCorrupt()
        {
            Assert.That(SaveOnce("M1"), Is.EqualTo(ReferenceSaveResult.Saved));
            var bytes = File.ReadAllBytes(RecordsPath).ToList();
            bytes.InsertRange(bytes.Count - 1, new byte[] { 0xC3 });
            File.WriteAllBytes(RecordsPath, bytes.ToArray());
            Assert.That(_store.ReadAll(CancellationToken.None).Status, Is.EqualTo(ReferenceReadStatus.Corrupt));
        }

        [Test]
        public void AnotherHolderOfTheLockMakesEveryOperationUnavailable()
        {
            Assert.That(SaveOnce("M1"), Is.EqualTo(ReferenceSaveResult.Saved));
            using (var session = _store.OpenSession())
            {
                using (Hold(LockPath))
                {
                    Assert.That(session.Save(Record(), "M2", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.Unavailable));
                    using (var blocked = _store.OpenSession())
                        Assert.That(blocked.Save(Record(), "M2", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.Unavailable));
                    Assert.That(_store.ReadAll(CancellationToken.None).Status, Is.EqualTo(ReferenceReadStatus.Unavailable));
                    Assert.That(_store.DeleteAll(CancellationToken.None), Is.EqualTo(ReferenceDeleteResult.Unavailable));
                }
                Assert.That(session.Save(Record(), "M2", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.Saved),
                    "The lock is held only per operation.");
            }
            Assert.That(File.ReadAllLines(RecordsPath).Length, Is.EqualTo(2));
        }

        [Test]
        public void EveryOperationReleasesTheLockHandle()
        {
            using (var session = _store.OpenSession())
            {
                session.Save(Record(), "M1", CancellationToken.None);
                using (Hold(LockPath)) { }
                session.Save(Record(), "M1", CancellationToken.None);
                using (Hold(LockPath)) { }
            }
            using (_store.OpenSession()) using (Hold(LockPath)) { }
            _store.ReadAll(CancellationToken.None);
            using (Hold(LockPath)) { }
            File.WriteAllText(RecordsPath, "corrupt\n");
            _store.ReadAll(CancellationToken.None);
            using (Hold(LockPath)) { }
            using (var session = _store.OpenSession()) session.Save(Record(), "M2", CancellationToken.None);
            using (Hold(LockPath)) { }
        }

        [Test]
        public void WriteFailureRestoresTheOriginalLengthAndTaintsTheSession()
        {
            Assert.That(SaveOnce("M1"), Is.EqualTo(ReferenceSaveResult.Saved));
            var original = File.ReadAllBytes(RecordsPath);
            var writes = 0;
            var store = new ReferenceMatchStore(_paths, write: (stream, bytes) =>
            {
                writes++;
                stream.Write(bytes, 0, bytes.Length / 2);
                throw new IOException("injected");
            });
            using (var session = store.OpenSession())
            {
                Assert.That(session.Save(Record(), "M2", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.Failed));
                Assert.That(File.ReadAllBytes(RecordsPath), Is.EqualTo(original));
                Assert.That(session.Save(Record(), "M3", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.Failed));
            }
            Assert.That(writes, Is.EqualTo(1), "A tainted session never writes again.");
        }

        [Test]
        public void WriteAndRestoreFailureStopsTheSessionAndTheNextReadReturnsIntactRecords()
        {
            Assert.That(SaveOnce("M1"), Is.EqualTo(ReferenceSaveResult.Saved));
            Assert.That(SaveOnce("M2"), Is.EqualTo(ReferenceSaveResult.Saved));
            var original = File.ReadAllBytes(RecordsPath);
            var writes = 0;
            var store = new ReferenceMatchStore(_paths,
                write: (stream, bytes) => { writes++; stream.Write(bytes, 0, bytes.Length - 3); stream.Flush(); throw new IOException("injected"); },
                restore: (stream, length) => throw new IOException("restore"));
            byte[] partial;
            using (var session = store.OpenSession())
            {
                Assert.That(session.Save(Record(), "M3", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.Failed));
                partial = File.ReadAllBytes(RecordsPath);
                Assert.That(partial.Length, Is.GreaterThan(original.Length), "The injected fragment remains on disk.");
                Assert.That(session.Save(Record(), "M4", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.Failed));
                Assert.That(File.ReadAllBytes(RecordsPath), Is.EqualTo(partial));
            }
            Assert.That(writes, Is.EqualTo(1));
            var read = new ReferenceMatchStore(_paths).ReadAll(CancellationToken.None);
            Assert.That(read.Status, Is.EqualTo(ReferenceReadStatus.Ready));
            Assert.That(read.Records, Has.Count.EqualTo(2));
            Assert.That(File.ReadAllBytes(RecordsPath), Is.EqualTo(original));
        }

        [Test]
        public void CommittedLengthMismatchRecoversAgainAndSeesOtherWriters()
        {
            Assert.That(SaveOnce("M1"), Is.EqualTo(ReferenceSaveResult.Saved));
            using (var first = _store.OpenSession())
            {
                Assert.That(SaveOnce("OTHER", new ReferenceMatchStore(_paths)), Is.EqualTo(ReferenceSaveResult.Saved));
                File.AppendAllText(RecordsPath, "{\"partial");
                Assert.That(first.Save(Record(), "OTHER", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.Duplicate));
                Assert.That(first.Save(Record(), "M2", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.Saved));
                File.AppendAllText(RecordsPath, "not json\n");
                Assert.That(first.Save(Record(), "M3", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.Corrupt));
            }
            Assert.That(File.ReadAllText(RecordsPath), Does.EndWith("not json\n"));
        }

        [Test]
        public void RecoveryWithAMissingOrReplacedKeyIsKeyUnavailable()
        {
            Assert.That(SaveOnce("M1"), Is.EqualTo(ReferenceSaveResult.Saved));
            using (var session = _store.OpenSession())
            {
                Assert.That(new ReferenceMatchStore(_paths).DeleteAll(CancellationToken.None), Is.EqualTo(ReferenceDeleteResult.Deleted));
                Assert.That(session.Save(Record(), "M2", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.KeyUnavailable));
                Assert.That(Directory.Exists(Dir) && File.Exists(RecordsPath), Is.False, "Nothing is written with the old key.");
            }
            Assert.That(SaveOnce("M1"), Is.EqualTo(ReferenceSaveResult.Saved));
            using (var session = _store.OpenSession())
            {
                var other = new ReferenceMatchStore(_paths);
                Assert.That(other.DeleteAll(CancellationToken.None), Is.EqualTo(ReferenceDeleteResult.Deleted));
                Assert.That(SaveOnce("X1", other), Is.EqualTo(ReferenceSaveResult.Saved));
                Assert.That(SaveOnce("X2", other), Is.EqualTo(ReferenceSaveResult.Saved));
                var before = File.ReadAllBytes(RecordsPath);
                Assert.That(session.Save(Record(), "M2", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.KeyUnavailable));
                Assert.That(File.ReadAllBytes(RecordsPath), Is.EqualTo(before));
            }
        }

        [Test]
        public void SameLengthReplacementByAnotherWriterIsDetectedThroughTheKey()
        {
            Assert.That(SaveOnce("M1"), Is.EqualTo(ReferenceSaveResult.Saved));
            var length = new FileInfo(RecordsPath).Length;
            using (var session = _store.OpenSession())
            {
                var other = new ReferenceMatchStore(_paths);
                Assert.That(other.DeleteAll(CancellationToken.None), Is.EqualTo(ReferenceDeleteResult.Deleted));
                Assert.That(SaveOnce("X1", other), Is.EqualTo(ReferenceSaveResult.Saved));
                Assert.That(new FileInfo(RecordsPath).Length, Is.EqualTo(length), "Precondition: the committed length did not change.");
                var before = File.ReadAllBytes(RecordsPath);
                Assert.That(session.Save(Record(), "M2", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.KeyUnavailable));
                Assert.That(File.ReadAllBytes(RecordsPath), Is.EqualTo(before), "Nothing is written with the stale key.");
                File.Delete(KeyPath);
                Assert.That(session.Save(Record(), "M3", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.KeyUnavailable),
                    "A key removed without a length change is detected as well.");
            }
        }

        [Test]
        public void KeyOnlySessionDoesNotWriteWithAKeyRemovedByAnotherWriter()
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllBytes(KeyPath, FixedKey());
            using (var session = _store.OpenSession())
            {
                Assert.That(session.HasKeyMaterial, Is.True, "Precondition: key present, zero records.");
                Assert.That(new ReferenceMatchStore(_paths).DeleteAll(CancellationToken.None), Is.EqualTo(ReferenceDeleteResult.Deleted));
                Assert.That(session.Save(Record(), "M1", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.KeyUnavailable),
                    "Committed length 0 on both sides; only the key re-check notices the deletion.");
                Assert.That(File.Exists(RecordsPath), Is.False);
            }
            Assert.That(SaveOnce("M1"), Is.EqualTo(ReferenceSaveResult.Saved), "A new session starts safely with a new key.");
        }

        [Test]
        public void KeylessSessionAdoptsAValidKeyCreatedMeanwhileInsteadOfOverwritingIt()
        {
            using (var session = _store.OpenSession())
            {
                Assert.That(session.HasKeyMaterial, Is.False, "Precondition: no directory, no key, zero records.");
                Directory.CreateDirectory(Dir);
                File.WriteAllBytes(KeyPath, FixedKey());
                Assert.That(session.Save(Record(), "M1", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.Saved));
            }
            Assert.That(File.ReadAllBytes(KeyPath), Is.EqualTo(FixedKey()), "The other writer's key is kept.");
            Assert.That((string)JObject.Parse(File.ReadAllText(RecordsPath))["key"], Is.EqualTo(ReferenceMatchStore.MatchKey(FixedKey(), "M1")));
        }

        [Test]
        public void TailOnlyRecoveryAdoptsAValidKeyInsteadOfLatching()
        {
            using (var session = _store.OpenSession())
            {
                Assert.That(session.HasKeyMaterial, Is.False, "Precondition: no directory, no key, zero records.");
                Directory.CreateDirectory(Dir);
                File.WriteAllBytes(KeyPath, FixedKey());
                File.WriteAllText(RecordsPath, "{\"schema\":1,\"key\":\"ab");
                Assert.That(session.Save(Record(), "M1", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.Saved),
                    "A length change from an unterminated tail with zero records keeps the run saving.");
                Assert.That(session.Save(Record(), "M2", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.Saved));
            }
            Assert.That(File.ReadAllBytes(KeyPath), Is.EqualTo(FixedKey()));
            var lines = File.ReadAllLines(RecordsPath);
            Assert.That(lines, Has.Length.EqualTo(2));
            Assert.That((string)JObject.Parse(lines[0])["key"], Is.EqualTo(ReferenceMatchStore.MatchKey(FixedKey(), "M1")));
        }

        [Test]
        public void KeylessSessionAdoptsTheValidKeyOfRecordsWrittenMeanwhile()
        {
            using (var session = _store.OpenSession())
            {
                Assert.That(session.HasKeyMaterial, Is.False, "Precondition: no directory, no key.");
                Assert.That(SaveOnce("OTHER", new ReferenceMatchStore(_paths)), Is.EqualTo(ReferenceSaveResult.Saved));
                var key = File.ReadAllBytes(KeyPath);
                Assert.That(session.Save(Record(), "M1", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.Saved),
                    "Records with a valid key are allowed (key table row 2); the run is not latched.");
                Assert.That(session.Save(Record(), "OTHER", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.Duplicate),
                    "The adopted key deduplicates the other writer's match.");
                Assert.That(session.Save(Record(), "M1", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.Duplicate));
                Assert.That(File.ReadAllBytes(KeyPath), Is.EqualTo(key));
            }
            var read = _store.ReadAll(CancellationToken.None);
            Assert.That(read.Status, Is.EqualTo(ReferenceReadStatus.Ready));
            Assert.That(read.Records, Has.Count.EqualTo(2));
        }

        [Test]
        public void SessionWithAKeyStillRefusesRecordsWrittenUnderAnotherKey()
        {
            Assert.That(SaveOnce("M1"), Is.EqualTo(ReferenceSaveResult.Saved));
            using (var session = _store.OpenSession())
            {
                var other = new ReferenceMatchStore(_paths);
                Assert.That(other.DeleteAll(CancellationToken.None), Is.EqualTo(ReferenceDeleteResult.Deleted));
                Assert.That(SaveOnce("X1", other), Is.EqualTo(ReferenceSaveResult.Saved));
                var before = File.ReadAllBytes(RecordsPath);
                Assert.That(session.Save(Record(), "M2", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.KeyUnavailable));
                Assert.That(File.ReadAllBytes(RecordsPath), Is.EqualTo(before));
            }
        }

        [Test]
        public void GenerationReadFailureWhileOpeningLeavesOnlyTheReturnedFailedSession()
        {
            Assert.That(SaveOnce("M1"), Is.EqualTo(ReferenceSaveResult.Saved));
            var store = new ReferenceMatchStore(_paths, openGeneration: path => throw new IOException("synthetic generation failure"));
            var session = store.OpenSession();
            try
            {
                Assert.That(store.ActiveSessions, Is.EqualTo(1), "No half-built session is left open.");
                Assert.That(session.HasKeyMaterial, Is.False);
                Assert.That(session.Save(Record(), "M2", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.Failed));
            }
            finally { session.Dispose(); }
            Assert.That(store.ActiveSessions, Is.Zero);
            Assert.That(File.ReadAllLines(RecordsPath), Has.Length.EqualTo(1));
        }

        [Test]
        public void OpeningASessionObservesCancellationAndLeavesNoOpenSession()
        {
            Assert.That(SaveOnce("M1"), Is.EqualTo(ReferenceSaveResult.Saved));
            Assert.Throws<OperationCanceledException>(() => _store.OpenSession(new CancellationToken(true)));
            Assert.That(_store.ActiveSessions, Is.Zero);
            using (Hold(LockPath)) { }
        }

        [TestCase(32)]
        [TestCase(33)]
        public void TransientLockViolationsAreRetriedBriefly(int win32)
        {
            Assert.That(SaveOnce("M1"), Is.EqualTo(ReferenceSaveResult.Saved));
            var calls = 0;
            var store = new ReferenceMatchStore(_paths, openLock: path =>
            {
                calls++;
                if (calls % 3 != 0) throw new IOException("synthetic", unchecked((int)0x80070000) | win32);
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            });
            var clock = Stopwatch.StartNew();
            using (var session = store.OpenSession())
                Assert.That(session.Save(Record(), "M2", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.Saved));
            Assert.That(calls, Is.EqualTo(6), "Open and save each succeeded on the third attempt.");
            Assert.That(store.ReadAll(CancellationToken.None).Records, Has.Count.EqualTo(2));
            Assert.That(clock.Elapsed, Is.LessThan(TimeSpan.FromSeconds(2)));
        }

        [Test]
        public void PersistentLockViolationGivesUpWithinHalfASecond()
        {
            Assert.That(SaveOnce("M1"), Is.EqualTo(ReferenceSaveResult.Saved));
            var calls = 0;
            var store = new ReferenceMatchStore(_paths, openLock: path =>
            {
                calls++;
                throw new IOException("synthetic", unchecked((int)0x80070020));
            });
            var clock = Stopwatch.StartNew();
            Assert.That(store.ReadAll(CancellationToken.None).Status, Is.EqualTo(ReferenceReadStatus.Unavailable));
            Assert.That(clock.Elapsed, Is.LessThanOrEqualTo(TimeSpan.FromMilliseconds(500)));
            Assert.That(calls, Is.EqualTo(5), "At most five attempts.");
        }

        [TestCase(32, "Unavailable")]
        [TestCase(33, "Unavailable")]
        [TestCase(5, "Failed")]
        [TestCase(-1, "Failed")]
        public void OnlySharingOrLockViolationsMeanUnavailable(int win32, string expected)
        {
            Assert.That(SaveOnce("M1"), Is.EqualTo(ReferenceSaveResult.Saved));
            var store = new ReferenceMatchStore(_paths, openLock: path => throw (win32 < 0 ? new IOException("synthetic")
                : new IOException("synthetic", unchecked((int)0x80070000) | win32)));
            using (var session = store.OpenSession())
                Assert.That(session.Save(Record(), "M2", CancellationToken.None).ToString(), Is.EqualTo(expected));
            Assert.That(store.ReadAll(CancellationToken.None).Status.ToString(), Is.EqualTo(expected));
            Assert.That(store.DeleteAll(CancellationToken.None).ToString(), Is.EqualTo(expected));
            Assert.That(File.ReadAllLines(RecordsPath).Length, Is.EqualTo(1));
        }

        [Test]
        public void DeletedRecordsWithAFailedCleanupAreReportedSeparately()
        {
            Assert.That(SaveOnce("M1"), Is.EqualTo(ReferenceSaveResult.Saved));
            using (new FileStream(KeyPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                Assert.That(_store.DeleteAll(CancellationToken.None), Is.EqualTo(ReferenceDeleteResult.DeletedWithCleanupFailure));
            Assert.That(File.Exists(RecordsPath), Is.False, "The records themselves are gone.");
            Assert.That(_store.ReadAll(CancellationToken.None).Status, Is.EqualTo(ReferenceReadStatus.Empty));
            Assert.That(_store.DeleteAll(CancellationToken.None), Is.EqualTo(ReferenceDeleteResult.Deleted));
            Assert.That(File.Exists(KeyPath), Is.False);
        }

        [Test]
        public void DeletingAStoreThatNeverExistedCreatesNothing()
        {
            Assert.That(_store.DeleteAll(CancellationToken.None), Is.EqualTo(ReferenceDeleteResult.Deleted));
            Assert.That(Directory.Exists(_paths.RootDirectory), Is.False);
        }

        [Test]
        public void ExternalSameLengthReplacementWithTheSameKeyIsRecoveredBeforeTheDuplicateCheck()
        {
            Assert.That(SaveOnce("M1"), Is.EqualTo(ReferenceSaveResult.Saved));
            var key = File.ReadAllBytes(KeyPath);
            var m1Length = new FileInfo(RecordsPath).Length;
            using (var first = _store.OpenSession())
            {
                Assert.That(first.Save(Record(), "M1", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.Duplicate));
                // Another writer deletes everything but cannot delete the key; a new session adopts it and writes M2.
                var other = new ReferenceMatchStore(_paths);
                using (new FileStream(KeyPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                    Assert.That(other.DeleteAll(CancellationToken.None), Is.EqualTo(ReferenceDeleteResult.DeletedWithCleanupFailure));
                var lengthBefore = 0L;
                using (var second = other.OpenSession())
                    Assert.That(second.Save(Record(), "M2", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.Saved));
                Assert.That(File.ReadAllBytes(KeyPath), Is.EqualTo(key), "Precondition: the same key was adopted.");
                lengthBefore = new FileInfo(RecordsPath).Length;
                Assert.That(lengthBefore, Is.EqualTo(m1Length), "Precondition: the external M2 file has exactly the M1 file's length.");
                Assert.That(File.ReadAllLines(RecordsPath), Has.Length.EqualTo(1), "Precondition: one line of the same length as before.");
                Assert.That(first.Save(Record(), "M2", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.Duplicate),
                    "The session notices the replaced file and recovers before checking duplicates.");
                Assert.That(new FileInfo(RecordsPath).Length, Is.EqualTo(lengthBefore));
                Assert.That(first.Save(Record(), "M1", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.Saved),
                    "M1 was deleted by the other writer, so it is new again.");
                Assert.That(first.Save(Record(), "M1", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.Duplicate),
                    "An unchanged file keeps rejecting duplicates.");
            }
            var read = _store.ReadAll(CancellationToken.None);
            Assert.That(read.Status, Is.EqualTo(ReferenceReadStatus.Ready), "No duplicate key line was written.");
            Assert.That(read.Records, Has.Count.EqualTo(2));
        }

        [Test]
        public void JunctionFixtureKeepsPercentCharactersLiteral()
        {
            if (Path.DirectorySeparatorChar != '\\') Assert.Ignore("Windows junction fixture.");
            var target = Path.Combine(_root, "target%TEMP%dir");
            Directory.CreateDirectory(target);
            File.WriteAllText(Path.Combine(target, "sentinel.txt"), "literal");
            var link = Path.Combine(_root, "link%PATH%name");
            Junction(link, target);
            try
            {
                Assert.That((File.GetAttributes(link) & FileAttributes.ReparsePoint) != 0, Is.True);
                Assert.That(File.ReadAllText(Path.Combine(link, "sentinel.txt")), Is.EqualTo("literal"));
            }
            finally { if (Directory.Exists(link)) Directory.Delete(link); }
        }

        [Test]
        public void CancellationAfterADurableWriteIsSaved()
        {
            using (var cancellation = new CancellationTokenSource())
            {
                var store = new ReferenceMatchStore(_paths, write: (stream, bytes) => { stream.Write(bytes, 0, bytes.Length); cancellation.Cancel(); });
                using (var session = store.OpenSession())
                {
                    Assert.That(session.Save(Record(), "M1", cancellation.Token), Is.EqualTo(ReferenceSaveResult.Saved));
                    Assert.Throws<OperationCanceledException>(() => session.Save(Record(), "M2", cancellation.Token));
                }
            }
            Assert.That(File.ReadAllLines(RecordsPath).Length, Is.EqualTo(1));
        }

        [Test]
        public void ClosingASessionClearsKeyMaterialAndRejectsFurtherSaves()
        {
            Assert.That(SaveOnce("M1"), Is.EqualTo(ReferenceSaveResult.Saved));
            var session = _store.OpenSession();
            Assert.That(_store.ActiveSessions, Is.EqualTo(1));
            Assert.That(session.HasKeyMaterial, Is.True);
            session.Dispose();
            session.Dispose();
            Assert.That(_store.ActiveSessions, Is.Zero);
            Assert.That(session.HasKeyMaterial, Is.False);
            Assert.Throws<ObjectDisposedException>(() => session.Save(Record(), "M2", CancellationToken.None));
        }

        [Test]
        public void SaveRejectsKeyedRecordsAndBlankIds()
        {
            using (var session = _store.OpenSession())
            {
                Assert.Throws<ArgumentException>(() => session.Save(Record().WithKey(new string('a', 64)), "M1", CancellationToken.None));
                Assert.Throws<ArgumentException>(() => session.Save(Record(), " ", CancellationToken.None));
                Assert.Throws<ArgumentException>(() => session.Save(null, "M1", CancellationToken.None));
            }
            Assert.That(Directory.Exists(Dir), Is.False);
        }

        [TestCase("normal")]
        [TestCase("corrupt")]
        [TestCase("keyless")]
        public void DeleteAllRemovesRecordsKeyLockAndDirectoryInEveryState(string state)
        {
            Assert.That(SaveOnce("M1"), Is.EqualTo(ReferenceSaveResult.Saved));
            File.WriteAllBytes(TempKeyPath, new byte[3]);
            if (state == "corrupt") File.AppendAllText(RecordsPath, "broken\n");
            if (state == "keyless") File.Delete(KeyPath);
            Assert.That(_store.DeleteAll(CancellationToken.None), Is.EqualTo(ReferenceDeleteResult.Deleted));
            Assert.That(File.Exists(RecordsPath) || File.Exists(KeyPath) || File.Exists(TempKeyPath), Is.False);
            Assert.That(Directory.Exists(Dir) && File.Exists(LockPath), Is.True,
                "The lock file and directory stay so a concurrent saver that already saw the directory can still lock.");
            Assert.That(_store.DeleteAll(CancellationToken.None), Is.EqualTo(ReferenceDeleteResult.Deleted), "Deleting an empty store is a no-op.");
            Assert.That(SaveOnce("M1"), Is.EqualTo(ReferenceSaveResult.Saved), "A fresh key is created after deletion.");
        }

        [Test]
        public void FailedRecordDeletionKeepsTheKey()
        {
            Assert.That(SaveOnce("M1"), Is.EqualTo(ReferenceSaveResult.Saved));
            var key = File.ReadAllBytes(KeyPath);
            using (new FileStream(RecordsPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                Assert.That(_store.DeleteAll(CancellationToken.None), Is.EqualTo(ReferenceDeleteResult.Failed));
            Assert.That(File.ReadAllBytes(KeyPath), Is.EqualTo(key));
            Assert.That(File.Exists(RecordsPath), Is.True);
            using (Hold(LockPath)) { }
            Assert.That(SaveOnce("M1"), Is.EqualTo(ReferenceSaveResult.Duplicate), "The store keeps working with its key.");
        }

        private static void Junction(string link, string target)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(link));
            // cmd expands %NAME% even inside quotes; the paths travel as environment values, which cmd expands only once.
            var start = new ProcessStartInfo("cmd.exe", "/d /c mklink /J \"%REF_LINK%\" \"%REF_TARGET%\"")
                { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            start.EnvironmentVariables["REF_LINK"] = link;
            start.EnvironmentVariables["REF_TARGET"] = target;
            using (var process = Process.Start(start))
            {
                if (!process.WaitForExit(5000)) { process.Kill(); Assert.Fail("Owned junction fixture creation timed out."); }
                Assert.That(process.ExitCode, Is.Zero);
            }
        }

        [TestCase("root")]
        [TestCase("directory")]
        [TestCase("records")]
        [TestCase("key")]
        [TestCase("lock")]
        [TestCase("tmp")]
        public void ReparsePointsAreRejectedAtEveryFileBoundary(string where)
        {
            if (Path.DirectorySeparatorChar != '\\') Assert.Ignore("Windows junction fixture.");
            var external = Path.Combine(_root, "external");
            Directory.CreateDirectory(external);
            File.WriteAllText(Path.Combine(external, "sentinel.txt"), "original");
            if (where != "root" && where != "directory" && where != "tmp") Assert.That(SaveOnce("M1"), Is.EqualTo(ReferenceSaveResult.Saved));
            var link = where == "root" ? _paths.RootDirectory : where == "directory" ? Dir : where == "records" ? RecordsPath :
                where == "key" ? KeyPath : where == "lock" ? LockPath : TempKeyPath;
            if (File.Exists(link)) File.Delete(link);
            Junction(link, external);
            try
            {
                using (var session = _store.OpenSession())
                    Assert.That(session.Save(Record(), "M2", CancellationToken.None), Is.EqualTo(ReferenceSaveResult.Failed));
                Assert.That(_store.ReadAll(CancellationToken.None).Status,
                    Is.EqualTo(where == "tmp" ? ReferenceReadStatus.Empty : ReferenceReadStatus.Failed));
                Assert.That(_store.DeleteAll(CancellationToken.None), Is.EqualTo(ReferenceDeleteResult.Failed));
                Assert.That(Directory.GetFileSystemEntries(external).Select(Path.GetFileName), Is.EqualTo(new[] { "sentinel.txt" }));
                Assert.That(File.ReadAllText(Path.Combine(external, "sentinel.txt")), Is.EqualTo("original"));
            }
            finally { if (Directory.Exists(link)) Directory.Delete(link); }
        }

        private static JObject BigBoard(int units)
        {
            var json = Fixture();
            json["info"]["participants"][0]["units"] = new JArray(Enumerable.Range(0, units).Select(i => new JObject
            {
                ["character_id"] = new string('U', 96), ["tier"] = 1,
                ["itemNames"] = new JArray(Enumerable.Repeat(new string('I', 96), 16))
            }));
            return json;
        }
    }
}
