# Preparation paquet WAPT pilote

Ce dossier ne tente pas de fournir un paquet WAPT final pret a publier, car le nom du paquet, les dependances WAPT exactes et les conventions de votre depot WAPT interne dependent de votre environnement.

Il fournit a la place un dossier de preparation reproductible, pragmatique, a partir du publish Desktop deja valide.

## Objectif

Assembler un contenu propre pour un premier deploiement interne sur quelques postes admins :

- binaires Desktop publies
- script bridge Python reel
- documentation minimale utile au pilote
- checklist pilote courte directement utilisable par l'equipe WAPT
- recette manuelle disponible en option

## Resultat attendu

Le script `Prepare-WaptPilotPackage.ps1` genere par defaut :

- `artifacts\package-prep\wapt-pilot\app\` : contenu a installer dans le repertoire applicatif
- `artifacts\package-prep\wapt-pilot\docs\` : documentation pilote a joindre au paquet
- `artifacts\package-prep\wapt-pilot\optional-manual-validation\` : assets utiles pour une recette manuelle, non obligatoires pour le paquet final

## Pourquoi cette approche

- elle reutilise le publish actuel sans le modifier
- elle force a distinguer les prerequis externes (`.NET Desktop Runtime 8 x64`, `Python`) du contenu reellement installe
- elle evite d'embarquer la base SQLite locale, les logs et les secrets du pilote

## Usage rapide

Depuis la racine du depot :

```powershell
dotnet publish .\WaptInventory.Desktop\WaptInventory.Desktop.csproj -p:PublishProfile=InternalRelease
powershell -ExecutionPolicy Bypass -File .\packaging\wapt-pilot\Prepare-WaptPilotPackage.ps1
```

Ensuite, construire le vrai paquet WAPT a partir de `artifacts\package-prep\wapt-pilot\app\` et joindre la documentation utile depuis `artifacts\package-prep\wapt-pilot\docs\`.

## Point important sur Python

Le bridge Python reel n'est pas embarque comme runtime autonome. Pour ce pilote, Python doit etre gere comme prerequis externe du poste admin ou comme dependance WAPT separee, selon vos usages internes.