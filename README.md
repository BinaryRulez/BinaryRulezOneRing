<p align="center"><img src="assets/icon.png" width="128" alt="Un anneau d'or gravé de lettres de feu"></p>

# BinaryRulezOneRing

Un Anneau pour les installer tous : tous les utilitaires de [BinaryRulez](https://github.com/BinaryRulez) derrière une seule icône, sur Windows et sur Mac.

![La fenêtre de BinaryRulezOneRing](docs/fenetre.png)

- **Clic gauche** sur l'Anneau : la fenêtre, réglable en hauteur.
- **Clic droit** : les mêmes actions, directement dans le menu.

## Installer sur Windows

Windows 10 (1903 ou plus récent) ou 11. Dans PowerShell :

```powershell
irm https://raw.githubusercontent.com/BinaryRulez/BinaryRulezOneRing/main/install.ps1 | iex
```

Ou télécharger `BinaryRulezOneRing.exe` depuis la [dernière version](https://github.com/BinaryRulez/BinaryRulezOneRing/releases/latest) et le lancer. L'exe n'est pas signé : si Windows affiche un avertissement, choisir « Informations complémentaires », puis « Exécuter quand même ».

L'Anneau démarre avec Windows et cherche les nouvelles versions une fois par jour, sauf si on le désactive dans le menu. Il n'installe rien sans qu'on le demande.

## Installer sur Mac

macOS 13 ou plus récent. Dans le Terminal :

```bash
curl -fsSL https://raw.githubusercontent.com/BinaryRulez/BinaryRulezOneRing/main/install.sh | bash
```

La même commande met à jour. L'appli n'est pas notariée par Apple : téléchargée avec un navigateur, elle est bloquée à la première ouverture. Avec la commande, elle s'ouvre directement.

![La fenêtre sur Mac](docs/fenetre-mac.png)

L'Anneau ne montre que les utilitaires qui existent sur Mac. MAJ 3 Clics demande macOS 26. Split demande l'accès « Accessibilité » à son premier lancement. Pour retirer l'Anneau : clic droit, « Désinstaller… ».

## Ce qu'il fait

- **Tout installer** : tous les utilitaires qui manquent. Ceux prévus pour un autre matériel (PC Lenovo, carte NVIDIA, souris KLIM, batterie) sont laissés de côté, mais leur bouton « Installer » marche quand même.
- **Tout mettre à jour** : ceux qui sont en retard.
- **Le bouton de chaque ligne** : installer, mettre à jour, lancer ou ouvrir. Certains utilitaires n'ont pas de fenêtre, seulement une icône près de l'horloge.
- **⋯** : ouvrir, page GitHub, désinstaller.

Sur Windows, LenovoPowerSwitch, MAJ 3 Clics et QuickFPS demandent les droits administrateur. Windows pose la question une seule fois pour les trois.

Chaque fichier vient de la dernière version publiée sur GitHub, et sa somme de contrôle SHA-256 est vérifiée avant de le lancer.

Pour retirer l'Anneau de Windows : Paramètres > Applications > Applications installées. Les utilitaires qu'il a installés restent.

## Ajouter un utilitaire

Rien à faire si le projet suit les habitudes des autres. L'Anneau trouve tout seul les dépôts publics de BinaryRulez dont la dernière version contient un `.exe` et sa somme de contrôle, qui s'installe avec `--install --quiet` et s'inscrit dans les applications installées avec l'éditeur « BinaryRulez ». Il les affiche en premier, avec la mention « Nouveau ». GitHub limite cette recherche à 60 questions par heure.

Sur Mac, il trouve les dépôts qui ont à leur racine un `install.sh` ou un `install-mac.sh` fait pour le Mac, et une version publiée. C'est ce script qui installe l'utilitaire, et qui le retire s'il connaît `--uninstall`.

Pour lui donner un vrai nom, une description française ou des réglages différents, ajouter une ligne à [apps.json](apps.json) sur `main` et son icône dans `assets/apps/<id>.png` (64 × 64). Les Anneaux déjà installés les lisent.

| Champ | Rôle |
|---|---|
| `id` | Nom du dépôt |
| `exe`, `folder` | Le fichier de la version publiée, et où il s'installe |
| `args` | Ce qui l'installe sans poser de question |
| `start` | Ce qui le lance sans fenêtre, si son installateur ne le fait pas |
| `admin` | S'installe pour tout le PC |
| `window` | Le relancer ouvre sa fenêtre |
| `needs` | `lenovo`, `nvidia`, `klim` ou `battery` |
| `mac` | Présent quand il existe sur Mac. Tout y est facultatif : `script`, `app` (nom de l'appli), `macos` (version minimale, 13 par défaut), `tags` (début des étiquettes, si les versions Mac sont publiées à part), `window`, `quit` (ce qui la ferme vraiment), `fr`, `en` |

La version Windows publiée doit contenir `SHA256SUMS.txt` ou `<exe>.sha256`.

## Compiler

```
dotnet build BinaryRulezOneRing.sln -c Release
dotnet test BinaryRulezOneRing.sln -c Release
```

Sur un Mac :

```
mac/scripts/build-app.sh
(cd mac && swift test)
```

L'icône est dessinée par `tools/make-icon.py`. Une nouvelle version est publiée quand `<Version>` change dans `Directory.Build.props` sur `main`, avec sa section dans `CHANGELOG.md` : ce que la pull request a compilé et testé est publié tel quel.

Le test complet, qui installe vraiment tous les utilitaires sur Windows et sur Mac, tourne chaque lundi et quand le code qui installe change.

Licence MIT. Projet de fan, sans lien avec les ayants droit du Seigneur des Anneaux.
