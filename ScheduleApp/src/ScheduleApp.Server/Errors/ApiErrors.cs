using Tinapayan.Shared.Core.Rules;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.UseCases.Wire;

namespace ScheduleApp.Server.Errors;

/// <summary>
/// A use case's failure as the wire carries it (docs/adr/0002): a rule's refusal 422, a save over another PC's 409, no right
/// 403, no session 401, anything else 500, each with its words and kind (ApiError), which the app's client throws again as
/// the same exception. What isn't a refusal is logged as an error.
/// </summary>
internal static class ApiErrors
{
    public static IApplicationBuilder UseApiErrors(this IApplicationBuilder app) => app.Use(async (context, next) =>
    {
        try
        {
            await next(context);
        }
        catch (Exception exception) when (!context.Response.HasStarted && !context.RequestAborted.IsCancellationRequested)
        {
            var (status, error) = Of(exception);
            if (status == StatusCodes.Status500InternalServerError)
            {
                ServerLog.RequestFailed(
                    context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("ScheduleApp.Server"),
                    exception, context.Request.Method, context.Request.Path);
            }

            await WriteAsync(context, status, error);
        }
    });

    public static (int Status, ApiError Error) Of(Exception exception) => exception switch
    {
        NotSignedInException ended => (StatusCodes.Status401Unauthorized, new ApiError(ended.Message, ApiErrorKind.NotSignedIn)),
        NoRightException noRight => (StatusCodes.Status403Forbidden, new ApiError(noRight.Message, ApiErrorKind.NoRight)),
        SavedSinceException since => (StatusCodes.Status409Conflict, new ApiError(since.Message, ApiErrorKind.SavedSince)),
        BusinessRuleException rule => (StatusCodes.Status422UnprocessableEntity, new ApiError(rule.Message, ApiErrorKind.Rule)),
        _ => (StatusCodes.Status500InternalServerError, new ApiError(Failure.Of(exception).Text, ApiErrorKind.Failed)),
    };

    public static Task WriteAsync(HttpContext context, int status, ApiError error)
    {
        context.Response.StatusCode = status;
        return context.Response.WriteAsJsonAsync(error, WireJson.Default.ApiError);
    }
}
