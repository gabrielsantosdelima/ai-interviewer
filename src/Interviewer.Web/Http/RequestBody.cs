using System.Text.Json;
using Interviewer.Web.Errors;
using Interviewer.Web.Json;

namespace Interviewer.Web.Http;

/// <summary>Reads request bodies with explicit limits and the error mapping of spec 3.2 (413, 415, 400).</summary>
public static class RequestBody
{
    /// <summary>JSON bodies (a JD or extras of 100,000 characters fits).</summary>
    public const int JsonLimit = 512 * 1024;

    /// <summary>The CV upload: 20 MB of file plus the multipart framing.</summary>
    public const long UploadLimit = 20L * 1024 * 1024 + 64 * 1024;

    /// <summary>Reads and deserializes a JSON body. Without a body, <paramref name="fallback"/> is returned when given, else 400.</summary>
    public static async Task<T> ReadJsonAsync<T>(HttpContext context, T? fallback = null)
        where T : class
    {
        var request = context.Request;
        if (request.ContentLength > JsonLimit)
        {
            throw ApiException.TooLarge($"the JSON body is larger than {JsonLimit / 1024} KB");
        }

        var bytes = await ReadAllAsync(request.Body, JsonLimit, context.RequestAborted);
        if (bytes.Length == 0)
        {
            return fallback ?? throw ApiException.BadRequest("a JSON body is required");
        }

        if (!IsJson(request.ContentType))
        {
            throw ApiException.UnsupportedMediaType("send the body as application/json");
        }

        try
        {
            return JsonSerializer.Deserialize(bytes, WebJson.Info<T>()) ?? throw ApiException.BadRequest("the JSON body must be an object");
        }
        catch (JsonException ex)
        {
            throw ApiException.BadRequest(
                "malformed JSON body or unknown property",
                [new(ProblemMapper.JsonPath(ex), ProblemMapper.Clean(ex.Message))]);
        }
    }

    /// <summary>The raw JSON bytes of a body (same limits and checks), for callers that parse it themselves.</summary>
    public static async Task<byte[]> ReadJsonBytesAsync(HttpContext context)
    {
        var request = context.Request;
        if (request.ContentLength > JsonLimit)
        {
            throw ApiException.TooLarge($"the JSON body is larger than {JsonLimit / 1024} KB");
        }

        var bytes = await ReadAllAsync(request.Body, JsonLimit, context.RequestAborted);
        if (bytes.Length == 0)
        {
            throw ApiException.BadRequest("a JSON body is required");
        }

        return IsJson(request.ContentType) ? bytes : throw ApiException.UnsupportedMediaType("send the body as application/json");
    }

    /// <summary>Caps the number of bytes the form reader may take from the request: more throws 413.</summary>
    public static void LimitBody(HttpContext context, long limit)
    {
        if (context.Request.ContentLength > limit)
        {
            throw ApiException.TooLarge($"the request body is larger than {limit / (1024 * 1024)} MB");
        }

        context.Request.Body = new LimitedReadStream(context.Request.Body, limit);
    }

    private static bool IsJson(string? contentType) =>
        contentType is not null
        && System.Net.Http.Headers.MediaTypeHeaderValue.TryParse(contentType, out var media)
        && (string.Equals(media.MediaType, "application/json", StringComparison.OrdinalIgnoreCase)
            || (media.MediaType?.EndsWith("+json", StringComparison.OrdinalIgnoreCase) ?? false));

    private static async Task<byte[]> ReadAllAsync(Stream body, int limit, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await body.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > limit)
            {
                throw ApiException.TooLarge($"the JSON body is larger than {limit / 1024} KB");
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    private sealed class LimitedReadStream(Stream inner, long limit) : Stream
    {
        private long _total;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => Count(inner.Read(buffer, offset, count));

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            Count(await inner.ReadAsync(buffer, cancellationToken));

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        private int Count(int read)
        {
            _total += read;
            return _total > limit
                ? throw ApiException.TooLarge($"the request body is larger than {limit / (1024 * 1024)} MB")
                : read;
        }
    }
}
