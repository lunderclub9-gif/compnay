using System.Windows;
using CompanyGuard.Desktop.Services;
using CompanyGuard.Desktop.ViewModels;
using CompanyGuard.Desktop.Views;
using CompanyGuard.OfflineSync;

namespace CompanyGuard.Desktop;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try
        {
            var environment = DesktopEnvironment.FromEnvironment();
            var setup = SetupClient.Create(environment);
            var apiClient = new System.Net.Http.HttpClient
            {
                BaseAddress = environment.ServiceBaseUri,
                Timeout = TimeSpan.FromSeconds(30),
            };
            var api = new CompanyGuardApiClient(apiClient);

            // Durable offline queue: a local reminder written while the service is unreachable
            // survives a restart and is replayed once the server answers again.
            var syncOutbox = new SyncOutbox(SyncOutbox.DefaultFilePath);
            // The push transport and the upload transport live in the cross-platform library, so
            // the shipped drain and the integration tests run the same code.
            var pushClient = new HttpSyncPushClient(apiClient, () => api.Token, () => api.DeviceId,
                async ct => await api.RefreshAsync(ct) is not null);
            var sync = new OfflineSyncService(pushClient, syncOutbox);
            var uploadClient = new HttpPendingUploadClient(apiClient, () => api.Token,
                async ct => await api.RefreshAsync(ct) is not null);

            var wizardViewModel = new FirstRunWizardViewModel(setup, environment);
            var wizard = new FirstRunWizard { DataContext = wizardViewModel };
            wizardViewModel.CloseRequested += (_, _) =>
            {
                wizard.Close();
                ShowLogin(api, sync, uploadClient, main =>
                {
                    MainWindow = main;
                    main.Show();
                });
            };

            MainWindow = wizard;
            wizard.Show();

            await wizardViewModel.InitializeAsync();
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"COMPANY GUARD n'a pas pu démarrer.\n\n{exception.Message}",
                "COMPANY GUARD",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private static void ShowLogin(CompanyGuardApiClient api, OfflineSyncService sync, IPendingUploadClient uploadClient, Action<MainWindow> onSuccess)
    {
        var vm = new LoginViewModel(api);
        var view = new LoginView { DataContext = vm };
        vm.LoginSucceeded += (_, _) =>
        {
            view.Close();
            onSuccess(new MainWindow { DataContext = new MainViewModel(api, sync, uploadClient) });
        };
        view.Show();
    }
}