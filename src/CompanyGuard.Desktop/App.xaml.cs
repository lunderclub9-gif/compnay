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
            // The client lives for the whole session; the wizard uses it on every step.
            var setup = SetupClient.Create(environment);
            var viewModel = new FirstRunWizardViewModel(setup, environment);
            var window = new FirstRunWizard { DataContext = viewModel };
            viewModel.CloseRequested += (_, _) => window.Close();

            MainWindow = window;
            window.Show();

            await viewModel.InitializeAsync();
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
