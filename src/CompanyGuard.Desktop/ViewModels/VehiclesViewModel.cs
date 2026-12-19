using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CompanyGuard.Desktop.Services;

namespace CompanyGuard.Desktop.ViewModels;

public sealed partial class VehiclesViewModel : ObservableObject
{
    private readonly CompanyGuardApiClient _api;

    [ObservableProperty] private ObservableCollection<VehicleDto> _vehicles = new();
    [ObservableProperty] private VehicleDto? _selectedVehicle;
    [ObservableProperty] private string _filter = string.Empty;
    [ObservableProperty] private string _status = string.Empty;

    public VehiclesViewModel(CompanyGuardApiClient api)
    {
        _api = api;
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            var all = await _api.ListVehiclesAsync();
            Vehicles.Clear();
            foreach (var vehicle in all)
            {
                if (string.IsNullOrWhiteSpace(Filter) || vehicle.Name.Contains(Filter, StringComparison.OrdinalIgnoreCase))
                    Vehicles.Add(vehicle);
            }
            Status = Vehicles.Count == 0 ? "Aucun véhicule trouvé." : $"{Vehicles.Count} véhicule(s).";
        }
        catch (Exception ex)
        {
            Status = $"Impossible de charger les véhicules : {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task RefreshAsync() => await LoadAsync();

    [RelayCommand]
    private void SelectVehicle(VehicleDto vehicle)
    {
        SelectedVehicle = vehicle;
        _ = LoadMaintenanceAsync(vehicle.Id);
    }

    private async Task LoadMaintenanceAsync(string vehicleId)
    {
        try
        {
            var maintenance = await _api.ListVehicleMaintenanceAsync(vehicleId);
            Status = $"{maintenance.Count} intervention(s) enregistrée(s).";
        }
        catch (Exception ex)
        {
            Status = $"Impossible de charger la maintenance : {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task NewVehicleAsync()
    {
        // In a full UI you would surface a dialog here. For now the backend supports creation;
        // the Android screen is the primary creation surface in V1.0.
        Status = "Création de véhicule non encore exposée dans cette vue.";
    }
}
