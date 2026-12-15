namespace Jellyfin.Plugin.SelectionFilms.Configuration;

// Les noms de ces énumérations sont enregistrés dans la configuration et repris dans configPage.html :
// on peut en ajouter, pas les renommer.

/// <summary>À qui s'adresse une sélection.</summary>
public enum SelectionAudience
{
    /// <summary>Une liste privée, calculée pour chaque utilisateur.</summary>
    EachUser,

    /// <summary>Une seule liste, partagée entre les utilisateurs choisis.</summary>
    Shared
}

/// <summary>Filtre sur les films déjà vus.</summary>
public enum WatchFilter
{
    /// <summary>Aucun destinataire ne l'a vu.</summary>
    Unseen,

    /// <summary>Au moins un destinataire ne l'a pas vu.</summary>
    NotSeenByAll,

    /// <summary>Au moins un destinataire l'a vu.</summary>
    Seen,

    /// <summary>Pas de filtre.</summary>
    Everything
}

/// <summary>Ordre des films, qui décide aussi lesquels sont gardés.</summary>
public enum SelectionOrder
{
    Recommended,
    Random,
    CommunityRating,
    CriticRating,
    RecentlyAdded,
    NewestRelease,
    OldestRelease,
    Shortest,
    Longest,
    Title
}

/// <summary>Information d'un film sur laquelle une règle peut porter.</summary>
public enum RuleField
{
    // Textes
    Title,
    Overview,
    Tagline,
    Genres,
    Tags,
    Studios,
    Countries,
    Saga,
    OfficialRating,
    OriginalLanguage,
    Actors,
    Directors,
    Writers,
    Producers,
    Composers,
    Libraries,
    Path,
    Container,
    VideoCodec,
    VideoRange,
    AudioCodecs,
    AudioLanguages,
    SubtitleLanguages,

    // Nombres
    CommunityRating,
    CriticRating,
    AgeRating,
    Year,
    Runtime,
    Resolution,
    Bitrate,
    FileSize,
    FrameRate,
    AudioChannels,
    PlayCount,

    // Dates
    ReleaseDate,
    DateAdded,
    LastPlayed,

    // Oui / non
    Favorite,
    InProgress,
    HasSubtitles,
    HasTrailer,
    Is3D
}

/// <summary>Comparaison faite par une règle.</summary>
public enum RuleOperator
{
    // Textes
    IsAny,
    IsAll,
    IsNone,
    ContainsAny,
    ContainsNone,

    // Nombres
    Equal,
    NotEqual,
    AtLeast,
    AtMost,

    // Dates
    Before,
    After,
    InLastDays,
    NotInLastDays,

    // Oui / non
    IsTrue,
    IsFalse,

    // Tous sauf oui / non
    IsPresent,
    IsMissing
}

/// <summary>Une condition sur un film.</summary>
public class SelectionRule
{
    public RuleField Field { get; set; }

    public RuleOperator Operator { get; set; }

    /// <summary>Valeurs comparées. Nombres avec un point décimal, dates au format AAAA-MM-JJ.</summary>
    public string[] Values { get; set; } = [];

    /// <summary>Accepte le film quand l'information manque.</summary>
    public bool AcceptMissing { get; set; }
}

/// <summary>Une sélection : ses destinataires, ses règles et son ordre.</summary>
public class SelectionDefinition
{
    /// <summary>Identifiant stable : il relie la sélection à ses listes de lecture.</summary>
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public bool Enabled { get; set; } = true;

    public SelectionAudience Audience { get; set; }

    /// <summary>
    /// Destinataires. Vide : tous les utilisateurs actifs pour <see cref="SelectionAudience.EachUser"/>,
    /// le premier administrateur pour <see cref="SelectionAudience.Shared"/>.
    /// </summary>
    public Guid[] UserIds { get; set; } = [];

    public WatchFilter Watch { get; set; }

    /// <summary>Vrai : toutes les règles doivent être respectées. Faux : une seule suffit.</summary>
    public bool MatchAll { get; set; } = true;

    public SelectionRule[] Rules { get; set; } = [];

    /// <summary>Ne garde que le premier film de chaque saga parmi ceux qui passent le filtre « vus ».</summary>
    public bool FirstOfSaga { get; set; }

    public SelectionOrder Order { get; set; }

    public int Size { get; set; } = 20;

    /// <summary>Durée d'un tirage, en jours, pour les ordres « conseillé » et « aléatoire ».</summary>
    public int RotationDays { get; set; } = 7;
}
