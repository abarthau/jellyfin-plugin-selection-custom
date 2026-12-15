using Jellyfin.Plugin.SelectionFilms.Configuration;
using Jellyfin.Plugin.SelectionFilms.Selection;

// Un mercredi : avec une rotation de 7 jours, la période va du lundi 14 au dimanche 20.
var now = new DateTime(2026, 12, 16, 4, 0, 0);
var failures = 0;

void Check(string name, bool ok)
{
    Console.WriteLine($"{(ok ? "ok    " : "ÉCHEC ")} {name}");
    failures += ok ? 0 : 1;
}

Candidate Make(
    string name, double? rating = 7, string? saga = null, int year = 2000, string? key = null, FilmState? state = null,
    string[]? genres = null, Dictionary<RuleField, object?>? values = null)
    => new(
        new Film
        {
            Id = Guid.NewGuid(), Name = name, Key = key ?? name, Rating = rating, Saga = saga, Genres = genres ?? [],
            Released = new DateTime(year, 1, 1), Added = new DateTime(2020, 1, 1), Values = f => values?.GetValueOrDefault(f)
        },
        state ?? FilmState.None);

string[] Names(Candidate[] films, SelectionDefinition definition, DateTime? at = null, string seed = "u")
    => FilmSelector.Select(films, definition, seed, at ?? now).Films.Select(f => f.Name).ToArray();

// Vrai si un film ayant cette valeur respecte la règle.
bool Rule(object? value, RuleOperator op, params string[] values)
    => RuleEvaluator.Compile([new SelectionRule { Field = RuleField.Genres, Operator = op, Values = values }], true, now)(
        Make("a", values: new() { [RuleField.Genres] = value }));

bool Refused(RuleOperator op, params string[] values)
{
    try
    {
        Rule(1d, op, values);
        return false;
    }
    catch (InvalidRuleException)
    {
        return true;
    }
}

string[] genres = ["Comédie", "Science-Fiction"];
Check("texte : est l'un de, sans accents ni majuscules", Rule(genres, RuleOperator.IsAny, "drame", "COMEDIE") && !Rule(genres, RuleOperator.IsAny, "science"));
Check("texte : n'est aucun de", Rule(genres, RuleOperator.IsNone, "Drame") && !Rule(genres, RuleOperator.IsNone, "Comédie"));
Check("texte : comprend tous", Rule(genres, RuleOperator.IsAll, "comédie", "science-fiction") && !Rule(genres, RuleOperator.IsAll, "comédie", "drame"));
Check("texte : contient", Rule(genres, RuleOperator.ContainsAny, "fiction") && !Rule(genres, RuleOperator.ContainsAny, "drame"));
Check("texte : ne contient pas", Rule(genres, RuleOperator.ContainsNone, "drame") && !Rule(genres, RuleOperator.ContainsNone, "fiction"));
Check("nombre : au moins, au plus", Rule(7.3, RuleOperator.AtLeast, "7.3") && Rule(7.3, RuleOperator.AtMost, "7.3") && !Rule(7.3, RuleOperator.AtLeast, "7.4"));
Check("nombre : égal, différent", Rule(2010d, RuleOperator.Equal, "2010") && Rule(2011d, RuleOperator.NotEqual, "2010") && !Rule(2010d, RuleOperator.NotEqual, "2010"));
Check("date : avant, après", Rule(new DateTime(1994, 5, 1), RuleOperator.Before, "1995-01-01") && Rule(new DateTime(1994, 5, 1), RuleOperator.After, "1994-04-30") && !Rule(new DateTime(1994, 5, 1, 12, 0, 0), RuleOperator.After, "1994-05-01"));
Check("date : derniers jours", Rule(now.AddDays(-29), RuleOperator.InLastDays, "30") && !Rule(now.AddDays(-31), RuleOperator.InLastDays, "30") && Rule(now.AddDays(-31), RuleOperator.NotInLastDays, "30"));
Check("oui / non", Rule(true, RuleOperator.IsTrue) && Rule(false, RuleOperator.IsFalse) && !Rule(false, RuleOperator.IsTrue));
Check("information absente", !Rule(null, RuleOperator.AtLeast, "1") && !Rule(Array.Empty<string>(), RuleOperator.IsAny, "x") && Rule(null, RuleOperator.IsNone, "x") && Rule(null, RuleOperator.IsMissing) && !Rule(null, RuleOperator.IsPresent) && Rule(1d, RuleOperator.IsPresent));
Check("information absente acceptée sur demande", RuleEvaluator.Compile([new() { Field = RuleField.Year, Operator = RuleOperator.AtLeast, Values = ["1"], AcceptMissing = true }], true, now)(Make("a")));
Check("règles mal remplies signalées", Refused(RuleOperator.AtLeast) && Refused(RuleOperator.AtLeast, "abc") && Refused(RuleOperator.IsAny, " ") && Refused(RuleOperator.Before, "12/05/2020") && Refused(RuleOperator.InLastDays, "-1"));

SelectionRule yearRule = new() { Field = RuleField.Year, Operator = RuleOperator.AtLeast, Values = ["2000"] };
SelectionRule runtimeRule = new() { Field = RuleField.Runtime, Operator = RuleOperator.AtMost, Values = ["100"] };
Candidate[] two =
[
    Make("les deux", values: new() { [RuleField.Year] = 2005d, [RuleField.Runtime] = 90d }),
    Make("une seule", values: new() { [RuleField.Year] = 2005d, [RuleField.Runtime] = 150d }),
    Make("aucune", values: new() { [RuleField.Year] = 1990d, [RuleField.Runtime] = 150d })
];
Check("toutes les règles", Names(two, new() { Rules = [yearRule, runtimeRule] }).SequenceEqual(["les deux"]));
Check("une seule règle suffit", Names(two, new() { Rules = [yearRule, runtimeRule], MatchAll = false }).Order().SequenceEqual(["les deux", "une seule"]));
Check("sans règle, tous les films", Names(two, new()).Length == 3);

Candidate[] states =
[
    Make("vu par tous", state: new() { SeenByAny = true, SeenByAll = true, PlayCount = 2, Favorite = true }),
    Make("vu par un", state: new() { SeenByAny = true }),
    Make("jamais vu")
];
string[] Watch(WatchFilter filter) => Names(states, new() { Watch = filter, Order = SelectionOrder.Title });
Check("films vus par personne", Watch(WatchFilter.Unseen).SequenceEqual(["jamais vu"]));
Check("films restant à voir pour quelqu'un", Watch(WatchFilter.NotSeenByAll).SequenceEqual(["jamais vu", "vu par un"]));
Check("films déjà vus", Watch(WatchFilter.Seen).SequenceEqual(["vu par tous", "vu par un"]));
Check("tous les films", Watch(WatchFilter.Everything).Length == 3);
Check("règle sur le nombre de lectures et les favoris", Names(states, new()
{
    Watch = WatchFilter.Everything,
    Rules = [new() { Field = RuleField.PlayCount, Operator = RuleOperator.AtLeast, Values = ["2"] }, new() { Field = RuleField.Favorite, Operator = RuleOperator.IsTrue }]
}).SequenceEqual(["vu par tous"]));

Candidate[] Saga(bool firstSeen) =>
[
    Make("3", saga: "s", year: 2003),
    Make("1", saga: "s", year: 2001, state: firstSeen ? new() { SeenByAny = true } : null),
    Make("2", saga: "s", year: 2002, values: new() { [RuleField.Year] = 2002d })
];
Check("saga : premier film seulement", Names(Saga(false), new() { FirstOfSaga = true }).SequenceEqual(["1"]));
Check("saga : propose la suite", Names(Saga(true), new() { FirstOfSaga = true }).SequenceEqual(["2"]));
Check("saga : pas de suite si le premier est refusé", Names(Saga(false), new() { FirstOfSaga = true, Rules = [yearRule] }).Length == 0);
Check("saga : option décochée", Names(Saga(false), new()).Length == 3);
Check("une seule copie d'un film, celle qui convient", Names(
    [Make("hd", key: "x", values: new() { [RuleField.Year] = 1080d }), Make("4k", key: "x", values: new() { [RuleField.Year] = 2160d })],
    new() { Rules = [yearRule] }).SequenceEqual(["4k"]));

Candidate[] mixed = [Make("b", 5, year: 1990), Make("a", 9, year: 2010), Make("É", null, year: 2000)];
string[] Order(SelectionOrder order) => Names(mixed, new() { Order = order });
Check("ordre : note, film sans note en dernier", Order(SelectionOrder.CommunityRating).SequenceEqual(["a", "b", "É"]));
Check("ordre : sortie", Order(SelectionOrder.NewestRelease).SequenceEqual(["a", "É", "b"]) && Order(SelectionOrder.OldestRelease).SequenceEqual(["b", "É", "a"]));
Check("ordre : titre", Order(SelectionOrder.Title).SequenceEqual(["a", "b", "É"]));

var many = Enumerable.Range(0, 200).Select(i => Make("film" + i, 6 + (i % 4), genres: [i % 2 == 0 ? "Action" : "Comédie"])).ToArray();
foreach (var order in new[] { SelectionOrder.Recommended, SelectionOrder.Random })
{
    var week = Names(many, new() { Order = order });
    Check($"{order} : respecte le nombre de films", week.Length == 20);
    Check($"{order} : stable pendant la semaine", week.SequenceEqual(Names(many.Reverse().ToArray(), new() { Order = order }, now.AddDays(4))));
    Check($"{order} : change la semaine suivante", !week.SequenceEqual(Names(many, new() { Order = order }, now.AddDays(5))));
    Check($"{order} : varie selon le destinataire", !week.SequenceEqual(Names(many, new() { Order = order }, seed: "v")));
}

FilmState seen = new() { SeenByAny = true, SeenByAll = true };
var history = Enumerable.Range(0, 10).Select(i => Make("vu" + i, genres: ["Action"], state: seen)).Append(Make("c", genres: ["Comédie"], state: seen));
var tasted = FilmSelector.Select(many.Concat(history).ToArray(), new(), "u", now);
var actions = tasted.Films.Count(f => f.Genres.Contains("Action"));
Check($"conseillé : favorise les genres regardés, sans exclusivité ({actions}/20)", actions is > 10 and < 20);
Check("compte les films possibles", tasted.MatchCount == 200);
Check("bibliothèque vide", Names([], new()).Length == 0);

Console.WriteLine(failures == 0 ? "Tous les tests passent." : $"{failures} test(s) en échec.");
return failures == 0 ? 0 : 1;
