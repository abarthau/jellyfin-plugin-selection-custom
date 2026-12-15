using Jellyfin.Plugin.SelectionFilms.Configuration;
using Jellyfin.Plugin.SelectionFilms.Selection;
using Jellyfin.Plugin.SelectionFilms.Services;
using MediaBrowser.Common.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.SelectionFilms.Api;

/// <summary>Résultat d'un aperçu. Sans destinataire, la sélection n'en a aucun d'actif.</summary>
public sealed record PreviewResponse(string? Recipient, int MatchCount, IEnumerable<PreviewFilm> Films);

/// <summary>Un film de l'aperçu.</summary>
public sealed record PreviewFilm(string Name, int? Year, double? Rating);

/// <summary>Sert la page de réglages. Réservé aux administrateurs.</summary>
[ApiController]
[Authorize(Policy = Policies.RequiresElevation)]
[Route("SelectionCustom")]
[Produces("application/json")]
public class SelectionController(SelectionService service) : ControllerBase
{
    private const int MaxSuggestions = 3000;

    /// <summary>Calcule une sélection sans l'enregistrer ni toucher aux listes.</summary>
    [HttpPost("Preview")]
    public ActionResult<PreviewResponse> Preview([FromBody] SelectionDefinition definition)
    {
        try
        {
            return service.Preview(definition) is var (recipient, result)
                ? new PreviewResponse(
                    recipient.Username,
                    result.MatchCount,
                    result.Films.Select(f => new PreviewFilm(f.Name, f.Released?.Year, f.Rating)))
                : new PreviewResponse(null, 0, []);
        }
        catch (InvalidRuleException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    /// <summary>Donne les valeurs présentes dans la bibliothèque pour un champ texte, les plus courantes d'abord.</summary>
    [HttpGet("Suggestions")]
    public ActionResult<IEnumerable<string>> Suggestions([FromQuery] RuleField field)
        => service.OpenLibrary().GetAllFilms()
            .SelectMany(f => f.Values(field) as string[] ?? [])
            .GroupBy(v => v)
            .OrderByDescending(g => g.Count())
            .Take(MaxSuggestions)
            .Select(g => g.Key)
            .ToList();
}
