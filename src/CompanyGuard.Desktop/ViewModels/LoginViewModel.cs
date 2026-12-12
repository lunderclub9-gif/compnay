using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CompanyGuard.Contracts;
using CompanyGuard.Desktop.Services;

namespace CompanyGuard.Desktop.ViewModels;

/// <summary>
/// Dedicated login screen view model. Wraps <see cref="CompanyGuardApiClient.LoginAsync"/>
/// and exposes a success event so the shell can switch to the main window.
/// </summary>
public sealed partial class LoginViewModel : ObservableObject
{
    private readonly CompanyGuardApiClient _api;

    [ObservableProperty] private string _userName = string.Empty;
    [ObservableProperty] private string _password = string.Empty;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _isBusy;

    public event EventHandler? LoginSucceeded;

    public LoginViewModel(CompanyGuardApiClient api)
    {
        _api = api ?? throw new ArgumentNullException(nameof(api));
    }

    [RelayCommand]
    private async Task LoginAsync()
    {
        if (string.IsNullOrWhiteSpace(UserName) || string.IsNullOrWhiteSpace(Password))
        {
            StatusMessage = "Identifiant et mot de passe obligatoires.";
            return;
        }

        IsBusy = true;
        StatusMessage = string.Empty;
        try
        {
            var login = await _api.LoginAsync(UserName, Password);
            if (login is null)
            {
                StatusMessage = "Identifiant ou mot de passe incorrect.";
                return;
            }

            _api.SetToken(login.AccessToken);
            StatusMessage = string.Empty;
            LoginSucceeded?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Connexion impossible : {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }
}