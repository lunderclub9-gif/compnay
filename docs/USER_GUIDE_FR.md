# Guide utilisateur (FR)

## Installation

1. Exécutez `COMPANY-GUARD-Setup.exe` (ou le fichier `COMPANY-GUARD-Setup.msi`) en tant qu'administrateur.
2. L'assistant installe l'application dans `C:\\Program Files\\COMPANY GUARD\\` et crée un raccourci sur le Bureau et dans le menu Démarrer.
3. Le service `CompanyGuardService` est installé et démarré automatiquement. Il démarre avec Windows.
4. L'application WPF se connecte automatiquement au service local sur `https://localhost:7443/`.
5. Les données sont conservées dans `C:\\ProgramData\\CompanyGuard\\`. La désinstallation conserve ces données.

## Utilisation

Application en français. Tableau de bord, échéances, calendrier, tâches, documents, contrats, véhicules, maintenance, utilisateurs, appareils, paramètres.

## Désinstallation

Utilisez **Applications installées** dans les Paramètres Windows ou **Programmes et fonctionnalités**. Le désinstallateur supprime le service et les raccourcis, mais conserve `C:\\ProgramData\\CompanyGuard` pour préserver les données.