using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Раскладывает префабы-детали по папкам:
///   Передняя подвеска, Задняя подвеска, Стекла, Кузов,
///   Колёса, Выхлоп, Оптика, Днище, Салон.
///
/// Переезд делается через AssetDatabase.MoveAsset, поэтому GUID деталей
/// не меняются и ссылки на них в сценах/префабах остаются рабочими.
/// Результат: parts/parts_index.json (для сборки манифеста).
/// </summary>
public static class WRXPartsOrganize
{
    const string PartsRoot = "Assets/Car/Subaru2014/parts";
    const string IndexFile = PartsRoot + "/parts_index.json";
    const string LogFile = "Logs/WRXPartsOrganize.log";
    const string Marker = "Logs/WRXPartsOrganize.done";

    static readonly List<string> Lines = new List<string>();

    static void Say(string s)
    {
        Lines.Add(s);
        Debug.Log("[WRXPARTORG] " + s);
    }

    static readonly string[] Folders = {
        "Передняя подвеска", "Задняя подвеска", "Стекла", "Кузов",
        "Колёса", "Выхлоп", "Оптика", "Днище", "Салон",
    };

    /// <summary>Папка детали по её имени.</summary>
    static string FolderFor(string name)
    {
        string n = name.ToLowerInvariant();

        if (n.StartsWith("glass_")) return "Стекла";
        if (n.StartsWith("front_")) return "Передняя подвеска";
        if (n.StartsWith("rear_")) return "Задняя подвеска";
        if (n.StartsWith("wheel_")) return "Колёса";
        if (n.StartsWith("exhaust_")) return "Выхлоп";
        if (n.StartsWith("sk_")) return "Салон";
        if (n.StartsWith("fuel_tank") || n == "underbody") return "Днище";
        if (n.StartsWith("headlight") || n.StartsWith("taillight") || n.StartsWith("foglights"))
            return "Оптика";
        // ходовая часть без префикса Front/Rear относится к задней
        if (n.StartsWith("axle_") || n.StartsWith("endlink_") ||
            n.Contains("control_arm") || n.StartsWith("trailing_arm"))
            return "Задняя подвеска";

        return "Кузов";
    }

    [MenuItem("Tools/WRX/Organize Parts")]
    public static void RunFromMenu()
    {
        Run();
    }

    // Автозапуска на загрузке редактора нет: раскладка запускается только вручную
    // через Tools -> WRX -> Organize Parts.
    static void Run()
    {
        try
        {
            Lines.Clear();
            Say("=== organizing parts in " + PartsRoot + " ===");

            if (!AssetDatabase.IsValidFolder(PartsRoot))
            {
                Say("parts folder not found");
                return;
            }

            // создаём папки
            foreach (var f in Folders)
            {
                string path = PartsRoot + "/" + f;
                if (!AssetDatabase.IsValidFolder(path))
                    AssetDatabase.CreateFolder(PartsRoot, f);
            }

            // детали, лежащие прямо в корне parts
            var rootAssets = AssetDatabase.FindAssets("t:Prefab", new[] { PartsRoot })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => p.StartsWith(PartsRoot + "/") && p.Count(c => c == '/') == PartsRoot.Count(c => c == '/') + 1)
                .OrderBy(p => p)
                .ToList();
            Say("prefab in root: " + rootAssets.Count);

            var index = new List<string>();
            foreach (var path in rootAssets)
            {
                string fileName = Path.GetFileNameWithoutExtension(path);
                string folder = FolderFor(fileName);
                string target = PartsRoot + "/" + folder + "/" + Path.GetFileName(path);

                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var mf = prefab != null ? prefab.GetComponentInChildren<MeshFilter>(true) : null;
                var mr = prefab != null ? prefab.GetComponentInChildren<MeshRenderer>(true) : null;
                string mesh = mf != null && mf.sharedMesh != null ? mf.sharedMesh.name : "";
                int polys = (mf != null && mf.sharedMesh != null) ? mf.sharedMesh.triangles.Length / 3 : 0;
                string material = (mr != null && mr.sharedMaterials.Length > 0 && mr.sharedMaterials[0] != null)
                                 ? mr.sharedMaterials[0].name : "";

                string err = AssetDatabase.MoveAsset(path, target);
                if (!string.IsNullOrEmpty(err))
                {
                    Say("MOVE FAILED " + path + " -> " + err);
                    continue;
                }
                Say(fileName + " -> " + folder + (mesh.Length > 0 ? "  (" + mesh + ", " + polys + " polys)" : ""));

                index.Add("    { \"prefab\": \"" + folder + "/" + Path.GetFileName(target)
                    + "\", \"name\": \"" + fileName + "\", \"mesh\": \"" + mesh
                    + "\", \"polygons\": " + polys + ", \"material\": \"" + material
                    + "\", \"folder\": \"" + folder + "\" }");
            }

            var json = new StringBuilder();
            json.Append("{\n  \"parts\": [\n").Append(string.Join(",\n", index.ToArray())).Append("\n  ]\n}\n");
            File.WriteAllText(IndexFile, json.ToString(), new UTF8Encoding(false));
            Say("index: " + IndexFile + " (" + index.Count + ")");

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Directory.CreateDirectory("Logs");
            File.WriteAllLines(LogFile, Lines);
            File.WriteAllText(Marker, "v1");
            Debug.Log("[WRXPARTORG] finished");
        }
        catch (Exception e)
        {
            Say("FATAL: " + e);
            try { Directory.CreateDirectory("Logs"); File.WriteAllLines(LogFile, Lines); } catch { }
            Debug.LogError("[WRXPARTORG] " + e);
        }
    }
}
