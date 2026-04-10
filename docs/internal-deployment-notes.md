# Notes de deploiement interne

WaptInventory est prepare ici pour un premier deploiement pilote sur quelques postes admins Windows.

## Prerequis externes du pilote

- Runtime .NET requis sur le poste cible : `Microsoft Windows Desktop Runtime 8` en `x64`
- Python reste un prerequis externe pour le bridge reel : prevoir `python.exe` sur le poste ou un chemin absolu connu dans Settings
- Aucun module Python tiers n'est requis pour les scripts fournis : le bridge utilise uniquement la bibliotheque standard Python

## Contenu minimal a deployer

- les fichiers publies du Desktop issus de `artifacts\publish\desktop-win-x64\`
- le script bridge reel `WaptInventory.WaptBridge\scripts\wapt_inventory_bridge.py`
- la documentation pilote minimale :
  - `docs\internal-first-use.md`
  - `docs\internal-deployment-notes.md`
  - `docs\pilot-validation-checklist.md`

## Contenu utile mais optionnel

- recette manuelle : `WaptInventory.WaptBridge\scripts\wapt_inventory_manual_bridge.py`
- fixture associee : `WaptInventory.WaptBridge\fixtures\manual-validation-snapshot.json`
- guide court : `docs\manual-validation.md`

## Contenu a ne pas embarquer

- la base locale `%LOCALAPPDATA%\WaptInventory\Data\waptinventory.db`
- les logs `%LOCALAPPDATA%\WaptInventory\Logs\*.log`
- les certificats clients, cles privees et secrets d'environnement du pilote
- les projets source, binaires de test, dossiers `.venv`, `obj` et `bin` du depot

## Chemins locaux a conserver hors paquet

Les donnees et les logs restent locaux au poste, hors du repertoire d'installation :

- base SQLite : `%LOCALAPPDATA%\WaptInventory\Data\waptinventory.db`
- logs applicatifs : `%LOCALAPPDATA%\WaptInventory\Logs\application-errors.log`
- logs synchronisation : `%LOCALAPPDATA%\WaptInventory\Logs\inventory-sync.log`
- logs bridge : `%LOCALAPPDATA%\WaptInventory\Logs\waptbridge.log`

## Recommandation pilote

Pour le premier lot pilote, preparer un paquet WAPT qui installe le contenu du publish Desktop et le script bridge reel dans le meme repertoire applicatif. Le script de preparation `packaging\wapt-pilot\Prepare-WaptPilotPackage.ps1` assemble deja un dossier de staging avec cette structure.