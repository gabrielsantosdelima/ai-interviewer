namespace Interviewer.Web.Errors;

/// <summary>Turns any exception of a request into a Problem Details body; unexpected ones are logged by type only.</summary>
public sealed class ErrorMiddleware(RequestDelegate next, ILogger<ErrorMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // The client went away: nothing to answer.
        }
        catch (Exception ex) when (!context.Response.HasStarted)
        {
            var problem = ProblemMapper.Map(ex);
            if (problem.Status >= StatusCodes.Status500InternalServerError)
            {
                // Type only: messages may carry local paths, never request content.
                logger.LogError("Request {Method} {Path} failed with {Type} ({Code})", context.Request.Method, context.Request.Path, ex.GetType().Name, problem.Code);
            }

            await ProblemMapper.WriteAsync(context, problem);
        }
    }
}
