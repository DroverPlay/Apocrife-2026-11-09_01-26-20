using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Восстанавливает цвет-множитель палитры у материалов карты после импорта FBX.
/// FBX с подключённой текстурой не сохраняет DiffuseColor как tint (_Color),
/// поэтому экспорт пишет MapBlockout_materials.json, а этот постпроцессор применяет его.
/// </summary>
public class MapBlockoutMaterialPostprocessor : AssetPostprocessor
{
    const string ModelPath = "Assets/MapBlockout/MapBlockout.fbx";
    const string ManifestPath = "Assets/MapBlockout/MapBlockout_materials.json";

    [Serializable]
    class Entry
    {
        public string name;
        public float r;
        public float g;
        public float b;
        public float a;
    }

    [Serializable]
    class Table
    {
        public Entry[] materials;
    }

    void OnPostprocessModel(GameObject root)
    {
        string path = assetPath.Replace('\\', '/');
        if (!string.Equals(path, ModelPath, StringComparison.OrdinalIgnoreCase))
            return;
        if (!File.Exists(ManifestPath))
            return;

        Table table;
        try
        {
            table = JsonUtility.FromJson<Table>(File.ReadAllText(ManifestPath));
        }
        catch (Exception e)
        {
            Debug.LogWarning("[MapBlockout] Не удалось прочитать манифест материалов: " + e.Message);
            return;
        }
        if (table == null || table.materials == null)
            return;

        var colors = new Dictionary<string, Color>();
        foreach (var e in table.materials)
        {
            if (e != null && !string.IsNullOrEmpty(e.name))
                colors[e.name] = new Color(e.r, e.g, e.b, e.a);
        }

        var seen = new HashSet<Material>();
        int applied = 0;
        foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            foreach (var mat in renderer.sharedMaterials)
            {
                if (mat == null || !seen.Add(mat))
                    continue;
                Color c;
                if (!colors.TryGetValue(mat.name, out c))
                    continue;
                if (mat.HasProperty("_Color"))
                    mat.SetColor("_Color", c);
                mat.color = c;
                EditorUtility.SetDirty(mat);
                applied++;
            }
        }
        Debug.Log("[MapBlockout] Применены цвета палитры к материалам: " + applied);
    }
}
