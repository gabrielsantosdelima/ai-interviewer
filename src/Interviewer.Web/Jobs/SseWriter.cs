using System.Globalization;
using System.Text;

namespace Interviewer.Web.Jobs;

/// <summary>
/// Streams a job as <c>text/event-stream</c>: every event after <c>Last-Event-ID</c> (replay on reconnect), then new ones
/// as they happen, a <c>: ping</c> comment every <see cref="Heartbeat"/> of silence, and the end of the stream once the
/// job is finished.
/// </summary>
public static class SseWriter
{
    public static readonly TimeSpan Heartbeat = TimeSpan.FromSeconds(15);

    public static async Task WriteAsync(HttpContext context, Job job, CancellationToken cancellationToken)
    {
        var response = context.Response;
        response.StatusCode = StatusCodes.Status200OK;
        response.ContentType = "text/event-stream";
        response.Headers.CacheControl = "no-store";
        response.Headers["X-Accel-Buffering"] = "no";
        await response.Body.FlushAsync(cancellationToken);

        var lastId = LastEventId(context.Request);
        while (!cancellationToken.IsCancellationRequested)
        {
            var (events, finished, changed) = job.Read(lastId);
            foreach (var e in events)
            {
                await response.WriteAsync(Format(e), Encoding.UTF8, cancellationToken);
                lastId = e.Id;
            }

            await response.Body.FlushAsync(cancellationToken);
            if (finished)
            {
                return;
            }

            try
            {
                await changed.WaitAsync(Heartbeat, cancellationToken);
            }
            catch (TimeoutException)
            {
                await response.WriteAsync(": ping\n\n", Encoding.UTF8, cancellationToken);
                await response.Body.FlushAsync(cancellationToken);
            }
        }
    }

    public static string Format(JobEvent e) =>
        $"id: {e.Id.ToString(CultureInfo.InvariantCulture)}\nevent: {e.Event}\ndata: {e.Data.GetRawText()}\n\n";

    /// <summary>The Last-Event-ID header (or <c>?lastEventId=</c>), 0 when absent or malformed.</summary>
    public static long LastEventId(HttpRequest request)
    {
        var text = request.Headers["Last-Event-ID"].FirstOrDefault() ?? request.Query["lastEventId"].FirstOrDefault();
        return long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : 0;
    }
}
