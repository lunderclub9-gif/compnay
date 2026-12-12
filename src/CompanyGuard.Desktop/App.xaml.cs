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
                var main = new MainWindow { DataContext = new MainViewModel(api) };
                MainWindow = main;
                main.Show();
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
}
