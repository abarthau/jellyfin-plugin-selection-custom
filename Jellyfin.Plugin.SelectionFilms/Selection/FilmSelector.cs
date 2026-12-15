using System.Text;
using Jellyfin.Plugin.SelectionFilms.Configuration;

namespace Jellyfin.Plugin.SelectionFilms.Selection;

/// <summary>Les films retenus, et le nombre de films qui respectaient les règles.</summary>
public sealed record SelectionResult(IReadOnlyList<Film> Films, int MatchCount);

/// <summary>
/// Choisit les films. Sans dépendance au serveur, et déterministe : à données égales, le résultat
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
    public static IReadOnlyDictionary<string, double> BuildTaste(IEnumerable<Candidate> candidates)
    {
        var totals = new Dictionary<string, double>();
        foreach (var (film, state) in candidates.Where(c => c.State.SeenByAny))
        {
            foreach (var genre in NormalizedGenres(film))
            {
                totals[genre] = totals.GetValueOrDefault(genre) + (state.Favorite ? 3 : 1);
            }
        }

        if (totals.Count == 0)
        {
            return totals;
        }

        // La racine carrée resserre les écarts : un genre peu regardé garde ses chances.
        var max = totals.Values.Max();
        return totals.ToDictionary(g => g.Key, g => Math.Sqrt(g.Value / max));
    }

    /// <summary>Applique une sélection.</summary>
    /// <param name="candidates">Les films accessibles aux destinataires.</param>
    /// <param name="definition">La sélection.</param>
    /// <param name="seed">Distingue les tirages d'un destinataire à l'autre.</param>
    /// <param name="now">L'heure locale.</param>
    public static SelectionResult Select(IReadOnlyCollection<Candidate> candidates, SelectionDefinition definition, string seed, DateTime now)
    {
        var matchesRules = RuleEvaluator.Compile(definition.Rules, definition.MatchAll, now);
        var pool = candidates.Where(c => PassesWatchFilter(c.State, definition.Watch));

        // Avant les règles : si le premier film d'une saga ne convient pas, on ne propose pas la suite à sa place.
        if (definition.FirstOfSaga)
        {
            pool = pool
                .GroupBy(c => c.Film.Saga is null ? "film:" + c.Film.Key : "saga:" + c.Film.Saga)
                .SelectMany(KeepFirst);
        }

        // Les copies d'un film peuvent différer (4K, langue...) : on garde une copie qui respecte les règles.
        var matches = pool.Where(matchesRules).DistinctBy(c => c.Film.Key).Select(c => c.Film).ToList();

        var rotation = Math.Max(1, definition.RotationDays);
        var period = (int)Math.Floor((now - _origin).TotalDays / rotation);
        var draw = $"{seed}|{period}|";

        var ordered = definition.Order switch
        {
            SelectionOrder.Recommended => Recommend(
                matches, BuildTaste(candidates), definition.Size, draw, _origin.AddDays((double)period * rotation)),
            SelectionOrder.Random => matches.OrderBy(f => StableRandom(draw + f.Key)),
            SelectionOrder.CommunityRating => matches.OrderByDescending(f => f.Rating ?? -1),
            SelectionOrder.CriticRating => matches.OrderByDescending(f => f.CriticRating ?? -1),
            SelectionOrder.RecentlyAdded => matches.OrderByDescending(f => f.Added),
            SelectionOrder.NewestRelease => matches.OrderByDescending(f => f.Released ?? DateTime.MinValue),
            SelectionOrder.OldestRelease => matches.OrderBy(f => f.Released ?? DateTime.MaxValue),
            SelectionOrder.Shortest => matches.OrderBy(f => f.Minutes ?? double.MaxValue),
            SelectionOrder.Longest => matches.OrderByDescending(f => f.Minutes ?? -1),
            _ => matches.OrderBy(f => RuleEvaluator.Normalize(f.Name), StringComparer.Ordinal)
        };

        // Départage par titre puis par clé, pour un ordre stable d'une nuit à l'autre.
        if (ordered is IOrderedEnumerable<Film> sorted)
        {
            ordered = sorted.ThenBy(f => f.Name, StringComparer.Ordinal).ThenBy(f => f.Key, StringComparer.Ordinal);
        }

        return new SelectionResult(ordered.Take(definition.Size).ToList(), matches.Count);
    }

    private static bool PassesWatchFilter(FilmState state, WatchFilter filter) => filter switch
    {
        WatchFilter.Unseen => !state.SeenByAny,
        WatchFilter.NotSeenByAll => !state.SeenByAll,
        WatchFilter.Seen => state.SeenByAny,
        _ => true
    };

    // Garde toutes les copies du premier film du groupe.
    private static IEnumerable<Candidate> KeepFirst(IEnumerable<Candidate> group)
    {
        var films = group.ToList();
        var first = films
            .OrderBy(c => c.Film.Released ?? DateTime.MaxValue)
            .ThenBy(c => c.Film.Name, StringComparer.Ordinal)
            .First();
        return films.Where(c => c.Film.Key == first.Film.Key);
    }

    private static IEnumerable<Film> Recommend(
        List<Film> films, IReadOnlyDictionary<string, double> taste, int size, string draw, DateTime periodStart)
    {
        var remaining = films
            .Select(f => (Film: f, Genres: NormalizedGenres(f)))
            .Select(f => (f.Film, f.Genres, Score: Score(f.Film, f.Genres, taste, draw, periodStart)))
            .ToList();

        var selected = new List<Film>();
        var genreCounts = new Dictionary<string, int>();
        while (selected.Count < size && remaining.Count > 0)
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

    private static double Score(Film film, string[] genres, IReadOnlyDictionary<string, double> taste, string draw, DateTime periodStart)
    {
        var quality = (film.Rating ?? film.CriticRating / 10) / 10 ?? 0.55;
        var affinity = taste.Count == 0 || genres.Length == 0 ? 0.5 : genres.Average(g => taste.GetValueOrDefault(g));
        var daysOld = Math.Max(0, (periodStart - film.Added).TotalDays);
        var recency = Math.Exp(-daysOld / 60);

        return (QualityWeight * quality) + (TasteWeight * affinity) + (RecencyWeight * recency)
            + (ChanceWeight * StableRandom(draw + film.Key));
    }

    // Plus un genre est déjà présent dans la sélection, plus il coûte : évite 20 films du même genre.
    private static double Penalty(string[] genres, Dictionary<string, int> counts, int selected)
        => selected == 0 || genres.Length == 0
            ? 0
            : RepetitionPenalty * genres.Average(g => (double)counts.GetValueOrDefault(g) / selected);

    private static string[] NormalizedGenres(Film film)
        => film.Genres.Select(RuleEvaluator.Normalize).Where(g => g.Length > 0).Distinct().ToArray();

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
