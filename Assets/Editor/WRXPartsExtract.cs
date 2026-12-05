using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Разбирает префаб машины на отдельные префабы-детали.
///
/// Правило отбора: деталь считается одной и той же, если отличается только
/// стороной (левый/правый). Имена вида "Door_FL" и "Door_FR" дают один префаб,
/// "Door_RL" и "Door_RR" - другой (префикс F/R в имени различает переднюю и
/// заднюю деталь).
///
/// Текущий префаб машины не меняется: он только читается.
/// Результат: Assets/Car/Subaru2014/parts/*.prefab + parts_manifest.json
/// </summary>
public static class WRXPartsExtract
{
    const string CarPrefab = "Assets/Car/Subaru2014/prefab/WRX_Car2014.prefab";
    const string OutDir = "Assets/Car/Subaru2014/parts";
    const string Manifest = OutDir + "/parts_manifest.json";
    const string LogFile = "Logs/WRXPartsExtract.log";
    const string Marker = "Logs/WRXPartsExtract.done";

    static readonly List<string> Lines = new List<string>();

    static void Say(string s)
    {
        Lines.Add(s);
        Debug.Log("[WRXPARTS] " + s);
    }

    class PartInfo
    {
        public string Prefab;
        public string Element;
        public string Side;
        public int Polygons;
        public string Material;
        public string Mesh;
        public string[] Replaced;
    }

    // сторона: _L/_R, _FL/_FR/_RL/_RR, _L1/_R2, _3L
    static readonly Regex[] SidePatterns = {
        new Regex(@"^([LR])$"),
        new Regex(@"^([LR])(\d+(?:\.\d+)?)$"),
        new Regex(@"^([FRB])([LR])$"),
        new Regex(@"^(\d+(?:\.\d+)?)([LR])$"),
    };

    /// <summary>Имя без указания стороны: "Door_FL" -> "Door_F", "Wheel_RL_Tire" -> "Wheel_R_Tire".</summary>
    static string Normalize(string name)
    {
        var tokens = name.Split('_');
        var sb = new List<string>();
        foreach (var t in tokens)
        {
            string s = t;
            for (int i = 0; i < SidePatterns.Length; i++)
            {
                var m = SidePatterns[i].Match(t);
                if (!m.Success) continue;
                switch (i)
                {
                    case 0: s = "SIDE"; break;
                    case 1: s = "SIDE" + m.Groups[2].Value; break;
                    case 2: s = m.Groups[1].Value + "SIDE"; break;
                    case 3: s = m.Groups[1].Value + "SIDE"; break;
                }
                break;
            }
            sb.Add(s);
        }
        return string.Join("_", sb.ToArray());
    }

    /// <summary>Сторона детали: L, R или пусто (деталь симметричная).</summary>
    static string SideOf(string name)
    {
        foreach (var t in CleanName(name).Split('_'))
        {
            for (int i = 0; i < SidePatterns.Length; i++)
            {
                var m = SidePatterns[i].Match(t);
                if (!m.Success) continue;
                if (i == 0) return m.Groups[1].Value;
                if (i == 1) return m.Groups[1].Value;
                if (i == 2) return m.Groups[2].Value;
                if (i == 3) return m.Groups[2].Value;
            }
        }
        return "";
    }

    static int SideRank(string name)
    {
        var s = SideOf(name);
        if (s == "") return 0;
        if (s == "L") return 1;
        return 2;
    }

    /// <summary>Имя без суффикса копии Blender (Name.001 -> Name).</summary>
    static string CleanName(string name)
    {
        var clean = Regex.Replace(name, @"\.\d{3}$", "");
        return string.IsNullOrEmpty(clean) ? name : clean;
    }

    /// <summary>Копии вида Name.001 уступают место оригиналу.</summary>
    static int CleanRank(string name)
    {
        return name != CleanName(name) ? 1 : 0;
    }

    class Part
    {
        public Mesh Mesh;
        public Material[] Materials;
        public Vector3 LocalScale;
        public Quaternion LocalRotation;
        public int Polys;
        public string Source;
        public string ContentHash;
    }

    /// <summary>Хеш геометрии: одинаковая геометрия = одна и та же деталь.</summary>
    static string ContentHash(Mesh mesh)
    {
        var verts = mesh.vertices;
        var norms = mesh.normals;
        var uv = mesh.uv;
        var tris = mesh.triangles;
        using (var sha = System.Security.Cryptography.SHA256.Create())
        {
            var ms = new MemoryStream();
            var buf = new byte[12];
            void W(float v) { Buffer.BlockCopy(BitConverter.GetBytes(v), 0, buf, 0, 4); ms.Write(buf, 0, 4); }
            foreach (var v in verts) { W(v.x); W(v.y); W(v.z); }
            if (norms != null && norms.Length == verts.Length)
                foreach (var n in norms) { W(n.x); W(n.y); W(n.z); }
            if (uv != null && uv.Length == verts.Length)
                foreach (var t in uv) { W(t.x); W(t.y); }
            foreach (var t in tris) { W(t); }
            return BitConverter.ToString(sha.ComputeHash(ms.ToArray())).Replace("-", "");
        }
    }

    /// <summary>Объединение групп: по геометрии и по паре "лево/право".</summary>
    class UnionFind
    {
        readonly Dictionary<string, string> parent = new Dictionary<string, string>();
        public void Add(string k) { if (!parent.ContainsKey(k)) parent[k] = k; }
        public string Find(string k)
        {
            Add(k);
            while (parent[k] != k) { parent[k] = parent[parent[k]]; k = parent[k]; }
            return k;
        }
        public void Union(string a, string b)
        {
            var ra = Find(a); var rb = Find(b);
            if (ra != rb) parent[rb] = ra;
        }
    }

    [MenuItem("Tools/WRX/Extract Parts")]
    public static void RunFromMenu()
    {
        Run();
    }

    static void Run()
    {
        try
        {
            Lines.Clear();
            Say("=== extracting parts from " + CarPrefab + " ===");

            var root = PrefabUtility.LoadPrefabContents(CarPrefab);
            try
            {
                // LOD1/LOD2 - уменьшенные копии тех же деталей, их не трогаем
                var lod = root.GetComponent<LODGroup>();
                var skip = new HashSet<int>();
                if (lod != null)
                {
                    var lods = lod.GetLODs();
                    for (int i = 1; i < lods.Length; i++)
                    {
                        foreach (var r in lods[i].renderers)
                            if (r != null) skip.Add(r.GetInstanceID());
                    }
                    Say("LOD renderers skipped: " + skip.Count);
                }

                var byKey = new Dictionary<string, List<Part>>();
                var all = new List<Part>();
                var renderers = root.GetComponentsInChildren<MeshRenderer>(true)
                    .Where(r => r != null && !skip.Contains(r.GetInstanceID()))
                    .Where(r => r.GetComponent<MeshFilter>() != null)
                    .Where(r => r.GetComponent<MeshFilter>().sharedMesh != null)
                    .ToList();
                Say("LOD0 renderers: " + renderers.Count);

                foreach (var r in renderers)
                {
                    var mf = r.GetComponent<MeshFilter>();
                    all.Add(new Part
                    {
                        Mesh = mf.sharedMesh,
                        Materials = r.sharedMaterials,
                        LocalScale = r.transform.localScale,
                        LocalRotation = r.transform.localRotation,
                        Polys = mf.sharedMesh.triangles.Length / 3,
                        Source = r.gameObject.name,
                        ContentHash = ContentHash(mf.sharedMesh),
                    });
                }

                // две детали считаются одной, если совпадает геометрия
                // (копии вида Name.001) или если это пара "лево/право"
                var uf = new UnionFind();
                var byContent = new Dictionary<string, string>();
                var bySide = new Dictionary<string, string>();
                int id = 0;
                var nodeOf = new Dictionary<Part, string>();
                foreach (var p in all)
                {
                    string node = "n" + (id++);
                    nodeOf[p] = node;
                    uf.Add(node);
                    if (byContent.TryGetValue(p.ContentHash, out var c)) uf.Union(node, c);
                    else byContent[p.ContentHash] = node;
                    string sk = Normalize(CleanName(p.Mesh.name));
                    if (bySide.TryGetValue(sk, out var s)) uf.Union(node, s);
                    else bySide[sk] = node;
                }
                foreach (var kv in all.GroupBy(p => uf.Find(nodeOf[p])))
                {
                    var list = kv.ToList();
                    // один и тот же меш внутри группы не дублируем
                    var uniq = new List<Part>();
                    foreach (var p in list)
                        if (!uniq.Any(q => q.Mesh == p.Mesh)) uniq.Add(p);
                    byKey[kv.Key] = uniq;
                }

                // папка назначения: чистим содержимое, саму папку не трогаем
                if (!AssetDatabase.IsValidFolder(OutDir))
                {
                    if (!AssetDatabase.IsValidFolder("Assets/Car/Subaru2014"))
                        AssetDatabase.CreateFolder("Assets/Car", "Subaru2014");
                    AssetDatabase.CreateFolder("Assets/Car/Subaru2014", "parts");
                }
                else
                {
                    foreach (var guid in AssetDatabase.FindAssets("", new[] { OutDir }))
                    {
                        var path = AssetDatabase.GUIDToAssetPath(guid);
                        if (!path.EndsWith(".meta")) AssetDatabase.DeleteAsset(path);
                    }
                }

                var manifest = new List<PartInfo>();
                int made = 0;
                foreach (var kv in byKey.OrderBy(k => k.Key))
                {
                    var group = kv.Value;
                    var pick = group.OrderBy(p => CleanRank(p.Mesh.name))
                                    .ThenBy(p => SideRank(p.Mesh.name))
                                    .ThenBy(p => p.Mesh.name, StringComparer.Ordinal)
                                    .ThenByDescending(p => p.Polys)
                                    .First();

                    string baseName = CleanName(pick.Mesh.name);
                    string path = OutDir + "/" + baseName + ".prefab";
                    int n = 1;
                    while (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null)
                        path = OutDir + "/" + baseName + "_" + (++n) + ".prefab";

                    var go = new GameObject(baseName);
                    go.transform.localScale = pick.LocalScale;
                    go.transform.localRotation = pick.LocalRotation;
                    var mf = go.AddComponent<MeshFilter>();
                    mf.sharedMesh = pick.Mesh;
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterials = pick.Materials;
                    PrefabUtility.SaveAsPrefabAsset(go, path);
                    UnityEngine.Object.DestroyImmediate(go);
                    made++;

                    manifest.Add(new PartInfo
                    {
                        Prefab = Path.GetFileName(path),
                        Element = Normalize(CleanName(pick.Mesh.name)),
                        Side = SideOf(baseName),
                        Polygons = pick.Polys,
                        Material = (pick.Materials != null && pick.Materials.Length > 0 && pick.Materials[0] != null)
                                   ? pick.Materials[0].name : "",
                        Mesh = pick.Mesh.name,
                        Replaced = group.Select(p => p.Source).ToArray(),
                    });

                    if (group.Count > 1)
                        Say("merged: " + string.Join(", ", group.Select(p => p.Source).ToArray())
                            + " -> " + Path.GetFileName(path) + " (" + pick.Polys + " polys)");
                }

                Say("parts created: " + made + " (from " + byKey.Count + " groups)");
                WriteManifest(manifest);
                Say("manifest: " + Manifest);

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            Directory.CreateDirectory("Logs");
            File.WriteAllLines(LogFile, Lines);
            File.WriteAllText(Marker, "v1");
            Debug.Log("[WRXPARTS] finished");
        }
        catch (Exception e)
        {
            Say("FATAL: " + e);
            try { Directory.CreateDirectory("Logs"); File.WriteAllLines(LogFile, Lines); } catch { }
            Debug.LogError("[WRXPARTS] " + e);
        }
    }

    static void WriteManifest(List<PartInfo> manifest)
    {
        var json = new StringBuilder();
        json.Append("{\n  \"source\": \"").Append(CarPrefab).Append("\",\n  \"parts\": [\n");
        for (int i = 0; i < manifest.Count; i++)
        {
            var p = manifest[i];
            json.Append("    { \"prefab\": \"").Append(p.Prefab)
                .Append("\", \"element\": \"").Append(p.Element)
                .Append("\", \"side\": \"").Append(p.Side)
                .Append("\", \"polygons\": ").Append(p.Polygons)
                .Append(", \"material\": \"").Append(p.Material)
                .Append("\", \"mesh\": \"").Append(p.Mesh)
                .Append("\", \"replaced\": [");
            for (int j = 0; j < p.Replaced.Length; j++)
            {
                if (j > 0) json.Append(", ");
                json.Append("\"").Append(p.Replaced[j]).Append("\"");
            }
            json.Append("] }");
            if (i < manifest.Count - 1) json.Append(",");
            json.Append("\n");
        }
        json.Append("  ]\n}\n");
        File.WriteAllText(Manifest, json.ToString(), new UTF8Encoding(false));
    }
}
