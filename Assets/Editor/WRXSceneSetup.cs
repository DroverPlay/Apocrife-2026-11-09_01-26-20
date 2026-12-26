using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

/// <summary>
/// Разовая настройка связки "персонаж - машина":
///  - WRXCarCamera на камеру персонажа (префаб UniversalCharacter),
///  - кнопка "Тестовая сцена" в ESC-меню сцены Game,
///  - TestScene добавлена в список сцен сборки.
///
/// Ждёт, пока отработает сборка машины (Logs/WRXCarSetup.done).
/// Гайд: Logs/WRXSceneSetup.done
/// </summary>
public static class WRXSceneSetup
{
    const string Version = "v1";
    const string Marker = "Logs/WRXSceneSetup.done";
    const string LogFile = "Logs/WRXSceneSetup.log";
    const string CarSetupMarker = "Logs/WRXCarSetup.done";
    const string CarSetupVersion = "v14";
    const string CharacterPrefab = "Assets/Resources/UniversalCharacter.prefab";
    const string GameScene = "Assets/Scenes/Game.unity";
    const string TestScene = "Assets/Scenes/TestScene.unity";
    const string ButtonName = "GoToTestSceneButton";
    const string ButtonLabel = "Тестовая сцена";

    static readonly StringBuilder Log = new StringBuilder();
    static bool started;

    // Автозапуска на загрузке редактора нет: настройка запускается только вручную
    // через Tools -> WRX -> Scene Setup.
    [MenuItem("Tools/WRX/Scene Setup")]
    public static void RunFromMenu()
    {
        Run();
    }

    static void Tick()
    {
        if (started) return;
        try
        {
            if (File.Exists(Marker) && File.ReadAllText(Marker).Trim() == Version) return;
            if (EditorApplication.isCompiling) return;
            // сначала должна отработать сборка машины
            if (!File.Exists(CarSetupMarker) || File.ReadAllText(CarSetupMarker).Trim() != CarSetupVersion)
            {
                EditorApplication.delayCall += Tick;
                return;
            }
            started = true;
            Run();
        }
        catch (System.Exception e)
        {
            started = true;
            Debug.LogError("[WRXSCENESETUP] " + e);
        }
    }

    static void Run()
    {
        Log.Length = 0;
        string previousScene = EditorSceneManager.GetActiveScene().path;

        AddCarCameraToCharacter();
        AddTravelButton();
        AddSceneToBuildSettings();

        try
        {
            Directory.CreateDirectory("Logs");
            File.WriteAllText(LogFile, Log.ToString());
            File.WriteAllText(Marker, Version);
        }
        catch (System.Exception) { }

        // вернуть редактор на ту сцену, которая была открыта
        if (!string.IsNullOrEmpty(previousScene) && previousScene != GameScene)
        {
            try { EditorSceneManager.OpenScene(previousScene, OpenSceneMode.Single); } catch (System.Exception) { }
        }
        Debug.Log("[WRXSCENESETUP] finished");
    }

    static void Add(string line)
    {
        Log.AppendLine(line);
        Debug.Log("[WRXSCENESETUP] " + line);
    }

    /// <summary>Камера машины живёт на камере персонажа - там и должен быть скрипт.</summary>
    static void AddCarCameraToCharacter()
    {
        var root = PrefabUtility.LoadPrefabContents(CharacterPrefab);
        try
        {
            var cams = root.GetComponentsInChildren<Camera>(true);
            if (cams.Length == 0) { Add("no camera in " + CharacterPrefab); return; }

            var camGo = cams[0].gameObject;
            if (camGo.GetComponent<WRXCarCamera>() == null)
            {
                camGo.AddComponent<WRXCarCamera>();
                Add("WRXCarCamera added to " + CharacterPrefab + " -> " + PathOf(camGo.transform));
            }
            else Add("WRXCarCamera already on " + CharacterPrefab);

            PrefabUtility.SaveAsPrefabAsset(root, CharacterPrefab);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    /// <summary>Кнопка "Тестовая сцена" в ESC-меню игры.</summary>
    static void AddTravelButton()
    {
        var scene = EditorSceneManager.OpenScene(GameScene, OpenSceneMode.Single);
        var esc = UnityEngine.Object.FindObjectOfType<ESCMenu>();
        if (esc == null) { Add("ESCMenu not found in " + GameScene); return; }

        var so = new SerializedObject(esc);
        var prop = so.FindProperty("_menu");
        var menu = prop != null ? prop.objectReferenceValue as GameObject : null;
        if (menu == null) { Add("ESCMenu._menu is empty"); return; }

        // кнопка прошлого прогона
        var old = menu.transform.Find(ButtonName);
        if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);

        var travel = esc.gameObject.GetComponent<WRXSceneTravel>();
        if (travel == null) travel = esc.gameObject.AddComponent<WRXSceneTravel>();

        var template = menu.GetComponentsInChildren<Button>(true).FirstOrDefault(b => b.name == "GoToMenuButton");
        if (template == null) template = menu.GetComponentInChildren<Button>(true);
        if (template == null) { Add("no button to copy in " + menu.name); return; }

        var go = UnityEngine.Object.Instantiate(template.gameObject, menu.transform);
        go.name = ButtonName;
        var btn = go.GetComponent<Button>();
        btn.onClick = new Button.ButtonClickedEvent();
        UnityEventTools.AddPersistentListener(btn.onClick, travel.GoToTestScene);

        var label = go.GetComponentInChildren<TMPro.TextMeshProUGUI>(true);
        if (label != null) label.text = ButtonLabel;
        else Add("no TMP label on the new button");

        // четыре кнопки - раскладываем в две строки
        var grid = menu.GetComponent<GridLayoutGroup>();
        if (grid != null)
        {
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 2;
            Add("BGMenu grid: 2 columns");
        }

        EditorSceneManager.SaveScene(scene);
        Add("button '" + ButtonName + "' ('" + ButtonLabel + "') added to " + menu.name + " -> WRXSceneTravel.GoToTestScene");
    }

    static void AddSceneToBuildSettings()
    {
        var scenes = EditorBuildSettings.scenes.ToList();
        if (scenes.Any(s => s.path == TestScene)) { Add("TestScene already in build settings"); return; }
        scenes.Add(new EditorBuildSettingsScene(TestScene, true));
        EditorBuildSettings.scenes = scenes.ToArray();
        Add("TestScene added to build settings");
    }

    static string PathOf(Transform t)
    {
        var parts = new List<string>();
        while (t != null) { parts.Insert(0, t.name); t = t.parent; }
        return string.Join("/", parts.ToArray());
    }
}
