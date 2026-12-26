using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Photon.Pun;
using Photon.Realtime;
using Apocrife.Inventory;

/// <summary>
/// Состояние онлайн-сессии: выбранный персонаж, ник, локальный игрок, внешность,
/// обмен инвентарём с файлами сохранения.
/// </summary>
public static class OnlineSession
{
    public const string PropNick = "nick";
    public const string PropReady = "ready";
    public const string PropSlot = "slot";
    public const string PropAppearance = "appearance";
    /// <summary>Сцена, в которой сейчас находится игрок (у каждого игрока своя).</summary>
    public const string PropScene = "scene";

    public const int MaxPlayers = 4;

    [Serializable]
    public class AppearanceList
    {
        public List<AppearancePrefEntry> entries = new List<AppearancePrefEntry>();
    }

    /// <summary>Слот персонажа, выбранный игроком для онлайн-игры (1..4; 0 — не выбран).</summary>
    public static int SelectedSlot { get; set; } = 0;

    /// <summary>Хост выбрал «Продолжить мир» при создании комнаты.</summary>
    public static bool HostWantsSavedWorld { get; set; } = false;

    /// <summary>Игрок ушёл из онлайна в CreateCharacter создавать нового персонажа.</summary>
    public static bool CreatingNewCharacter { get; set; } = false;

    /// <summary>Создан новый персонаж, но все 4 слота заняты: ждём выбора слота для замены в онлайн-меню.</summary>
    public static bool PendingCharacterCreate { get; private set; } = false;

    /// <summary>Внешность нового персонажа, ожидающего выбора слота для замены.</summary>
    public static List<AppearancePrefEntry> PendingCharacterAppearance { get; private set; } = new List<AppearancePrefEntry>();

    public static void SetPendingCharacterCreation(List<AppearancePrefEntry> appearance)
    {
        PendingCharacterCreate = true;
        PendingCharacterAppearance = appearance != null
            ? new List<AppearancePrefEntry>(appearance)
            : new List<AppearancePrefEntry>();
    }

    public static void ClearPendingCharacterCreation()
    {
        PendingCharacterCreate = false;
        PendingCharacterAppearance = new List<AppearancePrefEntry>();
    }

    /// <summary>После CreateCharacter нужно открыть онлайн-меню (панель выбора персонажа/комнаты).</summary>
    public static bool OpenOnlineMenuOnSceneLoad { get; set; } = false;

    /// <summary>Сообщение для показа в онлайн-меню (например, «Хост покинул игру»).</summary>
    public static string PendingHostMessage { get; set; } = string.Empty;

    /// <summary>Локальный сетевой игрок текущей сессии.</summary>
    public static NetworkedPlayer LocalPlayer { get; set; }

    public static string Nickname { get; set; } = string.Empty;

    public static List<AppearancePrefEntry> SelectedCharacterAppearance { get; private set; } = new List<AppearancePrefEntry>();

    public static bool IsOnline
    {
        get { return PhotonNetwork.InRoom; }
    }

    public static bool IsHost
    {
        get { return PhotonNetwork.InRoom && PhotonNetwork.IsMasterClient; }
    }

    public static int LocalActor
    {
        get { return PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : 0; }
    }

    /// <summary>Сообщить комнате, в какой сцене находится локальный игрок.</summary>
    public static void SetLocalScene(string sceneName)
    {
        if (!IsOnline || PhotonNetwork.LocalPlayer == null) return;

        sceneName = sceneName ?? string.Empty;
        Player local = PhotonNetwork.LocalPlayer;

        object existing;
        if (local.CustomProperties != null &&
            local.CustomProperties.TryGetValue(PropScene, out existing) &&
            existing is string && (string)existing == sceneName)
        {
            return;
        }

        ExitGames.Client.Photon.Hashtable props = new ExitGames.Client.Photon.Hashtable();
        props[PropScene] = sceneName;
        local.SetCustomProperties(props);
    }

    /// <summary>Сцена, в которой сейчас находится игрок (пусто, если неизвестно).</summary>
    public static string GetPlayerScene(Player player)
    {
        if (player == null) return string.Empty;

        object v;
        if (player.CustomProperties != null &&
            player.CustomProperties.TryGetValue(PropScene, out v) &&
            v is string)
        {
            return (string)v;
        }

        return string.Empty;
    }

    /// <summary>Ник игрока из его CustomProperties (или Photon NickName).</summary>
    public static string GetNick(Player player)
    {
        if (player == null) return string.Empty;

        object v;
        if (player.CustomProperties != null &&
            player.CustomProperties.TryGetValue(PropNick, out v) &&
            v is string && !string.IsNullOrEmpty((string)v))
        {
            return (string)v;
        }

        return player.NickName ?? string.Empty;
    }

    /// <summary>Выбрать сохранённого персонажа из слота: запомнить внешность и применить её к PlayerPrefs.</summary>
    public static void SelectCharacter(int slot)
    {
        SelectedSlot = Mathf.Clamp(slot, 1, GameSaveSystem.SlotCount);
        SelectedCharacterAppearance = new List<AppearancePrefEntry>();

        GameSaveSystem.SaveData data = GameSaveSystem.ReadSlot(SelectedSlot);
        if (data != null && data.appearance != null)
        {
            SelectedCharacterAppearance.AddRange(data.appearance);
            ApplyAppearanceToPlayerPrefs(SelectedCharacterAppearance);
        }

        // Инвентарь принадлежит выбранному персонажу (его слоту):
        // у нового персонажа слот пустой — инвентарь прошлого не переносится.
        ApplySlotInventory(data);
    }

    /// <summary>Записать в рабочее хранилище инвентарь выбранного слота (или пустой для нового персонажа).</summary>
    private static void ApplySlotInventory(GameSaveSystem.SaveData data)
    {
        InventorySaveFile file = (data != null && data.inventory != null)
            ? data.inventory
            : new InventorySaveFile();

        try
        {
            File.WriteAllText(PlayerInventory.SavePath, JsonUtility.ToJson(file, true));
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Online] Не удалось применить инвентарь слота: " + e.Message);
            return;
        }

        if (PlayerInventory.Instance != null)
            PlayerInventory.Instance.LoadFromDisk();
    }

    public static void ClearCharacterSelection()
    {
        SelectedSlot = 0;
        SelectedCharacterAppearance = new List<AppearancePrefEntry>();
    }

    /// <summary>Записать внешность в PlayerPrefs (нужно локальному персонажу до его создания).</summary>
    public static void ApplyAppearanceToPlayerPrefs(List<AppearancePrefEntry> entries)
    {
        if (entries == null) return;

        for (int i = 0; i < entries.Count; i++)
        {
            AppearancePrefEntry e = entries[i];
            if (e == null || string.IsNullOrEmpty(e.key)) continue;
            PlayerPrefs.SetInt(e.key, e.value);
        }

        PlayerPrefs.Save();
    }

    public static string SerializeAppearance(List<AppearancePrefEntry> entries)
    {
        AppearanceList list = new AppearanceList();
        if (entries != null) list.entries = entries;
        return JsonUtility.ToJson(list);
    }

    public static List<AppearancePrefEntry> DeserializeAppearance(string json)
    {
        List<AppearancePrefEntry> result = new List<AppearancePrefEntry>();
        if (string.IsNullOrEmpty(json)) return result;

        try
        {
            AppearanceList list = JsonUtility.FromJson<AppearanceList>(json);
            if (list != null && list.entries != null) result = list.entries;
        }
        catch (Exception)
        {
            // повреждённые данные — пустая внешность
        }

        return result;
    }

    // ---------------------------------------------------------------
    // Инвентарь локального игрока (для сохранения мира хостом)
    // ---------------------------------------------------------------

    public static InventorySaveFile CaptureLocalInventory()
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

    public static void ApplyLocalInventory(InventorySaveFile file)
    {
        if (file == null) return;

        try
        {
            File.WriteAllText(PlayerInventory.SavePath, JsonUtility.ToJson(file, true));
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Online] Не удалось записать инвентарь: " + e.Message);
            return;
        }

        if (PlayerInventory.Instance != null)
            PlayerInventory.Instance.LoadFromDisk();
    }

    public static void SetLocalInputEnabled(bool inputEnabled)
    {
        NetworkedPlayer local = LocalPlayer;
        if (local != null) local.SetInputEnabled(inputEnabled);
    }
}
