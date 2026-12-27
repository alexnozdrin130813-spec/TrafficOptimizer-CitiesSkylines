# TrafficOptimizer для Cities: Skylines 1 — технический анализ

Дата анализа: 19 декабря 2026 г.  
Версия подготовленного исходного кода: **1.4.7 Beta** (`VersionInfo`).
Отчёт подготовлен для текущего обновления и описывает точечные исправления совместимости и ограниченные диагностические возможности.

## Краткий вывод

Локальная версия проекта **реализует наблюдательную диагностику, но не автоматическую оптимизацию маршрутов или поведения VehicleAI**. Она собирает raw vanilla segment-density и доступные TM:PE per-lane speed/sample данные, сравнивает сопоставимые снимки, сообщает устойчивые признаки congestion, дисбаланс скорости полос и пространственные перепады плотности. До 24 bounded snapshots хранятся в save-data; доступны настраиваемые Observation/Balanced/Intensive scan modes и внутриигровые просмотрщики последнего отчёта/истории. `DecisionEngine` формирует отчёт-кандидаты, но не меняет сеть и не оценивает результат вмешательства. Automatic-intervention master switch сохранён и выключен по умолчанию; legacy TM:PE lane-connection automation требует явного включения двух настроек.

Текущая реализация телеметрии не даёт оснований заключать, что дорожная ситуация улучшилась. Сообщённые значения 73% и 75% не являются сопоставимым тестом: источник метрики, сохранение, период, население и другие условия не зафиксированы.

Поэтапная архитектура, ограничения API и критерии перехода к каждому следующему этапу описаны в [OPTIMIZATION_ROADMAP.md](OPTIMIZATION_ROADMAP.md).

Первоначальный аудит выявил два особенно важных риска, которые теперь исправлены в локальном коде:

1. Harmony теперь вызывает `UnpatchAll(VersionInfo.HarmonyId)` и откатывает частично установленные патчи только своего владельца.
2. TrafficOptimizer больше не вызывает `SetLaneArrows`: публичный API не раскрывает достаточно данных, чтобы надёжно отличить ручные arrows от значений по умолчанию.

Периодическая обработка теперь соблюдает настройку и startup delay. Мод отслеживает собственные lane connections в памяти процесса и удаляет их при выключении функции/мода или выгрузке города, если TM:PE API доступен. У TM:PE нет надёжного публичного API для определения владельца сохранённых настроек, поэтому безопасная очистка изменений предыдущего процесса не гарантируется.

> **Граница выводов.** Выводы о поведении сделаны по локальному исходному коду. Сигнатуры игрового API сверены отражением с локальными DLL Cities: Skylines; TM:PE API — с установленной сборкой 11.9.4.25100 и исходным кодом TM:PE. Игровое воспроизведение и нагрузочные тесты не проводились, поэтому последствия для конкретного города отмечены как риски, а не как установленный игровой баг.

## 1. Назначение и расхождения с описанием

Описание [Mod.cs](../Runtime/Mod.cs) и Steam Workshop заявляют улучшение потока машин; настройки также обещают автоматическую конфигурацию TM:PE arrows для новых перекрёстков. В активной логике:

- есть сегментный vehicle-count proxy и условная TM:PE telemetry по car-capable lanes, но нет алгоритма распределения машин между полосами;
- нет изменения скорости, приоритета или полосы движения автомобиля;
- нет вызовов создания/перестроения пути и нет изменения `Vehicle.m_path`;
- обнаружение congestion и lane imbalance заканчивается отчётом диагностических кандидатов; `DecisionEngine` прикрепляет его к истории и не выполняет действие;
- TM:PE arrows — фактическое изменение конфигурации перекрёстка, а не динамическое перераспределение трафика.

Поэтому названия функций в Workshop/описании не следует считать подтверждением автоматической оптимизации или измеренного улучшения.

### Область и версия источников

Подготовленный проект задаёт `VersionInfo.Version = "1.4.7 Beta"`. Публичный `main` GitHub на момент исследования указывал commit `c6b35d6fa6233f5672914ac159316cb0a7efdcd9` от 11 октября 2026 г. Публичный исходник отличался от рабочего дерева: локальный проект содержит исправленный TM:PE/Junction/lane telemetry pipeline, а локальный `.csproj` исключает `DebugOutputPatch.cs`, включённый в старую публичную копию. Изменения подготовки не отправлены автоматически в GitHub/Workshop.

Ссылки на внешние материалы:

- [GitHub: репозиторий TrafficOptimizer](https://github.com/alexnozdrin130813-spec/TrafficOptimizer-CitiesSkylines)
- [Steam Workshop: TrafficOptimizer](https://steamcommunity.com/sharedfiles/filedetails/?id=3817309797)
- [Harmony 1.2.0.1: HarmonyInstance.cs](https://raw.githubusercontent.com/pardeike/Harmony/v1.2.0.1/Harmony/HarmonyInstance.cs)
- [TM:PE: LaneArrowManager.cs](https://raw.githubusercontent.com/CitiesSkylinesMods/TMPE/master/TLM/TLM/Manager/Impl/LaneArrowManager.cs)
- [TM:PE: LaneConnectionManager.cs](https://raw.githubusercontent.com/CitiesSkylinesMods/TMPE/master/TLM/TLM/Manager/Impl/LaneConnection/LaneConnectionManager.cs)
- [TM:PE API: ILaneArrowManager.cs](https://raw.githubusercontent.com/CitiesSkylinesMods/TMPE/master/TLM/TMPE.API/Manager/ILaneArrowManager.cs)
- [TM:PE API: ILaneConnectionManager.cs](https://raw.githubusercontent.com/CitiesSkylinesMods/TMPE/master/TLM/TMPE.API/Manager/ILaneConnectionManager.cs)

## 2. Архитектура

Проект — C# class library для .NET Framework 4.7.2. Игровые библиотеки берутся из установленной папки Cities: Skylines. В проекте нет compile-time ссылки на TM:PE или Harmony; интеграция с ними в основном выполняется через reflection.

### Жизненный цикл

1. `Mod : IUserMod` в [Mod.cs](../Runtime/Mod.cs) показывает имя/описание, строит панель настроек и вызывает `Bootstrap.Initialize/Shutdown`.
2. [Bootstrap.cs](../Core/Bootstrap.cs) запускает логгер, загружает XML-конфиг, инициализирует `GameState`, ищет Harmony, применяет `NetworkChangePatch`, затем запускает анализаторы и сервисы.
3. [LoadingExtension.cs](../Loading/LoadingExtension.cs) отмечает загрузку/выгрузку города и уведомляет `JunctionConnectionService`.
4. [ThreadingExtension.cs](../Runtime/ThreadingExtension.cs) вызывается игрой на каждом update. Он читает `SimulationManager.instance.m_currentFrameIndex`, а сервисы обновляет только на каждом 64-м новом simulation frame.
5. [ServiceManager.cs](../Services/ServiceManager.cs) создаёт `TrafficService`, `DecisionEngine`, `StatisticsService` и `JunctionConnectionService`; каждый проходит общий lifecycle из [ServiceBase.cs](../Services/ServiceBase.cs).

### Важные классы

| Класс | Фактическая роль |
|---|---|
| `Mod` | UI мода и сохранение UI-настроек |
| `Bootstrap`, `GameState` | Порядок запуска, состояние города и номер кадра |
| `Config`, `ConfigData` | XML-настройки и значения по умолчанию |
| `Logger` | Вывод Info/Debug в `UnityEngine.Debug.Log`, Warning в `LogWarning`, Error/Exception в `LogError`; Debug зависит от настройки |
| `HarmonyBootstrap` | Reflection-поиск `Harmony.HarmonyInstance`, создание Harmony instance и снятие патчей |
| `NetworkChangePatch` | Postfix на `NetManager.CreateSegment` и `ReleaseSegment`; увеличивает счётчик ревизии |
| `TrafficService` | Запуск редкого анализа дорог/машин и заполнение `TrafficSnapshot` |
| `TrafficHistoryStore`, `TrafficHistoryDataExtension` | Ограниченное хранение до 24 снимков и сериализация в save-data текущего города |
| `DecisionEngine` | Вызывает диагностический анализатор, прикрепляет отчёт к снимку и публикует кандидаты; действий не применяет |
| `StatisticsService` | Публикует последний отчёт и периодически пишет краткую статистику диагностики; это не физическая скорость/загруженность города |
| `JunctionConnectionService` | Отслеживание изменений узлов и конфигурация TM:PE |
| `TMPEBridge` | Reflection-адаптер к API/реализациям TM:PE |
| `RoadAnalyzer`, `VehicleAnalyzer` | Чтение сетевых и транспортных буферов игры |
| `LaneLoadAnalyzer` | Расчёт count-per-lane proxy и сбор опциональной per-lane TM:PE telemetry; не балансировка |
| `BottleneckAnalyzer` | На активном diagnostic path классифицирует сегмент congestion при совместимых raw-density и TM:PE speed evidence, а также spatial raw-density discontinuities; не выполняет вмешательств |
| `UpdateScheduler` | Планировщик есть в исходниках, но вызовов его `Tick()` в проекте нет |
| `RoadData`, `VehicleData`, `TrafficSnapshot`, `TrafficSegmentMeasurement`, `LaneTrafficSample` | DTO-модели для транспортных данных; `AverageSpeed` в снимках не заполняется |
| `DebugOutputPatch` | Исходник присутствует, но исключён из локального `.csproj`; не является активным патчем |

`ModInfo.cs` пуст. В `packages.config` нет пакетов. Вспомогательные Python/PowerShell-скрипты лежат в корне, но не включены в проект и не исполняются игрой.

Если включить `DebugOutputPatch.cs` в локальный проект без других изменений, он также ссылается на отсутствующее `ConfigData.EnableGameLogCapture` и namespace `Harmony`, для которого текущий `.csproj` не содержит reference. Его нельзя считать рабочим/доступным логированием только потому, что файл и `0Harmony.dll` лежат рядом в workspace.

## 3. Алгоритмы TrafficOptimizer

### 3.1 Частота обновления

- `ThreadingExtension.OnUpdate` проверяет номер simulation frame при каждом вызове.
- Если номер изменился, увеличивается `_updateTick`; `ServiceManager.UpdateAll()` вызывается раз в 64 таких кадра.
- `TrafficService` ждёт, пока город загружен и истечёт `StartupDelaySeconds` (значение по умолчанию 90), затем запускает анализ при включённой статистике или bottleneck detection.
- Интервал ограничивается 120–600 секундами по конфигу и преобразуется в `intervalSeconds * 120` simulation frames. Это именно формула кода; фактическое wall-clock время зависит от игрового simulation rate.
- `StatisticsService` каждые 300 вызовов ServiceManager пишет краткую сводку последнего diagnostic report, если статистика включена. Основные снимки и отчёты создаются через `TrafficService`/`DecisionEngine`, а не в каждом таком update.

### 3.2 Smart Lane Balancing — сбор исходных данных частично реализован, балансировка отсутствует

`RoadAnalyzer` индексирует созданные сегменты и читает их порциями, вращая курсор между измерениями: Observation — 2,048, Balanced — 4,096, Intensive — 8,192 сегмента на scan. Каждая порция помечается полной только если покрыла весь текущий список сегментов. Параллельно он считает найденные `VehicleAnalyzer` записи на сегмент; `LaneLoadAnalyzer` делит число на число vehicle lanes и сохраняет `IsVehicleCountHotspotCandidate` при отношении не меньше 0.85. Это только point-in-time records-per-lane proxy, не occupancy, throughput, скорость или отдельная загрузка полос; диагностические conclusions не называют это процентом.

Дополнительно `LaneLoadAnalyzer` читает из TM:PE `LaneTrafficData` для каждой подходящей car-type lane в текущем сегментном batch. Сохраняются actual lane ID/index, direction, sample counters и `meanSpeed` в шкале 0–10,000; `lastTrafficBuffer == 0` отмечается как отсутствие недавнего sample, а не как свободная полоса. Отчёт отдельно показывает ожидаемые car lanes, попытки чтения, полосы без samples, ошибки чтения, повреждённые lane chains и недоступные segment buffers. Число ожидаемых car lanes учитывает все lane definitions, даже если API не может адресовать index выше 255; такое ограничение помечает storage неполным. Per-lane записи ограничены 20,000 на снимок. API status сообщает, распознал ли bridge интерфейс, а время/frame фиксируют только момент чтения TrafficOptimizer — TM:PE не отдаёт timestamp конкретного lane sample. Равные значения между чтениями не доказывают, что sample повторно использован или устарел. Это настоящие lane-specific sample/speed signals, но не точная очередь, occupancy или распределение всех транспортных классов. Bridge вызывает публичный getter и копирует поля результата, переиспользуя reflection arguments под lock; synchronization contract getter относительно simulation-step writes и точный thread context `OnUpdate` всё ещё требуют in-game проверки. Поэтому свежесть/согласованность не подтверждены и эти данные не управляют вмешательствами.

`TrafficHistoryStore` держит не более 24 снимков; `TrafficHistoryDataExtension` сериализует их в save-data города. Формат версии 4 читает legacy v1/v2/v3; данные и строки ограничены, число записей/версия проверяются, повреждённая история отклоняется. Записи включают per-segment raw density/vehicle counts, per-lane TM:PE samples, telemetry read frame/time, network revision, scan coverage и class counters; к текущему снимку прикрепляется diagnostic report. Сравнение учитывает совпадение network revision/mode и допустимый временной интервал. Дополнительная сводка показывает число пригодных предыдущих snapshots, несовпадения revision/mode/time-gap, matched segments/lanes и диапазон времени. Это matched-snapshot trends, а не фиксированные экспериментальные окна: нет контрольных участков, журнала вмешательств, достоверной population/simulation-accuracy метрики или оценки причинного эффекта. `ConfidenceScore` отчёта является coverage score — равным средним пяти coverage-компонентам плюс наличию известного возраста lane sample; при текущем API последний компонент неизвестен и равен нулю. Значение не является вероятностью. Внутриигровые кнопки открывают report/history и экспортируют CSV с единицами и ограничением 200,000 data rows; population остаётся `-1`, поскольку достоверный accessor не подтверждён.

`TrafficDiagnosticsAnalyzer` сравнивает пары TM:PE lanes только если совпадают segment ID и direction, каждая lane имеет минимальное число samples, а разница relative mean speed выше настройки. Persistence засчитывается только если тот же lane ID остаётся медленнее того же соседнего lane в сопоставимых предыдущих snapshots; при перестановке скоростей поддержка не засчитывается. Кандидат показывает отдельные evidence checks; неизвестная свежесть явно остаётся непрошедшим критерием. Это рекомендация проверить arrows/connections, не доказательство количества машин или причины. В проекте по-прежнему нет кода, который принудительно перемещает машину между полосами или меняет индивидуальное поведение автомобиля.

Вариант использовать TM:PE `ExtVehicles` для отдельного live-счётчика был оценён, но в этой версии не добавлен: внешний читатель видит изменяемый массив структур без публичного freshness/synchronization контракта, а полей текущей/следующей lane недостаточно, чтобы доказать целостность снимка между чтениями. Эти данные не используются для важных выводов и не смешиваются с lane traffic samples.

### 3.3 Congestion Reaction — только измерение/логирование

`TrafficService.AnalyzeTraffic()` получает rotating segment batch по mode, считает count-per-lane proxy, читает raw `NetSegment.m_trafficDensity`, собирает доступные TM:PE per-lane samples, записывает frame/network revision, segment/lane records и heuristic vehicle-class totals в `TrafficSnapshot`, добавляет снимок в историю и передаёт `DecisionEngine`. `TrafficDiagnosticsAnalyzer` сравнивает matched windows, строит отдельные trends и delegates active segment/spatial classification to `BottleneckAnalyzer`. High-density congestion candidate требует raw vanilla density выше порога, достаточного TM:PE sample count и low relative mean speed; без speed evidence остаётся только `HighRawDensitySignal`. Spatial candidate означает лишь raw-density discontinuity между connected segments выше отдельного configurable threshold. Ни одна классификация не доказывает причиной bottleneck junction, lane mapping или route demand; игровых действий не выполняется.

Старое умножение count-per-lane proxy на 100 удалено. В логе и report отдельно указаны vehicle records per vehicle lane, raw vanilla-density byte, TM:PE lane sample count и sample-weighted relative mean speed. Ни одна величина не называется физическим процентом загруженности. `TrafficSnapshot.AverageSpeed` по-прежнему не заполняется.

### 3.4 Анализ автомобилей, полос, сегментов и маршрутов

`VehicleAnalyzer.ScanVehicles()` по умолчанию проходит все доступные слоты до `min(m_vehicles.m_size, m_buffer.Length)` (локальная игра ограничивает буфер 16 384 слотами). Опция Limited сканирует только первые 10 000 слотов, а adaptive FPS guard также может снизить coverage. Снимок хранит число доступных/просканированных слотов и ошибки чтения; incomplete scan не допускается к vehicle-count diagnostics. Каждый `Created` record, найденный в scanned slots:

- сегмент берётся через `Vehicle.m_path`, `m_pathPositionIndex >> 1` и `PathUnit.GetPosition`;
- скорость читается через `Vehicle.GetLastFrameVelocity()` и масштабируется на `0.01`;
- `IsStuck` становится true после более 30 анализов подряд со скоростью ниже 0.2.

Сигнатуры `GetLastFrameVelocity(): Vector3` и `PathUnit.GetPosition(int, out Position): bool` подтверждены в локальной `Assembly-CSharp.dll`. Однако коэффициент `0.01` в исходнике не обоснован измерением/единицами API. Счётчик `StoppedSamples` обновляется при полном сканировании; если анализ выполняется раз в минимальный интервал, 31 низкоскоростной sample — это примерно 31 интервал анализа, а не 31 кадр. `TrafficService` записывает распределение найденных записей по `VehicleType`, но это существующая эвристическая классификация `VehicleAnalyzer`, не гарантированно исчерпывающая/авторитетная классификация всех транспортных средств.

Для vehicle analysis мод **читает** path unit, чтобы получить текущий сегмент, но не вызывает `PathManager.CreatePath`, не переписывает путь и не изменяет `m_path`/`m_pathPositionIndex`. TM:PE lane connections могут косвенно менять решения будущего vanilla/TM:PE routing, не изменяя path units уже движущихся автомобилей.

`RoadAnalyzer` формирует индекс всех созданных сегментов и вращает сегментный scan cursor. В снимке сохраняется число сегментов batch/доступных, а ограниченные batch помечаются incomplete; это не является одним синхронным citywide snapshot. Кэш сетевого индекса сверяется с `NetworkChangePatch.Revision`; при недоступном Harmony он пересчитывается при принудительном периодическом road scan.

### 3.5 TM:PE Junction Connections

Рабочий алгоритм находится в [JunctionConnectionService.cs](../Services/JunctionConnectionService.cs):

1. `NetworkChangePatch` устанавливает postfix для перегрузок `NetManager.CreateSegment` (2 метода в локальной игровой DLL) и `ReleaseSegment` (1 метод). Патч только увеличивает `Revision`.
2. Сервис замечает изменение ревизии при своём update и ждёт 240 simulation frames. Затем сравнивает подписи всех узлов с сохранённым массивом `NodeSignature`.
3. Для изменившихся созданных узлов (если `CanAutomaticallyConfigureLaneConnections == true`, то есть legacy toggle и master switch включены) строит подходы к узлу, читает направления/инверсию сегментов и vehicle lanes с `VehicleType.Car`, сортирует полосы по латеральной позиции и классифицирует форму узла как T/Y/X/FourWay/MultiWay.
4. До изменения сети проверяет, включена ли настройка, есть ли уже TM:PE node connections и совпадает ли `GetFinalLaneArrows()` для каждой lane с флагами vanilla lane. При существующих connections или обнаруженном/непроверяемом отличии arrows — пропускает узел.
5. Для поддерживаемого узла строит явные lane-to-lane connections на основе направлений, геометрии и флагов движения. Каждое успешное добавление записывает в in-memory ownership ledger. При частичном отказе пытается удалить только уже добавленные этим запуском connections; неудачно удалённые сохраняются в ledger для повторной попытки.
6. Не вызывает `SetLaneArrows`, `RemoveLaneConnectionsFromNode` или `ResetNodeLaneArrows`. Кнопка UI удаляет только connections, созданные этим экземпляром мода. При выключении опции очистка запускается в simulation action; при выгрузке города удаление выполняется до очистки ledger.

Периодическая проверка каждые 7200 simulation frames обходит не более 128 node IDs и учитывает effective master/legacy gate и `StartupDelaySeconds`. При default master switch `false` автоматических connections нет; ранее созданные в этом процессе connections сервис удаляет как owned changes. Полный обход большого node buffer происходит порциями и может занять много периодов. Вызов `TryConfigureNode()` повторно проверяет gate непосредственно перед API вызовами.

#### Проверка TM:PE API и значений параметров

В локальном окружении найдена `TMPE.API.dll` версии **11.9.4.25100**. Её публичный `ILaneArrowManager` предоставляет чтение `GetFinalLaneArrows`, а `ILaneConnectionManager` — query-методы. Исходная реализация TM:PE содержит методы изменения на concrete managers:

- `SetLaneArrows(uint laneId, LaneArrows flags, bool overrideHighwayArrows = false)`
- `AddLaneConnection(uint, uint, bool sourceStartNode, LaneEndTransitionGroup)`
- `RemoveLaneConnection(uint, uint, bool sourceStartNode, LaneEndTransitionGroup)`
- `RemoveLaneConnectionsFromNode(ushort)` — internal
- `ResetNodeLaneArrows(ushort)` — public

В предыдущей версии bridge третий параметр `SetLaneArrows` ошибочно получал `AtStartNode`; в TM:PE он означает `overrideHighwayArrows`, а setter не принимает segment-end. Этот вызов удалён. Текущий код использует только проверенный getter `GetFinalLaneArrows` и `AddLaneConnection`/`RemoveLaneConnection`; все bool результаты connection-операций проверяются. Значения TM:PE enum `LaneArrows` нормализуются по именам `Left`/`Forward`/`Right` в mask, совпадающий с используемыми модом turn-битами; сырые числовые значения enum напрямую с `NetLane.Flags` не сравниваются. Неизвестные биты приводят к отказу от автоматизации узла.
`TMPEBridge` теперь кэширует manager и проверенные `MethodInfo` на время города. Setter arrows намеренно не вызывается: публичный API даёт итоговые arrows, но не сообщает надёжно, установил ли их пользователь или highway/default rules. Сравнение итоговых arrows с `NetLane.Flags` является консервативной эвристикой, а не доказательством отсутствия user configuration; вручную установленные значения, совпадающие с vanilla, API не позволяет отличить. В таком случае мод оставляет arrows без изменений, но генерация connections всё ещё может влиять на routing, поэтому для полностью гарантированного сохранения ручной конфигурации потребуется тест в игре или отключение автоматизации.

Connection ownership хранится в памяти процесса, не в persistent per-city registry. TM:PE не предоставляет в проверенном публичном API стабильный owner ID для lane connection; поэтому очистка точечна в текущем сеансе, но не может надёжно распознать сохранённые прошлой сессией connection записи. Узел с уже существующими connections пропускается, глобальный сброс удалён.

### 3.6 Harmony и игровые API

Вызванный Harmony-патч не вмешивается в поиск пути или simulation step автомобилей. Он отслеживает только `CreateSegment`/`ReleaseSegment`. Сигнатуры локальной DLL:

- `bool NetManager.CreateSegment(ref ushort, ref Randomizer, NetInfo, ushort, ushort, Vector3, Vector3, uint, uint, bool)`
- перегрузка с дополнительным `TreeInfo`;
- `void NetManager.ReleaseSegment(ushort, bool)`.

Локальная `0Harmony.dll` — Harmony 1.2.0.1. Её `HarmonyInstance.Patch` имеет сигнатуру `(MethodBase, HarmonyMethod, HarmonyMethod, HarmonyMethod)`, подходящую reflection вызову в `NetworkChangePatch`. `DebugOutputPatch` не применяется: он не передан в `HarmonyBootstrap` и исключён из локального `.csproj`.

### 3.7 Mono-safe заявления

Код использует reflection вместо compile-time Harmony/TM:PE ссылок; у `HarmonyBootstrap` есть явный комментарий против сравнения `MethodInfo` через `==`. Это снижает некоторые проблемы Mono/Harmony binding. Но проект целится в .NET Framework 4.7.2, и в исходниках нет набора runtime-тестов на поддерживаемых версиях Mono/игры. Поэтому «Mono-safe» нельзя считать подтверждённой гарантией. Reflection-операции TMPEBridge при ошибке завершаются fail-closed и выдают warning с дедупликацией повторов; полностью подтвердить совместимость конкретной версии можно только runtime-тестом.

## 4. Производительность и стабильность

### Основные затраты

- Один анализ транспорта может пройти весь доступный vehicle buffer (до 16 384 слотов в проверенной игре) и построить словарь количества машин по сегментам. Каждый найденный автомобиль создаёт `VehicleData` object; при большом числе активных машин это создаёт временные GC allocations, хотя анализ не выполняется каждый кадр (интервал 120–600 секунд). Фактическое влияние требует профиля в игре. Limited/adaptive режимы сканируют префикс и явно отмечаются как incomplete.
- После этого для каждого выбранного сегмента код проходит по car-capable lanes и читает TM:PE lane data вызовом reflection-backed public getter. Метод/поля кэшируются, аргументы переиспользуются под lock, но `MethodInfo.Invoke` остаётся на каждый lane sample; per-lane runtime cost не профилировался. Sample list переиспользуется между анализами; snapshot хранит отдельный массив.
- История ограничена 24 снимками и payload 16 MiB, однако сериализация создаёт отдельный `MemoryStream`/byte array при сохранении; это bounded save-time work, не частый simulation-loop path.
- Изменение сети инвалидирует сегментный index; его перестроение проходит по доступным node/segment buffers и пока не профилировалось на крупном городе.
- Периодический TM:PE scan ограничен 128 node IDs за 7200 frames; reflection-разрешение API выполняется один раз на город, а button reset ограничен собственными connection records.
- `JunctionConnectionService` создаёт временные `List`/`HashSet` и connection objects при обработке перекрёстков. Это ограничено по частоте, но должно измеряться на больших сетях.
- Логгер направляет Info/Warning/Error в Unity game log и пишет Debug только при включённом debug mode. Bridge ограничивает повторяющиеся сообщения о несовместимом API; ошибки остаются видимыми в игре.

### Уязвимые места стабильности

- `VehicleAnalyzer` теперь проверяет `PathManager`, path ID, buffer length и position count; исключение чтения одного vehicle пропускает запись и не обрывает весь scan. Tracking state привязан к ключевым идентификаторам пути/машины и очищается для слотов, не встреченных в текущем scan.
- `StartupDelaySeconds` сериализуется; старые XML без этого элемента сохраняют значение по умолчанию. Конфиг хранится в пользовательской папке LocalApplicationData, а legacy-файл рядом со сборкой мигрируется при чтении.
- Порядок `GameState.Initialize()` и применения `DebugMode` исправлен.
- Road priority cache повторно собирается при изменении network revision; при отсутствующем Harmony — на принудительном периодическом scan.
- Отключение automatic setting/service пытается убрать только in-memory connections этого процесса. Ограничение предыдущих сессий описано выше.

### .NET performance scan — previous baseline

Список ниже — исторический baseline статического сканирования прежнего состояния кода. Он охватывал 34 `.cs` файла, включая не включённый в локальный проект `DebugOutputPatch.cs`; новые анализаторы и тесты появились позже, поэтому эти числа не являются повторным сканированием текущего дерева. Runtime-профилирования на большом городе не проводилось.

| Рецепт | Совпадений |
|---|---:|
| `.IndexOf("...")` с литеральной строкой | 0 |
| `.Substring(...)` | 0 |
| `.StartsWith` / `.EndsWith` / `.Contains` | 6 |
| `.ToLower()` / `.ToUpper()` | 0 |
| `.Replace(...)` | 0 |
| `params` | 0 |
| LINQ `Select/Where/OrderBy/GroupBy` | 0 |
| LINQ `All/Any` | 0 |
| `new Dictionary<...>` | 4 |
| `new List<...>` | 17 |
| `static readonly Dictionary<...>` | 2 |
| Regex usage | 0 |
| `async` / `await` / Task | 0 |
| Unsealed `public/internal class` | 5 |
| `sealed class` | 12 |
| `IEquatable<T>` | 1 |

`Contains` включает также коллекции и два вызова в некомпилируемом `DebugOutputPatch.cs`; в активном коде строковых `Contains` нет. Явных критических allocation/API anti-patterns в частых циклах не обнаружено; relevant costs — объекты `VehicleData` на каждую найденную машину и reflection invocation на sampled lane — не изменялись без профиля. Приоритет performance-аудита — измерить vehicle scan, lane telemetry, полные scans узлов после сетевых изменений и GC на большом городе.

#### Итоги performance-проверки

| Severity | Count | Top issue |
|---|---:|---|
| Critical | 0 | Критических .NET performance-паттернов не найдено |
| Moderate | 0 | Нет подтверждённых проблем, оправдывающих изменение горячего пути без профиля |
| Info | 1 | Измерить время/GC сканирования транспорта и узлов на большом городе |

> ⚠️ Эти результаты получены статическим анализом AI и могут содержать пропуски или ложные срабатывания. Перед оптимизацией проверяйте выводы профилем и тестом на поддерживаемой версии игры.

### Текущий статический scan исходников

Повторная проверка охватила 43 `.cs` файла вне `bin/obj`, включая tests и не включённый в текущий `.csproj` `DebugOutputPatch.cs`:

| Recipe | Hits |
|---|---:|
| `.IndexOf("...")` | 0 |
| `.Substring(...)` | 0 |
| `.StartsWith/.EndsWith/.Contains(...)` | 17 |
| `.ToLower()/.ToUpper()` | 0 |
| `.Replace(...)` | 0 |
| `params` | 2 |
| LINQ `Select/Where/OrderBy/GroupBy` | 0 |
| LINQ `All/Any` | 0 |
| `new Dictionary<T,...>` / `new List<T>` | 5 / 24 |
| `static readonly Dictionary<T,...>` | 2 |
| Regex (`new Regex`, `RegexOptions.Compiled`, `GeneratedRegex`) | 0 / 0 / 0 |
| `async/await/Task/ValueTask` | 0 |
| Unsealed / sealed class declarations | 5 / 21 (5 of 26 declarations are unsealed) |
| `IEquatable<T>` | 2 |

Большинство `.Contains` — проверки коллекций; два string `.Contains` находятся в исключённом `DebugOutputPatch.cs`. LINQ/regex/substring/string-case allocation patterns отсутствуют. Candidate aggregation повторно создаёт `List<TrafficProblem>` в bounded diagnostic report path (максимум 32 issues на report), который выполняется с минутным scan interval; без профиля это только informational allocation, не основание для усложнения кода. Сопоставление eligible lane identities в текущем report использует hash sets и проходит current/prior sample arrays линейно вместо поиска каждого current lane отдельно в каждом предыдущем массиве. Пиковое время выполнения и GC на большом сохранении всё ещё не измерены.

## 5. Оценка конкретных проблем

| Симптом | Вывод по коду |
|---|---|
| Машины застревают на перекрёстках | Не подтверждено воспроизведением. Мод добавляет lane connections в TM:PE; ошибочная карта переходов теоретически может ограничить routing, поэтому T/Y/X и асимметричные перекрёстки требуют игровых тестов. |
| Бесконечное переключение полос | Прямого изменения выбора полос автомобилей нет. Код не содержит цикла пересчёта/смены полос; такой симптом кодом не доказан. |
| Потеря маршрутов общественным/грузовым транспортом | Прямой перезаписи path units нет. Junction scanner связывает car lanes; connections могут влиять на общий road network, поэтому маршруты других типов нужно проверять в игре. Потеря маршрута не подтверждена. |
| Службы не доезжают | `Emergency` — лишь аналитическая классификация; отдельного управления служебными автомобилями нет. Риск возможен только косвенно на общих полосах/перекрёстках TM:PE. |
| Нарушение ручных TM:PE настроек | Теперь мод пропускает узлы с custom connections или итоговыми arrows, отличающимися от vanilla flags, и не вызывает arrow setter/reset. TM:PE не раскрывает владельца для пользовательского arrow override, совпадающего с default; поэтому для абсолютно гарантированного поведения такую настройку невозможно достоверно определить по публичному API. |
| Неправильные lane connections | Активный шаблон создаёт explicit connections на подходах, прошедших coverage/flags; корректность геометрических классификаторов не доказана для всех кастомных дорог. Нужны игровые тесты. |
| Бесконечный пересчёт маршрутов | В коде нет вызова `CreatePath`/`CalculatePath` и нет цикла повторного поиска. TM:PE может учесть новые lane connections при последующем routing; бесконечный пересчёт кодом не подтверждён. |
| Индексы, null, Harmony-конфликты | Path manager/id/buffer/position count теперь проверяются, одиночная ошибка автомобиля не обрывает scan. Harmony patches снимаются по owner ID. Игровое воспроизведение всё ещё необходимо. |
| Нагрузка на больших городах | Сервисы обновляются раз в 64 simulation frames; traffic analysis — с интервалом 120–600 секунд; periodic TM:PE scan — 128 nodes за интервал, reflection resolution кэшируется. Пиковое время/GC от vehicle DTO allocations, per-lane invocation и полного node diff scan не профилированы; наличие регрессии не подтверждено. |

## 6. Совместимость

### TM:PE

Это наиболее тесная интеграция. Для lane telemetry bridge проверяет signature и вызывает публичный `ITrafficMeasurementManager.GetLaneTrafficData(ushort, byte, out LaneTrafficData)` через reflection, не удерживая ссылку на mutable array. Getter возвращает копию структуры и проверяет lane bounds. Это сокращает риск чтения изменяемого массива, но не гарантирует синхронизацию с TM:PE simulation-step writes; она и thread context всё ещё требуют in-game проверки. При отсутствии/несовпадении API per-lane metrics пропускаются. `TM:PE lane API available` означает, что bridge распознал API, а не что для каждой полосы имеются актуальные samples. Нулевые/устаревшие samples не трактуются как свободная полоса. Узел с существующими custom connections не изменяется. Кнопка сброса работает только с connection records, созданными и запомненными текущим экземпляром мода; глобальный сброс TM:PE удалён. Очистка прошлых сессий без per-city ownership registry не гарантируется.

Установленный `TMPE.API.dll` имеет версию 11.9.4.25100. Публичный интерфейс API read-oriented, а setter-методы находятся на реализации. Следовательно, reflection по concrete type хрупче официального интерфейса и нуждается в проверке на каждом поддерживаемом TM:PE выпуске.

### Harmony

В локальной установке найден `0Harmony.dll` 1.2.0.1; сигнатуры патча совпадают с используемыми. Shutdown передаёт `VersionInfo.HarmonyId` в `UnpatchAll(string)`, а частичная установка откатывается с тем же owner ID. Изолированная проверка двумя владельцами показала, что снятие патчей TrafficOptimizer сохраняет патч второго owner; проверка в самой игре с реальными модами остаётся отдельным runtime test.

### Loading Screen Mod и Skyve

В исходниках и локальном `.csproj` нет ссылок, detection-кода или специальных интеграций с Loading Screen Mod или Skyve. Эти инструменты не меняются TrafficOptimizer напрямую. По статическому коду нельзя объявлять ни конфликт, ни полную совместимость; нужен тест совместной загрузки, особенно для одинаковых Harmony targets и порядка загрузки модов.

### Другие traffic mods и vanilla pathfinding

TrafficOptimizer не патчит `PathManager`/`VehicleAI` и не подменяет vanilla pathfinding. Explicit lane connections, созданные через TM:PE, могут повлиять на будущий routing; другие mods, меняющие routing/lanes, могут пересекаться с этими настройками. Код пропускает узлы с обнаруженными существующими connections, но не выполняет merge правил.

## 7. Ошибки, приоритеты и рекомендации

### Остаточные риски и рекомендации

1. **Высокий: ownership ledger только in-memory.** Для восстановления собственных connections после предыдущих процессов потребуется persistent registry, привязанный к конкретному сохранению; до внедрения не удалять connections, чьё происхождение неизвестно.
2. **Высокий: игровая проверка routing шаблонов.** Протестировать T/Y/X, сложные custom roads, highway, общественный/грузовой транспорт и emergency services на копии сохранения.
3. **Средний: итоги arrows имеют публичные ограничения.** Финальные значения, совпадающие с vanilla, не раскрывают ручной источник; при необходимости гарантии без исключений следует отключить автоматические connections для таких узлов или получить поддерживаемый TM:PE owner API.
4. **Средний: измерить крупные города.** Время/GC для vehicle scan, full node diff после road edits и periodic batch; профиля и реального benchmark сейчас нет.
5. **Средний: сообщения совместимости и отсутствие TM:PE.** Проверить в игре; reflection/API ошибки теперь логируются и кэшируются на город.
6. **Средний: сегментное покрытие и freshness.** Порционный rotating scan не представляет весь город в одном окне, а возраст TM:PE sample недоступен. Сопоставимые окна требуют одинакового network revision/mode и допустимого UTC-gap; runtime freshness ещё надо проверить.
7. **Высокий до включения любых действий: причинность/результаты.** Сейчас отчёт выдаёт кандидаты по metric evidence, но нет контрольных участков, интервенционного журнала или причинного эффекта. Автоматические изменения на основе этих сигналов не оправданы.
8. **Средний: неполные class/route данные.** Vehicle class labels эвристические, TM:PE lane samples не делятся по типам транспорта, а congestion/spatial discontinuity не определяют turn demand и неэффективный маршрут.

### Рекомендуемые тесты до публикации

- Город с ручными TM:PE arrows и custom lane connections: включение/выключение опции не должно менять их.
- Новый T-, Y-, X- и асимметричный узел; отдельно highway с override arrows и узел с двусторонними lanes.
- Большой город: замер времени/GC для vehicle scan, полного changed-node scan, periodic batch и кнопки reset.
- Проверка отключения мода: убедиться, что патчи TM:PE и других Harmony-модов остаются установлены; проверить simulation-action cleanup и перезапуск с сохранённым городом.
- Включить TrafficOptimizer без TM:PE, затем с несколькими версиями TM:PE; ошибки API должны быть видимы, а не бесшумно пропускаться.
- Проверить маршруты автобусов, грузовиков и экстренных служб на общей road infrastructure после применения arrows; записывать воспроизводимый маршрут до/после.
- Проверить старый/повреждённый XML и многократное включение/выключение мода.

## 8. Автоматическая проверка

- Debug and Release test builds succeed with 0 warnings/errors; both focused runners pass 66 assertions. Tests include matched-history rejection reasons, unavailable/no-sample TM:PE states, evidence-age confidence, v4 telemetry/report persistence and CSV row width/escaping/truncation.
- Изолированный тест с установленным TM:PE API 11.9.4.25100 подтвердил разрешение сигнатуры lane-data API, чтение sample fields без изменения единиц, отказ на out-of-range lane index и отсутствие данных.
- Изолированные проверки XML подтвердили round-trip настроек и `StartupDelaySeconds`, defaults для legacy XML, clamps диапазонов и отклонение malformed XML.
- Изолированный reflection-тест `TrafficHistoryStore` подтвердил round-trip timestamp, network revision, per-segment и per-lane значений, telemetry coverage, comparison summary, bounded retention, tombstone clear и безопасный отказ от malformed payload. Текущий writer — v4; чтение v1/v2/v3 поддерживается по version branches, но отдельные golden-payload migration tests старых версий ещё нужны.
- Reflection bridge-тест подтвердил копирование TM:PE sample fields и переданного lane direction и отклонение отсутствующего sample. Это проверяет контракт адаптера, но не потокобезопасность/свежесть getter в запущенной игре.
- CSV unit tests подтвердили одинаковую ширину всех record rows, экранирование запятых/кавычек, верное имя агрегированного `lastTrafficBuffer` count и явную truncation row при лимите.
- Изолированная Harmony 1.2.0.1 проверка подтвердила owner-scoped unpatch без удаления патча второго owner.
- Проверка преобразования TM:PE arrow enum подтвердила Left/Forward/Right и комбинированную маску; неизвестные флаги отклоняются.
- The test project build validates both configurations, but Cities: Skylines runtime, TM:PE city scenarios and large-city profiling were not run; the gameplay scenarios above remain required before claiming traffic improvement or release readiness.

### 8.1 Разбор ошибок из игрового лога

Локальный `output_log.txt` содержит ошибки от установленной сборки `TrafficOptimizer.dll`; он не доказывает, что в игре уже запущен DLL, собранный из текущего исходника.

- В этом же логе есть 17 `IndexOutOfRangeException` со стеком `UltimateEyecandy.GUI.AmbientPanel.ValueChanged`, а также отдельная ошибка `PopsApi`; эти записи не принадлежат TrafficOptimizer и не исправлялись в рамках этой задачи.
- **CSV / `Path.Combine`:** stack trace указывает на `Mod.ExportDiagnosticHistory`. Экспортёр теперь строит каталог вложенными двухаргументными `Path.Combine`, создаёт файл через `FileStream` и пишет CSV до закрытия потока. Тест проверяет путь, UTF-8 BOM, заголовок и строки на диске. Исключения экспорта отправляются в Unity log и fallback `TrafficOptimizer.log`; в просмотренном `output_log.txt` `MissingMethodException` фактически присутствует, хотя ранее пользователь не видел его в игровом Debug-окне.
- **Mono API при инициализации/сохранении:** лог содержит отсутствующие в игровом Mono `Xml.DtdProcessing`, двухаргументный `Monitor.Enter` из скомпилированного `lock`, и `Type.op_Equality` в TM:PE reflection bridge. Текущий код запрещает DTD через `XmlTextReader.ProhibitDtd`, использует `Monitor.Enter(object)` для ручной синхронизации, а сравнения `Type` — через `object.ReferenceEquals`. Устаревшее API DTD локально подавлено предупреждением, чтобы сохранить совместимость с игрой; обе конфигурации собираются без предупреждений.
- **`TypeLoadException: System.Action`:** локальный исходник содержал ссылку на `System.Action` в private shutdown helper. Она заменена private `ShutdownAction` delegate, чтобы исключить загрузку этого framework-типа из сборки мода. Stack trace игрового лога проходит через UI-кнопку и сам по себе не доказывает, что это была первопричина; устранение должно быть подтверждено повторным запуском в игре.
- **Harmony warnings:** прежний код трактовал `null` из `HarmonyInstance.Patch` как гарантированный отказ. Теперь установка считается успешной только если Harmony patch metadata содержит owner ID TrafficOptimizer; если API не подтверждает owner или не предоставляет метаданные, операция остаётся ошибкой. Добавлен тест на `null` return при наличии и отсутствии owner. Реальную установку на используемой игрой версии Harmony необходимо проверить в запуске игры.

Debug/Release builds и тесты подтверждают локальные исходники, но не заменяют установку новой DLL в Cities: Skylines и повторную проверку игрового `output_log.txt`. До этого runtime-устранение `TypeLoadException`, фактическая установка Harmony-патчей и успешный in-game CSV export остаются непроверенными.

## 9. Сводка

| Критерий | Результат |
|---|---|
| Отдельные TM:PE lane samples/speed | Сбор ограниченных sampled lanes и сравнение сопоставимых окон; это не vehicle counts/occupancy |
| Сохранение измерений | До 24 bounded snapshots, diagnostic summaries и report в save-data; in-game просмотр отчёта/истории |
| Smart Lane Balancing | Read-only lane speed imbalance candidates; automatic balancing отсутствует |
| Congestion Reaction | Read-only density/speed and connected-segment discontinuity candidates; automatic reaction/rollback отсутствуют |
| Изменение vanilla pathfinding | Прямых вызовов/патчей не найдено |
| Вмешательство в TM:PE | Да: conservative lane connections; пользовательские arrows не записываются |
| Подтверждённая Harmony-сигнатура | Совместима с локальной Harmony 1.2.0.1 |
| Harmony lifecycle | Unpatch ограничен owner ID; изолированный тест второго owner пройден |
| Совместимость с LSM/Skyve | Прямой интеграции нет; runtime-тест не выполнен |
| Debug / Release build | Обе сборки успешны, 0 предупреждений и ошибок |
| Игровые тесты | Не выполнялись |
| Observation/Balanced/Intensive | Персистентные режимы; они меняют бюджет сегментного скана, но не разрешают автоматические действия |
| Неизменённые user settings | Существующие node connections и отличающиеся arrows пропускаются; ownership arrows same-as-default API не раскрывает |
| Код проекта изменён | Да; внесённые изменения и ограничения описаны в этом отчёте |
