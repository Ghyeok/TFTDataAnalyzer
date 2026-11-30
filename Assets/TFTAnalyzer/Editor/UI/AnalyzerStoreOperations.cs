using System;
using System.Threading;
using System.Threading.Tasks;

namespace TFTAnalyzer.Editor.UI
{
    internal sealed class AnalyzerStoreOperations
    {
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private int _entered;
        // Shared across windows and bindings; closing one view cannot release an active operation.
        internal static AnalyzerStoreOperations Shared { get; } = new AnalyzerStoreOperations();
        /// <summary>Successful acquisitions so far; lets tests prove an operation takes the gate exactly once.</summary>
        internal int Entered => Volatile.Read(ref _entered);
        /// <summary>Whether an operation currently owns the gate.</summary>
        internal bool IsHeld => _gate.CurrentCount == 0;

        internal async Task<T> RunAsync<T>(Func<Task<T>> operation, CancellationToken token)
        {
            if (operation == null) throw new ArgumentNullException(nameof(operation));
            await _gate.WaitAsync(token);
            Interlocked.Increment(ref _entered);
            try
            {
                token.ThrowIfCancellationRequested();
                return await operation();
            }
            finally { _gate.Release(); }
        }

        /// <summary>
        /// Runs only if the gate is free right now (WaitAsync(0)); otherwise returns (false, default) without queueing,
        /// so a confirmed destructive operation can never run later against state the user has not seen.
        /// </summary>
        internal async Task<(bool Ran, T Result)> TryRunAsync<T>(Func<Task<T>> operation, CancellationToken token)
        {
            if (operation == null) throw new ArgumentNullException(nameof(operation));
            token.ThrowIfCancellationRequested();
            if (!await _gate.WaitAsync(0, token)) return (false, default(T));
            Interlocked.Increment(ref _entered);
            try
            {
                token.ThrowIfCancellationRequested();
                return (true, await operation());
            }
            finally { _gate.Release(); }
        }
    }
}
