using Jellyfin.Plugin.SelectionFilms.Selection;

// Un mercredi : avec une rotation de 7 jours, la période va du lundi 14 au dimanche 20.
var now = new DateTime(2026, 12, 16, 4, 0, 0);
var noTaste = new Dictionary<string, double>();
var failures = 0;

void Check(string name, bool ok)
{
    Console.WriteLine($"{(ok ? "ok    " : "ÉCHEC ")} {name}");
    failures += ok ? 0 : 1;
}

Film Make(string name, double? rating = 7, int? age = 0, string? saga = null, int year = 2000, int? minutes = 90, string? key = null, params string[] genres)
    => new()
    {
        Id = Guid.NewGuid(), Name = name, Key = key ?? name, Rating = rating, Age = age, Saga = saga, Minutes = minutes,
        Genres = genres, Released = new DateTime(year, 1, 1), Added = new DateTime(2020, 1, 1)
    };

string[] Names(IEnumerable<Film> films, Criteria criteria, DateTime? at = null, string[]? watched = null, IReadOnlyDictionary<string, double>? taste = null)
    => FilmSelector.Select(films, (watched ?? []).ToHashSet(), taste ?? noTaste, criteria, at ?? now).Select(f => f.Name).ToArray();

var family = new Criteria { MinRating = 6, MaxAge = 10, RequiredGenres = ["Familial", "Animation"], ExcludedGenres = ["Horreur"], MaxMinutes = 120 };

Check("écarte les films vus", Names([Make("a"), Make("b")], new(), watched: ["a"]).SequenceEqual(["b"]));
Check("écarte les copies d'un même film", Names([Make("a", key: "x"), Make("b", key: "x")], new()).Length == 1);
Check("respecte la note minimale", Names([Make("a", 5.9), Make("b", 6)], new() { MinRating = 6 }).SequenceEqual(["b"]));
Check("accepte un film sans note", Names([Make("a", null)], new() { MinRating = 6 }).Length == 1);
Check("famille : accepte un film adapté", Names([Make("a", genres: "Familial")], family).Length == 1);
Check("famille : refuse une classification trop haute", Names([Make("a", age: 12, genres: "Familial")], family).Length == 0);
Check("famille : refuse un film non classé", Names([Make("a", age: null, genres: "Familial")], family).Length == 0);
Check("famille : accepte un film non classé si demandé", Names([Make("a", age: null, genres: "Familial")], family with { AllowUnrated = true }).Length == 1);
Check("famille : refuse un drame « tous publics »", Names([Make("a", genres: "Drame")], family).Length == 0);
Check("famille : un genre exclu l'emporte", Names([Make("a", genres: ["Animation", "Horreur"])], family).Length == 0);
Check("famille : respecte la durée", Names([Make("a", minutes: 121, genres: "Familial")], family).Length == 0);
Check("ignore accents et majuscules", Names([Make("a", genres: "COMEDIE")], new() { RequiredGenres = ["Comédie"] }).Length == 1);

Film[] saga = [Make("3", saga: "s", year: 2003), Make("1", saga: "s", year: 2001), Make("2", saga: "s", year: 2002)];
Check("saga : commence par le premier", Names(saga, new()).SequenceEqual(["1"]));
Check("saga : propose la suite", Names(saga, new(), watched: ["1"]).SequenceEqual(["2"]));
Check("saga : pas de suite si le premier est refusé",
    Names([Make("1", age: 16, saga: "s", year: 2001), Make("2", saga: "s", year: 2002)], new() { MaxAge = 10 }).Length == 0);

var many = Enumerable.Range(0, 200).Select(i => Make("film" + i, 6 + (i % 4), genres: i % 2 == 0 ? "Action" : "Comédie")).ToArray();
var week = Names(many, new() { Seed = "u" });
Check("respecte le nombre de films", week.Length == 20);
Check("reste stable pendant la semaine", week.SequenceEqual(Names(many.Reverse(), new() { Seed = "u" }, now.AddDays(4))));
Check("change la semaine suivante", !week.SequenceEqual(Names(many, new() { Seed = "u" }, now.AddDays(5))));
Check("varie selon l'utilisateur", !week.SequenceEqual(Names(many, new() { Seed = "v" })));

var taste = FilmSelector.BuildTaste(Enumerable.Range(0, 10).Select(i => (Make("vu" + i, genres: "Action"), false)).Append((Make("c", genres: "Comédie"), false)));
var tasted = FilmSelector.Select(many, new HashSet<string>(), taste, new() { Seed = "u" }, now);
var actions = tasted.Count(f => f.Genres.Contains("Action"));
Check($"favorise les genres regardés, sans exclusivité ({actions}/20 action)", actions is > 10 and < 20);
Check("bibliothèque vide", Names([], new()).Length == 0);

Console.WriteLine(failures == 0 ? "Tous les tests passent." : $"{failures} test(s) en échec.");
return failures == 0 ? 0 : 1;
