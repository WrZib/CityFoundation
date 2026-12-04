using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Library.Mining;
using Library.Models;

namespace CityFoundation.ViewModels.Mining;

public class ExtractionViewModel : INotifyPropertyChanged
{
    private readonly ResourceExtractionSystem _system;
    private ExtractionSite? _selectedSite;

    public ObservableCollection<ExtractionSite> Sites { get; }
    public ObservableCollection<ResourceDeposit> Deposits { get; }

    public ExtractionSite? SelectedSite
    {
        get => _selectedSite;
        set
        {
            _selectedSite = value;
            OnPropertyChanged();
            ((RelayCommand)ToggleSiteCommand).RaiseCanExecuteChanged();
            ((RelayCommand)RemoveSiteCommand).RaiseCanExecuteChanged();
        }
    }

    public ICommand AddSiteCommand { get; }
    public ICommand ToggleSiteCommand { get; }
    public ICommand RemoveSiteCommand { get; }

    public ExtractionViewModel(ResourceExtractionSystem system, World world)
    {
        _system = system ?? throw new ArgumentNullException(nameof(system));
        Sites = new ObservableCollection<ExtractionSite>(_system.Sites);
        Deposits = new ObservableCollection<ResourceDeposit>(
            world.ResourceDeposits ?? Enumerable.Empty<ResourceDeposit>()
        );

        AddSiteCommand = new RelayCommand(
            _ => AddSite(),
            _ => Deposits.Count > 0
        );

        ToggleSiteCommand = new RelayCommand(
            _ => ToggleSite(),
            _ => SelectedSite != null
        );

        RemoveSiteCommand = new RelayCommand(
            _ => RemoveSite(),
            _ => SelectedSite != null
        );
    }

    private void AddSite()
    {
        if (Deposits.Count == 0) return;
        var deposit = Deposits.First();
        var site = _system.CreateSite(deposit, 50);
        Sites.Add(site);
    }

    private void ToggleSite()
    {
        if (SelectedSite != null)
            SelectedSite.IsActive = !SelectedSite.IsActive;
    }

    private void RemoveSite()
    {
        if (SelectedSite == null) return;
        _system.Sites.Remove(SelectedSite);
        Sites.Remove(SelectedSite);
        SelectedSite = null;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}