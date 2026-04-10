# Changelog

Ce document reconstruit les grandes etapes fonctionnelles du projet a partir de l'etat actuel du code. Il ne pretend pas reproduire un historique Git exact avant la preparation du depot GitHub.

## Etapes majeures reconstituees

### 1. Socle desktop et navigation

- creation de la solution WPF .NET 8 et des projets Core, Infrastructure, Desktop et WaptBridge
- mise en place d'une navigation MVVM avec Dashboard, Packages, Machines et Settings
- ajout du modele metier principal pour les machines, packages, installations et historiques de synchronisation

### 2. Cache local SQLite et services applicatifs

- ajout d'un cache SQLite pour consulter les donnees hors appel direct a WAPT
- mise en place des services de lecture des donnees, de l'initialisation de base et des parametres applicatifs
- ajout du suivi des synchronisations avec date, statut, compteurs et message de resultat

### 3. Bridge Python et contrat de snapshot

- definition d'un contrat JSON stable entre le bridge Python et l'application C#
- ajout du script bridge principal pour lire un inventaire WAPT et emettre un snapshot complet
- ajout d'un script de validation manuelle et d'une fixture de recette pour les verifications deterministes

### 4. Settings, test de connexion et diagnostics utilisateur

- ajout de l'ecran Settings pour configurer la connexion WAPT, Python, le bridge et le timeout
- ajout d'un test de connexion base sur le bridge avec `--configuration-test`
- ajout de messages de diagnostic utilisateur et de journaux techniques pour faciliter le support

### 5. Support du WAPT reel et du mode local automatique

- prise en charge de la connexion a un vrai serveur WAPT avec URL, identifiants, certificat client et certificat CA
- ajout du mode `AutomaticFromLocalWapt` pour reutiliser une installation WAPT locale detectee sur le poste
- prise en charge des certificats PKCS#12 et du mode de compatibilite certificat + cle privee separes
- gestion du secret de cle privee locale lorsque la cle detectee est chiffree

### 6. Durcissement de la synchronisation et de la base

- validation et normalisation tolerantes aux donnees WAPT partielles ou invalides
- journalisation des anomalies, warnings bridge et echecs de synchronisation
- ajout des migrations EF Core et du baselining des anciennes bases SQLite locales
- durcissement du flux pour eviter qu'une entree invalide ne bloque toute la lecture

### 7. Integration native `wapt-get server-request`

- alignement du mode WAPT local avec les appels natifs `wapt-get server-request`
- reduction des ecarts entre comportement local et comportement attendu par le serveur WAPT reel
- meilleur controle des timeouts, des erreurs JSON et des retours partiels sur `installed_packages`
- limitation du parallelisme local pour eviter la saturation des processus WAPT lors des grosses lectures

### 8. Preparation de deploiement pilote

- ajout d'un profil de publication desktop pour une livraison Windows pilotable
- ajout d'un script de preparation de paquet WAPT pilote sans embarquer les donnees locales ni les secrets
- ajout d'une documentation d'exploitation, de validation manuelle et de deploiement interne

### 9. Mode echantillon WAPT

- ajout d'une synchronisation legere distincte de la synchronisation complete
- limitation a 10 machines recentes avec lecture de `installed_packages` uniquement pour cet echantillon
- affichage explicite du mode echantillon dans le Dashboard et dans l'historique de lecture
- remplacement du cache local par le snapshot d'echantillon pour valider rapidement l'application sur un gros parc