namespace SpacePulse.Host.Infrastructure;

/// <summary>
/// <c>dotnet SpacePulse.Host.dll --healthcheck [url]</c>: container healthcheck probe (the aspnet image has no curl).
/// Exit code 0 when the URL answers 200 within 5 s, otherwise 1. Does not start the web host.
/// </summary>
internal static class HealthProbe
{
    public const string Argument = "--healthcheck";
    public const string DefaultUrl = "http://localhost:8080/health/ready";

    public static async Task<int> RunAsync(string[] args)
    {
        var url = args.Length > 1 ? args[1] : DefaultUrl;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            await Console.Error.WriteLineAsync("healthcheck: invalid URL");
            return 1;
        }

        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        try
        {
            using var response = await client.GetAsync(uri);
            await Console.Out.WriteLineAsync($"healthcheck: {(int)response.StatusCode}");
            return response.IsSuccessStatusCode ? 0 : 1;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            await Console.Error.WriteLineAsync($"healthcheck: {ex.GetType().Name}");
            return 1;
        }
    }
}
