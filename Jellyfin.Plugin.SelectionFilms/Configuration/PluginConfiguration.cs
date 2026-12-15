using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.SelectionFilms.Configuration;

/// <summary>Réglages du plugin, modifiables depuis le tableau de bord.</summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>Durée de vie d'une sélection, en jours, avant renouvellement.</summary>
    public int RotationDays { get; set; } = 7;

    /// <summary>Met les listes à jour dès qu'un film est marqué comme vu.</summary>
    public bool RefreshWhenWatched { get; set; } = true;

    public bool SoonEnabled { get; set; } = true;

    public string SoonName { get; set; } = "À voir prochainement";

    public int SoonSize { get; set; } = 20;

    /// <summary>Note minimale sur 10 ; 0 désactive le filtre.</summary>
    public double SoonMinRating { get; set; } = 6;

    /// <summary>Utilisateurs qui reçoivent une liste ; vide = tous les utilisateurs actifs.</summary>
    public Guid[] SoonUserIds { get; set; } = [];

    public bool FamilyEnabled { get; set; } = true;

    public string FamilyName { get; set; } = "À voir en famille";

    public int FamilySize { get; set; } = 15;

    public double FamilyMinRating { get; set; } = 6;

    /// <summary>Membres de la famille ; vide = premier administrateur seulement.</summary>
    public Guid[] FamilyUserIds { get; set; } = [];

    /// <summary>Âge maximal de la classification (10 accepte « Tous publics », G, PG, 6+...).</summary>
    public int FamilyMaxAge { get; set; } = 10;

    /// <summary>Accepte les films sans classification d'âge connue.</summary>
    public bool FamilyAllowUnrated { get; set; }

    /// <summary>Durée maximale en minutes ; 0 = sans limite.</summary>
    public int FamilyMaxMinutes { get; set; }

    /// <summary>Vrai : écarte un film dès qu'un membre l'a vu. Faux : seulement si tous l'ont vu.</summary>
    public bool FamilyUnseenByAll { get; set; } = true;

    /// <summary>Le film doit avoir au moins un de ces genres ; vide = aucun genre imposé.</summary>
    public string[] FamilyGenres { get; set; } = ["Familial", "Family", "Animation"];

    /// <summary>Un seul de ces genres suffit à écarter le film.</summary>
    public string[] FamilyExcludedGenres { get; set; } =
        ["Horreur", "Horror", "Thriller", "Crime", "Guerre", "War"];
}
