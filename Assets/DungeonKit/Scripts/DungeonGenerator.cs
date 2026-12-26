using System;
using System.Collections.Generic;
using UnityEngine;
using Apocrife.Interaction;

namespace DungeonKit
{
    /// <summary>
    /// Процедурный генератор данжа по сетке 2×2 м.
    /// Раскладывает модули из DungeonKitCatalog: полы, стены по рёбрам «пол / не-пол»,
    /// двери между комнатами и коридорами, окна и полу-стены на прямых внешних рёбрах,
    /// колонны в узлах границы и (опционально) потолок.
    /// </summary>
    [DisallowMultipleComponent]
    public class DungeonGenerator : MonoBehaviour
    {
        [Header("Каталог")]
        public DungeonKitCatalog catalog;

        [Header("Сетка и сид")]
        public bool useRandomSeed = true;
        public int seed = 12345;
        [Min(6)] public int width = 16;
        [Min(6)] public int height = 16;
        [Min(0.5f)] public float cellSize = 2.0f;
        [Min(0.5f)] public float wallHeight = 3.0f;

        [Header("Комнаты и коридоры")]
        [Range(2, 31)] public int roomCountMin = 4;
        [Range(2, 31)] public int roomCountMax = 7;
        public Vector2Int roomSizeMin = new Vector2Int(3, 3);
        public Vector2Int roomSizeMax = new Vector2Int(6, 6);

        [Header("Правила размещения")]
        [Range(0f, 1f)] public float doorChance = 0.9f;
        [Range(0f, 1f)] public float windowChance = 0.25f;
        [Range(0f, 1f)] public float halfWallChance = 0.08f;
        public bool addCeiling = true;
        public bool spawnDoorLeaf = true;

        [Header("Сундуки, факелы, пропсы, решётки")]
        [Range(0f, 1f)] public float barsChance = 0.08f;
        [Range(0f, 1f)] public float barsAccessChance = 0.25f;
        [Range(0f, 1f)] public float chestRoomChance = 0.5f;
        [Range(0, 6)] public int torchesPerRoom = 2;
        public Vector2Int propsPerRoom = new Vector2Int(2, 5);

        [Header("Корень сгенерированных объектов")]
        public Transform generatedRoot;

        [Header("Автогенерация и вход из стартовой комнаты")]
        [Tooltip("Строить данж автоматически при старте сцены")]
        public bool buildOnStart = false;
        [Tooltip("Прорубить входной коридор из нижнего ряда и оставить проём со стороны стартовой комнаты")]
        public bool connectStartRoom = false;
        [Tooltip("X входной клетки в нижнем ряду; -1 = центр ширины")]
        public int entranceX = -1;

        [Header("Головоломки и финальная комната")]
        [Tooltip("Генерировать печати, комнату рычагов и финальную комнату с алтарём")]
        public bool generatePuzzlesAndFinalRoom = false;

        private System.Random rng;
        private bool[,] floorMask;
        private int[,] roomMask;
        private bool[,] occupiedMask;
        private List<RectInt> rooms;
        private int actualSeed;
        private readonly Dictionary<DungeonCategory, string> lastVariant = new Dictionary<DungeonCategory, string>();
        private readonly HashSet<DungeonCategory> missingWarned = new HashSet<DungeonCategory>();
        private readonly Dictionary<long, DungeonCategory> wallKinds = new Dictionary<long, DungeonCategory>();

        private static readonly Vector2Int[] Dirs =
        {
            new Vector2Int(0, 1),
            new Vector2Int(1, 0),
            new Vector2Int(0, -1),
            new Vector2Int(-1, 0)
        };

        public int ActualSeed { get { return actualSeed; } }

        private void Start()
        {
            if (!buildOnStart) return;
            DungeonRunState.Ensure().BeginDungeonBuild(this);
        }

        /// <summary>Собрать данж с фиксированным (общим сетевым) сидом.</summary>
        public void BuildWithSeed(int fixedSeed)
        {
            useRandomSeed = false;
            seed = fixedSeed;
            Build();
        }

        [ContextMenu("Build Dungeon")]
        public void Build()
        {
            if (catalog == null)
            {
                Debug.LogError("[DungeonKit] Не назначен каталог (DungeonKitCatalog).");
                return;
            }

            width = Mathf.Max(6, width);
            height = Mathf.Max(6, height);
            cellSize = Mathf.Max(0.5f, cellSize);
            wallHeight = Mathf.Max(0.5f, wallHeight);

            actualSeed = useRandomSeed ? UnityEngine.Random.Range(int.MinValue, int.MaxValue) : seed;
            rng = new System.Random(actualSeed);
            lastVariant.Clear();
            missingWarned.Clear();
            wallKinds.Clear();

            floorMask = new bool[width, height];
            roomMask = new int[width, height];
            occupiedMask = new bool[width, height];
            for (int x = 0; x < width; x++)
                for (int z = 0; z < height; z++)
                    roomMask[x, z] = -1;

            rooms = new List<RectInt>();
            GenerateRooms();
            GenerateCorridors();
            if (connectStartRoom) CarveEntranceCorridor();

            EnsureRoot();
            ClearRoot();

            PlaceFloors();
            PlaceWallsAndDoors();
            PlaceColumns();
            PlaceCeilings();
            if (generatePuzzlesAndFinalRoom) PlacePuzzlesAndFinalRoom();
            PlaceChests();
            PlaceTorches();
            PlaceProps();

            Debug.Log(string.Format("[DungeonKit] Данж {0}x{1}, комнат: {2}, сид: {3}", width, height, rooms.Count, actualSeed));

            // В онлайне применяем к сгенерированным объектам сохранённое состояние сцены.
            OnlineWorldSync.NotifySceneBuilt(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
        }

        [ContextMenu("Clear Dungeon")]
        public void Clear()
        {
            ClearRoot();
        }

        // ------------------------------------------------------------------
        // Генерация плана
        // ------------------------------------------------------------------
        private void GenerateRooms()
        {
            int minW = Mathf.Max(2, roomSizeMin.x);
            int minH = Mathf.Max(2, roomSizeMin.y);
            int maxW = Mathf.Max(minW, Mathf.Min(Mathf.Max(roomSizeMin.x, roomSizeMax.x), width - 2));
            int maxH = Mathf.Max(minH, Mathf.Min(Mathf.Max(roomSizeMin.y, roomSizeMax.y), height - 2));

            int lo = Mathf.Max(1, Mathf.Min(roomCountMin, roomCountMax));
            int hi = Mathf.Max(lo, Mathf.Max(roomCountMin, roomCountMax));
            int target = Mathf.Min(rng.Next(lo, hi + 1), 20);

            int attempts = 0;
            while (rooms.Count < target && attempts < target * 80)
            {
                attempts++;
                int rw = rng.Next(minW, maxW + 1);
                int rh = rng.Next(minH, maxH + 1);
                int x = rng.Next(1, Mathf.Max(2, width - rw));
                int y = rng.Next(1, Mathf.Max(2, height - rh));
                var rect = new RectInt(x, y, rw, rh);

                bool overlap = false;
                for (int i = 0; i < rooms.Count; i++)
                {
                    RectInt o = rooms[i];
                    var expanded = new RectInt(o.x - 1, o.y - 1, o.width + 2, o.height + 2);
                    if (expanded.Overlaps(rect))
                    {
                        overlap = true;
                        break;
                    }
                }
                if (overlap) continue;

                rooms.Add(rect);
                int id = rooms.Count - 1;
                for (int ix = rect.x; ix < rect.x + rect.width; ix++)
                {
                    for (int iz = rect.y; iz < rect.y + rect.height; iz++)
                    {
                        floorMask[ix, iz] = true;
                        roomMask[ix, iz] = id;
                    }
                }
            }

            if (rooms.Count == 0)
            {
                var fallback = new RectInt(Mathf.Max(0, width / 4), Mathf.Max(0, height / 4),
                    Mathf.Max(2, width / 2), Mathf.Max(2, height / 2));
                rooms.Add(fallback);
                for (int ix = fallback.x; ix < fallback.x + fallback.width && ix < width; ix++)
                {
                    for (int iz = fallback.y; iz < fallback.y + fallback.height && iz < height; iz++)
                    {
                        floorMask[ix, iz] = true;
                        roomMask[ix, iz] = 0;
                    }
                }
            }
        }

        private void GenerateCorridors()
        {
            if (rooms.Count < 2) return;

            var order = new List<int>();
            for (int i = 0; i < rooms.Count; i++) order.Add(i);
            order.Sort(delegate(int a, int b)
            {
                int ca = rooms[a].x + rooms[a].width / 2;
                int cb = rooms[b].x + rooms[b].width / 2;
                if (ca != cb) return ca.CompareTo(cb);
                int ya = rooms[a].y + rooms[a].height / 2;
                int yb = rooms[b].y + rooms[b].height / 2;
                return ya.CompareTo(yb);
            });

            for (int i = 0; i < order.Count - 1; i++)
            {
                Vector2Int a = RoomCenter(rooms[order[i]]);
                Vector2Int b = RoomCenter(rooms[order[i + 1]]);
                CarveCorridor(a, b);
            }
        }

        private static Vector2Int RoomCenter(RectInt r)
        {
            return new Vector2Int(r.x + r.width / 2, r.y + r.height / 2);
        }

        private void CarveCorridor(Vector2Int a, Vector2Int b)
        {
            int stepX = b.x >= a.x ? 1 : -1;
            for (int x = a.x; ; x += stepX)
            {
                if (x < 0 || x >= width) break;
                if (roomMask[x, a.y] < 0) floorMask[x, a.y] = true;
                if (x == b.x) break;
            }

            int stepY = b.y >= a.y ? 1 : -1;
            for (int z = a.y; ; z += stepY)
            {
                if (z < 0 || z >= height) break;
                if (roomMask[b.x, z] < 0) floorMask[b.x, z] = true;
                if (z == b.y) break;
            }
        }

        private bool InBounds(int x, int z)
        {
            return x >= 0 && x < width && z >= 0 && z < height;
        }

        private static long EdgeKey(int x, int z, int dirIndex)
        {
            return ((long)x << 32) | ((long)z << 4) | (long)dirIndex;
        }

        private int GetEntranceCellX()
        {
            if (entranceX >= 0 && entranceX < width) return entranceX;
            return width / 2;
        }

        /// <summary>
        /// Гарантированный вход из стартовой комнаты: клетка (entranceX, 0) соединяется
        /// коридором с ближайшей комнатой; южная стена этой клетки не ставится (см. PlaceWallsAndDoors).
        /// </summary>
        private void CarveEntranceCorridor()
        {
            if (rooms == null || rooms.Count == 0) return;

            int ex = Mathf.Clamp(GetEntranceCellX(), 0, width - 1);
            floorMask[ex, 0] = true;

            int bestRoom = 0;
            int bestDist = int.MaxValue;
            for (int i = 0; i < rooms.Count; i++)
            {
                Vector2Int c = RoomCenter(rooms[i]);
                int d = Mathf.Abs(c.x - ex) + Mathf.Abs(c.y);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestRoom = i;
                }
            }

            CarveCorridor(new Vector2Int(ex, 0), RoomCenter(rooms[bestRoom]));
        }

        // ------------------------------------------------------------------
        // Расстановка модулей
        // ------------------------------------------------------------------
        private void PlaceFloors()
        {
            for (int x = 0; x < width; x++)
            {
                for (int z = 0; z < height; z++)
                {
                    if (!floorMask[x, z]) continue;
                    Vector3 pos = CellCenter(x, z);
                    Spawn(DungeonCategory.Floor, pos, Quaternion.identity);
                }
            }
        }

        private void PlaceWallsAndDoors()
        {
            for (int x = 0; x < width; x++)
            {
                for (int z = 0; z < height; z++)
                {
                    if (!floorMask[x, z]) continue;

                    // Двери: коридорная клетка (roomMask < 0), примыкающая к комнате.
                    // Ставим только в тупиковых клетках коридора (<= 2 соседей-полов),
                    // чтобы не плодить двери вдоль длинной стены комнаты.
                    if (roomMask[x, z] < 0)
                    {
                        int floorNeighbors = 0;
                        for (int k = 0; k < 4; k++)
                        {
                            int nx = x + Dirs[k].x;
                            int nz = z + Dirs[k].y;
                            if (InBounds(nx, nz) && floorMask[nx, nz]) floorNeighbors++;
                        }
                        if (floorNeighbors <= 2)
                        {
                            for (int k = 0; k < 4; k++)
                            {
                                int nx = x + Dirs[k].x;
                                int nz = z + Dirs[k].y;
                                if (!InBounds(nx, nz) || !floorMask[nx, nz] || roomMask[nx, nz] < 0) continue;

                                Vector3 pos = EdgeMidpoint(x, z, Dirs[k]);
                                Quaternion rot = EdgeRotation(Dirs[k]);

                                // Иногда вместо двери — полурешётка: 1 м прутьев + 1 м свободного прохода.
                                if (barsAccessChance > 0f && catalog.HasAny(DungeonCategory.WallBars) &&
                                    rng.NextDouble() < barsAccessChance)
                                {
                                    SpawnFiltered(DungeonCategory.WallBars, pos, rot,
                                        delegate(DungeonKitEntry e) { return e.prefab != null && e.prefab.name.Contains("_V03"); });
                                    continue;
                                }

                                if (rng.NextDouble() > doorChance) continue;
                                Spawn(DungeonCategory.WallDoor, pos, rot);
                                if (spawnDoorLeaf)
                                {
                                    // Pivot полотна — правый нижний угол (локальный +X).
                                    // Смещаем pivot на правую кромку проёма, чтобы полотно встало по центру.
                                    Vector3 leafPos = pos + rot * new Vector3(0.5f, 0f, 0f);
                                    Spawn(DungeonCategory.DoorLeaf, leafPos, rot);
                                }
                            }
                        }
                    }

                    int boundaryCount = 0;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + Dirs[k].x;
                        int nz = z + Dirs[k].y;
                        if (!InBounds(nx, nz) || !floorMask[nx, nz]) boundaryCount++;
                    }

                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + Dirs[k].x;
                        int nz = z + Dirs[k].y;
                        bool external = !InBounds(nx, nz) || !floorMask[nx, nz];
                        if (!external) continue;

                        // Проём входа из стартовой комнаты: южная грань входной клетки остаётся открытой.
                        if (connectStartRoom && x == GetEntranceCellX() && z == 0 &&
                            Dirs[k].x == 0 && Dirs[k].y == -1)
                        {
                            continue;
                        }

                        Vector3 pos = EdgeMidpoint(x, z, Dirs[k]);
                        Quaternion rot = EdgeRotation(Dirs[k]);

                        DungeonCategory cat = DungeonCategory.WallStraight;
                        if (boundaryCount == 1)
                        {
                            double roll = rng.NextDouble();
                            if (roll < barsChance && catalog.HasAny(DungeonCategory.WallBars))
                                cat = DungeonCategory.WallBars;
                            else if (roll < barsChance + windowChance && catalog.HasAny(DungeonCategory.WallWindow))
                                cat = DungeonCategory.WallWindow;
                            else if (roll < barsChance + windowChance + halfWallChance && catalog.HasAny(DungeonCategory.WallHalf))
                                cat = DungeonCategory.WallHalf;
                        }

                        wallKinds[EdgeKey(x, z, k)] = cat;

                        if (cat == DungeonCategory.WallBars)
                        {
                            // Полурешётка V03 (проход) на внешней границе не используется.
                            SpawnFiltered(cat, pos, rot,
                                delegate(DungeonKitEntry e) { return e.prefab != null && !e.prefab.name.Contains("_V03"); });
                        }
                        else
                        {
                            Spawn(cat, pos, rot);
                        }
                    }
                }
            }
        }

        private void PlaceColumns()
        {
            if (!catalog.HasAny(DungeonCategory.Column)) return;

            int entranceX = connectStartRoom ? GetEntranceCellX() : -10;
            for (int ix = 0; ix <= width; ix++)
            {
                for (int iz = 0; iz <= height; iz++)
                {
                    // Не ставим колонны в углах проёма входа из стартовой комнаты.
                    if (connectStartRoom && iz == 0 && (ix == entranceX || ix == entranceX + 1))
                        continue;

                    int count = 0;
                    for (int ox = -1; ox <= 0; ox++)
                    {
                        for (int oz = -1; oz <= 0; oz++)
                        {
                            int cx = ix + ox;
                            int cz = iz + oz;
                            if (cx >= 0 && cx < width && cz >= 0 && cz < height && floorMask[cx, cz])
                                count++;
                        }
                    }
                    if (count >= 1 && count <= 3)
                    {
                        Vector3 pos = new Vector3(ix * cellSize, 0f, iz * cellSize);
                        Spawn(DungeonCategory.Column, pos, Quaternion.identity);
                    }
                }
            }
        }

        private void PlaceCeilings()
        {
            if (!addCeiling) return;
            if (!catalog.HasAny(DungeonCategory.Ceiling)) return;

            for (int x = 0; x < width; x++)
            {
                for (int z = 0; z < height; z++)
                {
                    if (!floorMask[x, z]) continue;
                    Vector3 pos = CellCenter(x, z) + new Vector3(0f, wallHeight, 0f);
                    Spawn(DungeonCategory.Ceiling, pos, Quaternion.identity);
                }
            }
        }

        // ------------------------------------------------------------------
        // Головоломки и финальная комната
        // ------------------------------------------------------------------

        private int[,] BuildFloorDistances(int startX, int startZ)
        {
            int[,] dist = new int[width, height];
            for (int x = 0; x < width; x++)
                for (int z = 0; z < height; z++)
                    dist[x, z] = -1;

            if (!InBounds(startX, startZ) || !floorMask[startX, startZ]) return dist;

            var queue = new Queue<Vector2Int>();
            dist[startX, startZ] = 0;
            queue.Enqueue(new Vector2Int(startX, startZ));

            while (queue.Count > 0)
            {
                Vector2Int c = queue.Dequeue();
                for (int k = 0; k < 4; k++)
                {
                    int nx = c.x + Dirs[k].x;
                    int nz = c.y + Dirs[k].y;
                    if (!InBounds(nx, nz) || !floorMask[nx, nz]) continue;
                    if (dist[nx, nz] >= 0) continue;
                    dist[nx, nz] = dist[c.x, c.y] + 1;
                    queue.Enqueue(new Vector2Int(nx, nz));
                }
            }
            return dist;
        }

        private bool TryTakeRoomCell(RectInt room, out Vector3 pos)
        {
            pos = Vector3.zero;
            for (int ix = room.x; ix < room.x + room.width; ix++)
            {
                for (int iz = room.y; iz < room.y + room.height; iz++)
                {
                    if (!InBounds(ix, iz)) continue;
                    if (!floorMask[ix, iz] || occupiedMask[ix, iz]) continue;
                    occupiedMask[ix, iz] = true;
                    pos = CellCenter(ix, iz);
                    return true;
                }
            }
            return false;
        }

        private int PickPuzzleRoom(List<int> candidates, int excludeA, int excludeB, int excludeC)
        {
            var pool = new List<int>();
            for (int i = 0; i < candidates.Count; i++)
            {
                int r = candidates[i];
                if (r == excludeA || r == excludeB || r == excludeC) continue;
                pool.Add(r);
            }
            if (pool.Count == 0)
            {
                for (int i = 0; i < candidates.Count; i++)
                {
                    int r = candidates[i];
                    if (r == excludeA || r == excludeC) continue;
                    pool.Add(r);
                }
            }
            if (pool.Count == 0) return candidates[0];
            return pool[rng.Next(pool.Count)];
        }

        private GameObject InstantiateResource(string resourcePath, string name, Vector3 pos, Quaternion rot)
        {
            GameObject prefab = Resources.Load<GameObject>(resourcePath);
            if (prefab == null)
            {
                Debug.LogWarning("[DungeonKit] Не найден префаб Resources/" + resourcePath);
                return null;
            }

            GameObject go = Instantiate(prefab, generatedRoot, false);
            go.name = name;
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = Vector3.one;
            return go;
        }

        private void PlacePuzzlesAndFinalRoom()
        {
            if (rooms == null || rooms.Count == 0) return;
            if (generatedRoot == null) return;

            int ex = GetEntranceCellX();
            int sx = ex;
            int sz = 0;
            if (!InBounds(sx, sz) || !floorMask[sx, sz])
            {
                Vector2Int c0 = RoomCenter(rooms[0]);
                sx = c0.x;
                sz = c0.y;
            }

            int[,] dist = BuildFloorDistances(sx, sz);
            int finalRoom = 0;
            int bestDist = -1;
            for (int r = 0; r < rooms.Count; r++)
            {
                Vector2Int c = RoomCenter(rooms[r]);
                int d = InBounds(c.x, c.y) ? dist[c.x, c.y] : -1;
                if (d > bestDist)
                {
                    bestDist = d;
                    finalRoom = r;
                }
            }

            // Финальная комната и алтарь.
            Vector2Int fc = RoomCenter(rooms[finalRoom]);
            Vector3 altarPos = CellCenter(fc.x, fc.y);
            if (InBounds(fc.x, fc.y)) occupiedMask[fc.x, fc.y] = true;
            InstantiateResource("Dungeon/FinalAltar", "FinalAltar", altarPos, Quaternion.identity);

            var candidates = new List<int>();
            for (int r = 0; r < rooms.Count; r++)
                if (r != finalRoom) candidates.Add(r);
            if (candidates.Count == 0) candidates.Add(finalRoom);
            for (int i = candidates.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                int tmp = candidates[i];
                candidates[i] = candidates[j];
                candidates[j] = tmp;
            }

            int leverRoom = candidates[0];
            int[] order = DungeonRunState.GetLeverOrder(actualSeed);

            GameObject seqGo = new GameObject("Puzzle_LeverRoom");
            seqGo.transform.SetParent(generatedRoot, false);
            DungeonPuzzleSequence sequence = seqGo.AddComponent<DungeonPuzzleSequence>();
            var levers = new List<DungeonPuzzleLever>();
            for (int i = 0; i < 3; i++)
            {
                Vector3 pos;
                if (!TryTakeRoomCell(rooms[leverRoom], out pos)) break;
                GameObject leverGo = InstantiateResource("Dungeon/PuzzleLever", "Puzzle_Lever_" + (i + 1),
                    pos, Quaternion.identity);
                if (leverGo == null) break;
                DungeonPuzzleLever lever = leverGo.GetComponent<DungeonPuzzleLever>();
                if (lever == null) continue;
                lever.leverIndex = i + 1;
                levers.Add(lever);
            }

            Vector3 cluePos;
            if (!TryTakeRoomCell(rooms[leverRoom], out cluePos))
            {
                Vector2Int rc = RoomCenter(rooms[leverRoom]);
                cluePos = CellCenter(rc.x, rc.y);
            }
            GameObject clueGo = InstantiateResource("Dungeon/PuzzleClue", "Puzzle_Clue", cluePos, Quaternion.identity);
            if (clueGo != null)
            {
                DungeonPuzzleClue clue = clueGo.GetComponent<DungeonPuzzleClue>();
                if (clue != null) clue.SetOrder(order);
            }

            sequence.Configure(levers.ToArray(), order);

            // Две печати в случайных не-финальных комнатах.
            int sealRoom0 = PickPuzzleRoom(candidates, leverRoom, finalRoom, -1);
            int sealRoom1 = PickPuzzleRoom(candidates, leverRoom, finalRoom, sealRoom0);
            for (int i = 0; i < 2; i++)
            {
                int roomIndex = i == 0 ? sealRoom0 : sealRoom1;
                Vector3 pos;
                if (!TryTakeRoomCell(rooms[roomIndex], out pos))
                {
                    Vector2Int rc = RoomCenter(rooms[roomIndex]);
                    pos = CellCenter(rc.x, rc.y);
                }

                GameObject sealGo = InstantiateResource("Dungeon/PuzzleSeal", "Puzzle_Seal_" + i, pos, Quaternion.identity);
                if (sealGo == null) continue;
                DungeonPuzzleSeal seal = sealGo.GetComponent<DungeonPuzzleSeal>();
                if (seal != null) seal.sealIndex = i;
            }
        }

        // ------------------------------------------------------------------
        // Сундуки, факелы, пропсы
        // ------------------------------------------------------------------
        private bool IsNearCorridor(int x, int z)
        {
            for (int i = 0; i < 4; i++)
            {
                int nx = x + Dirs[i].x;
                int nz = z + Dirs[i].y;
                if (InBounds(nx, nz) && floorMask[nx, nz] && roomMask[nx, nz] < 0) return true;
            }
            return false;
        }

        /// <summary>Свободная клетка комнаты у стены + направление к стене (dx, dz).</summary>
        private bool FindRoomWallCell(RectInt room, int roomId, out int cx, out int cz, out int dx, out int dz)
        {
            cx = cz = dx = dz = 0;
            var candidates = new List<Vector3Int>();
            for (int ix = room.x; ix < room.x + room.width; ix++)
            {
                for (int iz = room.y; iz < room.y + room.height; iz++)
                {
                    if (ix < 0 || ix >= width || iz < 0 || iz >= height) continue;
                    if (roomMask[ix, iz] != roomId || occupiedMask[ix, iz] || IsNearCorridor(ix, iz)) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = ix + Dirs[k].x;
                        int nz = iz + Dirs[k].y;
                        if (!InBounds(nx, nz) || !floorMask[nx, nz])
                            candidates.Add(new Vector3Int(ix, iz, k));
                    }
                }
            }
            if (candidates.Count == 0) return false;
            Vector3Int pick = candidates[rng.Next(candidates.Count)];
            cx = pick.x;
            cz = pick.y;
            dx = Dirs[pick.z].x;
            dz = Dirs[pick.z].y;
            return true;
        }

        private void PlaceChests()
        {
            if (chestRoomChance <= 0f || !catalog.HasAny(DungeonCategory.Chest)) return;

            for (int r = 0; r < rooms.Count; r++)
            {
                if (rng.NextDouble() > chestRoomChance) continue;

                int cx, cz, dx, dz;
                if (!FindRoomWallCell(rooms[r], r, out cx, out cz, out dx, out dz)) continue;

                Vector3 dir = new Vector3(dx, 0f, dz);
                Vector3 center = CellCenter(cx, cz);
                // Задняя стенка сундука у внутренней плоскости стены (0.15 м от линии ребра).
                Vector3 pos = center + dir * (cellSize * 0.5f - 0.15f - 0.34f);
                Quaternion rot = Quaternion.LookRotation(-dir, Vector3.up);

                occupiedMask[cx, cz] = true;
                Spawn(DungeonCategory.Chest, pos, rot);
            }
        }

        private void PlaceTorches()
        {
            if (torchesPerRoom <= 0 || !catalog.HasAny(DungeonCategory.Torch)) return;

            float torchY = Mathf.Max(0.6f, wallHeight - 0.95f);

            for (int r = 0; r < rooms.Count; r++)
            {
                RectInt room = rooms[r];
                var candidates = new List<Vector3Int>();
                for (int ix = room.x; ix < room.x + room.width; ix++)
                {
                    for (int iz = room.y; iz < room.y + room.height; iz++)
                    {
                        if (ix < 0 || ix >= width || iz < 0 || iz >= height) continue;
                        if (roomMask[ix, iz] != r || occupiedMask[ix, iz]) continue;
                        for (int k = 0; k < 4; k++)
                        {
                            int nx = ix + Dirs[k].x;
                            int nz = iz + Dirs[k].y;
                            if (!InBounds(nx, nz) || !floorMask[nx, nz])
                            {
                                // Факелы ставим только на обычные прямые стены:
                                // окна, полу-стены и решётки не подходят.
                                DungeonCategory edgeKind;
                                if (!wallKinds.TryGetValue(EdgeKey(ix, iz, k), out edgeKind) ||
                                    edgeKind != DungeonCategory.WallStraight)
                                    continue;
                                candidates.Add(new Vector3Int(ix, iz, k));
                            }
                        }
                    }
                }
                if (candidates.Count == 0) continue;

                var used = new HashSet<long>();
                int placed = 0;
                int attempts = 0;
                int maxAttempts = Mathf.Min(candidates.Count * 3, 60);
                while (placed < torchesPerRoom && attempts < maxAttempts)
                {
                    attempts++;
                    Vector3Int c = candidates[rng.Next(candidates.Count)];
                    long key = (long)c.x * 1000000L + (long)c.y * 1000L + c.z;
                    if (used.Contains(key)) continue;
                    used.Add(key);

                    Vector3 dir = new Vector3(Dirs[c.z].x, 0f, Dirs[c.z].y);
                    Vector3 pos = CellCenter(c.x, c.y) + dir * (cellSize * 0.5f - 0.16f);
                    pos.y = torchY;
                    Quaternion rot = Quaternion.LookRotation(-dir, Vector3.up);
                    Spawn(DungeonCategory.Torch, pos, rot);
                    placed++;
                }
            }
        }

        private static bool IsSmallProp(string prefabName)
        {
            if (string.IsNullOrEmpty(prefabName)) return false;
            return prefabName.Contains("Bone") || prefabName.Contains("Skull");
        }

        private void PlaceProps()
        {
            if (!catalog.HasAny(DungeonCategory.Prop)) return;

            int minP = Mathf.Max(0, Mathf.Min(propsPerRoom.x, propsPerRoom.y));
            int maxP = Mathf.Max(0, Mathf.Max(propsPerRoom.x, propsPerRoom.y));
            if (maxP <= 0) return;

            for (int r = 0; r < rooms.Count; r++)
            {
                RectInt room = rooms[r];
                int target = rng.Next(minP, maxP + 1);
                if (target <= 0) continue;

                var freeCells = new List<Vector3Int>();
                for (int ix = room.x; ix < room.x + room.width; ix++)
                {
                    for (int iz = room.y; iz < room.y + room.height; iz++)
                    {
                        if (ix < 0 || ix >= width || iz < 0 || iz >= height) continue;
                        if (roomMask[ix, iz] != r || occupiedMask[ix, iz] || IsNearCorridor(ix, iz)) continue;
                        freeCells.Add(new Vector3Int(ix, 0, iz));
                    }
                }

                int placed = 0;
                int attempts = 0;
                while (placed < target && freeCells.Count > 0 && attempts < target * 6)
                {
                    attempts++;
                    int idx = rng.Next(freeCells.Count);
                    Vector3Int cell = freeCells[idx];
                    DungeonKitEntry entry = PickEntry(DungeonCategory.Prop, null);
                    if (entry == null) break;

                    int cx = cell.x;
                    int cz = cell.z;
                    string pname = entry.prefab != null ? entry.prefab.name : "";
                    bool small = IsSmallProp(pname);

                    float jx = ((float)rng.NextDouble() * 2f - 1f) * 0.32f;
                    float jz = ((float)rng.NextDouble() * 2f - 1f) * 0.32f;
                    Vector3 pos = CellCenter(cx, cz) + new Vector3(jx, 0f, jz);

                    Quaternion rot;
                    if (small)
                    {
                        // Маленьким пропсам (кости, череп) — полный случайный разворот
                        // и небольшой наклон, чтобы они не выглядели одинаково.
                        float yaw = (float)rng.NextDouble() * 360f;
                        float tiltX = ((float)rng.NextDouble() * 2f - 1f) * 10f;
                        float tiltZ = ((float)rng.NextDouble() * 2f - 1f) * 10f;
                        rot = Quaternion.Euler(tiltX, yaw, tiltZ);
                        pos.y = 0.015f;
                    }
                    else
                    {
                        int baseYaw = rng.Next(0, 4) * 90;
                        float jitter = ((float)rng.NextDouble() * 2f - 1f) * 8f;
                        rot = Quaternion.Euler(0f, baseYaw + jitter, 0f);
                    }

                    occupiedMask[cx, cz] = true;
                    InstantiateEntry(entry, pos, rot);
                    freeCells.RemoveAt(idx);
                    placed++;
                }
            }
        }

        private Vector3 CellCenter(int x, int z)
        {
            return new Vector3((x + 0.5f) * cellSize, 0f, (z + 0.5f) * cellSize);
        }

        private Vector3 EdgeMidpoint(int x, int z, Vector2Int dir)
        {
            return new Vector3((x + 0.5f + dir.x * 0.5f) * cellSize, 0f,
                               (z + 0.5f + dir.y * 0.5f) * cellSize);
        }

        private static Quaternion EdgeRotation(Vector2Int dir)
        {
            return Quaternion.Euler(0f, dir.x != 0 ? 90f : 0f, 0f);
        }

        // ------------------------------------------------------------------
        // Инстансы и выбор вариантов
        // ------------------------------------------------------------------
        private void EnsureRoot()
        {
            if (generatedRoot != null) return;
            Transform existing = transform.Find("GeneratedDungeon");
            if (existing != null)
            {
                generatedRoot = existing;
                return;
            }
            var go = new GameObject("GeneratedDungeon");
            go.transform.SetParent(transform, false);
            generatedRoot = go.transform;
        }

        private void ClearRoot()
        {
            if (generatedRoot == null) return;
            for (int i = generatedRoot.childCount - 1; i >= 0; i--)
            {
                GameObject child = generatedRoot.GetChild(i).gameObject;
                if (Application.isPlaying) Destroy(child);
                else DestroyImmediate(child);
            }
        }

        private GameObject Spawn(DungeonCategory category, Vector3 pos, Quaternion rot)
        {
            return SpawnFiltered(category, pos, rot, null);
        }

        private GameObject SpawnFiltered(DungeonCategory category, Vector3 pos, Quaternion rot, Predicate<DungeonKitEntry> filter)
        {
            DungeonKitEntry chosen = PickEntry(category, filter);
            if (chosen == null) return null;
            return InstantiateEntry(chosen, pos, rot);
        }

        private DungeonKitEntry PickEntry(DungeonCategory category, Predicate<DungeonKitEntry> filter)
        {
            List<DungeonKitEntry> entries = catalog.GetEntries(category);
            if (filter != null)
            {
                var filtered = new List<DungeonKitEntry>();
                for (int i = 0; i < entries.Count; i++)
                    if (filter(entries[i])) filtered.Add(entries[i]);
                entries = filtered;
            }

            if (entries.Count == 0)
            {
                if (missingWarned.Add(category))
                    Debug.LogWarning("[DungeonKit] В каталоге нет префабов категории " + category);
                return null;
            }

            return Pick(entries, category);
        }

        private GameObject InstantiateEntry(DungeonKitEntry chosen, Vector3 pos, Quaternion rot)
        {
            if (chosen == null || chosen.prefab == null) return null;
            GameObject go = Instantiate(chosen.prefab, generatedRoot, false);
            go.name = chosen.prefab.name;
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = Vector3.one;
            return go;
        }

        private DungeonKitEntry Pick(List<DungeonKitEntry> entries, DungeonCategory category)
        {
            if (entries.Count == 1) return entries[0];

            string lastId;
            lastVariant.TryGetValue(category, out lastId);

            for (int attempt = 0; attempt < 3; attempt++)
            {
                float total = 0f;
                for (int i = 0; i < entries.Count; i++) total += Mathf.Max(0.01f, entries[i].weight);
                double roll = rng.NextDouble() * total;
                DungeonKitEntry pick = entries[entries.Count - 1];
                float acc = 0f;
                for (int i = 0; i < entries.Count; i++)
                {
                    acc += Mathf.Max(0.01f, entries[i].weight);
                    if (roll <= acc)
                    {
                        pick = entries[i];
                        break;
                    }
                }
                if (attempt < 2 && !string.IsNullOrEmpty(lastId) && pick.id == lastId)
                    continue;
                lastVariant[category] = pick.id;
                return pick;
            }
            return entries[0];
        }
    }
}
