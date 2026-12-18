using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using GuessWho.Catalog.Application.Abstractions;

namespace GuessWho.Catalog.Infrastructure.Imports;

/// <summary>
/// The in-process queue between the API and the <see cref="ImportWorker"/>: an unbounded channel of job ids.
/// An id already waiting in the channel is not added twice. The channel is only a fast path: the jobs live in
/// the database, and the worker reads the queued ones from there on startup and every
/// <see cref="ImportQueueOptions.SweepInterval"/>.
/// </summary>
internal sealed class ChannelImportJobDispatcher : IImportJobDispatcher
{
    private readonly Channel<Guid> _channel = Channel.CreateUnbounded<Guid>(new UnboundedChannelOptions
    {
        SingleReader = false,
        SingleWriter = false,
    });

    private readonly ConcurrentDictionary<Guid, byte> _waiting = new();

    /// <summary>Ids in the channel that no worker has taken yet.</summary>
    public int Waiting => _waiting.Count;

    public void Dispatch(Guid jobId)
    {
        if (_waiting.TryAdd(jobId, 0) && !_channel.Writer.TryWrite(jobId))
        {
            _waiting.TryRemove(jobId, out _);
        }
    }

    /// <summary>Job ids as they are dispatched; several workers may read at once, each id reaches one of them.</summary>
    public async IAsyncEnumerable<Guid> ReadAllAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var jobId in _channel.Reader.ReadAllAsync(cancellationToken))
        {
            _waiting.TryRemove(jobId, out _);
            yield return jobId;
        }
    }
}
