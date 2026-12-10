using Interviewer.Core;
using Interviewer.Web.Errors;

namespace Interviewer.Web.Security;

/// <summary>
/// The loopback-only guard (spec 4): Host allowlist against DNS rebinding, Origin allowlist plus the custom
/// <c>X-Interviewer</c> header on every state-changing request (CSRF), and the security headers of every response.
/// </summary>
public sealed class LocalOnlyMiddleware(RequestDelegate next, WebOptions options)
{
    public const string CustomHeader = "X-Interviewer";

    private const string ContentSecurityPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; connect-src 'self'; font-src 'self'; frame-ancestors 'none'; base-uri 'none'";

    public async Task InvokeAsync(HttpContext context)
    {
        var headers = context.Response.Headers;
        headers.ContentSecurityPolicy = ContentSecurityPolicy;
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "no-referrer";
        headers["Permissions-Policy"] = "microphone=(self), camera=(), geolocation=()";
        if (context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
        {
            headers.CacheControl = "no-store";
        }

        if (!options.AllowedHosts.Contains(context.Request.Host.ToString(), StringComparer.OrdinalIgnoreCase))
        {
            await ProblemMapper.WriteAsync(
                context,
                ProblemMapper.Build(StatusCodes.Status400BadRequest, "bad_host", "the Host header is not 127.0.0.1 or localhost on the app's port", ExitCodes.Usage));
            return;
        }

        var origin = context.Request.Headers.Origin.ToString();
        var safeMethod = HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method);
        var originAllowed = options.AllowedOrigins.Contains(origin, StringComparer.OrdinalIgnoreCase);
        var denied = safeMethod
            ? origin.Length > 0 && !originAllowed ? "the Origin is not allowed" : null
            : !originAllowed ? "a state-changing request needs an allowed Origin"
            : context.Request.Headers[CustomHeader] != "1" ? $"a state-changing request needs the header {CustomHeader}: 1"
            : null;
        if (denied is not null)
        {
            await ProblemMapper.WriteAsync(
                context,
                ProblemMapper.Build(StatusCodes.Status403Forbidden, "forbidden_origin", denied, ExitCodes.Usage));
            return;
        }

        await next(context);
    }
}
