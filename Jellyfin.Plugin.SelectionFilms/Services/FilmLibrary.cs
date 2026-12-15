using System.Globalization;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.SelectionFilms.Configuration;
using Jellyfin.Plugin.SelectionFilms.Selection;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Globalization;

namespace Jellyfin.Plugin.SelectionFilms.Services;

/// <summary>
/// Lit les films de Jellyfin. Garde en mémoire ce qui a été lu : une instance sert
/// pour une mise à jour ou un aperçu, puis est abandonnée.
/// </summary>
public sealed class FilmLibrary(ILibraryManager libraryManager, IUserDataManager userDataManager, ILocalizationManager localization)
{
    private const int PeopleBatchSize = 500;

    private readonly Dictionary<Guid, Film> _films = [];
    private readonly Dictionary<Guid, UserFilms> _users = [];
    private readonly Dictionary<Guid, IReadOnlyList<PersonInfo>> _people = [];
    private readonly Dictionary<Guid, IReadOnlyList<MediaStream>> _streams = [];

    /// <summary>Tous les films du serveur.</summary>
    public List<Film> GetAllFilms() => LoadMovies(new InternalItemsQuery()).Select(ToFilm).ToList();

    /// <summary>Les films accessibles à tous ces utilisateurs, avec ce qu'ils en ont fait.</summary>
    public List<Candidate> GetCandidates(IReadOnlyList<User> users)
    {
        var all = users.Select(GetUserFilms).ToList();
        var common = all.Skip(1).Aggregate(
            all[0].Films.AsEnumerable(),
            (films, user) => films.Where(f => user.Ids.Contains(f.Id)));

        return common.Select(f => new Candidate(f, Merge(all.Select(u => u.States.GetValueOrDefault(f.Key)).ToList()))).ToList();
    }

    private static FilmState Merge(List<FilmState?> states) => new()
    {
        SeenByAny = states.Any(s => s?.SeenByAny == true),
        SeenByAll = states.All(s => s?.SeenByAny == true),
        Favorite = states.Any(s => s?.Favorite == true),
        InProgress = states.Any(s => s?.InProgress == true),
        PlayCount = states.Max(s => s?.PlayCount ?? 0),
        LastPlayed = states.Max(s => s?.LastPlayed)
    };

    private UserFilms GetUserFilms(User user)
    {
        if (_users.TryGetValue(user.Id, out var known))
        {
            return known;
        }

        // La requête liée à l'utilisateur applique ses droits d'accès et son contrôle parental.
        var movies = LoadMovies(new InternalItemsQuery(user));
        var userData = userDataManager.GetUserDataBatch(movies, user);
        var films = movies.Select(ToFilm).ToList();

        // Regroupé par film : avoir vu une copie, c'est avoir vu le film.
        var states = films
            .Where(f => userData.ContainsKey(f.Id))
            .GroupBy(f => f.Key)
            .ToDictionary(g => g.Key, g => Merge(g.Select(f => (FilmState?)ToState(userData[f.Id])).ToList()));

        return _users[user.Id] = new UserFilms(films, films.Select(f => f.Id).ToHashSet(), states);
    }

    private static FilmState ToState(UserItemData data) => new()
    {
        SeenByAny = data.Played,
        Favorite = data.IsFavorite,
        InProgress = data.PlaybackPositionTicks > 0,
        PlayCount = data.PlayCount,
        LastPlayed = data.LastPlayedDate
    };

    private List<Movie> LoadMovies(InternalItemsQuery query)
    {
        query.IncludeItemTypes = [BaseItemKind.Movie];
        query.Recursive = true;
        query.IsVirtualItem = false;
        query.DtoOptions = new DtoOptions(true) { EnableImages = false };
        return libraryManager.GetItemList(query).OfType<Movie>().ToList();
    }

    private Film ToFilm(Movie movie)
    {
        if (_films.TryGetValue(movie.Id, out var known))
        {
            return known;
        }

        var tmdb = movie.GetProviderId(MetadataProvider.Tmdb);
        var saga = movie.GetProviderId(MetadataProvider.TmdbCollection);
        return _films[movie.Id] = new Film
        {
            Id = movie.Id,
            Name = movie.Name ?? string.Empty,
            Genres = movie.Genres ?? [],
            Rating = ToDouble(movie.CommunityRating),
            CriticRating = ToDouble(movie.CriticRating),
            Released = movie.PremiereDate
                ?? (movie.ProductionYear is > 0 and < 9999 ? new DateTime(movie.ProductionYear.Value, 12, 31) : null),
            Added = movie.DateCreated,
            Minutes = movie.RunTimeTicks is { } ticks ? TimeSpan.FromTicks(ticks).TotalMinutes : null,
            Saga = string.IsNullOrEmpty(saga) ? null : saga,
            Key = string.IsNullOrEmpty(tmdb) ? movie.Id.ToString("N", CultureInfo.InvariantCulture) : "tmdb" + tmdb,
            Values = field => GetValue(movie, field)
        };
    }

    private object? GetValue(Movie movie, RuleField field) => field switch
    {
        RuleField.Title => Texts(movie.Name, movie.OriginalTitle),
        RuleField.Overview => Texts(movie.Overview),
        RuleField.Tagline => Texts(movie.Tagline),
        RuleField.Genres => Texts(movie.Genres),
        RuleField.Tags => Texts(movie.Tags),
        RuleField.Studios => Texts(movie.Studios),
        RuleField.Countries => Texts(movie.ProductionLocations),
        RuleField.Saga => Texts(movie.TmdbCollectionName),
        RuleField.OfficialRating => Texts(string.IsNullOrEmpty(movie.CustomRating) ? movie.OfficialRating : movie.CustomRating),
        RuleField.OriginalLanguage => Languages([movie.OriginalLanguage]),
        RuleField.Path => Texts(movie.Path),
        RuleField.Container => Texts(movie.Container?.Split(',')),
        RuleField.Libraries => Texts(libraryManager.GetCollectionFolders(movie).Select(f => f.Name).ToArray()),

        RuleField.Actors => People(movie, PersonKind.Actor, PersonKind.GuestStar),
        RuleField.Directors => People(movie, PersonKind.Director),
        RuleField.Writers => People(movie, PersonKind.Writer),
        RuleField.Producers => People(movie, PersonKind.Producer),
        RuleField.Composers => People(movie, PersonKind.Composer),

        RuleField.VideoCodec => Texts(Video(movie)?.Codec),
        RuleField.VideoRange => VideoRanges(Video(movie)),
        RuleField.FrameRate => ToDouble(Video(movie)?.ReferenceFrameRate),
        RuleField.AudioCodecs => Texts(Streams(movie, MediaStreamType.Audio).Select(s => s.Codec).ToArray()),
        RuleField.AudioLanguages => Languages(Streams(movie, MediaStreamType.Audio).Select(s => s.Language)),
        RuleField.SubtitleLanguages => Languages(Streams(movie, MediaStreamType.Subtitle).Select(s => s.Language)),
        RuleField.AudioChannels => Streams(movie, MediaStreamType.Audio).Max(s => (double?)s.Channels),

        RuleField.CommunityRating => ToDouble(movie.CommunityRating),
        RuleField.CriticRating => ToDouble(movie.CriticRating),
        RuleField.AgeRating => (double?)movie.GetParentalRatingScore()?.Score,
        RuleField.Year => (double?)movie.ProductionYear,
        RuleField.Runtime => movie.RunTimeTicks is { } ticks ? Math.Round(TimeSpan.FromTicks(ticks).TotalMinutes) : null,
        RuleField.Resolution => Resolution(movie.Width, movie.Height),
        RuleField.Bitrate => movie.TotalBitrate / 1e6,
        RuleField.FileSize => movie.Size / 1e9,

        RuleField.ReleaseDate => movie.PremiereDate,
        RuleField.DateAdded => movie.DateCreated,

        RuleField.HasSubtitles => movie.HasSubtitles,
        RuleField.HasTrailer => movie.RemoteTrailers?.Count > 0,
        RuleField.Is3D => movie.Video3DFormat.HasValue,
        _ => null
    };

    private static string[] Texts(params string?[]? values)
        => values?.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v!).ToArray() ?? [];

    // Passe par le texte : 7.3f converti directement donnerait 7.30000019, et « au plus 7.3 » échouerait.
    private static double? ToDouble(float? value)
        => value is { } v ? double.Parse(v.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture) : null;

    // Largeur et hauteur comptent : un film 4K en cinémascope ne fait que 1600 lignes de haut.
    private static double? Resolution(int width, int height) => (width, height) switch
    {
        ( <= 0, <= 0) => null,
        ( >= 3800, _) or (_, >= 2000) => 2160,
        ( >= 2500, _) or (_, >= 1400) => 1440,
        ( >= 1800, _) or (_, >= 1000) => 1080,
        ( >= 1200, _) or (_, >= 700) => 720,
        _ => 480
    };

    private static string[] VideoRanges(MediaStream? video)
    {
        if (video is null || video.VideoRange == Jellyfin.Data.Enums.VideoRange.Unknown)
        {
            return [];
        }

        // Par exemple « DOVIWithHDR10Plus » donne HDR, Dolby Vision et HDR10+.
        var type = video.VideoRangeType.ToString();
        var ranges = new List<string> { video.VideoRange.ToString() };
        if (type.Contains("DOVI", StringComparison.Ordinal))
        {
            ranges.Add("Dolby Vision");
        }

        if (type.Contains("HDR10Plus", StringComparison.Ordinal))
        {
            ranges.Add("HDR10+");
        }
        else if (type.Contains("HDR10", StringComparison.Ordinal))
        {
            ranges.Add("HDR10");
        }

        if (type.Contains("HLG", StringComparison.Ordinal))
        {
            ranges.Add("HLG");
        }

        return [.. ranges];
    }

    // Les fichiers notent une même langue de plusieurs façons (fr, fre, fra) : on les garde toutes.
    private string[] Languages(IEnumerable<string?> codes)
        => codes
            .Where(c => !string.IsNullOrWhiteSpace(c) && c != "und")
            .SelectMany(code => localization.FindLanguageInfo(code!) is { } culture
                ? [code!, culture.TwoLetterISOLanguageName, culture.DisplayName, .. culture.ThreeLetterISOLanguageNames]
                : new[] { code! })
            .Where(c => !string.IsNullOrEmpty(c))
            .Distinct()
            .ToArray();

    private string[] People(Movie movie, params PersonKind[] kinds)
    {
        if (!_people.ContainsKey(movie.Id))
        {
            // Une requête pour un lot de films, plutôt qu'une par film.
            var batch = _films.Keys.Where(id => id != movie.Id && !_people.ContainsKey(id)).Take(PeopleBatchSize - 1).Prepend(movie.Id).ToList();
            var found = libraryManager.GetPeopleByItems(batch);
            foreach (var id in batch)
            {
                _people[id] = found.GetValueOrDefault(id) ?? [];
            }
        }

        return Texts(_people[movie.Id].Where(p => kinds.Contains(p.Type)).Select(p => p.Name).Distinct().ToArray());
    }

    private MediaStream? Video(Movie movie) => Streams(movie, MediaStreamType.Video).FirstOrDefault();

    private IEnumerable<MediaStream> Streams(Movie movie, MediaStreamType type)
    {
        if (!_streams.TryGetValue(movie.Id, out var streams))
        {
            _streams[movie.Id] = streams = movie.GetMediaStreams();
        }

        return streams.Where(s => s.Type == type);
    }

    private sealed record UserFilms(List<Film> Films, HashSet<Guid> Ids, Dictionary<string, FilmState> States);
}
