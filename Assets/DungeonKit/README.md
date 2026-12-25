# Dungeon Kit для Unity 2022.3.13f1 (Built-in) — проект Apocrife

Модульный набор элементов подземелья (13 моделей, 8 материалов, 3 текстуры) с сеткой 2×2 м
и C#-генератором для процедурной сборки данжей. Набор уже перенесён в проект и настроен;
в сцене `Assets/Scenes/TestScene.unity` собран тестовый данж.

## 1. Что уже сделано в проекте

- Ассеты перенесены в `Assets/DungeonKit/`:
  - `Models/` — 13 FBX (`DUN_*`) + копии текстур `.fbm`;
  - `Textures/` — `T_StoneBrick.png`, `T_FloorFlagstone.png`, `T_WoodPlanks.png`;
  - `Scripts/` — `DungeonKitCatalog.cs`, `DungeonGenerator.cs`;
  - `Editor/` — `DungeonKitEditor.cs` (меню `DungeonKit`);
  - `Materials/` — 8 материалов Standard (`M_*`), созданы скриптом;
  - `Prefabs/` — 13 префабов `DUN_*.prefab` с коллайдерами, созданы скриптом;
  - `Data/DungeonKitCatalog.asset` — каталог модулей (13 записей), создан скриптом.
- В `TestScene.unity` добавлен объект **`DungeonKit_TestDungeon`** в позиции `(25, 0, 0)`:
  - компонент `DungeonGenerator`: `useRandomSeed = false`, `seed = 20261224`, `width = 12`, `height = 12`, `cellSize = 2`, `wallHeight = 3`, `roomCountMin = 4`, `roomCountMax = 6`, `doorChance = 0.9`, `windowChance = 0.25`, `halfWallChance = 0.08`, `addCeiling = true`, `spawnDoorLeaf = true`;
  - сгенерировано 256 объектов (внутри `DungeonKit_TestDungeon/GeneratedDungeon`), 256 рендереров, 293 коллайдера;
  - габариты данжа: X 26.77…45.23, Y -0.20…3.15, Z 1.82…22.23;
  - сцена сохранена. Резервная копия исходной сцены: `D:\modeling\dungeon\backup\TestScene_before_dungeonkit.unity`.
- Исходные объекты TestScene (`WRX_Ground`, `WRX_Car2014`, `WRX_Workbench`, `UniversalCharacter`, `CarAssembly` и др.) не изменялись.

Важно: при перемещении/повороте объекта `DungeonKit_TestDungeon` данж перемещается целиком —
дочерние объекты создаются в локальных координатах `GeneratedDungeon`. Генератор растит сетку
от своей позиции в сторону +X и +Z, верх пола на `y = 0` относительно объекта.

## 2. Быстрый просмотр тестового данжа

1. Откройте проект `F:\Simple-Merge-master\Apocrife` в Unity 2022.3.13f1.
2. Откройте сцену `Assets/Scenes/TestScene.unity`.
3. Найдите в Hierarchy объект `DungeonKit_TestDungeon` (позиция 25, 0, 0).
4. Выделите его и нажмите **F** в окне Scene (или дважды кликните по объекту в Hierarchy) — камера
   Scene View сфокусируется на данже. Существующая Main Camera стоит около старых объектов
   (6.4, 0, -3.6) и данж не видит — это нормально.

## 3. Как перегенерировать данж в TestScene

1. Выделите `DungeonKit_TestDungeon` в Hierarchy.
2. В инспекторе у компонента **DungeonGenerator** измените параметры:
   - `Seed` и `Use Random Seed` — воспроизводимость/случайность;
   - `Width`, `Height` — размер сетки в клетках (клетка 2 м);
   - `Room Count Min/Max`, `Room Size Min/Max` — комнаты;
   - `Door Chance`, `Window Chance`, `Half Wall Chance`, `Add Ceiling`, `Spawn Door Leaf`.
3. В контекстном меню компонента (три точки) выберите **Build Dungeon** — старые объекты
   `GeneratedDungeon` удаляются и строятся новые. **Clear Dungeon** — очистить данж.
4. Сохраните сцену (**Ctrl+S**). В Play Mode можно вызывать `GetComponent<DungeonGenerator>().Build()`
   из своего кода — там используется обычный `Destroy`.

Если хотите вернуть сцену до добавления данжа — удалите объект `DungeonKit_TestDungeon`
(или восстановите файл из резервной копии `TestScene_before_dungeonkit.unity`).

## 4. Использование в своей сцене

### 4.1. Автоматическая генерация

1. Создайте пустой GameObject, например `Dungeon`, и поставьте его туда, где должен начинаться данж
   (это левый нижний угол сетки в плоскости XZ, пол на `y = 0` объекта).
2. Добавьте компонент **DungeonGenerator** (пространство имён `DungeonKit`).
3. В поле **Catalog** перетащите `Assets/DungeonKit/Data/DungeonKitCatalog.asset`.
4. Настройте параметры и выберите **Build Dungeon** в контекстном меню компонента
   либо вызовите из кода:

```csharp
using DungeonKit;
using UnityEngine;

public class DungeonSpawnerExample : MonoBehaviour
{
    public DungeonGenerator generator;

    private void Start()
    {
        generator.Build();      // собрать данж в Play Mode
        // generator.Clear();   // удалить сгенерированных детей GeneratedDungeon
        Debug.Log("Seed: " + generator.ActualSeed);
    }
}
```

Генератор создаёт дочерний объект `GeneratedDungeon` и складывает все модули туда.
Если `generator` уже имеет дочерний `GeneratedDungeon`, он очищается перед сборкой.

### 4.2. Что и по каким правилам ставится

| Категория | Модели | Правило |
|---|---|---|
| Floor | `DUN_Floor_V01..V03` | каждая клетка пола |
| WallStraight | `DUN_Wall_Straight_V01..V03` | ребро клетки пола, где сосед — не пол или вне сетки |
| WallDoor | `DUN_Wall_Door_V01` | ребро между комнатой и тупиковой клеткой коридора (вероятность `doorChance`) |
| DoorLeaf | `DUN_Door_Leaf_V01` | вместе со стеной с дверью (если `spawnDoorLeaf`); pivot на правой кромке проёма, компонент `DungeonDoor`, открытие на E |
| WallWindow | `DUN_Wall_Window_V01` | внешнее ребро клетки ровно с одним внешним ребром (не угол), вероятность `windowChance` |
| WallHalf | `DUN_Wall_Half_V01` | то же условие, вероятность `halfWallChance` |
| Column | `DUN_Column_V01` | узел сетки, где среди 4 прилегающих клеток есть пол и есть не-пол |
| Ceiling | `DUN_Ceiling_V01` | над каждой клеткой пола на высоте `wallHeight` (если `addCeiling`) |
| Stairs | `DUN_Stairs_V01` | в каталоге; автоматически не ставится — для ручной расстановки |
| WallBars | `DUN_Wall_Bars_V01..V03` | внешние прямые рёбра с вероятностью `barsChance` (V01/V02); V03 — на входе в комнату вместо двери с вероятностью `barsAccessChance` (проход 1 м) |
| Chest | `DUN_Chest_V01` | в комнатах с вероятностью `chestRoomChance`; 5 пустых слотов, открытие на E |
| Torch | `DUN_Torch_V01` | на стенах комнат, до `torchesPerRoom`; зажигаются/тушатся на E |
| Prop | `DUN_Prop_Barrel/Crate/Table/Chair/Bone/Skull_V01` | в комнатах `propsPerRoom` (x..y) на свободные клетки; маленькие пропсы — случайный разворот и наклон |

Поворот стен: ребро вдоль X → Y 0°, ребро вдоль Z → Y 90°. Варианты одной категории выбираются
случайно по весу без повтора предыдущего варианта. Колонны закрывают углы и Т-стыки — отдельных
угловых моделей нет.

### 4.3. Ручная расстановка модулей

Все префабы лежат в `Assets/DungeonKit/Prefabs/`. Правила привязки:

- **Пол**: 2×2 м, pivot в центре клетки на уровне верха пола (`y = 0`). Центр клетки `(x,z)` —
  `((x+0.5)*2, 0, (z+0.5)*2)` от начала сетки.
- **Колонна**: 0.29×0.29×3 м (основание 0.29, ствол 0.23; сечение строго меньше толщины стены 0.30), pivot в центре основания в **узле** сетки `(ix*2, 0, iz*2)`.
- **Стена/полу-стена**: 2×3×0.3 м (полу-стена 1.05 м), pivot в центре ребра на `y = 0`,
  длина по локальной X. Ставьте на середину ребра между двумя узлами; поворот 0° или 90°.
- **Потолок**: 2×2×0.27 м, pivot в центре клетки на уровне низа плиты; ставится на `y = 3`.
- **Дверь**: `DUN_Wall_Door_V01` + `DUN_Door_Leaf_V01`; проём 1.0×2.1 м. Pivot полотна — **правый нижний угол** (в Unity локальный +X, основание, сторона петель). Генератор сам смещает pivot на правую кромку проёма (+0.5 м по локальной X), чтобы полотно встало по центру. На полотне компонент `DungeonDoor` (`Assets/Scripts/Interaction/DungeonDoor.cs`): наведите прицел на дверь и нажмите **E** — полотно плавно повернётся вокруг pivot на `openAngle` (95°) за `openDuration` (0.45 с); повторное E закрывает. Подсказка «Нажмите E чтобы открыть/закрыть дверь» выводится общей системой `PlayerInteraction` / `InteractionTarget`. У стены 3 коллайдера (обвод проёма), у полотна свой коллайдер, вращающийся вместе с дверью.
- **Лестница**: `DUN_Stairs_V01`, 4.0×3.0×2.0 м (15 ступеней), pivot в центре нижнего торца,
  подъём вдоль локальной +X; поверните объект через `Quaternion.Euler(0, yaw, 0)`.

### 4.4. Дверь: pivot, анимация и клавиша E

- Модель `DUN_Door_Leaf_V01` имеет pivot в правом нижнем углу. В локальных координатах Unity полотно занимает X от −1 до 0, Y от 0 до 2.05, Z ±0.06 м. В сцене pivot ставится на правую кромку проёма: `центр проёма + 0.5 * локальный +X`; `DungeonGenerator` делает это автоматически.
- Компонент `DungeonDoor` — наследник `InteractionTarget` (`Assets/Scripts/Interaction/DungeonDoor.cs`). Он добавляется на префаб `DUN_Door_Leaf_V01` при выполнении **Setup Project**.
- Поля инспектора: `Interact Key` = `E` (из `InteractionTarget`), `Open Angle` = 95°, `Open Duration` = 0.45 с, `Is Open` — стартовое состояние, `Block During Animation` = true, `Max Distance` = 3.5 м.
- Как работает: общая система `PlayerInteraction` находит дверь лучом/конусом от камеры, показывает подсказку и по нажатию `E` вызывает `Interact()`; `DungeonDoor` плавно открывает/закрывает полотно (`SmoothStep` + `Quaternion.Slerp` вокруг локальной оси Y). Взаимодействие доступно в игровых сценах из `SceneCursorState` (`Game`, `TestScene`, `Dungeon`) при закрытых меню и инвентаре. Перед выбором цели проверяется прямая видимость от глаз/груди персонажа до `FocusPoint`: стены, закрытые двери и другие твёрдые коллайдеры перекрывают взаимодействие (триггеры и коллайдеры самой цели игнорируются; цели `AlwaysAvailable`, например выход из машины, проверку не проходят).
- Чтобы дверь открывалась в другую сторону, задайте отрицательный `Open Angle` (например, −95°).

### 4.5. Сундуки, решётки, факелы и пропсы

**Сундуки (`DUN_Chest_V01`)** — корпус `DUN_Chest_Base_V01` + крышка `DUN_Chest_Lid_V01` (pivot на петлях), собираются Setup Project. Компонент `DungeonChest` (наследник `InteractionTarget`, `Assets/Scripts/Interaction/DungeonChest.cs`): по **E** открывается/закрывается с плавной анимацией крышки (**−80°** за 0.4 с) и открывает `ChestUI` (`Assets/Scripts/Inventory/ChestUI.cs`). Окно строится в рантайме: 5 слотов сундука + инвентарь игрока; поддерживаются **drag-and-drop** (перетаскивание стека из инвентаря игрока в слот сундука и обратно, перестановка/объединение внутри контейнера, при перетаскивании показывается «призрак» предмета и подсветка целевого слота) и быстрый перенос **ЛКМ** по слоту, **E** — закрыть окно и опустить крышку. Пока окно открыто: `PlayerInteraction.CanInteract()` возвращает false (`ChestUI.AnyOpen`), курсор разблокирован, **вращение камеры и перемещение/прыжок персонажа заблокированы** (`CameraController.cs`, `MuryotaisuController.cs`, `Player/PlayerController.cs`).

**Случайное наполнение сундуков** — при старте пустой сундук один раз заполняется по таблице `Assets/Resources/Dungeon/ChestLootTable.asset` (класс `ChestLootTable`, `Assets/Scripts/Interaction/ChestLootTable.cs`): сырьё — 50% (пластик, дерево, стекло, резина, металл; 2–8 шт.), полуфабрикаты — 20% (18 предметов, включая болты `mat_bolt`; 1–2 шт., болты 3–6 шт.), готовые детали `part` — 2% (25 предметов, 1 шт.); категории независимы, максимум 3 стека на сундук. Шансы, веса, количества и стеки меняются в Inspector ассета (или через override-таблицу в поле `Loot Table Override` у `DungeonChest`); для тестов есть `fixedSeed`, для отладки — `logLoot`/`logLootRoll`. Уже заполненный сундук не перегенерируется; содержимое между запусками не сохраняется. Подробности и проценты по каждому предмету — в `D:\modeling\dungeon\docs\CHEST_LOOT.md`.

**Проверка препятствий (сундуки, факелы, двери)** — открыть сундук или дверь и зажечь/потушить факел нельзя, если между персонажем и целью есть стена/закрытая дверь/пропс: `PlayerInteraction` проверяет прямую видимость от точки обзора персонажа (уровень глаз/груди) до `FocusPoint` цели и отсекает цели за твёрдыми коллайдерами как в луче из центра экрана, так и в запасном конусе. Триггеры (например, коллайдеры факелов и подборов) и коллайдеры самой цели не считаются препятствием; цели `AlwaysAvailable` (выход из машины) проверку не проходят.

**Стены из прутьев (`DUN_Wall_Bars_V01..V03`)** — габарит 2×3×0.3 м:
- `V01` — целая решётка;
- `V02` — решётка с дырой (выломанные/погнутые прутья, коллайдер на всю стену);
- `V03` — 1.0 м прутьев (правая половина, локальный X 0..1 в Unity) + 1.0 м полностью пустого прохода (X −1..0), `BoxCollider` только на половине с прутьями.

`V01/V02` могут ставиться на прямых внешних рёбрах с вероятностью `barsChance`; `V03` ставится на входе из коридора в комнату вместо двери с вероятностью `barsAccessChance` и оставляет свободный проход 1 м.

**Факелы (`DUN_Torch_V01`)** — корпус `DUN_Torch_V01` + пламя `DUN_Torch_Flame_V01` + дочерний `Light` (Point, тёплый, range 6, intensity 2, без теней), собираются Setup Project. Компонент `DungeonTorch` (`Assets/Scripts/Interaction/DungeonTorch.cs`): по **E** зажигает/тушит факел (включает/выключает пламя и Light), добавляет лёгкое мерцание; коллайдер — триггер, движению не мешает. Генератор ставит до `torchesPerRoom` факелов на стенах комнат **только на прямые стены** (`WallStraight`); стены с окном (`WallWindow`), полу-стены (`WallHalf`) и стены с решёткой (`WallBars`) для факелов исключены.

**Пропсы (`DUN_Prop_*`)** — бочка, ящик, стол, стул, кость, череп. Генератор расставляет `propsPerRoom.x..y` пропсов на свободные клетки комнат (не у дверей и не поверх сундуков) с небольшим случайным смещением. Крупные пропсы поворачиваются на 0/90/180/270° (±8°), маленькие (кость, череп) — на случайный угол 0..360° с наклоном ±10°, чтобы они не выглядели одинаково.

**Параметры генератора:** `barsChance = 0.08`, `barsAccessChance = 0.25`, `chestRoomChance = 0.5`, `torchesPerRoom = 2`, `propsPerRoom = (2, 5)`.

### 4.6. Сцена Dungeon: стартовая комната 6×6 м и вход в случайный данж

- `Assets/Scenes/Dungeon.unity` собрана заново: `StartRoom` — комната **6×6 м** (3×3 клетки по 2 м): 9 плит пола `DUN_Floor_V01`, 9 плит потолка `DUN_Ceiling_V01`, 12 стеновых модулей `DUN_Wall_Straight_V01` + дверь `DUN_Wall_Door_V01` и полотно `DUN_Door_Leaf_V01` в центре северной стены (`+Z`, дверь на `E`, открытие 95°), два факела `DUN_Torch_V01` по бокам от двери (оба горят, дают свет в комнате).
- В центре комнаты `(0, 0, 0)` — пустой GameObject `CharacterSpawner` с компонентом `CharacterSpawner`: при загрузке сцены переносит постоянного персонажа из `UniversalCharacterMeshCustomizer` в центр комнаты лицом к двери.
- `DungeonGenerator` в позиции `(−17, 0, 3)` (подобран под `width = 16`, `entranceX = 8`, `cellSize = 2`): `useRandomSeed = true`, `buildOnStart = true`, `connectStartRoom = true`. При `Start()` строит новый случайный данж; входная клетка нижнего ряда соединяется коридором с ближайшей комнатой, южная стена входа не ставится, колонны в углах проёма пропускаются — проход совпадает с дверью стартовой комнаты. Сид пишется в лог.
- Отдельной `Main Camera` в сцене нет: постоянный персонаж приносит свою камеру с `CameraController` (она является дочерним объектом префаба персонажа); старая тестовая камера удалена, чтобы не было двух `MainCamera`/AudioListener.
- **DevMenu (F11 → «Телепорт в данж»)**: закрывает меню и загружает сцену `Dungeon`; сцена добавлена в `EditorBuildSettings` (Build Settings). Повторное нажатие в самой `Dungeon` перезагружает сцену с новой генерацией.
- Пересобрать комнату/спавнер/генератор: **DungeonKit → 5. Build Dungeon Start Room** (очищает сцену `Dungeon` и собирает всё заново). В `TestScene` поведение генератора не изменилось: новые флаги `buildOnStart`/`connectStartRoom` по умолчанию выключены.

## 5. Меню DungeonKit (Editor)

- **DungeonKit → 1. Setup Project (Models, Prefabs, Catalog)** — заново импортирует модели,
  пересоздаёт материалы `Materials/M_*.mat`, префабы `Prefabs/DUN_*.prefab` с коллайдерами и
  каталог `Data/DungeonKitCatalog.asset`, затем запускает валидацию. Используйте после добавления
  новых FBX/текстур. Внимание: веса и ручные правки в каталоге/префабах при этом сбрасываются.
- **DungeonKit → 2. Validate Kit** — проверяет имена префабов, наличие Renderer/коллайдеров,
  обвод проёма у двери, габариты, материалы из `Assets/DungeonKit/Materials` и полноту категорий.
  Результат — в Console и диалоге.
- **DungeonKit → 3. Create Test Scene** — создаёт отдельную сцену
  `Assets/DungeonKit/Scenes/DungeonTest.unity` с камерой, светом и данжем. `TestScene` не трогает.
- **DungeonKit → 5. Build Dungeon Start Room** — пересобирает сцену `Assets/Scenes/Dungeon.unity`:
  стартовая комната 6×6 м с потолком, двумя факелами и дверью, `CharacterSpawner` в центре и
  `DungeonGenerator` с автогенерацией входа.

Для автоматизации из скриптов у `DungeonKit.EditorTools.DungeonKitEditor` есть флаг
`SuppressDialogs = true`, отключающий модальные окна.

## 6. Каталог и расширение набора

`DungeonKitCatalog` (ScriptableObject) содержит `entries` — записи вида:
`id`, `category` (`Floor`, `Column`, `WallStraight`, `WallDoor`, `WallWindow`, `WallHalf`,
`Ceiling`, `Stairs`, `DoorLeaf`), `prefab`, `weight`, `variantGroup`. Вес выбирается случайно
внутри категории (по умолчанию 1 — равновероятно).

Чтобы добавить вариант:
1. Положите FBX в `Assets/DungeonKit/Models/` с именем `DUN_<Категория>_V<NN>.fbx`
   (например `DUN_Wall_Straight_V04.fbx`), соблюдая габариты и pivot.
2. Для новых текстур положите PNG в `Assets/DungeonKit/Textures/`.
3. Выполните **DungeonKit → 1. Setup Project**.
4. При необходимости поменяйте `weight` в `Assets/DungeonKit/Data/DungeonKitCatalog.asset`.

## 7. Материалы и текстуры

8 материалов Standard (Built-in): `M_Stone`, `M_StoneDark`, `M_Floor`, `M_Trim`, `M_Moss`,
`M_Wood`, `M_Metal`, `M_Glass` (прозрачный). Текстуры: `T_StoneBrick`, `T_FloorFlagstone`,
`T_WoodPlanks`. UV — кубическая проекция с шагом 2 м.

Проект использует **Built-in Render Pipeline**. При переходе на URP/HDRP материалы нужно
конвертировать (Window → Rendering → Render Pipeline Converter), иначе они станут розовыми.

## 8. Ограничения и замечания

- Сундуки при старте получают случайное наполнение по таблице `Assets/Resources/Dungeon/ChestLootTable.asset` (5 слотов, содержимое не сохраняется между запусками); таблица редактируется в Inspector, для отдельного сундука доступен `Loot Table Override`. Окно `ChestUI` работает в Play Mode в игровых сценах (`Game`, `TestScene`, `Dungeon`).
- Колонна имеет сечение 0.29 м и полностью вписывается в толщину стены 0.30 м — не выпирает и не мерцает (z-fighting); стена с окном собрана из непересекающихся объёмов (кладка, наличник, подоконник, переплёт).
- Лестницы не расставляются автоматически; их можно добавить вручную или расширить генератор.
- Двери ставятся только в тупиковых клетках коридоров (у клетки коридора ≤ 2 соседа-пола), чтобы
  не плодить двери вдоль длинных стен комнат; при `doorChance < 1` часть входов остаётся открытой.
- Сцена `Dungeon` не содержит собственных камеры и персонажа: она рассчитана на переход из `Game`/`TestScene` с постоянным персонажем (его камера и `CharacterController` переносятся через `DontDestroyOnLoad`). При прямом запуске `Dungeon` в Play Mode `CharacterSpawner` предупредит в лог, что персонаж не найден.
- Навигация (NavMesh) не настраивается: добавьте NavMeshSurface/агента в своей сцене;
  коллайдеры уже размечены (стена с дверью проходима, окно — нет, полу-стена — препятствие).
- При изменении размеров моделей в Blender обновите константы коллайдеров в `DungeonKitEditor.AddColliders`.
- Если Unity MCP недоступен через инструменты оболочки, проектный MCP-сервер Unity работает на
  `http://127.0.0.1:8080/mcp` (запускается пакетом `com.coplaydev.unity-mcp` при открытом проекте).
