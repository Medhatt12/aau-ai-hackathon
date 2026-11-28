using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using SpacePulse.BuildingBlocks.Http;

namespace SpacePulse.Host.Security;

/// <summary>
/// ADR-0007 (F-03) CSRF guard for every state-changing request (POST/PUT/PATCH/DELETE, incl. login/logout):
/// 415 <c>request.json-required</c> unless <c>Content-Type: application/json</c>;
/// 403 <c>request.origin-invalid</c> unless <c>Origin</c> equals <c>SpacePulse:Security:AllowedOrigin</c>.
/// Runs as middleware so it also covers endpoints added later. No CORS policy is registered.
/// </summary>
internal sealed class CsrfProtectionMiddleware(RequestDelegate next, IOptions<SecurityOptions> options)
{
    public Task InvokeAsync(HttpContext context)
    {
        var method = context.Request.Method;
        if (HttpMethods.IsPost(method) || HttpMethods.IsPut(method) || HttpMethods.IsPatch(method) || HttpMethods.IsDelete(method))
        {
            if (!IsJson(context.Request.ContentType))
            {
                return ApiProblem.WriteAsync(context, StatusCodes.Status415UnsupportedMediaType, ProblemCodes.RequestJsonRequired);
            }

            var origin = context.Request.Headers.Origin;
            if (origin.Count != 1 || !string.Equals(origin[0], options.Value.AllowedOrigin, StringComparison.Ordinal))
            {
                return ApiProblem.WriteAsync(context, StatusCodes.Status403Forbidden, ProblemCodes.RequestOriginInvalid);
            }
        }

        return next(context);
    }

    private static bool IsJson(string? contentType) =>
        MediaTypeHeaderValue.TryParse(contentType, out var mediaType)
        && mediaType.MediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase);
}
