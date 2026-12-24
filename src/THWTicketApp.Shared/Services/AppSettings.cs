namespace THWTicketApp.Shared.Services;

public class AppSettings
{
    public string ApiBaseUrl { get; set; } = string.Empty;
    public int ConnectionTimeoutSeconds { get; set; } = 30;
    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiBaseUrl);

    /// <summary>
    /// Trims a stored or user-entered API URL and lifts a v1 address to v2.
    /// The app talks to /api/v2; installs from before the switch still have a
    /// /api/v1 URL in local storage.
    /// </summary>
    public static string NormalizeApiUrl(string? url)
    {
        var trimmed = (url ?? string.Empty).Trim().TrimEnd('/');
        return trimmed.EndsWith("/api/v1", StringComparison.OrdinalIgnoreCase)
            ? trimmed[..^"/api/v1".Length] + "/api/v2"
            : trimmed;
    }
}
