namespace Jellyfin.Plugin.SelectionFilms.Selection;

/// <summary>Ce que le moteur de sélection a besoin de savoir d'un film.</summary>
public sealed record Film
{
    public required Guid Id { get; init; }

    public required string Name { get; init; }

    public IReadOnlyList<string> Genres { get; init; } = [];

    /// <summary>Note sur 10.</summary>
    public double? Rating { get; init; }

    public DateTime? Released { get; init; }

    public DateTime Added { get; init; }

    /// <summary>Âge de la classification ; null si absente ou inconnue.</summary>
    public int? Age { get; init; }

    public int? Minutes { get; init; }

    /// <summary>Identifiant TMDB de la saga ; null hors saga.</summary>
    public string? Saga { get; init; }

    /// <summary>Clé commune aux copies d'un même film.</summary>
    public required string Key { get; init; }
}

/// <summary>Critères d'une sélection.</summary>
public sealed record Criteria
{
    public int Size { get; init; } = 20;

    public double MinRating { get; init; }

    public int RotationDays { get; init; } = 7;

    /// <summary>Distingue les tirages (un utilisateur, la famille...).</summary>
    public string Seed { get; init; } = string.Empty;

    /// <summary>Âge maximal ; null = pas de filtre d'âge.</summary>
    public int? MaxAge { get; init; }

    public bool AllowUnrated { get; init; }

    public int MaxMinutes { get; init; }

    public IReadOnlyList<string> RequiredGenres { get; init; } = [];

    public IReadOnlyList<string> ExcludedGenres { get; init; } = [];
}
