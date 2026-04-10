# Checklist pilote WaptInventory

Checklist courte pour la premiere equipe WAPT qui teste WaptInventory sur un petit perimetre.

Duree cible : 10 a 15 minutes sur un poste pilote.

## Avant de commencer

- verifier que l'application est bien installee depuis le paquet pilote
- preparer le nom d'au moins 1 machine attendue dans WAPT
- preparer le nom d'au moins 1 paquet attendu dans WAPT
- verifier que `python.exe` est disponible sur le poste ou connaitre son chemin absolu

## Checklist

- [ ] 1. Installation / lancement : lancer `WaptInventory.Desktop.exe`, verifier que l'application s'ouvre, que le Dashboard est visible et qu'aucun message bloquant n'apparait.
- [ ] 2. Configuration initiale : ouvrir Settings, verifier que le chemin SQLite et le repertoire de logs sont affiches, puis renseigner l'URL WAPT, le script bridge Python, le binaire Python, le certificat et la cle si necessaires, ainsi que le timeout.
- [ ] 3. Test de configuration bridge : cliquer sur `Tester la configuration` et verifier qu'un message de validation apparait, ou qu'une cause probable claire est indiquee si la configuration est incorrecte.
- [ ] 4. Premiere synchronisation : revenir sur Dashboard, cliquer sur `Synchroniser`, attendre la fin, puis noter le message final et l'etat `Succes complet`, `Succes partiel` ou `Echec`.
- [ ] 5. Verification des machines visibles : ouvrir l'ecran Machines et verifier qu'au moins la machine attendue apparait ou que la liste est coherente avec le perimetre pilote.
- [ ] 6. Verification des paquets visibles : ouvrir l'ecran Packages et verifier qu'au moins le paquet attendu apparait ou que la liste est coherente avec le perimetre pilote.
- [ ] 7. Verification d'un detail machine : ouvrir une machine attendue et verifier le nom, le FQDN si disponible, le systeme, l'adresse IP si disponible et la presence de plusieurs paquets installes.
- [ ] 8. Verification d'un detail paquet : ouvrir un paquet attendu et verifier l'identifiant, la version depot si disponible et la presence d'au moins une machine concernee.
- [ ] 9. Test d'un cas d'erreur simple : dans Settings, remplacer temporairement le chemin Python ou le chemin du script bridge par une valeur invalide, cliquer sur `Tester la configuration`, verifier qu'un message clair apparait, puis remettre la bonne valeur et retester.
- [ ] 10. Verification de l'emplacement des logs : depuis Dashboard, utiliser `Ouvrir le dossier de logs` ou relever le chemin dans Settings, puis verifier que le dossier existe et que les logs sont accessibles.

## Quoi remonter en cas de bug

- date et heure du test
- poste concerne
- version du paquet installe ou dossier applicatif utilise
- etape exacte de la checklist
- message visible dans l'application
- capture d'ecran si utile
- cause probable affichee dans Dashboard ou Settings
- nom du ou des fichiers de logs utiles (`waptbridge.log`, `inventory-sync.log`, `application-errors.log`)
- un exemple de machine ou de paquet attendu qui manque ou qui s'affiche mal

## Ce qui est normal

- voir des compteurs a zero avant la premiere synchronisation
- obtenir un `Succes partiel` si certaines donnees WAPT sont incompletes, en double ou ignorees
- utiliser `Tester la configuration` sans modifier l'inventaire SQLite
- trouver la base SQLite et les logs dans `%LOCALAPPDATA%\WaptInventory`, pas dans le dossier d'installation

## Ce qui n'est pas normal

- l'application ne s'ouvre pas ou se ferme immediatement
- la configuration disparait apres fermeture puis reouverture de l'application
- une synchronisation annoncee en succes laisse des listes vides alors que le perimetre pilote contient bien des donnees attendues
- le dossier de logs est introuvable ou impossible a ouvrir
- un message d'erreur apparait sans trace utile dans les logs