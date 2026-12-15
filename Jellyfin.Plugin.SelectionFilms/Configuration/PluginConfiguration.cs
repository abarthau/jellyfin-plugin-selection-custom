using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.SelectionFilms.Configuration;

/// <summary>Réglages du plugin, modifiables depuis le tableau de bord.</summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>Met les listes à jour dès qu'un film est marqué comme vu.</summary>
    public bool RefreshWhenWatched { get; set; } = true;

    /// <summary>Les sélections ; deux exemples sont fournis à l'installation.</summary>
    public SelectionDefinition[] Selections { get; set; } =
    [
        new()
        {
            Id = "soon",
            Name = "À voir prochainement",
            Audience = SelectionAudience.EachUser,
            FirstOfSaga = true,
            Rules = [new() { Field = RuleField.CommunityRating, Operator = RuleOperator.AtLeast, Values = ["6"], AcceptMissing = true }]
        },
        new()
        {
            Id = "family",
            Name = "À voir en famille",
            Audience = SelectionAudience.Shared,
            FirstOfSaga = true,
            Size = 15,
            Rules =
            [
                new() { Field = RuleField.AgeRating, Operator = RuleOperator.AtMost, Values = ["10"] },
                new() { Field = RuleField.Genres, Operator = RuleOperator.IsAny, Values = ["Familial", "Family", "Animation"] },
                new() { Field = RuleField.Genres, Operator = RuleOperator.IsNone, Values = ["Horreur", "Horror", "Thriller", "Crime", "Guerre", "War"] },
                new() { Field = RuleField.CommunityRating, Operator = RuleOperator.AtLeast, Values = ["6"], AcceptMissing = true }
            ]
        }
    ];
}
