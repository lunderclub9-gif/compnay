using System.Windows;
using CompanyGuard.Desktop.Services;
using CompanyGuard.Desktop.ViewModels;
using CompanyGuard.Desktop.Views;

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

            var wizardViewModel = new FirstRunWizardViewModel(setup, environment);
            var wizard = new FirstRunWizard { DataContext = wizardViewModel };
            wizardViewModel.CloseRequested += (_, _) =>
            {
                wizard.Close();
                ShowLogin(api, main =>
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

    private static void ShowLogin(CompanyGuardApiClient api, Action<MainWindow> onSuccess)
    {
        var vm = new LoginViewModel(api);
        var view = new LoginView { DataContext = vm };
        vm.LoginSucceeded += (_, _) =>
        {
            view.Close();
            onSuccess(new MainWindow { DataContext = new MainViewModel(api) });
        };
        view.Show();
    }
}