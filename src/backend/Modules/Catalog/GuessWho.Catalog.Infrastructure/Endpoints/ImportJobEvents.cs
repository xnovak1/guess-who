using System.Net.ServerSentEvents;
using System.Text.Json;
using GuessWho.Catalog.Application.Imports;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;

namespace GuessWho.Catalog.Infrastructure.Endpoints;

/// <summary>
/// The import status stream (<c>GET /api/catalog/admin/import-jobs/events</c>) as server-sent events, which the
/// browser's <c>EventSource</c> reads and reconnects by itself.
/// </summary>
internal static class ImportJobEvents
{
    /// <summary>Carries an <see cref="ImportJobDetails"/> as JSON each time a job is queued, starts or finishes.</summary>
    public const string ImportEvent = "import";

    /// <summary>Has no data, so <c>EventSource</c> never dispatches it; it only keeps idle proxies from closing the stream.</summary>
    public const string HeartbeatEvent = "heartbeat";

    public static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(20);

    public static async Task Stream(HttpContext context, ImportJobNotifier notifier, IOptions<JsonOptions> json)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(json);

        var cancellationToken = context.RequestAborted;

        // Subscribe before answering, so every change after the client sees the stream open reaches it. The
        // subscription ends with the request, or earlier when writing to the client fails.
        using var subscription = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var updates = notifier.Subscribe(subscription.Token);

        var response = context.Response;
        response.ContentType = "text/event-stream";
        response.Headers.CacheControl = "no-cache";
        response.Headers["X-Accel-Buffering"] = "no"; // nginx: pass each event on at once
        context.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();

        try
        {
            await response.StartAsync(cancellationToken);
            await response.Body.FlushAsync(cancellationToken);
            await SseFormatter.WriteAsync(
                WithHeartbeats(updates, subscription),
                response.Body,
                (item, buffer) =>
                {
                    if (item.Data is { } job)
                    {
                        using var writer = new Utf8JsonWriter(buffer);
                        JsonSerializer.Serialize(writer, job, json.Value.SerializerOptions);
                    }
                },
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The admin closed the page.
        }
    }

    private static async IAsyncEnumerable<SseItem<ImportJobDetails?>> WithHeartbeats(
        IAsyncEnumerable<ImportJobDetails> updates, CancellationTokenSource subscription)
    {
        var cancellationToken = subscription.Token;
        var enumerator = updates.GetAsyncEnumerator(cancellationToken);
        var next = enumerator.MoveNextAsync().AsTask();
        try
        {
            while (true)
            {
                using var heartbeat = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                var delay = Task.Delay(HeartbeatInterval, heartbeat.Token);
                if (await Task.WhenAny(next, delay) == next)
                {
                    await heartbeat.CancelAsync();
                    if (!await next)
                    {
                        yield break;
                    }

                    yield return new SseItem<ImportJobDetails?>(enumerator.Current, ImportEvent);
                    next = enumerator.MoveNextAsync().AsTask();
                }
                else
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    yield return new SseItem<ImportJobDetails?>(null, HeartbeatEvent);
                }
            }
        }
        finally
        {
            // A read may still be pending: end the subscription, let the read finish, then release it.
            await subscription.CancelAsync();
            await next.ContinueWith(_ => { }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            await enumerator.DisposeAsync();
        }
    }
}
