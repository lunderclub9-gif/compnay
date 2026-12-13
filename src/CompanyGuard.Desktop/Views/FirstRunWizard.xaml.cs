using System.Windows;
using System.Windows.Controls;
using CompanyGuard.Desktop.ViewModels;

namespace CompanyGuard.Desktop.Views;

/// <summary>
/// Code-behind for the first-run wizard. The only logic here moves the passphrase from the
/// PasswordBox controls to the view model: WPF does not allow binding the password property.
/// </summary>
public partial class FirstRunWizard : Window
{
    public FirstRunWizard()
    {
        InitializeComponent();
    }

    private void OnPassphraseChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is FirstRunWizardViewModel viewModel && sender is PasswordBox box)
        {
            viewModel.Passphrase = box.Password;
        }
    }

    private void OnPassphraseConfirmationChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is FirstRunWizardViewModel viewModel && sender is PasswordBox box)
        {
            viewModel.PassphraseConfirmation = box.Password;
        }
    }
}
