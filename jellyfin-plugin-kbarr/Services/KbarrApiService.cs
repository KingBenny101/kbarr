using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.Kbarr.Configuration;

namespace Jellyfin.Plugin.Kbarr.Services;

/// <summary>
/// Service for communicating with the kbarr API.
/// Handles authentication, search, and media requests.
/// Reads connection settings from the plugin configuration at call time.
/// </summary>
public class KbarrApiService
{
    private readonly HttpClient _httpClient;
    private string? _cachedToken;
    private DateTime _tokenExpiry = DateTime.MinValue;

    public KbarrApiService()
    {
        _httpClient = new HttpClient();
        _httpClient.Timeout = TimeSpan.FromSeconds(30);
    }

    /// <summary>
    /// Gets or sets whether the plugin is enabled.
    /// </summary>
    public bool IsEnabled { get; set; } = true;

    /// <summary>
    /// Gets the configured base URL for the kbarr server.
    /// </summary>
    private string? BaseUrl => Plugin.Instance?.Configuration?.KbarrUrl;

    /// <summary>
    /// Gets the configured kbarr username.
    /// </summary>
    private string? Username => Plugin.Instance?.Configuration?.KbarrUsername;

    /// <summary>
    /// Gets the configured kbarr password / API key.
    /// </summary>
    private string? Password => Plugin.Instance?.Configuration?.KbarrApiKey;

    /// <summary>
    /// Authenticates with kbarr and returns a bearer token.
    /// </summary>
    public async Task<string> GetTokenAsync(CancellationToken cancellationToken = default)
    {
        // Return cached token if still valid
        if (!string.IsNullOrEmpty(_cachedToken) && DateTime.UtcNow < _tokenExpiry)
        {
            return _cachedToken;
        }

        var baseUrl = BaseUrl;
        var username = Username;
        var password = Password;

        if (string.IsNullOrWhiteSpace(baseUrl) || string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException("Kbarr connection settings are not configured");
        }

        var loginUrl = EnsureTrailingSlash(baseUrl) + "api/auth/login";

        var loginBody = new
        {
            username = username,
            password = password
        };

        var json = JsonSerializer.Serialize(loginBody);
        var content = new StringContent(json, Encoding.UTF8, "application/json");

        var response = await _httpClient.PostAsync(loginUrl, content, cancellationToken);
        response.EnsureSuccessStatusCode();

        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
        using var doc = JsonDocument.Parse(responseBody);
        var token = doc.RootElement.GetProperty("token").GetString() ?? string.Empty;

        _cachedToken = token;
        _tokenExpiry = DateTime.UtcNow.AddMinutes(55);

        return token;
    }

    /// <summary>
    /// Searches kbarr for anime matching the given query.
    /// </summary>
    public async Task<List<KbarrSearchResult>> SearchAsync(string query, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return new List<KbarrSearchResult>();
        }

        var token = await GetTokenAsync(cancellationToken);
        var baseUrl = BaseUrl!;
        var searchUrl = EnsureTrailingSlash(baseUrl) + $"api/search?q={Uri.EscapeDataString(query)}";

        var request = new HttpRequestMessage(HttpMethod.Get, searchUrl);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
        var results = JsonSerializer.Deserialize<List<KbarrSearchResult>>(responseBody, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
        }) ?? new List<KbarrSearchResult>();

        return results;
    }

    /// <summary>
    /// Requests (adds) an anime to kbarr by title.
    /// Resolves the title to an AniDB ID via kbarr search, then adds it to the library.
    /// </summary>
    public async Task<KbarrRequestResult> RequestAsync(string title, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return new KbarrRequestResult
            {
                Success = false,
                Message = "Title is required"
            };
        }

        var token = await GetTokenAsync(cancellationToken);
        var baseUrl = BaseUrl!;
        var requestUrl = EnsureTrailingSlash(baseUrl) + "api/request";

        var requestBody = new
        {
            title = title
        };

        var json = JsonSerializer.Serialize(requestBody);
        var content = new StringContent(json, Encoding.UTF8, "application/json");

        var request = new HttpRequestMessage(HttpMethod.Post, requestUrl);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Content = content;

        var response = await _httpClient.SendAsync(request, cancellationToken);
        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            return new KbarrRequestResult
            {
                Success = false,
                Message = $"Request failed with status {(int)response.StatusCode}: {responseBody}"
            };
        }

        using var doc = JsonDocument.Parse(responseBody);
        var root = doc.RootElement;

        return new KbarrRequestResult
        {
            Success = true,
            Message = root.GetProperty("message").GetString() ?? "Media added successfully!",
            SourceId = root.GetProperty("source_id").GetString() ?? string.Empty,
            Title = root.GetProperty("title").GetString() ?? title,
            Added = root.GetProperty("added").GetBoolean()
        };
    }

    /// <summary>
    /// Tests the connection to the kbarr server.
    /// </summary>
    public async Task<KbarrTestResult> TestConnectionAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var baseUrl = BaseUrl;
            if (string.IsNullOrWhiteSpace(baseUrl))
            {
                return new KbarrTestResult { Success = false, Message = "Kbarr URL is not configured" };
            }

            var token = await GetTokenAsync(cancellationToken);
            var testUrl = EnsureTrailingSlash(baseUrl) + "api/health";

            var request = new HttpRequestMessage(HttpMethod.Get, testUrl);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

            var response = await _httpClient.SendAsync(request, cancellationToken);

            if (response.IsSuccessStatusCode)
            {
                return new KbarrTestResult { Success = true, Message = "Connected to kbarr successfully" };
            }

            return new KbarrTestResult
            {
                Success = false,
                Message = $"Connection failed with status {(int)response.StatusCode}"
            };
        }
        catch (Exception ex)
        {
            return new KbarrTestResult
            {
                Success = false,
                Message = "Connection error: " + ex.Message
            };
        }
    }

    private static string EnsureTrailingSlash(string url)
    {
        if (string.IsNullOrEmpty(url))
        {
            return url;
        }
        return url.EndsWith("/") ? url : url + "/";
    }
}

/// <summary>
/// Represents a search result from kbarr.
/// </summary>
public class KbarrSearchResult
{
    public string Source { get; set; } = string.Empty;
    public string SourceId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public bool Added { get; set; }
}

/// <summary>
/// Represents the result of a media request to kbarr.
/// </summary>
public class KbarrRequestResult
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public string SourceId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public bool Added { get; set; }
}

/// <summary>
/// Represents the result of a connection test.
/// </summary>
public class KbarrTestResult
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
}
