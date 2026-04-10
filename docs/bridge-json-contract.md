# Contrat JSON Bridge WAPT

Ce document fige le contrat JSON attendu entre le bridge Python et l'application C#.

## Principes

- Le payload racine represente un snapshot complet d'inventaire.
- Le contrat courant est `1.0`.
- La deserialisation cote C# est tolerante aux donnees partielles :
  - un package sans `identifier` ou sans `installedVersion` est ignore avec avertissement
  - une machine sans `hostname` et sans `waptHostId` est ignoree avec avertissement
  - une date absente ou invalide devient `null` et n'interrompt pas toute la synchronisation
- Les champs inconnus sont ignores.

## Structure racine

```json
{
  "contractVersion": "1.0",
  "generatedAtUtc": "2026-04-02T08:15:30Z",
  "machines": []
}
```

### Champs racine

| Champ | Type JSON | Obligation | Description |
| --- | --- | --- | --- |
| `contractVersion` | `string` | recommande | Version du contrat JSON. La valeur attendue actuelle est `1.0`. |
| `generatedAtUtc` | `string` ISO 8601 UTC | recommande | Date de generation du snapshot par le bridge. |
| `machines` | `array` | oui | Liste complete des machines remontees. Peut etre vide. |

## Machine

```json
{
  "waptHostId": "2f8f2e88-0f8a-4df5-9b24-5b9a8c5b7f31",
  "hostname": "PC-ADMIN-01",
  "fullyQualifiedDomainName": "pc-admin-01.contoso.local",
  "lastContactAtUtc": "2026-04-02T08:10:00Z",
  "site": "Paris",
  "group": "Administratif",
  "organizationalUnit": "OU=Workstations,OU=Paris,DC=contoso,DC=local",
  "packages": []
}
```

### Champs machine

| Champ | Type JSON | Obligation | Description |
| --- | --- | --- | --- |
| `waptHostId` | `string` | conditionnel | Identifiant technique WAPT si disponible. |
| `hostname` | `string` | conditionnel | Nom de machine. `hostname` ou `waptHostId` doit etre present. |
| `fullyQualifiedDomainName` | `string` | optionnel | Nom DNS complet si disponible. |
| `lastContactAtUtc` | `string` ISO 8601 UTC | optionnel | Dernier contact connu de la machine. |
| `site` | `string` | optionnel | Site ou emplacement logique. Accepte par le contrat, non exploite actuellement par les ecrans. |
| `group` | `string` | optionnel | Groupe metier ou technique. Accepte par le contrat, non exploite actuellement par les ecrans. |
| `organizationalUnit` | `string` | optionnel | OU ou chemin d'annuaire si disponible. Accepte par le contrat, non exploite actuellement par les ecrans. |
| `packages` | `array` | oui | Liste des packages installes sur la machine. Peut etre vide. |

## Package installe

```json
{
  "identifier": "tis-firefox-esr",
  "displayName": "Mozilla Firefox ESR",
  "installedVersion": "115.19.0-0",
  "repositoryVersion": "115.20.0-0",
  "lastReportedAtUtc": "2026-04-02T08:09:45Z",
  "description": "Navigateur Firefox ESR"
}
```

### Champs package

| Champ | Type JSON | Obligation | Description |
| --- | --- | --- | --- |
| `identifier` | `string` | oui | Nom canonique du package WAPT. C'est la cle fonctionnelle attendue par la synchronisation C#. |
| `displayName` | `string` | optionnel | Libelle lisible pour l'interface. |
| `installedVersion` | `string` | oui | Version installee sur la machine. |
| `repositoryVersion` | `string` | optionnel | Version disponible dans le depot si connue. |
| `lastReportedAtUtc` | `string` ISO 8601 UTC | optionnel | Date de derniere remontee de ce package. |
| `description` | `string` | optionnel | Description libre. |

## Exemple complet valide

```json
{
  "contractVersion": "1.0",
  "generatedAtUtc": "2026-04-02T08:15:30Z",
  "machines": [
    {
      "waptHostId": "2f8f2e88-0f8a-4df5-9b24-5b9a8c5b7f31",
      "hostname": "PC-ADMIN-01",
      "fullyQualifiedDomainName": "pc-admin-01.contoso.local",
      "lastContactAtUtc": "2026-04-02T08:10:00Z",
      "site": "Paris",
      "group": "Administratif",
      "organizationalUnit": "OU=Workstations,OU=Paris,DC=contoso,DC=local",
      "packages": [
        {
          "identifier": "tis-firefox-esr",
          "displayName": "Mozilla Firefox ESR",
          "installedVersion": "115.19.0-0",
          "repositoryVersion": "115.20.0-0",
          "lastReportedAtUtc": "2026-04-02T08:09:45Z"
        },
        {
          "identifier": "tis-7zip",
          "installedVersion": "24.08-1",
          "repositoryVersion": "24.09-1"
        }
      ]
    },
    {
      "hostname": "PC-LAB-03",
      "packages": []
    }
  ]
}
```

## Comportement de validation cote C#

- Si `contractVersion` est absente, la synchronisation continue et suppose `1.0`.
- Si `contractVersion` est differente de `1.0`, la synchronisation continue avec avertissement.
- Si `generatedAtUtc` est absente ou invalide, la date de debut de synchronisation cote C# est utilisee comme fallback.
- Si `lastContactAtUtc` ou `lastReportedAtUtc` sont absentes ou invalides, elles sont traitees comme `null`.
- Si un objet machine est partiellement incomplet, seule cette machine peut etre ignoree.
- Si un package est partiellement incomplet, seul ce package est ignore pour la machine concernee.