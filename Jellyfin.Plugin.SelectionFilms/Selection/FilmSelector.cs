using System.Globalization;
using System.Text;

namespace Jellyfin.Plugin.SelectionFilms.Selection;

/// <summary>
/// Choisit les films. Sans dépendance à Jellyfin, et déterministe : à données égales, le résultat
/// ne change pas pendant une période de rotation.
/// </summary>
public static class FilmSelector
{
    private const double QualityWeight = 0.35;
    private const double TasteWeight = 0.35;
    private const double RecencyWeight = 0.10;
    private const double ChanceWeight = 0.20;
    private const double RepetitionPenalty = 0.30;

    // Un lundi : une rotation de 7 jours tombe donc le lundi.
    private static readonly DateTime _origin = new(1970, 1, 5);

    /// <summary>Déduit les goûts des films vus. Le genre le plus regardé vaut 1.</summary>
    public static IReadOnlyDictionary<string, double> BuildTaste(IEnumerable<(Film Film, bool Favorite)> watched)
    {
        var totals = new Dictionary<string, double>();
        foreach (var (film, favorite) in watched)
        {
            foreach (var genre in NormalizedGenres(film))
            {
                totals[genre] = totals.GetValueOrDefault(genre) + (favorite ? 3 : 1);
            }
        }

        if (totals.Count == 0)
        {
            return totals;
        }

        var max = totals.Values.Max();
        // La racine carrée resserre les écarts : un genre peu regardé garde ses chances.
        return totals.ToDictionary(g => g.Key, g => Math.Sqrt(g.Value / max));
    }

    /// <summary>Sélectionne les films, dans l'ordre conseillé.</summary>
    /// <param name="films">Les films accessibles.</param>
    /// <param name="watchedKeys">Les clés des films considérés comme vus.</param>
    /// <param name="taste">Les goûts calculés par <see cref="BuildTaste"/>.</param>
    /// <param name="criteria">Les critères.</param>
    /// <param name="now">L'heure locale.</param>
    public static IReadOnlyList<Film> Select(
        IEnumerable<Film> films,
        IReadOnlySet<string> watchedKeys,
        IReadOnlyDictionary<string, double> taste,
        Criteria criteria,
        DateTime now)
    {
        var rotation = Math.Max(1, criteria.RotationDays);
        var period = (int)Math.Floor((now - _origin).TotalDays / rotation);
        var periodStart = _origin.AddDays((double)period * rotation);

        var required = criteria.RequiredGenres.Select(Normalize).Where(g => g.Length > 0).ToHashSet();
        var excluded = criteria.ExcludedGenres.Select(Normalize).Where(g => g.Length > 0).ToHashSet();

        // Le premier épisode non vu d'une saga est choisi avant les autres filtres :
        // si le premier ne convient pas, on ne propose pas la suite à sa place.
        var remaining = films
            .Where(f => !watchedKeys.Contains(f.Key))
            .DistinctBy(f => f.Key)
            .GroupBy(f => f.Saga is null ? "film:" + f.Key : "saga:" + f.Saga)
            .Select(g => g.OrderBy(f => f.Released ?? DateTime.MaxValue).ThenBy(f => f.Name, StringComparer.Ordinal).First())
            .Where(f => IsEligible(f, criteria, required, excluded))
            .Select(f => (Film: f, Genres: NormalizedGenres(f), Score: Score(f, taste, criteria.Seed, period, periodStart)))
            .ToList();

        var selected = new List<Film>();
        var genreCounts = new Dictionary<string, int>();
        while (selected.Count < criteria.Size && remaining.Count > 0)
        {
            var best = remaining.MaxBy(c => (c.Score - Penalty(c.Genres, genreCounts, selected.Count), c.Film.Key));
            remaining.Remove(best);
            selected.Add(best.Film);
            foreach (var genre in best.Genres)
            {
                genreCounts[genre] = genreCounts.GetValueOrDefault(genre) + 1;
            }
        }

        return selected;
    }

    private static bool IsEligible(Film film, Criteria criteria, HashSet<string> required, HashSet<string> excluded)
    {
        // Un film sans note n'est pas écarté : il reçoit une note neutre dans le score.
        if (film.Rating < criteria.MinRating)
        {
            return false;
        }

        if (criteria.MaxAge is { } maxAge && (film.Age is { } age ? age > maxAge : !criteria.AllowUnrated))
        {
            return false;
        }

        if (criteria.MaxMinutes > 0 && film.Minutes > criteria.MaxMinutes)
        {
            return false;
        }

        var genres = NormalizedGenres(film);
        return (required.Count == 0 || genres.Any(required.Contains)) && !genres.Any(excluded.Contains);
    }

    private static double Score(Film film, IReadOnlyDictionary<string, double> taste, string seed, int period, DateTime periodStart)
    {
        var genres = NormalizedGenres(film);
        var quality = film.Rating / 10 ?? 0.55;
        var affinity = taste.Count == 0 || genres.Length == 0 ? 0.5 : genres.Average(g => taste.GetValueOrDefault(g));
        var daysOld = Math.Max(0, (periodStart - film.Added).TotalDays);
        var recency = Math.Exp(-daysOld / 60);
        var chance = StableRandom($"{seed}|{period}|{film.Key}");

        return (QualityWeight * quality) + (TasteWeight * affinity) + (RecencyWeight * recency) + (ChanceWeight * chance);
    }

    // Plus un genre est déjà présent dans la sélection, plus il coûte : évite 20 films du même genre.
    private static double Penalty(string[] genres, Dictionary<string, int> counts, int selected)
        => selected == 0 || genres.Length == 0
            ? 0
            : RepetitionPenalty * genres.Average(g => (double)counts.GetValueOrDefault(g) / selected);

    private static string[] NormalizedGenres(Film film)
        => film.Genres.Select(Normalize).Where(g => g.Length > 0).Distinct().ToArray();

    // « Comédie » et « comedie » doivent être équivalents.
    private static string Normalize(string value)
        => string.Concat(value.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));

    // string.GetHashCode change à chaque démarrage ; FNV-1a suivi d'un mélange final reste stable.
    private static double StableRandom(string text)
    {
        var hash = 14695981039346656037UL;
        foreach (var b in Encoding.UTF8.GetBytes(text))
        {
            hash = unchecked((hash ^ b) * 1099511628211UL);
        }

        hash ^= hash >> 33;
        hash = unchecked(hash * 0xff51afd7ed558ccdUL);
        hash ^= hash >> 33;
        return (hash >> 11) / (double)(1UL << 53);
    }
}
