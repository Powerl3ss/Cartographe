# Cartographe

Placer les fenêtres de tous les plugins Dalamud dans Final Fantasy XIV, comme l'éditeur d'interface du jeu le fait pour ses propres fenêtres : grille, aimantation aux bords et aux autres fenêtres, réglage au pixel près et dispositions enregistrées.

| Commande | Effet |
| --- | --- |
| `/cartographe` | Ouvrir ou fermer le mode placement |
| `/cartographe config` | Ouvrir les réglages |
| `/cartographe Nom` | Appliquer la disposition « Nom » (aussi dans une macro) |

## Installation dans Dalamud

1. Si tu utilises déjà Powerl3ssPlugins, passe à l'étape 2. Sinon, dans `/xlsettings` → **Experimental** → **Custom Plugin Repositories**, ajoute et active cette adresse, puis enregistre.

   ```
   https://raw.githubusercontent.com/Powerl3ss/Powerl3ssPlugins/main/repo.json
   ```

2. Ouvre `/xlplugins`, actualise la liste, cherche **Cartographe** et clique sur **Installer**.
3. Tape `/cartographe`, ou ouvre **Système → Configuration de l'interface** dans le jeu.

## Le mode placement

Chaque fenêtre de plugin affichée reçoit un cadre et son nom. La souris passe sur une fenêtre : elle se met en couleur et se glisse directement, même si son plugin l'a verrouillée ou la laisse traverser par les clics. Ailleurs, la souris reste au jeu.

- **Aimantation** : près d'un repère, la fenêtre s'y colle et une ligne le montre. Repères : bords et milieu de l'écran, bords et milieu des autres fenêtres, ou côte à côte avec l'écart choisi.
- **Grille** : sans repère proche, le bord le plus proche d'une ligne de la grille s'y cale. Les boutons − et + de la barre d'outils changent la taille des carreaux.
- **Alt** maintenu pendant le glissement : placement libre.
- **Flèches** : la dernière fenêtre touchée bouge d'un pixel, d'un carreau avec **Maj**.
- **Clic droit** sur une fenêtre : centrer horizontalement ou verticalement, ou l'ignorer.
- **Annuler** remet toutes les fenêtres déplacées depuis l'ouverture du mode à leur place de départ.
- **Échap** ou **Terminer** ferme le mode.

Avec l'option **Ouvrir avec l'éditeur d'interface du jeu** (activée par défaut), le mode s'ouvre et se ferme avec l'éditeur du jeu : tout se place en même temps. La barre d'outils de Cartographe ne s'affiche pas alors ; la grille, l'aimant et les dispositions se règlent avec `/cartographe config`.

La nouvelle position est retenue comme si la fenêtre avait été glissée à la main : elle reste en place après un redémarrage du jeu.

## Dispositions

Une disposition retient la place des fenêtres affichées. Elle s'enregistre et s'applique depuis la barre d'outils, les réglages ou `/cartographe Nom`. Une fenêtre fermée prend sa place à sa prochaine ouverture. Sur un écran d'une autre taille, chaque fenêtre garde sa distance au bord le plus proche ; celles du milieu gardent leur position relative.

## Limites

Cartographe déplace les fenêtres de tous les plugins, mais certaines ne se laissent pas faire :

- une fenêtre dont le plugin impose la position à chaque image revient aussitôt à sa place. Son cadre passe en ambre avec la mention « position imposée par son plugin » ;
- les dessins posés directement sur le décor (marqueurs, cercles, textes flottants) ne sont pas des fenêtres : rien à saisir ;
- une disposition reconnaît les fenêtres par leur nom interne. Si un plugin le change dans une mise à jour, sa place est à refaire.

Les fenêtres ancrées les unes dans les autres, les menus et les infobulles sont laissés de côté. Une fenêtre inutile à placer peut être ignorée (clic droit, ou réglages → Fenêtres).

## Thèmes

Réglages → **Apparence** → **Thème** : **Carbone** (sombre, angles droits, ambre) ou **Observatoire** (presque noir, coins arrondis, vert et violet). **Appliquer à** choisit si le thème vaut pour tous les plugins Powerl3ss ou pour celui-ci seulement. Les tailles restent les mêmes.

## Développement

Avec le SDK .NET 10 et les bibliothèques de Dalamud 15 dans le dossier de développement de XIVLauncher :

```powershell
dotnet run --project Tests -c Release
dotnet build Cartographe/Cartographe.csproj -c Release
```

Chaque push sur `main` teste et compile le plugin. Quand la `<Version>` du `.csproj` change, GitHub Actions crée la release, met à jour `repo.json` et prévient le dépôt commun Powerl3ssPlugins.
