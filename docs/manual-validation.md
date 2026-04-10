# Recette manuelle WaptInventory

Recette interne courte pour verifier le flux complet avant packaging, sans dependre d'un serveur WAPT reel.

## Mode de test bridge

- Script de recette : `WaptInventory.WaptBridge/scripts/wapt_inventory_manual_bridge.py`
- Jeu de donnees : `WaptInventory.WaptBridge/fixtures/manual-validation-snapshot.json`
- Scenarios disponibles :
  - `--scenario success` : emet un snapshot JSON fixe et realiste
  - `--scenario error` : renvoie une erreur bridge explicite sur stderr

Verification rapide en ligne de commande :

```powershell
python .\WaptInventory.WaptBridge\scripts\wapt_inventory_manual_bridge.py --scenario success
python .\WaptInventory.WaptBridge\scripts\wapt_inventory_manual_bridge.py --scenario error
```

Le snapshot fourni couvre 3 machines, 5 packages distincts et 7 installations, ce qui suffit pour verifier Dashboard, listes et vues detail.

## Preparation

- Utiliser un poste de recette avec .NET 8 et Python disponibles.
- Optionnel pour repartir proprement : fermer l'application puis supprimer `%LOCALAPPDATA%\WaptInventory\Data\waptinventory.db` sur un poste de recette dedie.
- Construire puis lancer l'application :

```powershell
dotnet build .\WaptInventory.sln
dotnet run --project .\WaptInventory.Desktop\WaptInventory.Desktop.csproj
```

## Configuration manuelle dans Settings

Dans l'ecran Settings, verifier d'abord que le chemin SQLite et le repertoire de logs sont affiches.

Renseigner ensuite :

- `Nom du profil local` : `Recette manuelle` ou laisser vide
- `Chemin de l'executable bridge` : laisser vide
- `Chemin du script bridge Python` : chemin absolu vers `WaptInventory.WaptBridge/scripts/wapt_inventory_manual_bridge.py`
- `Chemin du binaire Python` : `python.exe` ou le binaire de la venv locale
- `Certificat client` : laisser vide
- `Cle privee associee` : laisser vide
- `Verification SSL` : laisser activee
- `Arguments avances` : `--scenario success`
- `Repertoire de travail` : laisser vide
- `URL du serveur WAPT` : laisser vide pour cette recette
- `Identifiant de connexion` : laisser vide pour cette recette
- `Mot de passe de connexion` : laisser vide pour cette recette
- `Timeout` : `30`

Cliquer sur `Enregistrer`, puis verifier que le statut passe a `Parametres enregistres.`.

## Scenario manuel de bout en bout

### 1. Ouverture de l'application

- La fenetre principale s'ouvre sans erreur bloquante.
- Le Dashboard s'affiche.
- Sur une base vide, les compteurs peuvent etre a zero avant la premiere synchronisation.

### 2. Chargement des parametres

- Aller dans Settings.
- Verifier que les valeurs enregistrees sont rechargees apres un retour sur l'ecran ou un redemarrage de l'application.
- Verifier que `Derniere synchronisation` est vide ou ancienne avant le premier import.

### 3. Lancement de la synchronisation

- Revenir sur Dashboard.
- Cliquer sur `Synchroniser`.
- Verifier la progression visible puis le message final de succes.

Attendu apres succes avec le fixture fourni :

- `Machines` = `3`
- `Packages` = `5`
- `Installations` = `7`
- Etat de la derniere synchronisation = `Succes complet`
- `Machines traitees` = `3`
- `Packages traites` = `5`
- `Elements ignores` = `0`
- `Anomalies` = `0`

### 4. Alimentation de SQLite

- Relever le chemin de base affiche dans Settings.
- Verifier que le fichier SQLite existe.
- Verifier les compteurs en base avec Python :

```powershell
$env:WAPTINV_DB = "$env:LOCALAPPDATA\WaptInventory\Data\waptinventory.db"
python -c "import os, sqlite3; db=os.environ['WAPTINV_DB']; con=sqlite3.connect(db); print('Machines=', con.execute('select count(*) from Machines').fetchone()[0]); print('Packages=', con.execute('select count(*) from Packages').fetchone()[0]); print('Installations=', con.execute('select count(*) from MachinePackages').fetchone()[0]); print('LastSync=', con.execute('select Status, MachinesProcessedCount, PackagesProcessedCount, IgnoredElementsCount, AnomaliesCount from SyncHistories order by rowid desc limit 1').fetchone())"
```

Attendu : `Machines= 3`, `Packages= 5`, `Installations= 7` et une derniere synchro `Success`.

### 5. Verification de Dashboard

- Le bandeau d'etat indique une synchronisation reussie recente.
- Le panneau de derniere synchronisation affiche les bons compteurs.
- L'historique contient une ligne `Success` avec les valeurs attendues.

### 6. Verification de Packages

- Ouvrir l'ecran Packages.
- Verifier que 5 packages sont visibles.
- Verifier en particulier la presence de `Mozilla Firefox ESR`, `7-Zip`, `Contoso VPN Client`, `VLC media player` et `Microsoft Teams Enterprise`.
- Ouvrir `Mozilla Firefox ESR`.

### 7. Verification de PackageDetails

- Verifier l'identifiant `tis-firefox-esr`.
- Verifier la version depot `115.20.0-0`.
- Verifier que 2 machines apparaissent dans la grille des machines concernees : `PC-ADMIN-01` et `PC-LAB-03`.

### 8. Verification de Machines

- Ouvrir l'ecran Machines.
- Verifier que 3 machines sont visibles : `PC-ADMIN-01`, `PC-LAB-03` et `LAPTOP-HR-07`.
- Ouvrir `PC-ADMIN-01`.

### 9. Verification de MachineDetails

- Verifier le FQDN `pc-admin-01.contoso.local`.
- Verifier le systeme `Windows 11 Pro 23H2`.
- Verifier l'adresse IP `10.20.1.15`.
- Verifier que 3 packages apparaissent dans la grille : `Mozilla Firefox ESR`, `7-Zip` et `Contoso VPN Client`.

### 10. Comportement en cas d'erreur bridge

- Retourner dans Settings.
- Remplacer `Arguments du bridge` par `--scenario error`.
- Enregistrer puis relancer `Synchroniser` depuis Dashboard.

Attendu :

- Le statut de synchronisation passe en erreur.
- Le resume de derniere synchronisation passe a `Echec`.
- L'historique ajoute une ligne `Error`.
- Le resume technique contient le message du bridge.
- Les compteurs d'inventaire restent inchanges a `3` machines, `5` packages et `7` installations.
- Les ecrans Packages, PackageDetails, Machines et MachineDetails restent consultables avec les donnees precedemment importees.

## Checklist interne

- [ ] L'application s'ouvre sans erreur bloquante.
- [ ] Les parametres bridge de recette peuvent etre charges et enregistres.
- [ ] La synchronisation `success` alimente SQLite avec `3` machines, `5` packages et `7` installations.
- [ ] Dashboard affiche un succes complet coherent avec l'historique.
- [ ] Packages et PackageDetails affichent les donnees attendues.
- [ ] Machines et MachineDetails affichent les donnees attendues.
- [ ] La synchronisation `error` remonte un echec visible sans corrompre les donnees deja importees.