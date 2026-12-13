# COMPANY GUARD

Compagnon métier local-first (service et application Windows, compagnon Android).

## État de la branche

Cette branche de travail est `feature/company-guard-v1-final-release`, basée sur
`feature/company-guard-offline-sync-hardening` au commit `39d685f`.
`main` n’est pas modifiée et aucune fusion n’est effectuée automatiquement.

La base comprend le service Windows, l’application WPF, l’authentification, les
rappels, contrats, documents, tâches, actifs, sauvegardes/restauration, ainsi que
le socle de synchronisation hors ligne et les stockages Android chiffrés. La
validation V1.0 reste conditionnée aux tests Windows, à un appareil ou émulateur
Android, à la validation physique du jumelage et à la signature de production.

## Vérification locale

- CI GitHub de la branche source : réussie sur les exécutions 70 à 76.
- Dans ce sandbox Linux, le SDK .NET n’est pas installé : les tests .NET locaux
  sont donc `NOT RUN`.
- Gradle est disponible, mais l’Android SDK est absent : les tests/build Android
  sont `NOT RUN` avec le diagnostic `SDK location not found`.

Voir `docs/` pour l’architecture, l’installation, la sécurité, la sauvegarde,
la synchronisation et le guide utilisateur français.

Revue synchronisation/sécurité : `docs/SECURITY_REVIEW_OFFLINE_SYNC.md`.
