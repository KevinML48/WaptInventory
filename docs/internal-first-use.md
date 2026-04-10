# Premiere utilisation interne

Note courte pour une petite equipe WAPT avant premier deploiement interne.

Pour une verification pilote pas a pas, utiliser aussi `docs/pilot-validation-checklist.md`.
Pour une recette courte sur une vraie connexion a un serveur WAPT existant, utiliser `docs/manual-real-wapt-validation.md`.

## Configuration

Dans Settings :

- renseigner eventuellement `Nom du profil local` pour identifier cette connexion sur le poste
- laisser `Chemin de l'executable bridge` vide si vous utilisez le bridge Python reel
- laisser de preference `Chemin du script bridge Python` vide si vous utilisez le script bridge fourni avec l'application; il est resolu automatiquement si le package est deploie proprement
- renseigner `Chemin du script bridge Python` seulement si vous utilisez volontairement un script personnalise hors emplacement standard
- renseigner `Chemin du binaire Python` avec `python.exe` ou un chemin absolu valide seulement si la resolution locale standard n'est pas suffisante
- si un client WAPT est deja installe sur le poste, laisser de preference `URL du serveur WAPT`, `Certificat client`, `Cle privee associee` et `Certificat CA du serveur` se reprendre automatiquement depuis `wapt-get.ini`
- sinon, renseigner `Certificat client` avec le fichier certificat (`.crt`/`.cer`) et `Cle privee associee` avec la cle (`.pem`/`.key`) correspondante; un fichier `.crt` seul ne suffit pas
- laisser `Verification SSL` activee sauf environnement de test controle
- renseigner `URL du serveur WAPT` si elle n'est pas deja reprise automatiquement depuis une installation WAPT locale (`wapt-get.ini`)
- renseigner `Identifiant de connexion` si le serveur attend une authentification HTTP Basic ou equivalente
- renseigner `Mot de passe de connexion` si cet identifiant est requis
- conserver `Timeout` a `90` au premier essai, puis ajuster si necessaire
- reserver `Arguments avances` aux options rares, par exemple `--host-limit 200`

Si `Chemin du script bridge Python` et `Chemin de l'executable bridge` sont tous les deux remplis, le script Python est utilise en priorite.

Regle de portabilite :

- ne recopiez pas d'un poste a l'autre un chemin technique auto-detecte juste parce qu'il fonctionne localement
- laissez l'application re-resoudre automatiquement les chemins standards quand c'est possible
- si un chemin sauvegarde ne correspond plus au poste ou au profil courant, l'application tente de l'ignorer puis de revenir sur une resolution portable

Le bouton `Tester la configuration` lance le bridge avec les valeurs actuellement saisies du profil local sans ecrire quoi que ce soit en base SQLite.

## Lancer une synchronisation

- ouvrir Dashboard
- cliquer sur `Synchroniser`
- verifier la progression, le message final et, si besoin, le bouton `Ouvrir le dossier de logs`

Lecture rapide du resultat :

- `Succes complet` : import termine sans anomalie bloquante
- `Succes partiel` : import termine mais certaines lignes ont ete ignorees ou normalisees
- `Echec` : le bridge ou la mise a jour SQLite n'a pas abouti

En cas d'echec, Dashboard affiche d'abord une cause probable simple (script introuvable, Python introuvable, URL absente/invalide, acces reseau, SSL/certificat, timeout, JSON invalide). Les details techniques complets restent dans les logs.

## Base locale et logs

Emplacements par defaut :

- base SQLite : `%LOCALAPPDATA%\WaptInventory\Data\waptinventory.db`
- logs applicatifs : `%LOCALAPPDATA%\WaptInventory\Logs\application-errors.log`
- logs de synchronisation : `%LOCALAPPDATA%\WaptInventory\Logs\inventory-sync.log`
- logs bridge : `%LOCALAPPDATA%\WaptInventory\Logs\waptbridge.log`

Ces chemins sont aussi visibles dans Settings.

## En cas d'erreur

Verifier dans cet ordre :

- le resume de la derniere synchronisation dans Dashboard
- la cause probable affichee dans Dashboard
- le bouton `Ouvrir le dossier de logs` dans Dashboard si vous devez aller plus loin
- les chemins configures dans Settings pour le script, Python et le repertoire de travail
- le fichier `waptbridge.log` pour les erreurs de lancement, timeout, stdout vide ou JSON invalide
- le fichier `inventory-sync.log` pour les anomalies de normalisation ou les erreurs SQLite
- le fichier `application-errors.log` pour les erreurs WPF inattendues

Verification manuelle du bridge hors application :

```powershell
python .\WaptInventory.WaptBridge\scripts\wapt_inventory_bridge.py --dry-run
```

Si le bridge reel echoue, tester ensuite la commande equivalente avec vos vrais arguments `--server-url`, `--client-cert`, `--client-key`, `--username` et options SSL, ainsi que la variable d'environnement de mot de passe attendue par le script si necessaire, pour isoler rapidement un probleme de configuration ou d'acces WAPT.