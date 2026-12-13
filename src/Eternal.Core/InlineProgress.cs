namespace Eternal.Core;

// Reports on the caller's thread. Progress{T} on a background thread queues each report to the thread pool, where
// it can land after the work it describes has already finished.
internal sealed class InlineProgress<T>(Action<T> report) : IProgress<T>
{
    public void Report(T value) => report(value);
}
