# WaptInventory

WaptInventory est une application desktop WPF en .NET 8 qui lit un inventaire WAPT reel, le normalise, puis le rend consultable depuis un cache SQLite local. Le projet cible un usage Windows d'administration interne, avec une interface de consultation rapide, un bridge Python pour dialoguer avec WAPT et un outillage de diagnostic adapte aux environnements reels.

## Objectif du logiciel

- consulter rapidement les machines et packages visibles depuis WAPT
- disposer d'un cache local stable pour l'affichage et le diagnostic
- tester une configuration WAPT avant lecture reelle
- supporter a la fois une connexion manuelle et un mode WAPT local automatique
- proposer un mode echantillon pour valider rapidement l'application sur un gros parc

## Stack technique

| Domaine | Choix |
| --- | --- |
| Desktop | WPF, .NET 8, `CommunityToolkit.Mvvm` |
| Metier | C# avec contrats de services et modeles communs |
| Persistance | SQLite + Entity Framework Core 8 |
| Integration WAPT | script Python reel + execution de processus |
| Tests | xUnit + `Microsoft.NET.Test.Sdk` |
| Packaging | publish .NET desktop + script PowerShell de preparation WAPT pilote |

## Architecture de la solution

| Projet | Role |
| --- | --- |
| `WaptInventory.Desktop` | interface WPF, navigation MVVM, Dashboard, Machines, Packages, Settings |
| `WaptInventory.Core` | modeles, contrats de services, validation de configuration, classification des erreurs bridge |
| `WaptInventory.Infrastructure` | SQLite, migrations EF Core, services de lecture et de synchronisation |
| `WaptInventory.WaptBridge` | execution du bridge externe et integration du script Python reel |
| `WaptInventory.Infrastructure.Tests` | tests des services de persistance, de configuration et de synchronisation |
| `WaptInventory.WaptBridge.Tests` | tests du bridge, de ses diagnostics et du script Python |

Une description plus detaillee est disponible dans `docs/architecture.md`.

## Fonctionnement general

1. L'application demarre, initialise les logs et ouvre la base SQLite locale.
2. Les parametres applicatifs sont lus depuis SQLite, avec fallback d'environnement au demarrage si necessaire.
3. L'ecran Settings permet de tester la connexion WAPT sans ecrire de donnees en base.
4. Le Dashboard declenche une lecture complete ou un echantillon WAPT via le bridge Python.
5. Le snapshot JSON retourne par le bridge est valide, normalise, puis importe dans SQLite.
6. Les ecrans Dashboard, Machines et Packages lisent ensuite le cache local plutot que d'interroger WAPT directement.

## Mode WAPT local

Le projet prend en charge un mode `AutomaticFromLocalWapt` qui reutilise une installation WAPT deja presente sur le poste.

Ce mode permet notamment de :

- reutiliser `waptconsole.ini` ou `wapt-get.ini` quand ils sont detectes
- reprendre automatiquement l'URL serveur, certains chemins et le runtime Python local WAPT
- utiliser en priorite les appels natifs `wapt-get server-request` quand ils sont disponibles
- gerer un certificat PKCS#12 ou un couple certificat + cle privee separes
- demander le secret de cle privee locale quand une cle chiffree doit etre deverrouillee

Le mode local evite de dupliquer inutilement une configuration deja maintenue par l'outillage WAPT du poste d'administration.

## Synchronisation complete et mode echantillon

Le Dashboard expose deux modes de lecture :

- `Mettre a jour depuis WAPT` pour une lecture complete
- `Charger un echantillon WAPT` pour une lecture reduite a 10 machines recentes

Le mode echantillon reutilise le pipeline nominal mais injecte des contraintes de charge (`--host-limit 10 --max-workers 2 --recent-first`) afin de verifier rapidement le fonctionnement du logiciel sans interroger tout le parc. Le cache local est alors remplace par le contenu de l'echantillon, ce qui rend le resultat visible immediatement dans l'interface.

## Prerequis

Pour developper :

- Windows avec .NET SDK 8
- PowerShell pour les scripts de build et de packaging
- Python accessible si vous utilisez le bridge Python hors runtime WAPT local

Pour executer l'application publiee :

- Windows avec `Microsoft Windows Desktop Runtime 8 x64`
- acces a un serveur WAPT ou a une installation WAPT locale exploitable
- package Python `cryptography` si vous utilisez un certificat client PKCS#12 avec le bridge Python

## Lancement, build et tests

Restaurer l'outil EF local :

```powershell
dotnet tool restore
```

Compiler la solution :

```powershell
dotnet build .\WaptInventory.sln -c Release
```

Lancer l'application Desktop :

```powershell
dotnet run --project .\WaptInventory.Desktop\WaptInventory.Desktop.csproj -c Release
```

Executer les tests :

```powershell
dotnet test .\WaptInventory.sln -c Release --no-build
```

Publier une version desktop pilote :

```powershell
dotnet publish .\WaptInventory.Desktop\WaptInventory.Desktop.csproj -p:PublishProfile=InternalRelease
```

## Donnees locales et logs

Les donnees runtime sont volontairement hors du depot et hors du dossier applicatif :

- base SQLite : `%LOCALAPPDATA%\WaptInventory\Data\waptinventory.db`
- logs applicatifs : `%LOCALAPPDATA%\WaptInventory\Logs\application-errors.log`
- logs de synchronisation : `%LOCALAPPDATA%\WaptInventory\Logs\inventory-sync.log`
- logs bridge : `%LOCALAPPDATA%\WaptInventory\Logs\waptbridge.log`

Cette separation simplifie les mises a jour, evite d'embarquer des donnees utilisateur dans les livrables et facilite la preparation d'un paquet WAPT propre.

Les chemins techniques lies au bridge et a l'installation WAPT locale sont resolus dynamiquement autant que possible. Un override explicite reste possible dans Settings, mais un chemin enregistre puis devenu invalide sur un autre poste ou un autre profil Windows est ignore au profit d'une resolution portable basee sur les emplacements standards Windows.

## Documentation utile

- `docs/architecture.md` : vue d'ensemble de l'architecture actuelle
- `docs/bridge-json-contract.md` : contrat JSON entre le bridge et l'application C#
- `docs/internal-first-use.md` : premiere mise en service interne
- `docs/manual-real-wapt-validation.md` : recette manuelle sur un vrai serveur WAPT
- `docs/pilot-validation-checklist.md` : checklist de validation pilote
- `packaging/wapt-pilot/README.md` : preparation du paquet WAPT pilote

## Etat actuel du projet

Le projet est en etat pilote publiable pour un depot GitHub prive ou interne.

Capacites actuellement presentes dans le code :

- interface de consultation Desktop complete avec Dashboard, Machines, Packages et Settings
- test de connexion WAPT avec diagnostics utilisateur
- synchronisation reelle via bridge Python et journalisation technique
- mode WAPT local automatique avec integration `wapt-get server-request`
- prise en charge des secrets de cle privee locale et des certificats PKCS#12
- cache SQLite avec migrations EF Core et historique de synchronisation
- mode echantillon WAPT pour validation rapide sur gros parc
- tests automatises sur les couches Infrastructure et WaptBridge

Le depot est prepare pour ne pas versionner les artefacts locaux, les bases SQLite, les logs, les certificats et les fichiers temporaires. Les scripts, tests et documents utiles au packaging pilote restent conserves.

## Historique fonctionnel

Un resume des grandes etapes reconstituees du developpement est disponible dans `CHANGELOG.md`.