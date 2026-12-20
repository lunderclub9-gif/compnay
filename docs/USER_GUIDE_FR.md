# Guide utilisateur — COMPANY GUARD (Windows + Android)

## 1. Avant l'installation

- Windows 10/11 64 bits.
- Utilisez un compte Windows administrateur pour installer ou mettre à niveau COMPANY GUARD.
- Pour relier un téléphone, le PC et le téléphone doivent pouvoir communiquer sur le même réseau local. Le service utilise HTTPS sur TCP 7443.
- Fermez les anciennes fenêtres COMPANY GUARD avant une mise à niveau.

## 2. Installation sur Windows

1. Téléchargez `COMPANY-GUARD-Setup.exe`.
2. Cliquez avec le bouton droit sur le fichier, puis choisissez **Exécuter en tant qu'administrateur**.
3. Acceptez la demande de contrôle de compte utilisateur et suivez l'assistant WiX.
4. À la fin, ouvrez COMPANY GUARD depuis le Bureau ou le menu Démarrer.
5. Le service Windows `CompanyGuardService` est installé en démarrage automatique. Il héberge l'API locale sur `https://localhost:7443/`.
6. Les données et pièces jointes sont stockées sous `C:\\ProgramData\\CompanyGuard\\`. Ne supprimez pas ce dossier pour dépanner une installation.

Le MSI `COMPANY-GUARD-Setup.msi` est également fourni pour les administrateurs qui en ont besoin. Pour une installation normale, privilégiez le Setup EXE.

## 3. Premier démarrage et compte administrateur

1. Ouvrez COMPANY GUARD depuis le raccourci installé.
2. Si l'écran de configuration initiale est présenté, créez le compte administrateur principal et conservez ses identifiants dans un endroit sûr.
3. Connectez-vous avec l'identifiant et le mot de passe créés.
4. Depuis les paramètres d'administration, ajoutez les utilisateurs nécessaires et attribuez uniquement les rôles dont ils ont besoin.
5. Créez les premières fiches (véhicules, équipements, contrats, documents, tâches et rappels).

Si l'application indique que le service est indisponible, vérifiez dans `services.msc` que `CompanyGuardService` est démarré. Ne réinstallez pas et ne supprimez pas le dossier de données avant d'avoir sauvegardé les fichiers.

## 4. Relier un téléphone Android

1. Installez l'APK COMPANY GUARD sur le téléphone Android. L'APK de CI est une version de test signée avec la clé Android de débogage; ce n'est pas une version signée avec une clé de distribution de production.
2. Connectez le téléphone au réseau local autorisé du PC.
3. Sur Windows, connectez-vous avec un compte autorisé, ouvrez la section **Appareils** et demandez un code de jumelage temporaire.
4. Sur Android, ouvrez COMPANY GUARD, indiquez l'adresse du PC ou son nom réseau lorsqu'il est demandé, puis saisissez le code temporaire.
5. Validez la demande d'association sur Windows si l'application le demande.
6. Vérifiez que le téléphone apparaît dans la liste des appareils associés et que la synchronisation se termine.
7. En cas de perte du téléphone, révoquez l'appareil depuis Windows. Ne partagez jamais le code de jumelage.

Le port TCP 7443 est ouvert par l'installateur sur le sous-réseau local uniquement. N'exposez pas ce port directement sur Internet et ne désactivez pas le pare-feu Windows.

## 5. Sauvegarde et restauration

- Effectuez régulièrement une sauvegarde chiffrée depuis l'écran **Sauvegarde**.
- Conservez une copie sur un support séparé et protégé.
- Avant une restauration, vérifiez que vous sélectionnez la bonne archive et que l'application a terminé la synchronisation.
- Ne supprimez pas manuellement les dossiers `db`, `blobs`, `backups`, `secrets` ou `pki` dans ProgramData.

## 6. Mise à niveau

1. Créez une sauvegarde chiffrée.
2. Fermez l'application Windows.
3. Lancez le nouveau `COMPANY-GUARD-Setup.exe` en tant qu'administrateur.
4. Laissez l'installateur terminer la mise à niveau.
5. Rouvrez l'application et vérifiez les données et l'état de synchronisation.

La mise à niveau MSI est conçue pour conserver les données dans ProgramData. N'interrompez pas l'installation pendant les migrations.

## 7. Désinstallation et conservation des données

Utilisez **Paramètres Windows → Applications installées → COMPANY GUARD → Désinstaller**. L'installateur supprime le service et les raccourcis, mais le dossier `C:\\ProgramData\\CompanyGuard\\` est conservé pour éviter la perte des données. Ne le supprimez que si vous avez exporté et vérifié toutes les sauvegardes et si vous souhaitez réellement effacer les données locales.

## 8. Dépannage rapide

- **Service arrêté :** ouvrez `services.msc`, démarrez `CompanyGuardService`, puis consultez `C:\\ProgramData\\CompanyGuard\\logs\\service-startup.log` si le démarrage échoue.
- **Téléphone non connecté :** vérifiez le réseau local, le nom/adresse du PC, le port TCP 7443, le pare-feu et la validité du code temporaire.
- **Erreur de certificat :** n'ignorez pas l'avertissement et ne désactivez pas TLS; vérifiez l'heure du PC et la procédure d'association.
- **Données manquantes :** arrêtez les modifications, conservez les sauvegardes et contactez l'administrateur avant toute restauration.

## 9. Limites de validation connues

Les tests automatiques sur les runners Windows et l'émulateur Android ne remplacent pas un essai sur votre PC Windows 11 et votre téléphone réel. Les mesures de performances sur un PC Intel N100 avec 4 Go de RAM et les essais physiques de jumelage/synchronisation doivent être consignés séparément dans `docs/TEST_REPORT.md`.
