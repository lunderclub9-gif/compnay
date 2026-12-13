# COMPANY GUARD — Audit final de préparation V1.0

Date : 13 décembre 2026
Branche : `feature/company-guard-v1-final-release`
Base : `39d685fbd06672ea5325ca402ad2f65733bdc42a` (`feature/company-guard-offline-sync-hardening`)

## 1. Topologie Git

- `main` observée à `07bd8467ae2bbaccde9df8b0551ad197cf1b7195` et non modifiée.
- `feature/company-guard-v1-complete` observée à `8a73cfe11bcc58b47459e8898f45d19b7a6b558a`.
- La branche finale a été créée sans réécrire ni supprimer de branche existante.
- La branche finale contient désormais les correctifs incrémentaux publiés après la création :
  `2a96119`, `51516e5`, `4339ceb`, `055c1e9`, `eb7c45f` et `ede560c`.

## 2. État réel

La branche source contient une base réelle pour le service Windows, WPF, les contrats,
les rappels, les tâches, contrats, documents, actifs, maintenance, sauvegardes/restauration,
l’authentification et la synchronisation hors ligne. Le push/pull, les révisions,
l’idempotence, les tombstones, les outboxes Windows/Android, les conflits et le stockage
Android chiffré sont présents dans le code et couverts par des tests ciblés.

Cette base ne justifie pas encore une déclaration « production ready » : l’interface
Android expose encore principalement connexion, tableau de bord et rappels; les parcours
Android complets demandés (tâches, calendrier, documents, actifs, conflits visibles et
pièces jointes) ne sont pas tous exposés comme écrans utilisateur. Les tests physiques,
Windows et de récupération inter-machine restent à exécuter.

## 3. Modifications de cette branche finale

- Documentation Android corrigée : Gradle est présent, l’Android SDK est le blocage réel.
- README mis à jour avec la branche, la base et les limites de validation.
- Authentification Android durcie : logout local immédiat et révocation distante différée
  rejouée au retour réseau.
- Synchronisation durcie : séquences transactionnelles, déduplication des suppressions,
  conflits conservés, curseur Android protégé et payloads Windows conservés en dead-letter.
- Sauvegarde durcie dans `ede560c` : les snapshots utilisent des connexions SQLite non
  poolées et ne nettoient plus le pool global, ce qui évite d’invalider des requêtes
  parallèles.
- Marqueurs persistants de livraison ajoutés aux notifications Android. Un redémarrage,
  un retry WorkManager ou l’exécution horaire ne redélivre plus le même rappel; une nouvelle
  date d’échéance crée volontairement une nouvelle possibilité de notification.

## 4. Vérifications

| Vérification | Résultat | Preuve |
| --- | --- | --- |
| État Git et branches distantes | PASSÉ | branches et commits inspectés |
| PR GitHub | PASSÉ | PR #8 fusionnée; PR #2, #3 et #4 ouvertes |
| CI GitHub branche finale | PARTIELLEMENT PASSÉ | runs des commits `4339ceb`, `055c1e9` et `ede560c` réussis; `51516e5` a échoué sur le round-trip backup avant `ede560c` |
| Tests .NET dans ce sandbox | NON EXÉCUTÉ | `dotnet: command not found` |
| Tests/build Android dans ce sandbox | NON EXÉCUTÉ | `SDK location not found` |
| Tests Android sur appareil/émulateur | NON EXÉCUTÉ | matériel absent |
| Acceptation Windows 11 | NON EXÉCUTÉ | Windows absent |
| Mesures N100 / 4 Go RAM | NON MESURÉ | matériel absent |
| Signature de production | BLOQUÉ | clé non fournie |

Le run `49149385460` sur `ede560c` est réussi sur Windows et Linux. Il valide la
compilation et les tests automatisés .NET disponibles, mais ne remplace pas les
validations Android, matérielles et de signature listées ci-dessous.

## 5. Décision de release

**NOT READY — IMPLEMENTATION INCOMPLETE.**

L’absence des toolchains locales, de Windows, d’un appareil Android, de l’acceptation
physique et de la clé de signature empêche de fournir les preuves exigées pour une
release de production ou une acceptation réelle contrôlée.

## 6. Blocages restants

1. Installer .NET 10 et exécuter la solution complète avec rapport de tests.
2. Installer Android SDK/platform 34 et exécuter build, tests unitaires et instrumentation.
3. Exécuter l’acceptation Windows : installation, service, notifications, upgrade,
   sauvegarde/restauration et désinstallation.
4. Exécuter l’acceptation avec un téléphone Android réel : jumelage, offline/reconnect,
   conflit et pièces jointes.
5. Mesurer les performances sur N100 / 4 Go.
6. Obtenir une clé de signature de production et vérifier l’installeur et l’APK.
7. Trancher la décision propriétaire D2 concernant le Recovery Kit; elle n’a pas été
   inventée ni contournée.
8. Compléter les écrans Android V1 restants avant toute déclaration de couverture complète.
