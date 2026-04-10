# Architecture

## Objectif

WaptInventory est une application desktop Windows qui lit un inventaire WAPT reel, le normalise, puis l'expose dans un cache SQLite local pour une consultation rapide et stable.

Le projet reste volontairement simple :

- l'interface WPF orchestre les actions utilisateur
- le coeur definit les contrats et les regles de validation
- l'infrastructure gere SQLite et la synchronisation
- un bridge Python isole l'integration avec WAPT

## Projets de la solution

| Projet | Role principal |
| --- | --- |
| `WaptInventory.Desktop` | application WPF, navigation MVVM, ecrans Dashboard, Machines, Packages et Settings |
| `WaptInventory.Core` | modeles metier, contrats de services, contrats JSON, validation de configuration et diagnostics |
| `WaptInventory.Infrastructure` | persistance SQLite, migrations EF Core, services de lecture et de synchronisation |
| `WaptInventory.WaptBridge` | execution du bridge externe et integration du script Python reel |
| `WaptInventory.Infrastructure.Tests` | tests des services de persistence, configuration et synchronisation |
| `WaptInventory.WaptBridge.Tests` | tests du bridge, des messages de diagnostic et de l'integration Python |

## Flux de demarrage

1. `WaptInventory.Desktop` demarre l'application et initialise les handlers d'erreurs globaux.
2. `DatabaseInitializer` ouvre ou cree la base SQLite locale, bascule les bases historiques si necessaire, puis applique les migrations EF Core.
3. Les services applicatifs sont composes manuellement au demarrage.
4. Les ViewModels chargent leurs donnees depuis le cache local.

## Source de verite de configuration

La source de verite courante est la base SQLite via `ApplicationSettingsService`.

Les variables d'environnement servent uniquement :

- au fallback de demarrage
- au debug local
- a certains secrets transitoires attendus par le bridge Python

Le mode `AutomaticFromLocalWapt` peut completer ou remplacer une configuration manuelle en reutilisant les informations detectees dans une installation WAPT locale (`waptconsole.ini`, `wapt-get.ini`, Python WAPT, certificats et secret de cle si necessaire).

## Flux fonctionnel principal

### 1. Test de connexion

1. L'utilisateur configure la connexion depuis Settings.
2. `WaptConnectionTestService` resolut les parametres effectifs.
3. Le bridge est execute avec `--configuration-test`.
4. Le resultat est traduit en message clair pour l'utilisateur.

### 2. Synchronisation complete

1. Le Dashboard declenche `SynchronizeAsync`.
2. `InventorySynchronizationService` charge et valide les parametres effectifs.
3. `WaptBridgeExecutionService` execute le bridge Python et deserialise le snapshot JSON.
4. Le snapshot est valide, normalise et enrichi de warnings/anomalies.
5. Le cache SQLite est mis a jour.
6. Un historique de synchronisation est enregistre.
7. Les vues Machines et Packages se rafraichissent depuis le cache local.

### 3. Synchronisation echantillon

Le mode echantillon reutilise exactement le meme pipeline que la synchronisation complete, avec des arguments bridge adaptes :

- `--host-limit 10`
- `--max-workers 2`
- `--recent-first`

Ce mode charge un sous-ensemble recent du parc WAPT et remplace le cache local par cet echantillon afin de faciliter la validation rapide sur un gros parc sans lancer une lecture complete.

## Bridge Python

Le script principal est `WaptInventory.WaptBridge/scripts/wapt_inventory_bridge.py`.

Responsabilites principales :

- lire la configuration de connexion WAPT
- interroger l'API WAPT ou le runtime local WAPT
- preferer le chemin natif `wapt-get server-request` quand il est disponible en mode local
- recuperer les machines et leurs `installed_packages`
- produire un snapshot JSON compatible avec `docs/bridge-json-contract.md`
- ecrire les erreurs explicites sur stderr avec un code retour exploitable cote C#

## Persistance locale

La base SQLite locale contient :

- les parametres applicatifs
- les machines normalisees
- les packages normalises
- les relations machine/package
- l'historique des synchronisations

Les fichiers locaux sont volontairement hors du repertoire applicatif :

- base : `%LOCALAPPDATA%\WaptInventory\Data\waptinventory.db`
- logs : `%LOCALAPPDATA%\WaptInventory\Logs\*.log`

## Observabilite et robustesse

Le projet embarque plusieurs niveaux de diagnostic :

- classification des echecs de bridge
- messages utilisateur simples pour Settings et Dashboard
- journaux techniques de synchronisation et de bridge
- tolerance aux donnees WAPT partielles ou mal formees
- preservation d'un resultat exploitable meme en presence d'anomalies non bloquantes

## Validation et tests

La solution dispose de tests automatises pour :

- la resolution de configuration WAPT locale
- les requetes bridge et leur classification d'erreurs
- la synchronisation et la mise a jour du cache SQLite
- le comportement du bridge Python, y compris le mode echantillon et le mode local WAPT

## Frontieres volontairement conservees

L'architecture reste volontairement pragmatique :

- pas de refactor global de type clean architecture lourde
- composition manuelle au demarrage plutot qu'un conteneur d'injection complexe
- bridge Python conserve pour rester compatible avec l'ecosysteme WAPT existant
- packaging pilote prepare, mais construction du paquet WAPT final laissee a l'environnement cible