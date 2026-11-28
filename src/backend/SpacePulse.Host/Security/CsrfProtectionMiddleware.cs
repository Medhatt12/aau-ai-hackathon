using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using SpacePulse.BuildingBlocks.Http;

namespace SpacePulse.Host.Security;

/// <summary>
/// ADR-0007 (F-03) CSRF guard for every state-changing request (POST/PUT/PATCH/DELETE, incl. login/logout):
/// 415 <c>request.json-required</c> unless <c>Content-Type: application/json</c>;
/// 403 <c>request.origin-invalid</c> unless <c>Origin</c> equals <c>SpacePulse:Security:AllowedOrigin</c>.
/// Hub branch (design §6.1, SR-RT-02, TM-07 CSWSH): <b>every</b> request under <c>/hubs/</c> (any method, incl. the
/// WebSocket upgrade GET) needs exactly one matching <c>Origin</c>; the JSON content-type rule is not applied there.
/// Runs as middleware (before authentication) so it also covers endpoints added later. No CORS policy is registered.
/// </summary>
internal sealed class CsrfProtectionMiddleware(RequestDelegate next, IOptions<SecurityOptions> options)
{
    public Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.StartsWithSegments("/hubs", StringComparison.OrdinalIgnoreCase))
        {
            return HasAllowedOrigin(context)
                ? next(context)
                : ApiProblem.WriteAsync(context, StatusCodes.Status403Forbidden, ProblemCodes.RequestOriginInvalid);
        }

        var method = context.Request.Method;
        if (HttpMethods.IsPost(method) || HttpMethods.IsPut(method) || HttpMethods.IsPatch(method) || HttpMethods.IsDelete(method))
        {
            if (!IsJson(context.Request.ContentType))
            {
                return ApiProblem.WriteAsync(context, StatusCodes.Status415UnsupportedMediaType, ProblemCodes.RequestJsonRequired);
            }

            if (!HasAllowedOrigin(context))
            {
                return ApiProblem.WriteAsync(context, StatusCodes.Status403Forbidden, ProblemCodes.RequestOriginInvalid);
            }
        }

        return next(context);
    }

    private bool HasAllowedOrigin(HttpContext context)
    {
        var origin = context.Request.Headers.Origin;
        return origin.Count == 1 && string.Equals(origin[0], options.Value.AllowedOrigin, StringComparison.Ordinal);
    }

    private static bool IsJson(string? contentType) =>
        MediaTypeHeaderValue.TryParse(contentType, out var mediaType)
        && mediaType.MediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase);
}
