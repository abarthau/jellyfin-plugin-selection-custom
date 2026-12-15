using Jellyfin.Plugin.SelectionFilms.Configuration;

namespace Jellyfin.Plugin.SelectionFilms.Selection;

/// <summary>Un film, indépendamment des utilisateurs.</summary>
public sealed record Film
{
    public required Guid Id { get; init; }

    public required string Name { get; init; }

    public IReadOnlyList<string> Genres { get; init; } = [];

    /// <summary>Note du public sur 10.</summary>
    public double? Rating { get; init; }

    /// <summary>Note de la critique sur 100.</summary>
    public double? CriticRating { get; init; }

    public DateTime? Released { get; init; }

    public DateTime Added { get; init; }

    public double? Minutes { get; init; }

    /// <summary>Identifiant TMDB de la saga ; null hors saga.</summary>
    public string? Saga { get; init; }

    /// <summary>Clé commune aux copies d'un même film.</summary>
    public required string Key { get; init; }

    /// <summary>
    /// Donne la valeur d'un champ : string[], double, DateTime ou bool, et null si elle est inconnue.
    /// Une fonction, car certaines valeurs (acteurs, pistes) coûtent une requête et servent rarement.
    /// </summary>
    public Func<RuleField, object?> Values { get; init; } = _ => null;
}

/// <summary>Ce que les destinataires d'une sélection ont fait d'un film.</summary>
public sealed record FilmState
{
    public static readonly FilmState None = new();

    public bool SeenByAny { get; init; }

    public bool SeenByAll { get; init; }

    public bool Favorite { get; init; }

    public bool InProgress { get; init; }

    public int PlayCount { get; init; }

    public DateTime? LastPlayed { get; init; }
}

/// <summary>Un film proposé à une sélection.</summary>
public sealed record Candidate(Film Film, FilmState State)
{
    public object? Value(RuleField field) => field switch
    {
        RuleField.Favorite => State.Favorite,
        RuleField.InProgress => State.InProgress,
        RuleField.PlayCount => (double)State.PlayCount,
        RuleField.LastPlayed => State.LastPlayed,
        _ => Film.Values(field)
    };
}
