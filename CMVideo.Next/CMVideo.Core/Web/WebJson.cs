using System.Net;
using System.Text.Json;

namespace CMVideo.Core.Web;

/// <summary>Reading JSON from free services, which are often briefly busy.</summary>
internal static class WebJson
{
    private const int Attempts = 5;

    /// <summary>Null means "no such page". Busy answers (429 and 5xx) are tried again.</summary>
    public static async Task<JsonDocument?> GetAsync(HttpClient http, string url, TimeSpan retryDelay, CancellationToken cancel)
    {
        for (int attempt = 1; ; attempt++)
        {
            using var response = await http.GetAsync(url, cancel);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return null;

            bool busy = response.StatusCode == HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500;
            if (busy && attempt < Attempts)
            {
                await Task.Delay(retryDelay * attempt, cancel);
                continue;
            }

            response.EnsureSuccessStatusCode();
            return await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancel), cancellationToken: cancel);
        }
    }

    public static string? Text(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()!.Trim()
            : null;

    /// <summary>Whether a failed request means the service can't be reached now, rather than a mistake of ours.</summary>
    public static bool IsUnreachable(Exception e, CancellationToken cancel) =>
        e is HttpRequestException or JsonException || (e is TaskCanceledException && !cancel.IsCancellationRequested);
}
