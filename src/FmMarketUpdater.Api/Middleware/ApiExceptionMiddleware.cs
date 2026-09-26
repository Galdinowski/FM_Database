using FmMarketUpdater.Core.Domain;

namespace FmMarketUpdater.Api.Middleware;

public sealed class ApiExceptionMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (DailyQuotaException ex)
        {
            await WriteError(context, StatusCodes.Status409Conflict, new { error = ex.Message, code = "quota" });
        }
        catch (InvalidOperationException ex)
        {
            await WriteError(context, StatusCodes.Status400BadRequest, new { error = ex.Message });
        }
        catch (ArgumentException ex)
        {
            await WriteError(context, StatusCodes.Status400BadRequest, new { error = ex.Message });
        }
    }

    private static Task WriteError(HttpContext context, int statusCode, object body)
    {
        context.Response.StatusCode = statusCode;
        return context.Response.WriteAsJsonAsync(body);
    }
}

public static class ApiExceptionMiddlewareExtensions
{
    public static IApplicationBuilder UseApiExceptionMapping(this IApplicationBuilder app) =>
        app.UseMiddleware<ApiExceptionMiddleware>();
}
