# Интеграция кадров и производства с городом

```mermaid
flowchart TD
    Map[Карта и инструменты WPF] --> Build[CityBuildingService]
    Build --> Workplace[CityBuilding Workplace]
    Build --> Site[Кадровая площадка]
    Build --> Factory[Текстильная фабрика]
    HR[PersonnelViewModel] --> Staff[PersonnelService]
    Card[TextileFactoryCardViewModel] --> Ops[Склад и заказы]
    Site --> Staff
    Clock[GameClock и SimulationEngine] --> Population[PopulationSystem и транспорт]
    Population --> Employment[Resident EmploymentRecord]
    Staff --> Employment
    Employment --> Attendance[Присутствие и роль работника]
    Clock --> Industry[TextileProductionSystem]
    Attendance --> Industry
    Industry --> Ops
    Ops --> Factory
    Employment --> City[CityState]
    Staff --> City
    Factory --> City
    City --> Save[WorldSaveService JSON версия 4]
```

## Единые точки входа

Размещение фабрики предварительно проверяет возможность создания типового штата и использует те же проверки участка и дороги, что и обычное предприятие. При общем сносе каскад учитывает кадровое назначение и состояние текстиля. Хранилище дорог, граф поездок, алгоритмы перемещения и графические модели зданий общие.

`CitySimulation.Create` регистрирует текстильную систему после HousingWear, Demography, Population, Transit и Traffic. При обычной паузе минутный расчёт останавливается. Явное продвижение игрового времени выполняется существующим `AdvanceGameTime`. Отраслевой прогресс не меняет общую ревизию карты.

Окна читают снимки представления только при `IsReady`. При фоновой прокрутке, генерации, загрузке и сохранении команды заблокированы. Успешный `Attach` закрывает окна прежнего мира, ошибка чтения сохраняет мир и его окна. Снятие фабрики с карты делает её карточку недоступной для изменений. Таймеры и подписки WPF освобождаются при закрытии.

## Совместимость сохранений

`PersonnelState` и `TextileState` входят в сериализуемый `CityState`. Ссылки — GUID, штатная позиция договора необязательна. Бинарная оболочка и её версия 4 сохраняются. Старые секции города без модульных полей получают пустые начальные значения. `CityStateValidator` перед записью и после чтения проверяет ссылки, лимиты, квалификацию, резервы и прогресс. Состояние сети дорог при этой проверке не требуется. Совокупный предел JSON города остаётся 16 000 000 байт. При повторной загрузке создаётся новый `World`.

## Проверка

```powershell
dotnet build CityFoundation.slnx -m:1
dotnet test CityFoundation.slnx --no-build -m:1
dotnet test CityFoundation.slnx --no-build -m:1 --filter 'FullyQualifiedName~ModuleInterfaceTests|FullyQualifiedName~ModulePersistenceTests'
dotnet test CityFoundation.slnx --no-build -m:1 --filter 'FullyQualifiedName~ThreeActiveFactoriesAt100x' --logger 'console;verbosity=detailed'
```

- `PersonnelTests` проверяет штат, договоры, справочники, увольнение, жизненный цикл и обычных работодателей.
- `TextileProductionTests` проверяет размещение, цепочку до готового изделия, недоступность материалов, работников и машин, конкуренцию за ресурсы, отмену, вместимость и дорожное восстановление.
- `ModulePersistenceTests` проверяет версии 1–4, кадровый договор, очередь, резерв, промежуточное состояние, повторную загрузку и отказ при повреждении.
- `ModuleInterfaceTests` выполняет STA-проверки меню, окон, привязок, команд и выбора зданий на обеих картах. Интерактивную демонстрацию можно пройти по [README](../../README.md#пример-для-демонстрации).

Для демонстрационных материалов полезны изображения дерева организации, штата с кандидатами и историей, фабрики в двух режимах карты, оборудования, склада до и после запуска, очереди с причиной ожидания и результата продолжения после загрузки. Основание для описания поведения — реализация в `Library/Personnel`, `Library/Textile` и тесты в `Library.Tests`.
