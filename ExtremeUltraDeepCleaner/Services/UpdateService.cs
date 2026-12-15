using System.Net.Http;
using System.Text.Json;

namespace ExtremeUltraDeepCleaner.Services
{
    /// <summary>Metadata returned by the update check endpoint.</summary>
    public class UpdateInfo
    {
        public string Version { get; set; } = string.Empty;
        public string ReleaseDate { get; set; } = string.Empty;
        public string DownloadUrl { get; set; } = string.Empty;
        public string Sha256Hash { get; set; } = string.Empty;
        public string ReleaseNotes { get; set; } = string.Empty;
    }

    /// <summary>Truthful result distinguishing up-to-date, update-available, and network/API errors.</summary>
    public sealed record UpdateCheckResult(
        bool Succeeded,
        bool UpdateAvailable,
        UpdateInfo? Update,
        string? ErrorMessage);

    public interface IUpdateService
    {
        Task<UpdateInfo?> CheckForUpdatesAsync(CancellationToken cancellationToken = default);
        Task<UpdateCheckResult> CheckForUpdatesDetailedAsync(CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Checks GitHub Releases for a newer version (read-only; never auto-downloads or executes anything).
    /// </summary>
    public class UpdateService : IUpdateService
    {
        private static readonly HttpClient SharedClient = CreateHttpClient();
        private readonly string _checkUrl;
        private readonly string _currentVersion;

        private static HttpClient CreateHttpClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("ExtremeUltraDeepCleaner/2.0");
            return client;
        }

        public UpdateService(string checkUrl, string currentVersion)
        {
            _checkUrl = checkUrl;
            _currentVersion = currentVersion;
        }

        public async Task<UpdateInfo?> CheckForUpdatesAsync(CancellationToken cancellationToken = default)
        {
            var detailed = await CheckForUpdatesDetailedAsync(cancellationToken).ConfigureAwait(false);
            return detailed.UpdateAvailable ? detailed.Update : null;
        }

        public async Task<UpdateCheckResult> CheckForUpdatesDetailedAsync(CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(_checkUrl) || !Uri.TryCreate(_checkUrl, UriKind.Absolute, out var uri) ||
                uri.Scheme != Uri.UriSchemeHttps)
            {
                return new UpdateCheckResult(false, false, null, "Update URL must be a valid HTTPS address.");
            }

            try
            {
                using var response = await SharedClient.GetAsync(uri, cancellationToken).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    return new UpdateCheckResult(false, false, null,
                        $"Update server returned HTTP {(int)response.StatusCode} ({response.ReasonPhrase}).");
                }

                string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                using var doc = JsonDocument.Parse(body);
                var root = doc.RootElement;

                string tagName = root.TryGetProperty("tag_name", out var tag) ? tag.GetString() ?? "" : "";
                string notes = root.TryGetProperty("body", out var bodyEl) ? bodyEl.GetString() ?? "" : "";
                string htmlUrl = root.TryGetProperty("html_url", out var urlEl) ? urlEl.GetString() ?? "" : "";
                string published = root.TryGetProperty("published_at", out var pub) ? pub.GetString() ?? "" : "";

                string remoteVersion = tagName.TrimStart('v', 'V');
                if (string.IsNullOrEmpty(remoteVersion))
                {
                    return new UpdateCheckResult(false, false, null, "Release metadata did not include a valid version tag.");
                }

                if (Version.TryParse(remoteVersion, out var remote) &&
                    Version.TryParse(_currentVersion, out var current) &&
                    remote > current)
                {
                    return new UpdateCheckResult(true, true, new UpdateInfo
                    {
                        Version = remoteVersion,
                        ReleaseDate = published,
                        DownloadUrl = htmlUrl,
                        ReleaseNotes = notes
                    }, null);
                }

                return new UpdateCheckResult(true, false, null, null);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return new UpdateCheckResult(false, false, null, ex.Message);
            }
        }
    }
}
