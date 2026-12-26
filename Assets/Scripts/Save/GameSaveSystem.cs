using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using Muryotaisu;
using Apocrife.CarAssembly;
using Apocrife.Inventory;

/// <summary>Значение PlayerPrefs (внешность персонажа: ключи CharCustomizer_*).</summary>
[Serializable]
public class AppearancePrefEntry
{
    public string key;
    public int value;
}

/// <summary>Уровень верстака для сцены (PlayerPrefs: WorkbenchLevel_&lt;сцена&gt;).</summary>
[Serializable]
public class WorkbenchSaveEntry
{
    public string sceneName;
    public int level;
}

/// <summary>Содержимое файла прогресса сборки автомобиля (car_assembly_*.json).</summary>
[Serializable]
public class CarAssemblyFileEntry
{
    public string fileName;
    public string json;
}

/// <summary>
/// Единая система сохранения игры: 4 слота (save_slot_1.json ... save_slot_4.json в persistentDataPath).
///
/// Слот хранит: сцену, позицию и поворот игрока, инвентарь, внешность персонажа,
/// уровни верстаков по сценам и файлы прогресса сборки автомобилей.
///
/// При загрузке слота данные пишутся в родные хранилища систем, а после загрузки сцены
/// синглтоны (инвентарь, внешность) перечитываются — им нужен явный reload, т.к. они DontDestroyOnLoad.
/// </summary>
public static class GameSaveSystem
{
    public const int SlotCount = 4;
    public const int SaveVersion = 1;

    private const string CurrentSlotKey = "save_current_slot";
    private const string WorkbenchKeyPrefix = "WorkbenchLevel_";
    private const string SaveFilePrefix = "save_slot_";
    private const string SaveFileSuffix = ".json";

    [Serializable]
    public class SaveData
    {
        public int version = SaveVersion;
        public string savedAtUtc = string.Empty;
        public string sceneName = string.Empty;
        public Vector3 playerPosition;
        public Vector3 playerRotation;
        public InventorySaveFile inventory = new InventorySaveFile();
        public List<AppearancePrefEntry> appearance = new List<AppearancePrefEntry>();
        public List<WorkbenchSaveEntry> workbenches = new List<WorkbenchSaveEntry>();
        public List<CarAssemblyFileEntry> carAssemblies = new List<CarAssemblyFileEntry>();
    }

    private static bool _reloadPending;
    private static bool _sceneHandlerRegistered;

    /// <summary>Последний выбранный слот (куда пишет автосохранение при выходе в меню / из игры).</summary>
    public static int CurrentSlot
    {
        get { return Mathf.Clamp(PlayerPrefs.GetInt(CurrentSlotKey, 1), 1, SlotCount); }
        set
        {
            PlayerPrefs.SetInt(CurrentSlotKey, Mathf.Clamp(value, 1, SlotCount));
            PlayerPrefs.Save();
        }
    }

    public static string SlotPath(int slot)
    {
        return Path.Combine(Application.persistentDataPath, SaveFilePrefix + slot + SaveFileSuffix);
    }

    public static bool IsValidSlot(int slot)
    {
        return slot >= 1 && slot <= SlotCount;
    }

    public static bool HasSlot(int slot)
    {
        if (!IsValidSlot(slot)) return false;
        try
        {
            return File.Exists(SlotPath(slot));
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static int FindFirstEmptySlot()
    {
        for (int i = 1; i <= SlotCount; i++)
        {
            if (!HasSlot(i)) return i;
        }
        return 0;
    }

    /// <summary>Создать слот для нового персонажа (внешность из CreateCharacter) перед онлайн-игрой.</summary>
    public static bool CreateCharacterSlot(int slot, List<AppearancePrefEntry> appearance)
    {
        if (!IsValidSlot(slot) || HasSlot(slot)) return false;

        return WriteCharacterSlot(slot, appearance);
    }

    /// <summary>Перезаписать слот новым персонажем (когда все 4 слота заняты и игрок выбрал замену).</summary>
    public static bool ReplaceCharacterSlot(int slot, List<AppearancePrefEntry> appearance)
    {
        if (!IsValidSlot(slot)) return false;

        return WriteCharacterSlot(slot, appearance);
    }

    private static bool WriteCharacterSlot(int slot, List<AppearancePrefEntry> appearance)
    {
        try
        {
            SaveData data = new SaveData();
            data.version = SaveVersion;
            data.savedAtUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            data.sceneName = "CreateCharacter";
            data.appearance = appearance != null
                ? new List<AppearancePrefEntry>(appearance)
                : new List<AppearancePrefEntry>();

            File.WriteAllText(SlotPath(slot), JsonUtility.ToJson(data, true));
            return true;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Save] Не удалось создать слот персонажа: " + e.Message);
            return false;
        }
    }

    /// <summary>Короткая подпись слота для панели выбора.</summary>
    public static string GetSlotSummary(int slot)
    {
        SaveData data = ReadSlot(slot);
        if (data == null) return "Слот " + slot + " — пусто";

        string when = data.savedAtUtc;
        DateTime parsed;
        if (DateTime.TryParse(data.savedAtUtc, CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out parsed))
        {
            when = parsed.ToLocalTime().ToString("dd.MM.yyyy HH:mm");
        }

        return "Слот " + slot + " — " + data.sceneName + " · " + when;
    }

    /// <summary>Прочитать слот. Возвращает null, если файла нет или он повреждён.</summary>
    public static SaveData ReadSlot(int slot)
    {
        if (!IsValidSlot(slot)) return null;

        try
        {
            string path = SlotPath(slot);
            if (!File.Exists(path)) return null;

            string json = File.ReadAllText(path);
            if (string.IsNullOrEmpty(json)) return null;

            SaveData data = JsonUtility.FromJson<SaveData>(json);
            if (data == null || string.IsNullOrEmpty(data.sceneName)) return null;
            return data;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Save] Не удалось прочитать слот " + slot + ": " + e.Message);
            return null;
        }
    }

    public static bool CanLoad(SaveData data)
    {
        return data != null && !string.IsNullOrEmpty(data.sceneName) && IsSceneInBuild(data.sceneName);
    }

    /// <summary>Сохранить текущее состояние игры в слот.</summary>
    public static bool SaveGame(int slot)
    {
        if (!IsValidSlot(slot)) slot = CurrentSlot;

        try
        {
            SaveData data = CaptureState();
            string json = JsonUtility.ToJson(data, true);
            File.WriteAllText(SlotPath(slot), json);
            CurrentSlot = slot;
            return true;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Save] Не удалось сохранить в слот " + slot + ": " + e.Message);
            return false;
        }
    }

    /// <summary>Собрать текущее состояние игры в объект сохранения.</summary>
    public static SaveData CaptureState()
    {
        SaveData data = new SaveData();
        data.version = SaveVersion;
        data.savedAtUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
        data.sceneName = SceneManager.GetActiveScene().name;

        Transform player = FindPlayerTransform();
        if (player != null)
        {
            data.playerPosition = player.position;
            data.playerRotation = player.eulerAngles;
        }

        data.inventory = CaptureInventory();
        data.appearance = CaptureAppearance();
        data.workbenches = CaptureWorkbenches();
        data.carAssemblies = CaptureCarAssemblies();
        return data;
    }

    /// <summary>Загрузить слот.</summary>
    public static bool LoadGame(int slot, GameObject characterPrefab = null)
    {
        SaveData data = ReadSlot(slot);
        if (data == null) return false;

        CurrentSlot = slot;
        return LoadFromData(data, characterPrefab);
    }

    /// <summary>
    /// Применить данные слота и загрузить сохранённую сцену.
    /// position/rotation игрока восстанавливает PersistentObject после загрузки сцены.
    /// </summary>
    public static bool LoadFromData(SaveData data, GameObject characterPrefab = null)
    {
        if (!CanLoad(data))
        {
            Debug.LogError("[Save] Невозможно загрузить сохранение: сцена не найдена в Build Settings.");
            return false;
        }

        ApplyInventory(data);
        ApplyAppearance(data);
        ApplyWorkbenches(data);
        ApplyCarAssemblies(data);
        PlayerPrefs.Save();

        ArmReloadSingletonsAfterSceneLoad();

        // 1. Персонаж уже есть в текущей сессии (загрузка из ESC-меню в сцене игры).
        if (PersistentObject.Instance != null)
        {
            PersistentObject.Instance.LoadSceneAt(data.sceneName, data.playerPosition, data.playerRotation);
            return true;
        }

        // 2. Персонажа нет (загрузка из главного меню) — создаём из префаба.
        if (characterPrefab != null)
        {
            GameObject go = UnityEngine.Object.Instantiate(characterPrefab);
            go.name = characterPrefab.name;

            if (PersistentObject.Instance != null)
            {
                PersistentObject.Instance.LoadSceneAt(data.sceneName, data.playerPosition, data.playerRotation);
                return true;
            }
        }

        Debug.LogWarning("[Save] Нет персонажа для восстановления позиции — загружаю только сцену.");
        SceneManager.LoadScene(data.sceneName);
        return true;
    }

    // ---------------------------------------------------------------
    // Снимок состояния
    // ---------------------------------------------------------------

    private static Transform FindPlayerTransform()
    {
        if (OnlineSession.IsOnline && OnlineSession.LocalPlayer != null)
            return OnlineSession.LocalPlayer.transform;

        if (PersistentObject.Instance != null) return PersistentObject.Instance.transform;

        try
        {
            GameObject tagged = GameObject.FindGameObjectWithTag("Player");
            if (tagged != null) return tagged.transform;
        }
        catch (Exception)
        {
            // тег Player может быть не определён в проекте
        }

        MuryotaisuController controller = UnityEngine.Object.FindObjectOfType<MuryotaisuController>();
        if (controller != null) return controller.transform;

        return null;
    }

    private static InventorySaveFile CaptureInventory()
    {
        InventorySaveFile file = new InventorySaveFile();
        file.version = PlayerInventory.SaveVersion;

        PlayerInventory inv = PlayerInventory.Instance;
        if (inv == null) return file;

        ItemStack[] slots = inv.Slots;
        for (int i = 0; i < slots.Length; i++)
        {
            ItemStack s = slots[i];
            if (s == null || s.IsEmpty)
            {
                file.slots.Add(new InventoryStackEntry { id = string.Empty, count = 0 });
                continue;
            }
            file.slots.Add(new InventoryStackEntry { id = s.definition.SafeId, count = s.count });
        }

        ItemStack[] armor = inv.Armor;
        for (int i = 0; i < armor.Length; i++)
        {
            ItemStack s = armor[i];
            if (s == null || s.IsEmpty)
            {
                file.armor.Add(new InventoryStackEntry { id = string.Empty, count = 0 });
                continue;
            }
            file.armor.Add(new InventoryStackEntry { id = s.definition.SafeId, count = s.count });
        }

        return file;
    }

    private static List<AppearancePrefEntry> CaptureAppearance()
    {
        List<AppearancePrefEntry> entries = new List<AppearancePrefEntry>();
        UniversalCharacterMeshCustomizer customizer = UniversalCharacterMeshCustomizer.Instance;
        if (customizer != null)
            customizer.CaptureAppearancePrefs(entries);
        return entries;
    }

    private static List<WorkbenchSaveEntry> CaptureWorkbenches()
    {
        List<WorkbenchSaveEntry> list = new List<WorkbenchSaveEntry>();

        int sceneCount = SceneManager.sceneCountInBuildSettings;
        for (int i = 0; i < sceneCount; i++)
        {
            string sceneName = Path.GetFileNameWithoutExtension(SceneUtility.GetScenePathByBuildIndex(i));
            if (string.IsNullOrEmpty(sceneName)) continue;

            int level = Mathf.Clamp(PlayerPrefs.GetInt(WorkbenchKeyPrefix + sceneName, 1), 1, 3);
            list.Add(new WorkbenchSaveEntry { sceneName = sceneName, level = level });
        }

        return list;
    }

    private static List<CarAssemblyFileEntry> CaptureCarAssemblies()
    {
        // Просим все станции сцены сбросить текущее состояние на диск до чтения файлов.
        CarAssemblyManager[] managers = UnityEngine.Object.FindObjectsOfType<CarAssemblyManager>(true);
        for (int i = 0; i < managers.Length; i++)
        {
            if (managers[i] != null) managers[i].SaveToDisk();
        }

        List<CarAssemblyFileEntry> list = new List<CarAssemblyFileEntry>();
        try
        {
            string dir = Application.persistentDataPath;
            if (!Directory.Exists(dir)) return list;

            string[] files = Directory.GetFiles(dir, CarAssemblySaveSystem.FileNamePrefix + "*.json");
            for (int i = 0; i < files.Length; i++)
            {
                list.Add(new CarAssemblyFileEntry
                {
                    fileName = Path.GetFileName(files[i]),
                    json = File.ReadAllText(files[i])
                });
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Save] Не удалось собрать файлы сборки автомобилей: " + e.Message);
        }

        return list;
    }

    // ---------------------------------------------------------------
    // Применение данных слота
    // ---------------------------------------------------------------

    private static void ApplyInventory(SaveData data)
    {
        try
        {
            InventorySaveFile file = data.inventory ?? new InventorySaveFile();
            File.WriteAllText(PlayerInventory.SavePath, JsonUtility.ToJson(file, true));
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Save] Не удалось записать инвентарь: " + e.Message);
        }
    }

    private static void ApplyAppearance(SaveData data)
    {
        if (data.appearance == null) return;

        for (int i = 0; i < data.appearance.Count; i++)
        {
            AppearancePrefEntry e = data.appearance[i];
            if (e == null || string.IsNullOrEmpty(e.key)) continue;
            PlayerPrefs.SetInt(e.key, e.value);
        }
    }

    private static void ApplyWorkbenches(SaveData data)
    {
        if (data.workbenches == null) return;

        for (int i = 0; i < data.workbenches.Count; i++)
        {
            WorkbenchSaveEntry e = data.workbenches[i];
            if (e == null || string.IsNullOrEmpty(e.sceneName)) continue;
            PlayerPrefs.SetInt(WorkbenchKeyPrefix + e.sceneName, Mathf.Clamp(e.level, 1, 3));
        }
    }

    private static void ApplyCarAssemblies(SaveData data)
    {
        try
        {
            string dir = Application.persistentDataPath;

            // Удаляем текущие файлы станций, чтобы прогресс сборки точно соответствовал слоту.
            if (Directory.Exists(dir))
            {
                string[] existing = Directory.GetFiles(dir, CarAssemblySaveSystem.FileNamePrefix + "*.json");
                for (int i = 0; i < existing.Length; i++) File.Delete(existing[i]);
            }

            if (data.carAssemblies == null) return;

            for (int i = 0; i < data.carAssemblies.Count; i++)
            {
                CarAssemblyFileEntry e = data.carAssemblies[i];
                if (e == null || string.IsNullOrEmpty(e.fileName) || e.json == null) continue;

                string fileName = Path.GetFileName(e.fileName);
                if (!fileName.StartsWith(CarAssemblySaveSystem.FileNamePrefix) ||
                    !fileName.EndsWith(CarAssemblySaveSystem.FileNameSuffix)) continue;

                File.WriteAllText(Path.Combine(dir, fileName), e.json);
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Save] Не удалось восстановить файлы сборки автомобилей: " + e.Message);
        }
    }

    // ---------------------------------------------------------------
    // Перечитывание синглтонов после загрузки сцены
    // ---------------------------------------------------------------

    private static void ArmReloadSingletonsAfterSceneLoad()
    {
        _reloadPending = true;

        if (!_sceneHandlerRegistered)
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            _sceneHandlerRegistered = true;
        }
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!_reloadPending) return;
        _reloadPending = false;

        if (PlayerInventory.Instance != null)
            PlayerInventory.Instance.LoadFromDisk();

        if (UniversalCharacterMeshCustomizer.Instance != null)
            UniversalCharacterMeshCustomizer.Instance.LoadCharacter();
    }

    private static bool IsSceneInBuild(string sceneName)
    {
        int sceneCount = SceneManager.sceneCountInBuildSettings;
        for (int i = 0; i < sceneCount; i++)
        {
            string name = Path.GetFileNameWithoutExtension(SceneUtility.GetScenePathByBuildIndex(i));
            if (name == sceneName) return true;
        }
        return false;
    }
}
