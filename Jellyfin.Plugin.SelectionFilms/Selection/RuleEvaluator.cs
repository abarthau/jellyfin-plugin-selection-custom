using System.Globalization;
using System.Text;
using Jellyfin.Plugin.SelectionFilms.Configuration;

namespace Jellyfin.Plugin.SelectionFilms.Selection;

/// <summary>Une règle est mal remplie. Le message est destiné à l'utilisateur.</summary>
public sealed class InvalidRuleException(string message) : Exception(message);

/// <summary>Transforme des règles en filtre.</summary>
public static class RuleEvaluator
{
    // Ces champs demandent des requêtes supplémentaires : ils sont évalués en dernier.
    private static readonly HashSet<RuleField> _costly =
    [
        RuleField.Actors, RuleField.Directors, RuleField.Writers, RuleField.Producers, RuleField.Composers,
        RuleField.Libraries, RuleField.VideoCodec, RuleField.VideoRange, RuleField.AudioCodecs, RuleField.AudioLanguages,
        RuleField.SubtitleLanguages, RuleField.FrameRate, RuleField.AudioChannels
    ];

    public static Func<Candidate, bool> Compile(IReadOnlyCollection<SelectionRule> rules, bool matchAll, DateTime now)
    {
        if (rules.Count == 0)
        {
            return _ => true;
        }

        var tests = rules.OrderBy(r => _costly.Contains(r.Field)).Select(r => CompileRule(r, now)).ToArray();
        return matchAll
            ? candidate => Array.TrueForAll(tests, test => test(candidate))
            : candidate => Array.Exists(tests, test => test(candidate));
    }

    /// <summary>Ignore la casse, les accents et les espaces autour : « Comédie » vaut « comedie ».</summary>
    public static string Normalize(string value)
        => string.Concat(value.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));

    private static Func<Candidate, bool> CompileRule(SelectionRule rule, DateTime now)
    {
        var field = rule.Field;
        if (rule.Operator is RuleOperator.IsMissing or RuleOperator.IsPresent)
        {
            var wantMissing = rule.Operator == RuleOperator.IsMissing;
            return c => IsMissing(c.Value(field)) == wantMissing;
        }

        var test = CompileTest(rule, now);

        // « N'est aucun de », « différent de »... sont vrais pour une information absente.
        var acceptMissing = rule.AcceptMissing
            || rule.Operator is RuleOperator.IsNone or RuleOperator.ContainsNone or RuleOperator.NotEqual
                or RuleOperator.NotInLastDays or RuleOperator.IsFalse;

        return c =>
        {
            var value = c.Value(field);
            return IsMissing(value) ? acceptMissing : test(value!);
        };
    }

    private static bool IsMissing(object? value) => value is null or string[] { Length: 0 };

    private static Func<object, bool> CompileTest(SelectionRule rule, DateTime now)
    {
        switch (rule.Operator)
        {
            case RuleOperator.IsTrue:
                return v => v is true;
            case RuleOperator.IsFalse:
                return v => v is false;

            case RuleOperator.IsAny or RuleOperator.IsAll or RuleOperator.IsNone:
                var exact = Texts(rule).ToHashSet();
                return rule.Operator switch
                {
                    RuleOperator.IsAny => v => NormalizeAll(v).Any(exact.Contains),
                    RuleOperator.IsNone => v => !NormalizeAll(v).Any(exact.Contains),
                    _ => v => exact.IsSubsetOf(NormalizeAll(v))
                };

            case RuleOperator.ContainsAny or RuleOperator.ContainsNone:
                var parts = Texts(rule);
                var wanted = rule.Operator == RuleOperator.ContainsAny;
                return v => NormalizeAll(v).Any(text => parts.Any(p => text.Contains(p, StringComparison.Ordinal))) == wanted;

            case RuleOperator.Equal:
                var equal = Number(rule);
                return v => v is double d && Math.Abs(d - equal) < 0.0001;
            case RuleOperator.NotEqual:
                var different = Number(rule);
                return v => v is double d && Math.Abs(d - different) >= 0.0001;
            case RuleOperator.AtLeast:
                var minimum = Number(rule);
                return v => v is double d && d >= minimum;
            case RuleOperator.AtMost:
                var maximum = Number(rule);
                return v => v is double d && d <= maximum;

            case RuleOperator.Before:
                var before = Date(rule);
                return v => v is DateTime d && d.Date < before;
            case RuleOperator.After:
                var after = Date(rule);
                return v => v is DateTime d && d.Date > after;
            case RuleOperator.InLastDays:
                var since = DaysAgo(rule, now);
                return v => v is DateTime d && d >= since;
            case RuleOperator.NotInLastDays:
                var until = DaysAgo(rule, now);
                return v => v is DateTime d && d < until;

            default:
                throw new InvalidRuleException($"Comparaison inconnue : {rule.Operator}.");
        }
    }

    private static IEnumerable<string> NormalizeAll(object value)
        => value is string[] texts ? texts.Select(Normalize) : [];

    private static string[] Texts(SelectionRule rule)
    {
        var texts = rule.Values.Select(Normalize).Where(t => t.Length > 0).ToArray();
        return texts.Length > 0 ? texts : throw new InvalidRuleException($"La règle « {rule.Field} » n'a pas de valeur.");
    }

    private static double Number(SelectionRule rule)
        => rule.Values.Length == 1
            && double.TryParse(rule.Values[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            && double.IsFinite(number)
            ? number
            : throw new InvalidRuleException($"La règle « {rule.Field} » attend un nombre.");

    private static DateTime Date(SelectionRule rule)
        => rule.Values.Length == 1
            && DateTime.TryParseExact(rule.Values[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : throw new InvalidRuleException($"La règle « {rule.Field} » attend une date.");

    private static DateTime DaysAgo(SelectionRule rule, DateTime now)
        => Number(rule) is var days and >= 0 and <= 100000
            ? now.AddDays(-days)
            : throw new InvalidRuleException($"La règle « {rule.Field} » attend un nombre de jours positif.");
}
