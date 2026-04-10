# Contenu du dossier de preparation

## A inclure dans le paquet pilote

- tout le contenu de `app\`
- le script reel `app\WaptInventory.WaptBridge\scripts\wapt_inventory_bridge.py`
- au minimum ces documents depuis `docs\` :
  - `internal-first-use.md`
  - `internal-deployment-notes.md`
  - `pilot-validation-checklist.md`

## Optionnel pour la phase pilote

- `optional-manual-validation\WaptInventory.WaptBridge\scripts\wapt_inventory_manual_bridge.py`
- `optional-manual-validation\WaptInventory.WaptBridge\fixtures\manual-validation-snapshot.json`
- `optional-manual-validation\docs\manual-validation.md`

Ces fichiers servent a une verification manuelle ou a une recette de support, pas au fonctionnement nominal de l'application.

## A ne pas inclure

- `%LOCALAPPDATA%\WaptInventory\Data\waptinventory.db`
- `%LOCALAPPDATA%\WaptInventory\Logs\*.log`
- certificats clients, cles privees et mots de passe
- dossiers `.venv`, `bin`, `obj`, projets de tests et sources du depot

## Prerequis a traiter a part

- `Microsoft Windows Desktop Runtime 8 x64`
- `Python` sur le poste cible ou dependance WAPT dediee

## Note de fonctionnement

Le publish actuel est framework-dependent (`SelfContained=false`). Le runtime .NET n'est donc pas dans `app\`. Le bridge reel repose sur `python.exe` et la bibliotheque standard Python uniquement.