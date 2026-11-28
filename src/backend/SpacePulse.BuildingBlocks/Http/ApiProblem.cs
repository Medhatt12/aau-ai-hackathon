using System.Diagnostics;
using Microsoft.AspNetCore.Http;

namespace SpacePulse.BuildingBlocks.Http;

/// <summary>
/// Problem codes from rest-api-v1 §3 used by ITER-00 endpoints.
/// </summary>
public static class ProblemCodes
{
    public const string ValidationFailed = "validation.failed";
    public const string AuthRequired = "auth.required";
    public const string AuthInvalidCredentials = "auth.invalid-credentials";
    public const string AuthForbidden = "auth.forbidden";
    public const string AuthRateLimited = "auth.rate-limited";
    public const string RequestOriginInvalid = "request.origin-invalid";
    public const string RequestJsonRequired = "request.json-required";
    public const string ResourceNotFound = "resource.not-found";
    public const string ServerError = "server.error";

    public const string TypePrefix = "https://spacepulse.local/problems/";

    /// <summary>Default code for a status code when an endpoint did not set one explicitly.</summary>
    public static string ForStatus(int statusCode) => statusCode switch
    {
        StatusCodes.Status400BadRequest => ValidationFailed,
        StatusCodes.Status401Unauthorized => AuthRequired,
        StatusCodes.Status403Forbidden => AuthForbidden,
        StatusCodes.Status404NotFound => ResourceNotFound,
        StatusCodes.Status415UnsupportedMediaType => RequestJsonRequired,
        StatusCodes.Status429TooManyRequests => AuthRateLimited,
        _ when statusCode >= 500 => ServerError,
        _ => ValidationFailed,
    };

    /// <summary>Generic, user-safe detail texts (no internals).</summary>
    public static string DefaultDetail(string code) => code switch
    {
        AuthRequired => "Sign-in required",
        AuthInvalidCredentials => "Invalid sign-in",
        AuthForbidden => "You are not allowed to perform this action",
        AuthRateLimited => "Too many sign-in attempts. Please try again later",
        RequestOriginInvalid => "Request origin is not allowed",
        RequestJsonRequired => "Content-Type must be application/json",
        ResourceNotFound => "Resource not found",
        ServerError => "An unexpected error occurred",
        _ => "The request is invalid",
    };
}

/// <summary>
/// Writes RFC 9457 ProblemDetails in the rest-api-v1 §3 shape:
/// <c>{ type, title, status, detail, code, traceId }</c> (traceId is added by the host's ProblemDetails customisation).
/// </summary>
public static class ApiProblem
{
    public static IResult Result(int statusCode, string code, string? detail = null) =>
        Results.Problem(
            statusCode: statusCode,
            title: TitleFor(statusCode),
            detail: detail ?? ProblemCodes.DefaultDetail(code),
            type: ProblemCodes.TypePrefix + code,
            extensions: new Dictionary<string, object?> { ["code"] = code });

    /// <summary>Writes the problem directly (for middleware / authentication events).</summary>
    public static Task WriteAsync(HttpContext context, int statusCode, string code, string? detail = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Response.StatusCode = statusCode;
        return Result(statusCode, code, detail).ExecuteAsync(context);
    }

    public static string TitleFor(int statusCode) => statusCode switch
    {
        400 => "Bad Request",
        401 => "Unauthorized",
        403 => "Forbidden",
        404 => "Not Found",
        409 => "Conflict",
        415 => "Unsupported Media Type",
        429 => "Too Many Requests",
        503 => "Service Unavailable",
        _ when statusCode >= 500 => "Internal Server Error",
        _ => "Error",
    };

    public static string CurrentTraceId(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return Activity.Current?.Id ?? context.TraceIdentifier;
    }
}
