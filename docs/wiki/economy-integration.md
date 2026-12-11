# Интеграция коммерции и строительной промышленности с городом

```mermaid
flowchart TD
    Map[Панель инструментов и карта WPF] --> VM[MainViewModel]
    VM --> Build[CityBuildingService]
    Build --> B1[Магазин, кафе, автозаправка]
    Build --> B2[Заводы стройматериалов и строительная организация]
    B1 --> CServ[CommerceService и CommerceState]
    B2 --> IServ[ConstructionIndustryService и ConstructionIndustryState]
    Map --> UI[CommerceWindow, ConstructionWindow, карточки]
    UI --> CServ
    UI --> IServ
    Clock[GameClock и SimulationEngine] --> CSys[CommerceSystem]
    Clock --> ISys[ConstructionIndustrySystem]
    CSys --> CServ
    ISys --> IServ
    CSys --> Finance[FinanceService и бюджет города]
    ISys --> Finance
    B1 --> Sites[ActivitySites: рабочие места]
    B2 --> Sites
    Sites --> Pop[PopulationSystem: трудоустройство]
    Pop --> CSys
    Pop --> ISys
    CServ --> Save[WorldSaveService: JSON CityState, формат 5]
    IServ --> Save
    CServ --> Valid[CityStateValidator]
    IServ --> Valid
    Render[TerrainMeshScene.Objects и StylizedArt] --> B1
    Render --> B2
```

## Единые точки входа

Оба модуля используют существующие сервисы города и не создают собственных хранилищ дорог, жителей или бюджета:

- **Размещение.** `CommerceService.Place` и `ConstructionIndustryService.Place` вызывают `CityBuildingService.Place`, поэтому работают общие проверки клетки, дороги и бюджета, списание стоимости и имя здания.
- **Снос.** `CityBuildingService.Remove` вызывает `CommerceService.Remove` и `ConstructionIndustryService.Remove`; записи модулей очищаются вместе со зданием.
- **Рабочие места.** Новые виды зданий (`Shop`, `Cafe`, `GasStation`, `CementPlant`, `ConcretePlant`, `BrickFactory`, `ConstructionCompany`) отнесены в `ActivitySites` к `ActivitySiteKind.Work`. Население может трудоустраиваться туда автоматически, а модули учитывают число трудоустроенных по `Employment.WorkplaceId`.
- **Время.** `CitySimulation.Create` регистрирует `CommerceSystem` и `ConstructionIndustrySystem` после `ResourceAndEnergySystem` и до систем служб. Обе системы обрабатывают состояние один раз в новый игровой час; на паузе расчёт стоит.
- **Бюджет.** Выручка, содержание, закупки и награды за проекты проходят через `FinanceService.AddIncome` / `AddExpense`, поэтому операции видны в существующих окнах бюджета и налогов.
- **Представление.** Оба модуля имеют отдельные категории на панели, окна управления и карточки, а также отрисовку зданий в объёмном и плоском режимах.

## Изменённые общие файлы

| Файл | Что добавлено |
| --- | --- |
| `Library/Population/CityState.cs` | Свойства `Commerce` и `ConstructionIndustry`, новые значения `BuildingKind`. |
| `Library/Population/CityBuildingService.cs` | Стоимости, вместимость, названия и очистка при сносе для новых зданий. |
| `Library/Integration/ActivitySites.cs` | Новые виды зданий как рабочие места. |
| `Library/Simulation/CitySimulation.cs` | Регистрация `CommerceSystem` и `ConstructionIndustrySystem`. |
| `Library/Persistence/CityStateValidator.cs` | Вызовы `CommerceValidation` и `ConstructionValidation`. |
| `CityFoundation/MainWindow.xaml`, `MainWindow.xaml.cs` | Кнопки категорий «Коммерция» и «Стройиндустрия», инструменты, открытие окон и карточек, закрытие окон при смене мира. |
| `CityFoundation/ViewModels/MainViewModel.cs` | Команды размещения, управления и закупки/отмены проектов. |
| `CityFoundation/Rendering/TerrainMeshScene.Objects.cs`, `StylizedArt.cs` | Отрисовка новых зданий в двух режимах карты. |

## Совместимость сохранений

`CommerceState` и `ConstructionIndustryState` входят в сериализуемый `CityState`, который записывается в `.sav` в составе текущего формата 5. Бинарная оболочка сохранения не менялась: новые поля просто добавляются в JSON города. Старые сохранения без этих полей получают пустые начальные состояния (свойства инициализированы `new()`), поэтому загрузка старых миров остаётся рабочей.

`CityStateValidator.Validate` перед записью и после чтения проверяет:

- уникальность идентификаторов точек, предприятий и проектов;
- существование связанных зданий и соответствие их `BuildingKind` типу точки или предприятия;
- конечность и неотрицательность чисел, лимиты складов, проектов и истории;
- корректность дат истории и проектов относительно `GameClock.Epoch` и текущего времени.

Повторная загрузка создаёт новый `World` и заново подключает системы через `CitySimulation.Create`.

## Окна и их жизненный цикл

- `CommerceWindow`, `CommerceCardWindow`, `ConstructionWindow`, `ConstructionFacilityCardWindow` обновляют данные по `DispatcherTimer` раз в секунду; таймер останавливается при закрытии окна.
- `MainWindow.RenderWorldAsync` при смене или создании мира закрывает окна обоих модулей вместе с остальными модульными окнами.
- Если в карточке объект уже снесён, она показывает соответствующее состояние и блокирует кнопки управления.
- Кнопки постройки из окна управления скрывают его, включают режим выбора клетки на карте и возвращают окно после успешной постройки (или при ошибке).

## Проверка

```powershell
dotnet build CityFoundation/CityFoundation.csproj -c Release
dotnet test Library.Tests/Library.Tests.csproj -c Release
dotnet run --project CityFoundation/CityFoundation.csproj -c Release
```

Точечные запуски тестов:

```powershell
dotnet test Library.Tests/Library.Tests.csproj -c Release --filter "FullyQualifiedName~CommerceTests"
dotnet test Library.Tests/Library.Tests.csproj -c Release --filter "FullyQualifiedName~ConstructionIndustryTests"
dotnet test Library.Tests/Library.Tests.csproj -c Release --filter "FullyQualifiedName~EconomyInterfaceTests"
```

- `CommerceTests` — размещение, продажи, бюджет, закупки, снос, сохранение/загрузка, валидация, окна.
- `ConstructionIndustryTests` — предприятия, рецепты, проекты, доходы, отмена, снос, сохранение/загрузка, валидация, окна.
- `EconomyInterfaceTests` — категории и инструменты панели, совместная работа обоих модулей в одном городе и сохранение общего состояния.

Для демонстрации удобно создать новый мир, построить магазин, кафе и автозаправку рядом с дорогой, затем цементный, бетонный и кирпичный заводы и строительную организацию. На скорости 100× за несколько часов накопятся материалы, после чего в окне «Управление стройиндустрией» можно создать жилой или инфраструктурный проект и дождаться его сдачи.
