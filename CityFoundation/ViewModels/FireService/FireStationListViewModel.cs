using Library.FireService;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace CityFoundation.ViewModels.FireService
{
    public sealed class FireStationListViewModel : ModuleViewModel
    {
        private readonly Action<Guid> openCard;
        private readonly Action<Guid> focusOnMap;
        private readonly Action<Guid?> openPersonnel;
        private IReadOnlyList<FireStationSummary> stations = Array.Empty<FireStationSummary>();
        private Guid? selectedId;
        private string summary = "";

        public IReadOnlyList<FireStationSummary> Stations => stations;
        public string Summary { get => summary; private set { if (summary != value) { summary = value; Notify(); } } }
        public Guid? SelectedId
        {
            get => selectedId;
            set { if (selectedId != value) { selectedId = value; Notify(); RefreshCommands(); } }
        }

        public RelayCommand OpenCommand { get; }
        public RelayCommand FocusCommand { get; }
        public RelayCommand PersonnelCommand { get; }

        public FireStationListViewModel(MainViewModel city, Action<Guid> openCard, Action<Guid> focusOnMap, Action<Guid?> openPersonnel)
            : base(city)
        {
            this.openCard = openCard;
            this.focusOnMap = focusOnMap;
            this.openPersonnel = openPersonnel;

            OpenCommand = new RelayCommand(() => openCard(SelectedId!.Value), () => CanRead && SelectedId.HasValue,
                () => City.ReportFailure("Открыть карточку", "Выберите подразделение МЧС в списке."));
            FocusCommand = new RelayCommand(() => focusOnMap(SelectedId!.Value), () => CanRead && SelectedId.HasValue,
                () => City.ReportFailure("Найти на карте", "Выберите подразделение МЧС в списке."));
            PersonnelCommand = new RelayCommand(OpenSelectedPersonnel, () => CanRead && SelectedId.HasValue,
                () => City.ReportFailure("Кадровая политика", "Выберите подразделение МЧС в списке."));

            Refresh(true);
        }

        protected override void ReadSnapshot(bool force)
        {
            var list = FireStationService.Describe(Context);
            SetRows(ref stations, list, nameof(Stations));
            if (SelectedId.HasValue && !list.Any(s => s.BuildingId == SelectedId.Value))
                SelectedId = list.FirstOrDefault()?.BuildingId;
            else if (!SelectedId.HasValue && list.Count > 0)
                SelectedId = list[0].BuildingId;

            int activeIncidents = Context.City.Fire.Incidents.Count(i => !i.IsTerminal);
            Summary = $"Подразделений МЧС: {list.Count} · Техники: {list.Sum(s => s.VehiclesCount)} · Активных ЧС: {activeIncidents}";
        }

        protected override void RefreshCommands()
        {
            OpenCommand.RaiseCanExecuteChanged();
            FocusCommand.RaiseCanExecuteChanged();
            PersonnelCommand.RaiseCanExecuteChanged();
        }

        private void OpenSelectedPersonnel()
        {
            if (!CanRead || !SelectedId.HasValue) return;
            var orgId = Context.City.Personnel.Sites.FirstOrDefault(s => s.BuildingId == SelectedId.Value)?.OrganizationId;
            openPersonnel(orgId);
        }
    }
}
