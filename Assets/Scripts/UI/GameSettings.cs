using UnityEngine;

/// <summary>
/// Пользовательские настройки громкости и графики (хранятся в PlayerPrefs).
///
/// Применяются при старте игры и при открытии главного меню, чтобы значения
/// не сбрасывались при переходах между сценами.
/// </summary>
public static class GameSettings
{
    private const string VolumeKey = "settings_volume";
    private const string QualityKey = "settings_quality";
    private const string FullscreenKey = "settings_fullscreen";
    private const string VSyncKey = "settings_vsync";

    public const float DefaultVolume = 0.8f;

    public static float Volume
    {
        get { return Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey, DefaultVolume)); }
    }

    public static int QualityIndex
    {
        get
        {
            int max = Mathf.Max(0, QualitySettings.names.Length - 1);
            return Mathf.Clamp(PlayerPrefs.GetInt(QualityKey, QualitySettings.GetQualityLevel()), 0, max);
        }
    }

    public static bool Fullscreen
    {
        get { return PlayerPrefs.GetInt(FullscreenKey, Screen.fullScreen ? 1 : 0) == 1; }
    }

    public static bool VSync
    {
        get { return PlayerPrefs.GetInt(VSyncKey, QualitySettings.vSyncCount > 0 ? 1 : 0) == 1; }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void ApplyOnStartup()
    {
        ApplyAll();
    }

    public static void ApplyAll()
    {
        ApplyVolume(Volume);
        ApplyQuality(QualityIndex);
        ApplyVSync(VSync);
        ApplyFullscreen(Fullscreen);
    }

    public static void Save()
    {
        PlayerPrefs.Save();
    }

    public static void SetVolume(float value)
    {
        // Сохраняем в память на каждое движение ползунка, на диск — через Save() при закрытии панели.
        value = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat(VolumeKey, value);
        ApplyVolume(value);
    }

    public static void SetQuality(int index)
    {
        if (QualitySettings.names.Length == 0) return;

        index = Mathf.Clamp(index, 0, QualitySettings.names.Length - 1);
        PlayerPrefs.SetInt(QualityKey, index);
        PlayerPrefs.Save();
        ApplyQuality(index);

        // Смена уровня качества сбрасывает VSync к пресету уровня — возвращаем выбор игрока.
        ApplyVSync(VSync);
    }

    public static void SetFullscreen(bool enabled)
    {
        PlayerPrefs.SetInt(FullscreenKey, enabled ? 1 : 0);
        PlayerPrefs.Save();
        ApplyFullscreen(enabled);
    }

    public static void SetVSync(bool enabled)
    {
        PlayerPrefs.SetInt(VSyncKey, enabled ? 1 : 0);
        PlayerPrefs.Save();
        ApplyVSync(enabled);
    }

    private static void ApplyVolume(float value)
    {
        AudioListener.volume = Mathf.Clamp01(value);
    }

    private static void ApplyQuality(int index)
    {
        if (QualitySettings.names.Length == 0) return;
        QualitySettings.SetQualityLevel(Mathf.Clamp(index, 0, QualitySettings.names.Length - 1), false);
    }

    private static void ApplyVSync(bool enabled)
    {
        QualitySettings.vSyncCount = enabled ? 1 : 0;
    }

    private static void ApplyFullscreen(bool enabled)
    {
        // В редакторе не трогаем окно Game view: переключение там работает непредсказуемо.
        if (Application.isEditor) return;

        Screen.fullScreenMode = enabled ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
    }
}
