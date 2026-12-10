using Library.Commerce;
using Library.ConstructionIndustry;
using Library.FireService;
using Library.Generation;
using Library.Industry;
using Library.Models;
using Library.Persistence;
using Library.PoliceService;
using CityFoundation.Rendering;
using Library.Construction;
using Library.Population;
using Library.Simulation;
using Library.Textile;
using Library.Education;
using Library.Healthcare;
using Library.Industry;
using Library.Transport;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using System.Linq;


namespace CityFoundation.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged

{
    public WorldMapRenderer? Renderer { get; set; }
    private readonly WorldSaveService saves = new();
    private SimulationEngine? simulation;
    private World? world;
    private bool isBusy;
    private string status = "Инициализация...";
    private ResidentRow? selectedResident;
    private RoadCell? routeStart;
    private TravelMode routeMode;
    private TimeSpan presentationElapsed;
    private RoadCell? previewFrom, previewTo;
    private long previewRevision = -1;
    private long presentedTextileRevision;
    private readonly Dictionary<Guid, long> presentedCompletions = new();
    private readonly Dictionary<string, object?> displayed = new();
    private string frameRate = "— FPS";
    public string FrameRate => frameRate;
    public void UpdateFrameRate(double framesPerSecond)
    { frameRate = $"{framesPerSecond:F0} FPS"; NotifyChanged(nameof(FrameRate), frameRate); }
    public ObservableCollection<ResidentRow> Residents { get; } = new();
    public IReadOnlyList<RoadCell> PreviewRoute { get; private set; } = Array.Empty<RoadCell>();
    public event Action? CityChanged;
    public event Action? FocusCityRequested;
    public event Action<MapPosition>? FocusResidentRequested;
    public event PropertyChangedEventHandler? PropertyChanged;

    public NotificationCenter Notifications { get; } = new();

    public MainViewModel()
    {
        Notifications.Posted += notice => Status = notice.Message;
        PauseCommand = new RelayCommand(() => { World!.Clock.SetPaused(!World.Clock.IsPaused); RefreshClock(); },
            CanControlTime, () => ReportNotReady("Управление временем"));
        SpeedCommand = new RelayCommand(value => RunCityAction("Изменение скорости", () =>
        {
            if (!int.TryParse(value?.ToString(), out int speed) || speed is not (1 or 10 or 100))
                throw new InvalidOperationException("Допустимые скорости игры: ×1, ×10 и ×100.");
            World!.Clock.SetSpeed(speed); World.Clock.SetPaused(false); RefreshClock();
        }), _ => CanControlTime(), _ => ReportNotReady("Изменение скорости"));
        DemoCommand = new RelayCommand(() => RunCityAction("Демонстрационный район", () =>
        {
            new DemoDistrictService().Create(World!);
            simulation = CitySimulation.Create(World!);
            Status = $"Район готов: {World!.City.Residents.Count} жителей, автомобилей {World.City.Vehicles.Count(v => v.Kind == VehicleKind.Car)}, автобусов {World.City.BusLines.Count}. Отправление в 07:30.";
            if (World.City.BusLines.Count == 0) Notifications.Warning("Район создан без автобуса",
                World.City.Events.LastOrDefault(e => e.Message.StartsWith("Автобус не запущен:"))?.Message ?? "Между остановками нет кругового автомобильного маршрута.");
            FocusCityRequested?.Invoke();
        }), () => IsReady && World!.City.Buildings.Count == 0 && World.City.Residents.Count == 0,
            () => { if (!EnsureReady("Демонстрационный район")) return; ReportFailure("Демонстрационный район", "Город уже содержит здания или жителей. Для демонстрационного района нужен пустой город; существующая застройка не заменяется."); });
        BusLineCommand = new RelayCommand(() => RunCityAction("Запуск автобуса", () =>
        {
            var line = TransitSystem.CreateLine(World!, World!.City.Buildings.Select(b => b.Id));
            Status = $"{line.Name}: {line.StopBuildingIds.Count} остановок, 16 мест.";
        }), () => IsReady && World!.City.Buildings.Count >= 2,
            () => { if (!EnsureReady("Запуск автобуса")) return; ReportFailure("Запуск автобуса", $"Для маршрута нужны минимум два здания. Сейчас зданий: {World!.City.Buildings.Count}. Постройте здания у соединённых дорог."); });
        AdvanceHourCommand = new AsyncRelayCommand(() => AdvanceCalendarAsync(TimeSpan.FromHours(1)), () => IsReady, () => ReportNotReady("Расчёт часа"));
        AdvanceDayCommand = new AsyncRelayCommand(() => AdvanceCalendarAsync(TimeSpan.FromDays(1)), () => IsReady, () => ReportNotReady("Расчёт дня"));
        PreferenceCommand = new RelayCommand(value => RunCityAction("Способ передвижения", () =>
        {
            if (!Enum.TryParse<CommutePreference>(value?.ToString(), out var preference) || !Enum.IsDefined(preference))
                throw new InvalidOperationException("Выберите пеший маршрут, личный автомобиль или автобус.");
            var person = SelectedResident!.Resident;
            if (preference == CommutePreference.Car && !World!.City.Vehicles.Any(v => v.Id == person.OwnedVehicleId && v.OwnerResidentId == person.Id))
                throw new InvalidOperationException($"У жителя {person.Name} нет личного автомобиля. Выберите пеший маршрут или автобус.");
            person.Preference = preference;
            if (preference == CommutePreference.Bus && World!.City.BusLines.Count == 0)
                Notifications.Warning("Автобус пока недоступен", "Предпочтение сохранено, но автобусных линий ещё нет. До их запуска житель будет ходить пешком.");
            else Status = "Способ передвижения изменён для следующей поездки.";
        }), _ => IsReady && SelectedResident?.Resident.IsAlive == true, _ => ReportResidentRequired("Способ передвижения", true));
        FocusResidentCommand = new RelayCommand(() => FocusResidentRequested?.Invoke(SelectedResident!.Resident.Position),
            () => IsReady && SelectedResident != null, () => ReportResidentRequired("Найти жителя на карте", false));
    }

    public void ReportFailure(string action, string reason) => Notifications.Error(action, reason);
    public void ReportException(string action, Exception exception) => ReportFailure(action, ActionFailureMessage.FromException(exception));
    public bool EnsureReady(string action)
    {
        if (IsReady) return true;
        ReportNotReady(action); return false;
    }
    private void ReportNotReady(string action) => ReportFailure(action, IsBusy
        ? "Сейчас выполняется другая операция. Дождитесь завершения расчёта, загрузки или сохранения."
        : "Мир ещё не готов. Сначала создайте или загрузите мир.");
    private void ReportResidentRequired(string action, bool alive)
    {
        if (!EnsureReady(action)) return;
        ReportFailure(action, SelectedResident is null ? "Житель не выбран. Выберите строку в списке жителей или жителя на карте."
            : alive && !SelectedResident.Resident.IsAlive ? "Умершему жителю нельзя изменить способ передвижения." : "Действие сейчас недоступно.");
    }
    public World? World => world;
    public bool HasWorld => world != null;
    public bool IsBusy
    {
        get => isBusy;
        set { isBusy = value; Notify(); Notify(nameof(IsReady)); RefreshCommands(); }
    }
    public bool IsReady => HasWorld && !IsBusy;
    public string Status { get => status; set { status = value; Notify(); } }
    public string GameDate => World?.Clock.Now.ToString("dd.MM.yyyy HH:mm") ?? "—";
    public string PauseLabel => World?.Clock.IsPaused == true ? "Пуск" : "Пауза";
    public bool IsPaused => World?.Clock.IsPaused == true;
    public bool IsSpeed1 => World?.Clock.Speed == 1;
    public bool IsSpeed10 => World?.Clock.Speed == 10;
    public bool IsSpeed100 => World?.Clock.Speed == 100;
    public RelayCommand PauseCommand { get; }
    public RelayCommand SpeedCommand { get; }
    public RelayCommand DemoCommand { get; }
    public RelayCommand BusLineCommand { get; }
    public AsyncRelayCommand AdvanceHourCommand { get; }
    public AsyncRelayCommand AdvanceDayCommand { get; }
    public RelayCommand PreferenceCommand { get; }
    public RelayCommand FocusResidentCommand { get; }
    public ResidentRow? SelectedResident
    {
        get => selectedResident;
        set { selectedResident = value; Notify(); Notify(nameof(SelectedResidentId)); Notify(nameof(SelectedResidentInfo)); PreferenceCommand.RaiseCanExecuteChanged(); FocusResidentCommand.RaiseCanExecuteChanged(); CityChanged?.Invoke(); }
    }
    public Guid? SelectedResidentId => SelectedResident?.Id;
    public int PopulationCount => World?.City.Residents.Count(r => r.IsAlive) ?? 0;
    public int BuildingCount => World?.City.Buildings.Count ?? 0;

    public string BalanceText =>
        World == null ? "0 ₽" : $"{World.City.Finance.Balance:N0} ₽";
    public string EmploymentSummary => $"Работают: {World?.City.Residents.Count(r => r.IsAlive && r.Employment != null) ?? 0}";
    public string EducationSummary => $"Учатся: {World?.City.Residents.Count(r => r.IsAlive && r.Education.SchoolId != null) ?? 0}";
    public string DemographySummary => $"Родилось: {World?.City.Births ?? 0} · умерло: {World?.City.Deaths ?? 0}";
    public string TrafficSummary => World is null ? "" : $"Машин в пути: {World.City.Vehicles.Count(v => v.IsOnRoad)}\nАвтобусов: {World.City.Vehicles.Count(v => v.Kind == VehicleKind.Bus)}\nНет пути: {World.City.Residents.Count(r => r.IsAlive && r.Activity == ResidentActivity.Blocked)}";
    public string EventsText => World is null ? "" : string.Join("\n", World.City.Events.TakeLast(5).Reverse().Select(e => $"{e.Date:dd.MM HH:mm}  {e.Message}"));
    public string SelectedResidentInfo
    {
        get
        {
            var person = SelectedResident?.Resident;
            if (person is null || World is null) return "Выберите жителя в списке или на карте.";
            var home = World.City.Households.FirstOrDefault(h => h.Id == person.HouseholdId)?.HomeId;
            var vehicle = World.City.Vehicles.FirstOrDefault(v => v.Id == person.CurrentVehicleId);
            var trip = vehicle?.Journey ?? person.Journey;
            string place(Guid? id) => CityBuildingService.Find(World, id)?.Name ?? "—";
            string preference = person.Preference switch { CommutePreference.Walk => "Пешком", CommutePreference.Car => "Автомобиль", _ => "Автобус" };
            return $"{person.Name}, {person.AgeAt(World.Clock.Now)} лет\n" +
                $"{ResidentRow.ActivityTitle(person.Activity)}\nДом: {place(home)}\nРабота: {place(person.Employment?.WorkplaceId)}\n" +
                $"Образование: {ResidentRow.EducationTitle(person.Education.Level)}\nУчёба: {place(person.Education.SchoolId)} ({person.Education.StudyDays} дн.)\n" +
                $"Предпочтение: {preference}\nЛичный автомобиль: {(person.OwnedVehicleId is null ? "нет" : "есть")}\n" + (trip is null ? "" : $"Пройдено: {trip.DistanceTravelledMeters:F0} м\n") +
                (string.IsNullOrEmpty(person.Problem) ? "" : person.Problem);
        }
    }

    public void Attach(World value)
    {
        world = value;
        simulation = CitySimulation.Create(value);
        presentedCompletions.Clear();
        foreach (var factory in value.City.Textile.Factories)
            presentedCompletions.Add(factory.BuildingId, factory.Totals.CompletedOrders);
        presentedTextileRevision = value.City.Textile.Revision;
        Residents.Clear(); selectedResident = null; PreviewRoute = Array.Empty<RoadCell>(); routeStart = null;
        presentationElapsed = TimeSpan.Zero; Notify(nameof(SelectedResident));
        previewFrom = previewTo = null; previewRevision = -1;
        Notify(nameof(World)); Notify(nameof(HasWorld)); Notify(nameof(IsReady));
        RefreshClock(); RefreshCommands();
        RefreshCity();
    }
    public async Task CreateAsync() => Attach(await Task.Run(() => new WorldGenerator().Generate(Random.Shared.Next(1, int.MaxValue))));
    public async Task LoadAsync(string path) => Attach(await Task.Run(() => saves.Load(path)));
    public Task SaveAsync(string path)
    {
        var snapshot = World ?? throw new InvalidOperationException("Сначала создайте мир.");
        return Task.Run(() => saves.Save(snapshot, path));
    }
    public void Save(string path) => saves.Save(World ?? throw new InvalidOperationException("Сначала создайте мир."), path);
    public void Advance(TimeSpan elapsed)
    {
        if (!IsReady) return;
        simulation!.Advance(elapsed);
        presentationElapsed += elapsed;
        if (presentationElapsed >= TimeSpan.FromMilliseconds(200))
        { presentationElapsed = TimeSpan.Zero; RefreshClock(); RefreshCity(); }
        else CityChanged?.Invoke();
    }

    public void PlaceBuilding(RoadCell cell, BuildingKind kind) => RunCityAction("Строительство здания", () =>
    {
        var building = new CityBuildingService().Place(World!, cell, kind);
        Status = $"{building.Name}: вместимость {building.Capacity}.";
    });
    public void PlaceHome(RoadCell cell, HousingType type, int floors) => RunCityAction("Строительство дома", () =>
    {
        var home = new CityBuildingService().PlaceHome(World!, cell, type, floors);
        Status = $"{home.Name}: этажей {floors}, квартир {home.Housing!.Apartments}, до {home.Capacity} жителей.";
    });
    public void PlaceTextileFactory(RoadCell cell) => RunCityAction("Строительство текстильной фабрики", () =>
    {
        var factory = new TextileFactoryService().Place(World!, cell);
        var name = CityBuildingService.Find(World!, factory.BuildingId)!.Name;
        Notifications.Information("Текстильная фабрика построена", $"{name}: три цеха и 12 штатных мест.");
    });

    //строит коммерческий объект и возвращает id здания
    public Guid? PlaceCommerceFacility(RoadCell cell, CommerceType type)
    {
        Guid? buildingId = null;
        RunCityAction("Строительство коммерческого объекта", () =>
        {
            var facility = new CommerceService().Place(World!, cell, type);
            buildingId = facility.BuildingId;
            var building = CityBuildingService.Find(World!, facility.BuildingId);
            Status = $"Построено: {building?.Name}.";
        });
        return buildingId;
    }

    //открывает или закрывает коммерческую точку
    public void SetCommerceEnabled(Guid buildingId, bool enabled) => RunCityAction("Управление коммерцией", () =>
        new CommerceService().SetEnabled(World!, buildingId, enabled));

    //закупает товар на склад коммерческой точки
    public void RestockCommerce(Guid buildingId) => RunCityAction("Закупка товара", () =>
        new CommerceService().Restock(World!, buildingId));

    //строит предприятие строительной промышленности и возвращает id здания
    public Guid? PlaceConstructionFacility(RoadCell cell, ConstructionFacilityType type)
    {
        Guid? buildingId = null;
        RunCityAction("Строительство предприятия стройиндустрии", () =>
        {
            var facility = new ConstructionIndustryService().Place(World!, cell, type);
            buildingId = facility.BuildingId;
            var building = CityBuildingService.Find(World!, facility.BuildingId);
            Status = $"Построено: {building?.Name}.";
        });
        return buildingId;
    }

    //включает или останавливает предприятие строительной промышленности
    public void SetConstructionFacilityEnabled(Guid buildingId, bool enabled) => RunCityAction("Управление стройиндустрией", () =>
        new ConstructionIndustryService().SetEnabled(World!, buildingId, enabled));

    //создаёт новый строительный проект
    public void CreateConstructionProject(ConstructionProjectType type) => RunCityAction("Новый строительный проект", () =>
    {
        var project = new ConstructionIndustryService().CreateProject(World!, type);
        Status = $"Начат проект «{project.Name}».";
    });

    //отменяет выбранный строительный проект
    public void CancelConstructionProject(Guid projectId) => RunCityAction("Отмена строительного проекта", () =>
    {
        new ConstructionIndustryService().CancelProject(World!, projectId);
        Status = "Строительный проект отменён.";
    });

    public void PlaceMedicalClinic(RoadCell cell) => RunCityAction("Поликлиника", () => { new MedicalFacilityService().Place(World!, cell, FacilityType.Clinic); Status = "Поликлиника построена."; });
    public void PlaceMedicalHospital(RoadCell cell) => RunCityAction("Городская больница", () => { new MedicalFacilityService().Place(World!, cell, FacilityType.Hospital); Status = "Городская больница построена."; });
    public void PlaceMedicalPrivateHospital(RoadCell cell) => RunCityAction("Частная больница", () => { new MedicalFacilityService().Place(World!, cell, FacilityType.PrivateHospital); Status = "Частная больница построена."; });
    public void PlaceMedicalCenter(RoadCell cell) => RunCityAction("Медцентр", () => { new MedicalFacilityService().Place(World!, cell, FacilityType.SpecializedCenter); Status = "Медцентр построен."; });
    public void PlaceSchool(RoadCell cell) => RunCityAction("Школа", () => { new EducationFacilityService().Place(World!, cell, BuildingKind.School); Status = "Школа построена."; });
    public void PlaceCollege(RoadCell cell) => RunCityAction("Колледж", () => { new EducationFacilityService().Place(World!, cell, BuildingKind.College); Status = "Колледж построен."; });
    public void PlaceUniversity(RoadCell cell) => RunCityAction("Университет", () => { new EducationFacilityService().Place(World!, cell, BuildingKind.University); Status = "Университет построен."; });
    public void PlaceFireStation(RoadCell cell, FireStationType type) => RunCityAction("Строительство подразделения МЧС", () =>
    {
        var station = new FireStationService().Place(World!, cell, type);
        var name = CityBuildingService.Find(World!, station.BuildingId)!.Name;
        Notifications.Information("Подразделение МЧС построено", $"{name}: техники {station.CrewIds.Count}, штат {station.StaffCapacity}.");
    });

    public void PlacePoliceFacility(RoadCell cell, PoliceFacilityType type) => RunCityAction("Строительство подразделения полиции / УИС", () =>
    {
        var facility = new PoliceFacilityService().Place(World!, cell, type);
        var name = CityBuildingService.Find(World!, facility.BuildingId)!.Name;
        Notifications.Information("Подразделение построено", $"{name}: техники {facility.UnitIds.Count}, штат {facility.StaffCapacity}.");
    });

    public Guid? PlaceIndustryProcessor(RoadCell cell, ResourceType resource, MaterialType output)
    {
        Guid? buildingId = null;
        RunCityAction("Строительство перерабатывающего предприятия", () =>
        {
            var building = new CityBuildingService().Place(World!, cell, BuildingKind.Workplace);
            new IndustryService().RegisterProcessor(World!, building.Id, resource, output);
            building.Name = $"Цех переработки {World!.City.Industry.Processors.Count}";
            buildingId = building.Id;
            Status = $"{building.Name}: переработка ресурса «{resource}» в материал «{output}».";
        });
        return buildingId;
    }

    public Guid? PlaceIndustryPowerPlant(RoadCell cell, PowerSource source, double capacity)
    {
        Guid? buildingId = null;
        RunCityAction("Строительство электростанции", () =>
        {
            var building = new CityBuildingService().Place(World!, cell, BuildingKind.Workplace);
            new IndustryService().RegisterPowerPlant(World!, building.Id, source, capacity,
                source is PowerSource.Wind or PowerSource.Solar or PowerSource.Hydro ? 0 : 1);
            building.Name = $"Электростанция {World!.City.Industry.PowerPlants.Count}";
            buildingId = building.Id;
            Status = $"{building.Name}: электростанция «{source}», мощность {capacity:F1} ед./мин.";
        });
        return buildingId;
    }



    private void PlaceExtractionSite(RoadCell cell, ResourceType type, int rate, int maxDistance = 12)
    {
        if (World == null || World.ExtractionSystem == null) return;

        ResourceDeposit? deposit = null;

        // Одна строительная клетка соответствует области 5x5 клеток карты.
        int startX = cell.X * ConstructionGrid.CellSize;
        int startY = cell.Y * ConstructionGrid.CellSize;


        // Ищем месторождение непосредственно под строительной клеткой.
        for (int x = startX; x < startX + ConstructionGrid.CellSize && deposit == null; x++)
        {
            for (int y = startY; y < startY + ConstructionGrid.CellSize; y++)
            {
                var cellData = World.GetCell(x, y);

                if (cellData.HasValue && cellData.Value.ResourceDepositId != 0)
                {
                    deposit = World.ResourceDeposits.FirstOrDefault(d =>
                        d.Id == cellData.Value.ResourceDepositId &&
                        d.Type == type &&
                        d.RemainingAmount > 0);

                    if (deposit != null)
                        break;

                }
            }
        }

        // Если под зданием нет нужного ресурса, ищем ближайшее месторождение.
        if (deposit == null)
        {
            deposit = World.ResourceDeposits
                .Where(d => d.Type == type && d.RemainingAmount > 0)
                .OrderBy(d =>
                    Math.Abs(d.CenterX / ConstructionGrid.CellSize - cell.X) +
                    Math.Abs(d.CenterY / ConstructionGrid.CellSize - cell.Y))
                .FirstOrDefault();

            if (deposit != null)
            {
                int distance =
                    Math.Abs(deposit.CenterX / ConstructionGrid.CellSize - cell.X) +
                    Math.Abs(deposit.CenterY / ConstructionGrid.CellSize - cell.Y);

                if (distance > maxDistance)
                {
                    ReportFailure("Слишком далеко от месторождения",
                        $"Ближайшее месторождение «{type}» в {distance} клетках. " +
                        $"Максимум: {maxDistance}. Постройте ближе к ресурсу.");
                    return;
                }
            }
        }

        if (deposit == null)
        {
            ReportFailure("Месторождение не найдено",
                $"На карте нет месторождения «{type}» с доступными запасами.");
            return;
        }

        try
        {
            var service = new CityBuildingService();
            var building = service.Place(World, cell, BuildingKind.Workplace);

            building.Name = $"{type} Extraction Site #{building.Id}";

            var site = World.ExtractionSystem.CreateSite(deposit, rate);
            site.IsActive = true;


            World.City.Revision++;

            Status = $"Предприятие «{type}» построено в клетке ({cell.X}, {cell.Y}). " +
                     $"Запасы месторождения: {deposit.RemainingAmount:F0} ед.";
        }
        catch (InvalidOperationException ex)
        {
            ReportFailure("Строительство невозможно", ex.Message);
        }
    }


    public void PlaceIronMine(RoadCell cell) => PlaceExtractionSite(cell, ResourceType.Iron, 40);

    public void PlaceOilRig(RoadCell cell) => PlaceExtractionSite(cell, ResourceType.Oil, 60);

    public void PlaceCopperMine(RoadCell cell) => PlaceExtractionSite(cell, ResourceType.Copper, 45);

    public void PlaceGasWell(RoadCell cell) => PlaceExtractionSite(cell, ResourceType.Gas, 55);

    public void PlaceWoodMill(RoadCell cell)
    {
        if (World == null || World.ExtractionSystem == null) return;

        try
        {
            var service = new CityBuildingService();
            var building = service.Place(World, cell, BuildingKind.Workplace);
            building.Name = $"Лесопилка #{building.Id}";

            int newDepositId = World.ResourceDeposits.Count > 0
                ? World.ResourceDeposits.Max(d => d.Id) + 1
                : 1;

            var woodDeposit = new ResourceDeposit
            {
                Id = newDepositId,
                Type = ResourceType.Wood,
                CenterX = cell.X,
                CenterY = cell.Y,
                RadiusCells = 5,
                AreaCells = 100,
                TotalAmount = 5000,
                RemainingAmount = 5000,
                Richness = 0.8,
                DepthMeters = 0,
                ShapeSeed = 0,
                SizeMeters = 100
            };
            World.ResourceDeposits.Add(woodDeposit);

            var site = World.ExtractionSystem.CreateSite(woodDeposit, 35);
            site.IsActive = true;

            World.City.Revision++;
            Status = $"Лесопилка построена в клетке ({cell.X}, {cell.Y}).";
        }
        catch (InvalidOperationException ex)
        {
            ReportFailure("Строительство невозможно", ex.Message);
        }
    }
   
    public void RepairHome(Guid id) => RunCityAction("Ремонт дома", () => HousingService.Repair(World!, id, 25));
    public void RemoveBuilding(RoadCell cell) => RunCityAction("Снос здания", () =>
    {
        var building = World!.City.Buildings.FirstOrDefault(b => b.Cell == cell) ?? throw new InvalidOperationException("Выберите клетку здания.");
        new CityBuildingService().Remove(World, building.Id); Status = $"Снесено: {building.Name}.";
    });
    public void SettleFamily(RoadCell cell) => RunCityAction("Заселение семьи", () =>
    {
        var home = World!.City.Buildings.FirstOrDefault(b => b.Kind == BuildingKind.Home && (b.Cell == cell || b.Entrance == cell))
            ?? throw new InvalidOperationException("Выберите жилой дом для заселения.");
        new PopulationService().SettleFamily(World, home.Id); Status = $"В {home.Name} поселились четыре жителя.";
    });
    public void SelectResident(Guid id) => SelectedResident = Residents.FirstOrDefault(r => r.Id == id);
    public void BeginRoute(TravelMode mode)
    { if (!EnsureReady("Построение маршрута")) return; routeMode = mode; routeStart = null; previewFrom = previewTo = null; PreviewRoute = Array.Empty<RoadCell>(); Status = "Выберите начало и конец маршрута на дороге."; CityChanged?.Invoke(); }
    public void SelectRouteCell(RoadCell cell) => RunCityAction("Построение маршрута", () =>
    {
        if (!World!.RoadNetwork.Roads.ContainsKey(cell)) throw new InvalidOperationException("Выберите клетку дороги.");
        if (routeStart is null) { routeStart = cell; PreviewRoute = [cell]; Status = "Теперь выберите конец маршрута."; return; }
        previewFrom = routeStart; previewTo = cell; previewRevision = World.RoadNetwork.Revision;
        var result = new RoutePlanner().Find(World, routeStart.Value, cell, routeMode, 60);
        PreviewRoute = result.Cells; routeStart = null;
        Status = result.Cells.Count == 0 ? "Между выбранными точками нет пути." : $"Маршрут: {result.DistanceMeters:F0} м, примерно {result.EstimatedSeconds / 60:F1} мин.";
        if (result.Cells.Count == 0) ReportFailure("Маршрут не найден", routeMode == TravelMode.Pedestrian
            ? "Дороги не соединены в непрерывный пешеходный путь. Проверьте разрывы и соединения на перекрёстках."
            : "Нет разрешённого автомобильного пути: возможен разрыв дороги или одностороннее движение против маршрута. Проверьте соединения и стрелки.");
    });

    private void RunCityAction(string title, Action action)
    {
        if (!EnsureReady(title)) return;
        try { action(); PopulationSystem.AssignActivities(World!); }
        catch (Exception ex) { ReportException(title, ex); }
        RefreshCity(); RefreshClock(); RefreshCommands();
    }

    internal void RunModuleAction(World context, string title, Action action, bool refreshResidents)
    {
        if (!EnsureReady(title)) return;
        if (!ReferenceEquals(World, context))
        {
            ReportFailure(title, "Это окно относится к предыдущему миру.");
            return;
        }
        try
        {
            action();
            if (refreshResidents) RefreshCity();
            Notifications.Information(title, "Изменение применено.");
        }
        catch (Exception ex) { ReportException(title, ex); }
    }
    private async Task AdvanceCalendarAsync(TimeSpan amount)
    {
        if (!IsReady) return;
        IsBusy = true; Status = "Расчёт жизни города...";
        try { await Task.Run(() => simulation!.AdvanceGameTime(amount)); Status = "Расчёт завершён."; }
        catch (Exception ex) { ReportException("Расчёт жизни города", ex); }
        finally { IsBusy = false; RefreshClock(); RefreshCity(); }
    }
    private void RefreshCity()
    {
        if (World is null) return;
        if (previewFrom is { } from && previewTo is { } to && previewRevision != World.RoadNetwork.Revision)
        {
            previewRevision = World.RoadNetwork.Revision;
            PreviewRoute = new RoutePlanner().Find(World, from, to, routeMode, 60).Cells;
            if (PreviewRoute.Count == 0) Status = "Дорожная сеть изменилась: выбранный маршрут недоступен.";
        }
        if (Residents.Count != World.City.Residents.Count)
        {
            var known = Residents.Select(r => r.Id).ToHashSet();
            foreach (var person in World.City.Residents.Where(p => !known.Contains(p.Id))) Residents.Add(new(person));
        }
        foreach (var row in Residents) row.Refresh(World);
        NotifyChanged(nameof(PopulationCount), PopulationCount);
        NotifyChanged(nameof(BuildingCount), BuildingCount);
        NotifyChanged(nameof(BalanceText), BalanceText);
        NotifyChanged(nameof(EmploymentSummary), EmploymentSummary); NotifyChanged(nameof(EducationSummary), EducationSummary);
        NotifyChanged(nameof(DemographySummary), DemographySummary); NotifyChanged(nameof(TrafficSummary), TrafficSummary);
        NotifyChanged(nameof(EventsText), EventsText); NotifyChanged(nameof(SelectedResidentInfo), SelectedResidentInfo);
        PresentTextileCompletions();
        CityChanged?.Invoke();
    }

    private void PresentTextileCompletions()
    {
        var textile = World!.City.Textile;
        if (presentedTextileRevision == textile.Revision) return;
        presentedTextileRevision = textile.Revision;
        long completed = 0;
        foreach (var factory in textile.Factories)
        {
            long count = factory.Totals.CompletedOrders;
            completed += count - presentedCompletions.GetValueOrDefault(factory.BuildingId);
            presentedCompletions[factory.BuildingId] = count;
        }
        foreach (var removed in presentedCompletions.Keys.Except(textile.Factories.Select(f => f.BuildingId)).ToArray())
            presentedCompletions.Remove(removed);
        if (completed > 0)
            Notifications.Information("Текстильное производство", $"Оприходовано заказов: {completed}. Выпуск доступен на складе.");
    }
    private bool CanControlTime() => IsReady;
    private void RefreshCommands()
    {
        PauseCommand.RaiseCanExecuteChanged(); SpeedCommand.RaiseCanExecuteChanged(); DemoCommand.RaiseCanExecuteChanged();
        BusLineCommand.RaiseCanExecuteChanged(); AdvanceHourCommand.RaiseCanExecuteChanged(); AdvanceDayCommand.RaiseCanExecuteChanged();
        PreferenceCommand.RaiseCanExecuteChanged();
        FocusResidentCommand.RaiseCanExecuteChanged();
    }
    private void RefreshClock()
    {
        NotifyChanged(nameof(GameDate), GameDate); NotifyChanged(nameof(PauseLabel), PauseLabel); NotifyChanged(nameof(IsPaused), IsPaused);
        NotifyChanged(nameof(IsSpeed1), IsSpeed1); NotifyChanged(nameof(IsSpeed10), IsSpeed10); NotifyChanged(nameof(IsSpeed100), IsSpeed100);
    }
    private void NotifyChanged(string name, object? value)
    {
        if (displayed.TryGetValue(name, out var previous) && Equals(previous, value)) return;
        displayed[name] = value; Notify(name);
    }
    private void Notify([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));

}

public sealed class AsyncRelayCommand(Func<Task> execute, Func<bool> canExecute, Action? rejected = null) : ICommand
{
    private bool running;
    public bool CanExecute(object? parameter) => rejected != null || (!running && canExecute());
    public async void Execute(object? parameter)
    {
        if (running || !canExecute()) { rejected?.Invoke(); return; }
        running = true; RaiseCanExecuteChanged();
        try { await execute(); }
        finally { running = false; RaiseCanExecuteChanged(); }
    }
    public event EventHandler? CanExecuteChanged;
    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

public sealed class RelayCommand : ICommand
{
    private readonly Action<object?> execute;
    private readonly Predicate<object?> canExecute;
    private readonly Action<object?>? rejected;
    public RelayCommand(Action execute, Func<bool> canExecute, Action? rejected = null)
        : this(_ => execute(), _ => canExecute(), rejected is null ? null : _ => rejected()) { }
    public RelayCommand(Action<object?> execute, Predicate<object?> canExecute, Action<object?>? rejected = null)
    { this.execute = execute; this.canExecute = canExecute; this.rejected = rejected; }
    // Keep guarded buttons clickable so their rejection reason is accessible.
    public bool CanExecute(object? parameter) => rejected != null || canExecute(parameter);
    public void Execute(object? parameter) { if (canExecute(parameter)) execute(parameter); else rejected?.Invoke(parameter); }
    public event EventHandler? CanExecuteChanged;
    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}



