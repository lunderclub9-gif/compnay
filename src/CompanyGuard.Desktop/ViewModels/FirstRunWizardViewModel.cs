using System.IO;
using System.Net.Http;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CompanyGuard.Contracts;
using CompanyGuard.Desktop.Services;
using CompanyGuard.Domain;

namespace CompanyGuard.Desktop.ViewModels;

/// <summary>
/// The first-run wizard. Three steps: service state, recovery kit export and verification,
/// final check. The account-creation step belongs to M2 and is not shown as a working form.
/// </summary>
public sealed partial class FirstRunWizardViewModel : ObservableObject
{
    private readonly ISetupService _setup;
    private readonly DesktopEnvironment _environment;
    private readonly ISystemInspector _inspector;

    public FirstRunWizardViewModel(ISetupService setup, DesktopEnvironment environment, ISystemInspector? inspector = null)
    {
        _setup = setup ?? throw new ArgumentNullException(nameof(setup));
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
        _inspector = inspector ?? new WindowsSystemInspector();
        KitPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            $"COMPANY-GUARD-KIT-{DateTime.Now:yyyyMMdd}.cgkit.json");
    }

    public event EventHandler? CloseRequested;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Step1Visibility))]
    [NotifyPropertyChangedFor(nameof(Step2Visibility))]
    [NotifyPropertyChangedFor(nameof(Step3Visibility))]
    [NotifyPropertyChangedFor(nameof(CanGoBack))]
    [NotifyPropertyChangedFor(nameof(CanGoNext))]
    [NotifyPropertyChangedFor(nameof(CanFinish))]
    [NotifyPropertyChangedFor(nameof(FinishVisibility))]
    [NotifyPropertyChangedFor(nameof(NextVisibility))]
    private int _step = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanGoNext))]
    [NotifyPropertyChangedFor(nameof(RetryVisibility))]
    private bool _serviceReachable;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanGoNext))]
    private bool _isBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanGoNext))]
    [NotifyPropertyChangedFor(nameof(CanFinish))]
    [NotifyPropertyChangedFor(nameof(StepBlockedReason))]
    private bool _kitVerified;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanFinish))]
    private bool _kitSkipped;

    [ObservableProperty] private string _passphrase = string.Empty;

    [ObservableProperty] private string _passphraseConfirmation = string.Empty;

    [ObservableProperty] private string _kitPath;

    [ObservableProperty] private string _statusMessage = string.Empty;

    [ObservableProperty] private string _certificateFingerprint = string.Empty;

    [ObservableProperty] private string _bitLockerMessage = string.Empty;

    [ObservableProperty] private string _serviceVersion = string.Empty;

    [ObservableProperty] private string _passphraseHint = string.Empty;

    public Visibility Step1Visibility => Step == 1 ? Visibility.Visible : Visibility.Collapsed;

    public Visibility Step2Visibility => Step == 2 ? Visibility.Visible : Visibility.Collapsed;

    public Visibility Step3Visibility => Step == 3 ? Visibility.Visible : Visibility.Collapsed;

    public Visibility FinishVisibility => Step == 3 ? Visibility.Visible : Visibility.Collapsed;

    public Visibility NextVisibility => Step < 3 ? Visibility.Visible : Visibility.Collapsed;

    public Visibility RetryVisibility => ServiceReachable ? Visibility.Collapsed : Visibility.Visible;

    public bool CanGoBack => !IsBusy && Step > 1;

    public bool CanGoNext => !IsBusy && Step switch
    {
        1 => ServiceReachable,
        2 => RecoveryKitStepCanContinue,
        _ => false,
    };

    public bool CanFinish => !IsBusy && Step == 3 && (KitVerified || KitSkipped);

    /// <summary>
    /// The step policy comes from <see cref="RecoveryKitPolicy"/> only. While D2 is pending the
    /// step does not continue, and it does not continue because the decision is missing, not
    /// because verification was made mandatory by the wizard.
    /// </summary>
    public bool RecoveryKitStepCanContinue => RecoveryKitPolicy.Gate switch
    {
        RecoveryKitGate.VerifyBeforeContinuing => KitVerified,
        RecoveryKitGate.SkippableWithWarning => true,
        _ => false,
    };

    /// <summary>There is a skip button only after the owner refused the mandatory kit.</summary>
    public bool SkipIsAvailable => RecoveryKitPolicy.AllowsSkip;

    public Visibility SkipVisibility => SkipIsAvailable ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Explains the step policy in French. It never claims that D2 is decided.</summary>
    public string DecisionNotice => RecoveryKitPolicy.Gate switch
    {
        RecoveryKitGate.VerifyBeforeContinuing =>
            "Décision D2 prise par le propriétaire : le kit de récupération est obligatoire. Vérifiez le kit pour continuer.",
        RecoveryKitGate.SkippableWithWarning =>
            "Décision D2 prise par le propriétaire : le kit de récupération n'est pas obligatoire. Si vous ignorez cette étape, les données deviendront illisibles après une panne du disque.",
        _ =>
            "Décision D2 en attente du propriétaire : personne n'a encore décidé si le kit de récupération est obligatoire. L'étape ne peut pas continuer et aucune option « ignorer » n'est proposée. Exportez et vérifiez le kit, puis attendez la décision.",
    };

    /// <summary>Shown when the step cannot continue, with the real reason.</summary>
    public string StepBlockedReason => RecoveryKitPolicy.Gate switch
    {
        RecoveryKitGate.VerifyBeforeContinuing when !KitVerified =>
            "Vérifiez le kit de récupération pour continuer.",
        RecoveryKitGate.PendingOwnerDecision =>
            "Étape bloquée : la décision D2 n'est pas encore tranchée par le propriétaire.",
        _ => string.Empty,
    };

    public async Task InitializeAsync()
    {
        IsBusy = true;
        try
        {
            await RefreshServiceStateAsync().ConfigureAwait(true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task RetryAsync()
    {
        IsBusy = true;
        StatusMessage = string.Empty;
        try
        {
            await RefreshServiceStateAsync().ConfigureAwait(true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void Next()
    {
        if (!CanGoNext)
        {
            return;
        }

        StatusMessage = string.Empty;
        Step = Math.Min(3, Step + 1);
        if (Step == 3)
        {
            LoadFinalChecks();
        }
    }

    [RelayCommand]
    private void Back()
    {
        StatusMessage = string.Empty;
        Step = Math.Max(1, Step - 1);
    }

    [RelayCommand]
    private async Task ExportAsync()
    {
        if (IsBusy)
        {
            return;
        }

        if (Passphrase != PassphraseConfirmation)
        {
            StatusMessage = "Les deux phrases de passe ne sont pas identiques.";
            return;
        }

        if (Passphrase.Length < 12)
        {
            StatusMessage = "La phrase de passe doit contenir au moins 12 caractères.";
            return;
        }

        IsBusy = true;
        KitVerified = false;
        StatusMessage = "Export du kit en cours…";
        try
        {
            var result = await _setup.ExportRecoveryKitAsync(Passphrase, CancellationToken.None).ConfigureAwait(true);
            if (!result.Exported || string.IsNullOrEmpty(result.KitBase64))
            {
                StatusMessage = result.Error ?? "Le kit n'a pas pu être exporté.";
                return;
            }

            // The service never writes the kit. The desktop asks the user where to save it.
            var kitBytes = Convert.FromBase64String(result.KitBase64);
            try
            {
                var dialog = new Microsoft.Win32.SaveFileDialog
                {
                    Title = "Enregistrer le kit de récupération",
                    FileName = Path.GetFileName(KitPath),
                    DefaultExt = ".cgkit.json",
                    Filter = "Kit de récupération (*.cgkit.json)|*.cgkit.json|Tous les fichiers (*.*)|*.*",
                    AddExtension = true,
                    OverwritePrompt = true,
                };

                if (dialog.ShowDialog() != true)
                {
                    StatusMessage = "Export annulé : aucun fichier n'a été enregistré.";
                    return;
                }

                File.WriteAllBytes(dialog.FileName, kitBytes);
                KitPath = dialog.FileName;
            }
            finally
            {
                System.Security.Cryptography.CryptographicOperations.ZeroMemory(kitBytes);
            }

            StatusMessage = "Kit exporté. Vérifiez-le maintenant.";
        }
        catch (HttpRequestException exception)
        {
            StatusMessage = $"Le service n'a pas répondu : {exception.Message}";
        }
        catch (TaskCanceledException)
        {
            StatusMessage = "Le service n'a pas répondu à temps.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task VerifyAsync()
    {
        if (IsBusy)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(Passphrase))
        {
            StatusMessage = "Saisissez la phrase de passe du kit pour le vérifier.";
            return;
        }

        if (!File.Exists(KitPath))
        {
            KitVerified = false;
            StatusMessage = "Le fichier du kit est introuvable à cet emplacement.";
            return;
        }

        var length = new FileInfo(KitPath).Length;
        if (length == 0 || length > RecoveryKitLimits.MaxKitBytes)
        {
            KitVerified = false;
            StatusMessage = "Ce fichier n'a pas la taille d'un kit de récupération.";
            return;
        }

        IsBusy = true;
        StatusMessage = "Vérification du kit en cours…";
        try
        {
            var kitBytes = File.ReadAllBytes(KitPath);
            RecoveryKitVerifyResponse result;
            try
            {
                result = await _setup
                    .VerifyRecoveryKitAsync(Convert.ToBase64String(kitBytes), Passphrase, CancellationToken.None)
                    .ConfigureAwait(true);
            }
            finally
            {
                System.Security.Cryptography.CryptographicOperations.ZeroMemory(kitBytes);
            }

            if (!result.Valid)
            {
                KitVerified = false;
                StatusMessage = result.Error ?? "Le kit n'a pas pu être vérifié.";
                return;
            }

            KitVerified = true;
            PassphraseHint = string.Empty;
            StatusMessage = $"Kit vérifié le {result.CreatedAtUtc}. Conservez-le hors de ce poste.";
        }
        catch (HttpRequestException exception)
        {
            KitVerified = false;
            StatusMessage = $"Le service n'a pas répondu : {exception.Message}";
        }
        catch (TaskCanceledException)
        {
            KitVerified = false;
            StatusMessage = "Le service n'a pas répondu à temps.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Only reachable when <see cref="SkipIsAvailable"/> is true, that is, only after the owner
    /// refused the mandatory kit. There is no skip path while D2 is pending.
    /// </summary>
    [RelayCommand]
    private void SkipRecoveryKit()
    {
        if (!SkipIsAvailable || IsBusy)
        {
            return;
        }

        KitSkipped = true;
        StatusMessage =
            "Kit ignoré. L'avertissement reste affiché : sans kit, une panne du disque rend les données illisibles.";
    }

    [RelayCommand]
    private void Finish()
    {
        if (!CanFinish)
        {
            return;
        }

        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    private async Task RefreshServiceStateAsync()
    {
        try
        {
            var status = await _setup.GetStatusAsync(CancellationToken.None).ConfigureAwait(true);
            ServiceReachable = true;
            ServiceVersion = $"{status.Version} (schéma {status.SchemaVersion})";
            CertificateFingerprint = _setup.ServerFingerprint ?? "non disponible";
            if (!status.SetupPending)
            {
                StatusMessage = "La première installation est déjà terminée sur ce poste.";
            }
        }
        catch (HttpRequestException)
        {
            ServiceReachable = false;
            StatusMessage = "Le service COMPANY GUARD ne répond pas sur ce poste.";
        }
        catch (TaskCanceledException)
        {
            ServiceReachable = false;
            StatusMessage = "Le service COMPANY GUARD ne répond pas à temps.";
        }
        catch (IOException exception)
        {
            ServiceReachable = false;
            StatusMessage = $"Le certificat local est illisible : {exception.Message}";
        }
    }

    private void LoadFinalChecks()
    {
        CertificateFingerprint = _setup.ServerFingerprint ?? "non disponible";
        BitLockerMessage = _inspector.ReadBitLockerState() switch
        {
            ProtectionState.On => "BitLocker est actif sur ce poste.",
            ProtectionState.Off => "BitLocker n'est pas actif. Si le poste est volé, les données de l'application sont exposées. Activez BitLocker.",
            _ => "L'état de BitLocker n'a pas pu être lu. Vérifiez-le manuellement.",
        };
    }
}
