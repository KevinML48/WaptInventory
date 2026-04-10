# Recette manuelle - vraie connexion WAPT

Recette courte pour verifier que WaptInventory lit bien les donnees d'un serveur WAPT existant et que l'interface reste coherente avec ce que WAPT expose.

Utiliser en complement de `docs/internal-first-use.md` pour la configuration detaillee.

## 1. Configurer la connexion WAPT

Dans Settings :

- renseigner l'URL du serveur WAPT
- renseigner l'identifiant et le mot de passe si necessaires
- renseigner en priorite le certificat client PKCS#12 (`.p12` ou `.pfx`) et son mot de passe si votre serveur l'exige
- renseigner le certificat CA du serveur si votre serveur utilise une autorite interne
- n'utiliser le couple certificat + cle privee separes (`.crt` + `.pem`) que via les `Options techniques avancees` en mode de compatibilite
- laisser les `Options techniques avancees` par defaut sauf besoin particulier
- enregistrer le profil local

## 2. Tester la connexion

- cliquer sur `Tester la connexion`
- verifier qu'un message de succes clair s'affiche
- en cas d'echec, noter le message visible puis ouvrir les logs seulement si besoin

## 3. Lancer la premiere lecture reelle

- ouvrir Dashboard
- cliquer sur `Mettre a jour depuis WAPT`
- attendre la fin de la lecture
- verifier la date et l'heure de la `Derniere lecture depuis WAPT`

## 4. Verifier les donnees visibles

- comparer le nombre de machines visibles dans WAPT avec le compteur `Machines visibles depuis WAPT`
- comparer le nombre de paquets visibles dans WAPT avec le compteur `Packages visibles depuis WAPT`
- verifier 2 ou 3 paquets connus dans l'ecran Packages
- verifier une machine connue dans l'ecran Machines
- ouvrir une machine precise et verifier quelques packages installes
- ouvrir un paquet precis et verifier les machines ou il apparait

## 5. Ce qu'il faut comparer entre WAPT et l'application

- le nombre total de machines visibles
- le nombre total de paquets visibles
- le nom d'une machine connue
- les packages installes d'une machine connue
- la presence d'un paquet connu sur une ou plusieurs machines
- la date de derniere remontee si elle est visible cote WAPT

## 6. Cas d'erreur volontaire

- dans Settings, saisir volontairement une URL WAPT invalide ou des identifiants incorrects
- cliquer sur `Tester la connexion`
- verifier qu'une erreur utilisateur claire s'affiche
- verifier qu'aucune lecture WAPT reussie nouvelle n'apparait dans Dashboard

## 7. Logs si besoin

Verifier dans cet ordre :

- le message visible dans Settings ou Dashboard
- `waptbridge.log` pour les erreurs techniques de connexion
- `inventory-sync.log` pour les anomalies de lecture ou de mise a jour du cache local
- `application-errors.log` pour un probleme WPF inattendu

## Ce qui est normal / ce qui ne l'est pas

Normal :

- un leger decalage temporel entre WAPT et WaptInventory tant qu'aucune nouvelle lecture n'a ete lancee
- un cache local encore visible apres un echec de lecture WAPT
- quelques lignes ignorees si WAPT remonte des donnees incompletes

Pas normal :

- une connexion valide mais aucun changement de date de derniere lecture
- une machine clairement visible dans WAPT mais absente apres une lecture reussie
- un paquet connu visible dans WAPT mais absent de l'application sans avertissement associe
- un message de succes alors que les compteurs affiches sont manifestement incoherents avec WAPT

## Quoi remonter si l'affichage ne correspond pas a WAPT

- l'heure de la derniere lecture WAPT dans Dashboard
- l'URL WAPT utilisee et le type d'authentification utilise
- le nombre de machines et de paquets vu dans WAPT
- le nombre de machines et de paquets vu dans WaptInventory
- le nom d'une machine precise a comparer
- le nom d'un paquet precis a comparer
- le message utilisateur affiche
- un extrait utile de `waptbridge.log` ou `inventory-sync.log` si necessaire