using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace GuessWho.Catalog.Application.Imports;

/// <summary>
/// Tells every listening admin (the server-sent events stream) when an import job changes. In memory and per
/// process: a listener sees the changes made by this backend instance from the moment it subscribes.
/// </summary>
public sealed class ImportJobNotifier
{
    /// <summary>Updates kept for a listener that reads slowly; older ones are dropped first.</summary>
    internal const int ListenerBuffer = 256;

    private readonly ConcurrentDictionary<Guid, Channel<ImportJobDetails>> _listeners = new();

    /// <summary>Listeners currently subscribed.</summary>
    public int ListenerCount => _listeners.Count;

    public void Publish(ImportJobDetails update)
    {
        ArgumentNullException.ThrowIfNull(update);

        foreach (var listener in _listeners.Values)
        {
            listener.Writer.TryWrite(update);
        }
    }

    /// <summary>
    /// Every update published from now until <paramref name="cancellationToken"/> is cancelled. The subscription
    /// starts when this method is called, not when enumeration starts, so nothing published in between is missed.
    /// </summary>
    public IAsyncEnumerable<ImportJobDetails> Subscribe(CancellationToken cancellationToken)
    {
        var id = Guid.NewGuid();
        var channel = Channel.CreateBounded<ImportJobDetails>(new BoundedChannelOptions(ListenerBuffer)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
        });
        _listeners[id] = channel;
        var registration = cancellationToken.Register(() => Unsubscribe(id));

        return ReadAsync(id, channel.Reader, registration, cancellationToken);
    }

    private async IAsyncEnumerable<ImportJobDetails> ReadAsync(
        Guid id,
        ChannelReader<ImportJobDetails> reader,
        CancellationTokenRegistration registration,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var update in reader.ReadAllAsync(cancellationToken))
            {
                yield return update;
            }
        }
        finally
        {
            await registration.DisposeAsync();
            Unsubscribe(id);
        }
    }

    private void Unsubscribe(Guid id)
    {
        if (_listeners.TryRemove(id, out var channel))
        {
            channel.Writer.TryComplete();
        }
    }
}
