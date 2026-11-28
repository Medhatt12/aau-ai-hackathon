using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using SpacePulse.BuildingBlocks.Http;
using SpacePulse.BuildingBlocks.Security;
using SpacePulse.Modules.Bookings.Application;
using SpacePulse.Modules.Bookings.Contracts;

namespace SpacePulse.Modules.Bookings.Endpoints;

/// <summary>
/// R2, R3, B1–B5, S1 (rest-api-v1, feat-002 design §7, feat-003-004 design §4.5/§4.7). Endpoints are thin: authentication via policy, object-level
/// checks inside the use cases. GET handlers only call read use cases (no state change on GET, SR-BKG-15).
/// </summary>
internal static class BookingEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/v1").RequireAuthorization(Policies.Employee).WithTags("Bookings");

        api.MapGet("/rooms/availability", GetAvailabilityAsync).RequireRateLimiting(RateLimitPolicies.UserRead);
        api.MapGet("/rooms/{roomId}/schedule", GetScheduleAsync).RequireRateLimiting(RateLimitPolicies.UserRead);
        api.MapPost("/bookings", CreateAsync).RequireRateLimiting(RateLimitPolicies.UserWrite);
        api.MapGet("/bookings/mine", GetMineAsync).RequireRateLimiting(RateLimitPolicies.UserRead);
        api.MapGet("/bookings/{id}", GetAsync).RequireRateLimiting(RateLimitPolicies.UserRead);
        api.MapPost("/bookings/{id}/cancel", CancelAsync).RequireRateLimiting(RateLimitPolicies.UserWrite);

        // B5 (design §4.5): body `{}` — no field is bound (server time only, SR-REL-08); CSRF rule via the global middleware.
        api.MapPost("/bookings/{id}/check-in", CheckInAsync).RequireRateLimiting(RateLimitPolicies.UserWrite);

        // S1 (design §4.7): read-only; timers come from configuration only (SR-REL-07).
        api.MapGet("/settings/timers", (TimerSettingsQuery query) => Results.Ok(query.Get())).RequireRateLimiting(RateLimitPolicies.UserRead);
    }

    private static async Task<IResult> CheckInAsync(string id, ClaimsPrincipal user, BookingCommands commands, CancellationToken cancellationToken) =>
        Caller(user) is { } caller
            ? ToResult(await commands.CheckInAsync(caller, id, cancellationToken), Results.Ok)
            : Unauthenticated();

    private static async Task<IResult> GetAvailabilityAsync(
        [FromQuery] string? startUtc,
        [FromQuery] string? endUtc,
        [FromQuery] string? attendees,
        BookingQueries queries,
        CancellationToken cancellationToken) =>
        ToResult(await queries.GetAvailabilityAsync(startUtc, endUtc, attendees, cancellationToken), Results.Ok);

    private static async Task<IResult> GetScheduleAsync(
        string roomId,
        [FromQuery] string? fromUtc,
        [FromQuery] string? toUtc,
        ClaimsPrincipal user,
        BookingQueries queries,
        CancellationToken cancellationToken) =>
        Caller(user) is { } caller
            ? ToResult(await queries.GetScheduleAsync(caller, roomId, fromUtc, toUtc, cancellationToken), Results.Ok)
            : Unauthenticated();

    private static async Task<IResult> CreateAsync(
        CreateBookingRequest? request,
        ClaimsPrincipal user,
        BookingCommands commands,
        CancellationToken cancellationToken) =>
        Caller(user) is { } caller
            ? ToResult(await commands.CreateAsync(caller, request, cancellationToken), b => Results.Created($"/api/v1/bookings/{b.BookingId:D}", b))
            : Unauthenticated();

    private static async Task<IResult> GetMineAsync(
        [FromQuery] string? fromUtc,
        [FromQuery] string? toUtc,
        ClaimsPrincipal user,
        BookingQueries queries,
        CancellationToken cancellationToken) =>
        Caller(user) is { } caller
            ? ToResult(await queries.GetMineAsync(caller, fromUtc, toUtc, cancellationToken), Results.Ok)
            : Unauthenticated();

    private static async Task<IResult> GetAsync(string id, ClaimsPrincipal user, BookingQueries queries, CancellationToken cancellationToken) =>
        Caller(user) is { } caller
            ? ToResult(await queries.GetAsync(caller, id, cancellationToken), Results.Ok)
            : Unauthenticated();

    private static async Task<IResult> CancelAsync(
        string id,
        CancelBookingRequest? request,
        ClaimsPrincipal user,
        BookingCommands commands,
        CancellationToken cancellationToken) =>
        Caller(user) is { } caller
            ? ToResult(await commands.CancelAsync(caller, id, request, cancellationToken), Results.Ok)
            : Unauthenticated();

    private static BookingCaller? Caller(ClaimsPrincipal user) =>
        user.GetUserId() is { } userId && user.FindFirst(SpacePulseClaimTypes.Role)?.Value is { Length: > 0 } role
            ? new BookingCaller(userId, role)
            : null;

    private static IResult Unauthenticated() => ApiProblem.Result(StatusCodes.Status401Unauthorized, ProblemCodes.AuthRequired);

    private static IResult ToResult<T>(Outcome<T> outcome, Func<T, IResult> onSuccess)
    {
        if (outcome.Error is { } error)
        {
            return error.Errors is { } errors
                ? ApiProblem.Validation(errors, error.Detail)
                : ApiProblem.Result(error.Status, error.Code, error.Detail);
        }

        return onSuccess(outcome.Value!);
    }
}
