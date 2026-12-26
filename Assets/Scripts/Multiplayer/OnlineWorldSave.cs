using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Apocrife.Inventory;

/// <summary>Запись игрока в сохранении онлайн-мира.</summary>
[Serializable]
public class OnlinePlayerRecord
{
    public string nick = string.Empty;
    public string sceneName = string.Empty;
    public Vector3 position;
    public Vector3 rotation;
    public InventorySaveFile inventory = new InventorySaveFile();
}

/// <summary>Состояние одного объекта мира (ключ вида "kind:path" в сцене).</summary>
[Serializable]
public class OnlineSceneValue
{
    public string scene = string.Empty;
    public string key = string.Empty;
    public string value = string.Empty;
}

/// <summary>Сид генерации сцены (общий для всех игроков).</summary>
[Serializable]
public class OnlineSceneSeed
{
    public string scene = string.Empty;
    public int seed;
}

/// <summary>Сохранение мира хоста: сцена, позиции и инвентари всех игроков, состояние объектов мира.</summary>
[Serializable]
public class OnlineWorldData
{
    public int version = 2;
    public string sceneName = string.Empty;
    public string savedAtUtc = string.Empty;
    public List<OnlinePlayerRecord> players = new List<OnlinePlayerRecord>();
    public List<OnlineSceneValue> worldState = new List<OnlineSceneValue>();
    public List<OnlineSceneSeed> sceneSeeds = new List<OnlineSceneSeed>();
}

/// <summary>
/// Файл онлайн-мира хоста: online_world_slot_N.json рядом с save_slot_N.json
/// (не затирает офлайн-сохранение слота).
/// </summary>
public static class OnlineWorldSave
{
    private const string FilePrefix = "online_world_slot_";
    private const string FileSuffix = ".json";

    public static string WorldPath(int slot)
    {
        return Path.Combine(Application.persistentDataPath, FilePrefix + slot + FileSuffix);
    }

    public static bool IsValidSlot(int slot)
    {
        return slot >= 1 && slot <= GameSaveSystem.SlotCount;
    }

    public static bool HasWorld(int slot)
    {
        if (!IsValidSlot(slot)) return false;
        try
        {
            return File.Exists(WorldPath(slot));
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static bool Save(int slot, OnlineWorldData data)
    {
        if (!IsValidSlot(slot) || data == null) return false;

        try
        {
            data.savedAtUtc = DateTime.UtcNow.ToString("o", System.Globalization.CultureInfo.InvariantCulture);
            File.WriteAllText(WorldPath(slot), JsonUtility.ToJson(data, true));
            return true;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Online] Не удалось сохранить мир: " + e.Message);
            return false;
        }
    }

    public static OnlineWorldData Load(int slot)
    {
        if (!IsValidSlot(slot)) return null;

        try
        {
            string path = WorldPath(slot);
            if (!File.Exists(path)) return null;

            string json = File.ReadAllText(path);
            if (string.IsNullOrEmpty(json)) return null;

            OnlineWorldData data = JsonUtility.FromJson<OnlineWorldData>(json);
            if (data == null || string.IsNullOrEmpty(data.sceneName)) return null;
            return data;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Online] Не удалось прочитать мир: " + e.Message);
            return null;
        }
    }
}
