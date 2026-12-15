# Sélection Custom

[![Vérification](https://github.com/abarthau/jellyfin-plugin-selection-custom/actions/workflows/build.yml/badge.svg)](https://github.com/abarthau/jellyfin-plugin-selection-custom/actions/workflows/build.yml)

Plugin pour **Jellyfin 12.4 et les versions 12 suivantes**. Il crée des listes de lecture de films à partir de **vos propres règles**, et les tient à jour.

Quelques exemples :

- les films d'animation en français de moins d'1 h 40, pour toute la famille ;
- les films de votre réalisateur préféré que vous n'avez pas encore vus ;
- les films en 4K et Dolby Vision ;
- les films notés plus de 7,5, ajoutés il y a plus d'un an et jamais regardés.

Deux sélections sont prêtes à l'emploi, et modifiables : **À voir prochainement** et **À voir en famille**.

Tout se passe sur votre serveur : le plugin n'envoie aucune donnée à un service externe.

## Sommaire

- [Installation](#installation)
- [Créer une sélection](#créer-une-sélection)
- [Informations utilisables dans les règles](#informations-utilisables-dans-les-règles)
- [Ordre des films](#ordre-des-films)
- [Mises à jour des listes](#mises-à-jour-des-listes)
- [Questions fréquentes](#questions-fréquentes)
- [Désinstallation](#désinstallation)
- [Développement](#développement)

## Installation

1. Dans Jellyfin, ouvrez **Tableau de bord → Plugins**, puis la gestion des **dépôts**.
2. Ajoutez un dépôt nommé `Sélection Custom`, avec cette adresse :

   ```
   https://raw.githubusercontent.com/abarthau/jellyfin-plugin-selection-custom/main/manifest.json
   ```

3. Installez **Sélection Custom** depuis le catalogue, puis redémarrez Jellyfin.
4. Ouvrez les réglages du plugin. Dans « À voir en famille », cochez les membres de la famille.
5. Cliquez sur **Enregistrer et générer maintenant**.

Les sélections apparaissent dans **Listes de lecture**.

## Créer une sélection

Dans les réglages du plugin, partez d'un modèle ou d'une sélection vide, puis choisissez :

1. **Le type de liste** : une liste privée par utilisateur, ou une seule liste partagée.
2. **Les films à proposer** : ceux que personne n'a vus, ceux que quelqu'un n'a pas vus, ceux déjà vus, ou tous.
3. **Les destinataires** : les utilisateurs concernés.
4. **Les règles** : ajoutez-en autant que nécessaire. Le film doit les respecter toutes, ou une seule, à votre choix.
5. **L'ordre et le nombre de films**.

Le bouton **Aperçu** montre le résultat sans rien enregistrer.

Pour une saga, vous pouvez ne proposer que le premier film non vu. Les films doivent avoir un identifiant de collection TMDB.

Les bibliothèques autorisées et le contrôle parental de chaque utilisateur sont toujours respectés. Une liste partagée ne contient que des films accessibles à tous ses destinataires.

## Informations utilisables dans les règles

| Groupe | Informations |
| --- | --- |
| Film | Titre, résumé, accroche, genre, étiquette, saga, studio, pays de production, langue originale, année, date de sortie, durée |
| Notes et âge | Note du public, note de la critique, âge conseillé, classification exacte |
| Équipe | Acteur, réalisateur, scénariste, producteur, compositeur |
| Spectateurs | Favori, lecture en cours, nombre de lectures, dernière lecture |
| Image et son | Résolution, HDR / Dolby Vision, codec vidéo, images par seconde, 3D, langue audio, codec audio, canaux audio, langue des sous-titres, présence de sous-titres |
| Fichier | Bibliothèque, date d'ajout, taille, débit, format, chemin, bande-annonce en ligne |

Les comparaisons dépendent de l'information :

| Type | Comparaisons |
| --- | --- |
| Texte | est l'un de, n'est aucun de, comprend tous, contient, ne contient pas |
| Nombre | au moins, au plus, égal à, différent de |
| Date | dans les derniers jours, il y a plus de, avant le, après le |
| Oui / non | oui, non |

À savoir :

- Les accents et les majuscules ne comptent pas.
- On peut aussi tester si une information est renseignée ou non.
- Par défaut, un film dont l'information manque est écarté. L'option **Accepter si l'information manque** change cela règle par règle.
- La résolution tient compte de la largeur : un film 4K en cinémascope compte bien comme 2160.
- Dans une liste partagée, une règle sur les favoris est respectée dès qu'un destinataire a mis le film en favori.

## Ordre des films

L'ordre décide aussi quels films sont gardés quand il y en a trop : conseillé, aléatoire, mieux notés, ajoutés récemment, sortis récemment, plus anciens, plus courts, plus longs ou par titre.

L'ordre **conseillé** donne un score à chaque film :

| Critère | Poids | Détail |
| --- | --- | --- |
| Note | 35 % | Note du public, ou à défaut celle de la critique |
| Goûts | 35 % | Genres des films déjà vus ; un favori compte triple |
| Hasard | 20 % | Renouvelé à chaque tirage, stable entre-temps |
| Nouveauté | 10 % | Avantage aux films ajoutés récemment |

Plus un genre est déjà présent dans la liste, moins il est favorisé, pour garder de la variété.

## Mises à jour des listes

- Une tâche planifiée vérifie les listes chaque nuit à 4 h. Son horaire se change dans **Tableau de bord → Tâches planifiées**.
- Les ordres « conseillé » et « aléatoire » font un nouveau tirage tous les 7 jours, le lundi. Cette durée se règle.
- Un film vu est remplacé environ 30 secondes plus tard.

## Questions fréquentes

**Une liste est vide ou trop courte.**
Retirez les règles une par une en regardant l'aperçu. Souvent, une information manque dans la fiche des films : cochez « Accepter si l'information manque ». La liste familiale demande par exemple une classification d'âge **et** un genre familial, car beaucoup de drames sont « Tous publics ».

**Puis-je ajouter ou retirer des films à la main ?**
Vos changements seront remplacés à la mise à jour suivante. Pour garder un film de côté, utilisez une autre liste : le plugin ne modifie que celles qu'il a créées.

**Le plugin peut-il supprimer mes films ?**
Non. Il ne crée, modifie et supprime que ses propres listes de lecture.

**Les sélections peuvent-elles s'afficher sur l'écran d'accueil ?**
Non, elles restent dans « Listes de lecture ».

**Le plugin n'apparaît pas dans le catalogue.**
Vérifiez l'adresse du dépôt et la version du serveur : il faut Jellyfin 12.4 au minimum.

## Désinstallation

1. Dans les réglages, supprimez ou désactivez toutes les sélections, puis cliquez sur **Enregistrer et générer maintenant** : les listes sont supprimées.
2. Désinstallez le plugin, puis redémarrez Jellyfin.

## Développement

Il faut le SDK .NET 10.

```
dotnet run --project tests
dotnet build Jellyfin.Plugin.SelectionFilms -c Release
```

| Dossier | Contenu |
| --- | --- |
| `Jellyfin.Plugin.SelectionFilms/Selection` | Règles et choix des films, sans dépendance à Jellyfin |
| `Jellyfin.Plugin.SelectionFilms/Services` | Lecture de la bibliothèque, listes de lecture, tâche planifiée |
| `Jellyfin.Plugin.SelectionFilms/Configuration` | Réglages et page du tableau de bord |
| `Jellyfin.Plugin.SelectionFilms/Api` | Aperçu et suggestions pour la page de réglages |
| `scripts` | Mise à jour de `manifest.json` |
| `tests` | Tests des règles et du choix des films |

### Publier une version

1. Sur GitHub, ouvrez **Actions → Publier une version → Run workflow**.
2. Saisissez un numéro (par exemple `1.0.0`) et les nouveautés, puis lancez.

Le workflow compile le plugin, crée la release et met à jour `manifest.json`. Si l'envoi du manifeste est refusé, activez **Settings → Actions → General → Workflow permissions → Read and write permissions**.

## Licence

[GPL-3.0](LICENSE)
