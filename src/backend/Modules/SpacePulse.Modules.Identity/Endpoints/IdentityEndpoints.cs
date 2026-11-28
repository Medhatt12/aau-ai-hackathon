using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using SpacePulse.BuildingBlocks.Http;
using SpacePulse.BuildingBlocks.Security;
using SpacePulse.Modules.Identity.Application;
using SpacePulse.Modules.Identity.Contracts;

namespace SpacePulse.Modules.Identity.Endpoints;

internal static partial class IdentityEndpoints
{
    public const string LoginRateLimitPolicy = "auth-login";

    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/auth").WithTags("Auth");

        group.MapPost("/login", LoginAsync)
            .AllowAnonymous()
            .RequireRateLimiting(LoginRateLimitPolicy);

        group.MapPost("/logout", LogoutAsync).RequireAuthorization(Policies.Employee);

        group.MapGet("/me", MeAsync).RequireAuthorization(Policies.Employee);
    }

    private static async Task<IResult> LoginAsync(
        LoginRequest? request,
        HttpContext context,
        AuthService auth,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Password))
        {
            return ApiProblem.Result(StatusCodes.Status400BadRequest, ProblemCodes.ValidationFailed, "E-mail and password are required");
        }

        var logger = loggerFactory.CreateLogger("SpacePulse.Identity.Auth");
        var user = await auth.ValidateCredentialsAsync(request.Email, request.Password, cancellationToken);
        if (user is null)
        {
            // BR-032: no e-mail, name or password in logs.
            LogSignInFailed(logger);
            return ApiProblem.Result(StatusCodes.Status401Unauthorized, ProblemCodes.AuthInvalidCredentials, "Invalid sign-in");
        }

        var sessionId = await auth.CreateSessionAsync(user.Id, cancellationToken);

        // SEC-05: a valid incoming session cookie is replaced, not kept alongside the new session.
        if (context.User.GetSessionId() is { } previousSessionId)
        {
            await auth.RevokeSessionAsync(previousSessionId, cancellationToken);
        }

        var principal = ClaimsPrincipalExtensions.CreatePrincipal(user.Id, user.Role, sessionId);
        await context.SignInAsync(SpacePulseAuthentication.Scheme, principal, new AuthenticationProperties { IsPersistent = false });
        LogSignedIn(logger, user.Id);
        return Results.Ok(new MeResponse(user.Id, user.DisplayName, user.Role));
    }

    private static async Task<IResult> LogoutAsync(HttpContext context, AuthService auth, ILoggerFactory loggerFactory, CancellationToken cancellationToken)
    {
        var sessionId = context.User.GetSessionId();
        if (sessionId is { } id)
        {
            await auth.RevokeSessionAsync(id, cancellationToken);
        }

        await context.SignOutAsync(SpacePulseAuthentication.Scheme);
        var logger = loggerFactory.CreateLogger("SpacePulse.Identity.Auth");
        if (context.User.GetUserId() is { } userId)
        {
            LogSignedOut(logger, userId);
        }

        return Results.NoContent();
    }

    private static async Task<IResult> MeAsync(HttpContext context, AuthService auth, CancellationToken cancellationToken)
    {
        var me = context.User.GetUserId() is { } userId ? await auth.GetMeAsync(userId, cancellationToken) : null;
        return me is null
            ? ApiProblem.Result(StatusCodes.Status401Unauthorized, ProblemCodes.AuthRequired)
            : Results.Ok(me);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Sign-in failed (invalid credentials)")]
    private static partial void LogSignInFailed(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "User {UserId} signed in")]
    private static partial void LogSignedIn(ILogger logger, Guid userId);

    [LoggerMessage(Level = LogLevel.Information, Message = "User {UserId} signed out")]
    private static partial void LogSignedOut(ILogger logger, Guid userId);
}
