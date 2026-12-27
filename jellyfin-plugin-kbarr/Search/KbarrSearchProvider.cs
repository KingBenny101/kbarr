using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.Kbarr.Services;
using MediaBrowser.Controller.Search;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.Kbarr.Search;

/// <summary>
/// Local search provider that injects kbarr search results into Jellyfin search.
/// When a user searches in Jellyfin, kbarr anime results appear alongside library items.
/// </summary>
public class KbarrSearchProvider : ILocalSearchProvider
{
    private readonly KbarrApiService _kbarrApiService;

    public KbarrSearchProvider(KbarrApiService kbarrApiService)
    {
        _kbarrApiService = kbarrApiService;
    }

    /// <inheritdoc />
    public Task<IEnumerable<SearchResult>> GetSearchResults(SearchRequest request, CancellationToken cancellationToken)
    {
        if (!_kbarrApiService.IsEnabled)
        {
            return Task.FromResult(Enumerable.Empty<SearchResult>());
        }

        if (string.IsNullOrWhiteSpace(request.SearchTerm))
        {
            return Task.FromResult(Enumerable.Empty<SearchResult>());
        }

        return GetKbarrSearchResultsAsync(request.SearchTerm, request.Limit ?? 10, cancellationToken);
    }

    private async Task<IEnumerable<SearchResult>> GetKbarrSearchResultsAsync(string query, int limit, CancellationToken cancellationToken)
    {
        try
        {
            var results = await _kbarrApiService.SearchAsync(query, cancellationToken);

            return results
                .Take(limit)
                .Select(r => new SearchResult
                {
                    Name = r.Title,
                    Score = 100,
                    SearchProviderName = "Kbarr",
                    ImageUrl = string.Empty,
                    Overview = r.Added ? "Already in kbarr library" : "Not yet in kbarr library — click to request",
                    ItemId = $"kbarr:{r.Source}:{r.SourceId}",
                    ItemType = MediaBrowser.Model.Entities.MediaType.Series
                });
        }
        catch
        {
            return Enumerable.Empty<SearchResult>();
        }
    }
}
