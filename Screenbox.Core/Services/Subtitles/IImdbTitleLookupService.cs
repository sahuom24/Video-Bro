using System.Threading;
using System.Threading.Tasks;

namespace Screenbox.Core.Services.Subtitles;

/// <summary>
/// Resolves IMDb identifiers (<c>tt...</c>) from parsed media titles for public subtitle catalogs.
/// </summary>
public interface IImdbTitleLookupService
{
    Task<string?> FindImdbIdAsync(
        string title,
        int? year,
        bool isSeries,
        CancellationToken cancellationToken = default);
}
