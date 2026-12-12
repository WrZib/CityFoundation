using Library.PoliceService;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace CityFoundation.ViewModels.PoliceService
{
    public sealed class PoliceFacilityListViewModel : ModuleViewModel
    {
        private readonly Action<Guid> openCard;
        private readonly Action<Guid> focusOnMap;
        private readonly Action<Guid?> openPersonnel;
        private IReadOnlyList<PoliceFacilitySummary> facilities = Array.Empty<PoliceFacilitySummary>();
        private Guid? selectedId;
        private string summary = "";

        public IReadOnlyList<PoliceFacilitySummary> Facilities => facilities;
        public string Summary { get => summary; private set { if (summary != value) { summary = value; Notify(); } } }
        public Guid? SelectedId
        {
            get => selectedId;
            set { if (selectedId != value) { selectedId = value; Notify(); RefreshCommands(); } }
        }

        public RelayCommand OpenCommand { get; }
        public RelayCommand FocusCommand { get; }
        public RelayCommand PersonnelCommand { get; }

        public PoliceFacilityListViewModel(MainViewModel city, Action<Guid> openCard, Action<Guid> focusOnMap, Action<Guid?> openPersonnel)
            : base(city)
        {
            this.openCard = openCard;
            this.focusOnMap = focusOnMap;
            this.openPersonnel = openPersonnel;

            OpenCommand = new RelayCommand(() => openCard(SelectedId!.Value), () => CanRead && SelectedId.HasValue,
                () => City.ReportFailure("Открыть карточку", "Выберите подразделение полиции или УИС в списке."));
            FocusCommand = new RelayCommand(() => focusOnMap(SelectedId!.Value), () => CanRead && SelectedId.HasValue,
                () => City.ReportFailure("Найти на карте", "Выберите подразделение полиции или УИС в списке."));
            PersonnelCommand = new RelayCommand(OpenSelectedPersonnel, () => CanRead && SelectedId.HasValue,
                () => City.ReportFailure("Кадровая политика", "Выберите подразделение полиции или УИС в списке."));

            Refresh(true);
        }

        protected override void ReadSnapshot(bool force)
        {
            var list = PoliceFacilityService.Describe(Context);
            SetRows(ref facilities, list, nameof(Facilities));
            if (SelectedId.HasValue && !list.Any(f => f.BuildingId == SelectedId.Value))
                SelectedId = list.FirstOrDefault()?.BuildingId;
            else if (!SelectedId.HasValue && list.Count > 0)
                SelectedId = list[0].BuildingId;

            int activeIncidents = Context.City.Police.Incidents.Count(i => !i.IsTerminal);
            int activeInmates = Context.City.Police.Inmates.Count(i => !i.IsReleased);
            Summary = $"Подразделений: {list.Count} · Техники: {list.Sum(f => f.VehiclesCount)} · Активных вызовов: {activeIncidents} · В УИС/КПЗ: {activeInmates}";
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
