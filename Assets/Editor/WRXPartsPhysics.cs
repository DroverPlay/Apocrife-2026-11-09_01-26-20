using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Добавляет физику к префабам-деталям: коллайдер и Rigidbody каждому объекту.
///
/// Коллайдер: BoxCollider по габаритам меша (дёшево, стабильно, без cooking).
/// Если USE_CONVEX_MESH = true - вместо бокса ставится выпуклый MeshCollider
/// (точнее по форме, но требует cooking и шумит на сложных мешах).
///
/// Rigidbody: масса считается из реального объёма геометрии (сумма объёмов
/// треугольников) × DENSITY, с ограничением снизу и сверху.
///
/// Отчёты: Logs/WRXPartsPhysics.log + parts/parts_physics.json
/// </summary>
public static class WRXPartsPhysics
{
    const string PartsRoot = "Assets/Car/Subaru2014/parts";
    const string Report = PartsRoot + "/parts_physics.json";
    const string LogFile = "Logs/WRXPartsPhysics.log";
    const string Marker = "Logs/WRXPartsPhysics.done";

    const bool USE_CONVEX_MESH = false;
    const float DENSITY = 1000f;      // кг/м^3 - средняя плотность деталей
    const float MIN_MASS = 0.05f;      // кг
    const float MAX_MASS = 120f;       // кг

    static readonly List<string> Lines = new List<string>();

    static void Say(string s)
    {
        Lines.Add(s);
        Debug.Log("[WRXPHYS] " + s);
    }

    /// <summary>Объём меша в его локальных единицах (знаковая сумма по треугольникам).</summary>
    static float MeshVolume(Mesh mesh)
    {
        var verts = mesh.vertices;
        var tris = mesh.triangles;
        double volume = 0.0;
        for (int i = 0; i < tris.Length; i += 3)
        {
            var a = verts[tris[i]];
            var b = verts[tris[i + 1]];
            var c = verts[tris[i + 2]];
            volume += (Vector3.Dot(a, Vector3.Cross(b, c))) / 6.0;
        }
        return Mathf.Abs((float)volume);
    }

    class PartReport
    {
        public string Prefab;
        public string Folder;
        public int Colliders;
        public float Mass;
        public float VolumeLiters;
        public string ColliderType;
    }

    [MenuItem("Tools/WRX/Add Physics To Parts")]
    public static void RunFromMenu()
    {
        Run();
    }

    static void Run()
    {
        try
        {
            Lines.Clear();
            Say("=== adding physics to parts in " + PartsRoot + " ===");

            var paths = AssetDatabase.FindAssets("t:Prefab", new[] { PartsRoot })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => p.EndsWith(".prefab"))
                .OrderBy(p => p)
                .ToList();
            Say("prefabs found: " + paths.Count);

            var reports = new List<PartReport>();

            foreach (var path in paths)
            {
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    // чистим старое, чтобы скрипт можно было запускать повторно
                    foreach (var rb in root.GetComponentsInChildren<Rigidbody>(true)) UnityEngine.Object.DestroyImmediate(rb);
                    foreach (var col in root.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(col);

                    float volume = 0f;
                    int colliders = 0;

                    foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
                    {
                        var mesh = mf.sharedMesh;
                        if (mesh == null || mesh.vertexCount == 0) continue;

                        var scale = mf.transform.localScale;
                        float vol = MeshVolume(mesh) * Mathf.Abs(scale.x * scale.y * scale.z);
                        volume += vol;

                        if (USE_CONVEX_MESH)
                        {
                            var mc = mf.gameObject.AddComponent<MeshCollider>();
                            mc.sharedMesh = mesh;
                            mc.convex = true;
                        }
                        else
                        {
                            var bc = mf.gameObject.AddComponent<BoxCollider>();
                            bc.center = mesh.bounds.center;
                            bc.size = mesh.bounds.size;
                        }
                        colliders++;
                    }

                    float mass = Mathf.Clamp(volume * DENSITY, MIN_MASS, MAX_MASS);
                    var rbRoot = root.AddComponent<Rigidbody>();
                    rbRoot.mass = mass;
                    rbRoot.interpolation = RigidbodyInterpolation.Interpolate;
                    rbRoot.collisionDetectionMode = CollisionDetectionMode.Discrete;

                    PrefabUtility.SaveAsPrefabAsset(root, path);

                    var folder = path.Substring(PartsRoot.Length + 1);
                    folder = folder.Contains("/") ? folder.Substring(0, folder.LastIndexOf('/')) : "";
                    reports.Add(new PartReport
                    {
                        Prefab = path.Substring(PartsRoot.Length + 1),
                        Folder = folder,
                        Colliders = colliders,
                        Mass = mass,
                        VolumeLiters = volume * 1000f,
                        ColliderType = USE_CONVEX_MESH ? "MeshCollider(convex)" : "BoxCollider",
                    });
                    Say(Path.GetFileName(path) + ": colliders " + colliders
                        + ", volume " + (volume * 1000f).ToString("0.0") + " l"
                        + ", mass " + mass.ToString("0.00") + " kg");
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            WriteReport(reports);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Directory.CreateDirectory("Logs");
            File.WriteAllLines(LogFile, Lines);
            File.WriteAllText(Marker, "v1");
            Debug.Log("[WRXPHYS] finished: " + reports.Count + " parts");
        }
        catch (Exception e)
        {
            Say("FATAL: " + e);
            try { Directory.CreateDirectory("Logs"); File.WriteAllLines(LogFile, Lines); } catch { }
            Debug.LogError("[WRXPHYS] " + e);
        }
    }

    static void WriteReport(List<PartReport> reports)
    {
        var sb = new StringBuilder();
        sb.Append("{\n  \"collider\": \"").Append(USE_CONVEX_MESH ? "MeshCollider(convex)" : "BoxCollider")
          .Append("\",\n  \"density\": ").Append(DENSITY.ToString(CultureInfo.InvariantCulture))
          .Append(",\n  \"parts\": [\n");
        for (int i = 0; i < reports.Count; i++)
        {
            var r = reports[i];
            sb.Append("    { \"prefab\": \"").Append(r.Prefab)
              .Append("\", \"colliders\": ").Append(r.Colliders)
              .Append(", \"volume_l\": ").Append(r.VolumeLiters.ToString("0.0", CultureInfo.InvariantCulture))
              .Append(", \"mass_kg\": ").Append(r.Mass.ToString("0.00", CultureInfo.InvariantCulture))
              .Append(" }");
            if (i < reports.Count - 1) sb.Append(",");
            sb.Append("\n");
        }
        sb.Append("  ]\n}\n");
        File.WriteAllText(Report, sb.ToString(), new UTF8Encoding(false));
        Say("report: " + Report);
    }
}
