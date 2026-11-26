using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// One-shot setup of the Subaru WRX 2014 game asset inside the Apocrife project:
/// import settings, materials, prefabs, colliders, LOD group and the TestScene stand.
/// Runs automatically once (guarded by a marker file), can be re-run from the menu.
/// </summary>
public static class WRXCarSetup
{
    const string Root = "Assets/Car/Subaru2014";
    const string FbxDir = Root + "/fbx";
    const string TexDir = Root + "/textures";
    const string MatDir = Root + "/material";
    const string PrefabDir = Root + "/prefab";
    const string PrevDir = Root + "/preview";
    const string ScriptDir = Root + "/Scripts";
    const string ScenePath = "Assets/Scenes/TestScene.unity";
    const string LogFile = "Logs/WRXCarSetup.log";
    const string Marker = "Logs/WRXCarSetup.done";
    const string Version = "v14";

    static readonly List<string> Lines = new List<string>();
    static bool failed = false;

    static void Say(string s)
    {
        Lines.Add(DateTime.Now.ToString("HH:mm:ss") + "  " + s);
        Debug.Log("[WRXSETUP] " + s);
    }

    // Автозапуска на загрузке редактора нет: сборка запускается только вручную
    // через Tools -> WRX Car -> Run Setup.
    [MenuItem("Tools/WRX Car/Run Setup")]
    public static void RunFromMenu()
    {
        RunGuarded();
    }

    static void RunGuarded()
    {
        try
        {
            Run();
        }
        catch (Exception e)
        {
            failed = true;
            Say("FATAL: " + e);
            Say(e.StackTrace);
            DumpLog();
        }
    }

    static void DumpLog()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogFile));
            File.WriteAllLines(LogFile, Lines);
        }
        catch (Exception) { }
    }

    // ------------------------------------------------------------------ material table

    class MatSpec
    {
        public string Key;
        public string Asset;
        public Color Col;
        public float Metallic;
        public float Smooth;
        public string Albedo;
        public string Normal;
        public bool Cutout;
        public bool Transparent;
        public float Alpha = 1f;
        public int ZWrite = 0;
        public Color Emission = new Color(0f, 0f, 0f, 1f);
        public bool DoubleSided = true;
    }

    static MatSpec[] Specs()
    {
        return new[]
        {
            new MatSpec { Key="CarPaint", Asset="WRX_CarPaint", Col=new Color(0.007f,0.063f,0.254f), Metallic=1f, Smooth=0.50f },
            new MatSpec { Key="chrome", Asset="WRX_Chrome", Col=new Color(0.360f,0.360f,0.360f), Metallic=1f, Smooth=0.80f },
            new MatSpec { Key="gold", Asset="WRX_Gold", Col=new Color(0.558f,0.351f,0.100f), Metallic=1f, Smooth=0.60f },
            new MatSpec { Key="plastic", Asset="WRX_Plastic", Col=new Color(0.017f,0.006f,0.008f), Metallic=0f, Smooth=0.50f },
            new MatSpec { Key="rubber", Asset="WRX_Rubber", Col=new Color(0.010f,0.010f,0.010f), Metallic=0f, Smooth=0.30f },
            new MatSpec { Key="Susp_Alu", Asset="WRX_Susp_Alu", Col=new Color(0.600f,0.612f,0.632f), Metallic=1f, Smooth=0.67f },
            new MatSpec { Key="Susp_BlackMetal", Asset="WRX_Susp_BlackMetal", Col=new Color(0.021f,0.021f,0.024f), Metallic=1f, Smooth=0.42f },
            new MatSpec { Key="Susp_BrakeCaliper", Asset="WRX_Susp_BrakeCaliper", Col=new Color(0.075f,0.078f,0.085f), Metallic=0.45f, Smooth=0.58f },
            new MatSpec { Key="Susp_BrakeDisc", Asset="WRX_Susp_BrakeDisc", Col=new Color(0.380f,0.392f,0.405f), Metallic=1f, Smooth=0.74f },
            new MatSpec { Key="Susp_Piston", Asset="WRX_Susp_Piston", Col=new Color(0.780f,0.790f,0.805f), Metallic=1f, Smooth=0.89f },
            new MatSpec { Key="Susp_Spring", Asset="WRX_Susp_Spring", Col=new Color(0.720f,0.105f,0.030f), Metallic=1f, Smooth=0.76f },
            new MatSpec { Key="HeatShield_Alu", Asset="WRX_HeatShield_Alu", Col=new Color(0.500f,0.510f,0.530f), Metallic=0.88f, Smooth=0.70f },
            new MatSpec { Key="Exhaust_Polished", Asset="WRX_Exhaust_Polished", Col=new Color(0.580f,0.580f,0.600f), Metallic=1f, Smooth=0.87f },
            new MatSpec { Key="Underbody_Steel", Asset="WRX_Underbody_Steel", Col=new Color(0.055f,0.058f,0.062f), Metallic=0.85f, Smooth=0.48f },
            new MatSpec { Key="Underbody_Plastic", Asset="WRX_Underbody_Plastic", Col=new Color(0.020f,0.020f,0.022f), Metallic=0f, Smooth=0.52f },
            new MatSpec { Key="Underbody_Exhaust", Asset="WRX_Underbody_Exhaust", Col=new Color(0.085f,0.082f,0.078f), Metallic=0.90f, Smooth=0.38f },
            new MatSpec { Key="Underbody_FuelTank", Asset="WRX_Underbody_FuelTank", Col=new Color(0.030f,0.030f,0.032f), Metallic=0.10f, Smooth=0.25f },
            new MatSpec { Key="Tinted_Glass", Asset="WRX_Tinted_Glass", Col=new Color(0.220f,0.280f,0.340f), Metallic=0f, Smooth=1.00f, Transparent=true, Alpha=0.45f, ZWrite=1 },
            // lights and mirrors are routed by object name (the FBX shares one "Tinted_Glass" slot with the windows)
            new MatSpec { Key="WRX_HeadlightLens", Asset="WRX_HeadlightLens", Col=new Color(0.420f,0.450f,0.480f), Metallic=0.15f, Smooth=0.92f },
            new MatSpec { Key="WRX_HeadlightBulb", Asset="WRX_HeadlightBulb", Col=new Color(0.850f,0.850f,0.830f), Metallic=0f, Smooth=0.60f, Emission=new Color(1.40f,1.30f,1.00f,1f) },
            new MatSpec { Key="WRX_TaillightLens", Asset="WRX_TaillightLens", Col=new Color(0.260f,0.020f,0.015f), Metallic=0f, Smooth=0.90f, Emission=new Color(0.45f,0.05f,0.03f,1f) },
            new MatSpec { Key="wrx:M_Interior_Max1", Asset="WRX_Interior_Textured", Col=new Color(1f,1f,1f), Metallic=0f, Smooth=0.65f, Albedo="Interior_D.png", Normal="Car_Subaru_ImprezaWRX_2010_Interior_NO.png", Cutout=true },
            new MatSpec { Key="wrxM_Interior_Max1", Asset="WRX_SteeringWheel_Textured", Col=new Color(0.8f,0.8f,0.8f), Metallic=0.63f, Smooth=0.59f, Albedo="Image_11.png", Normal="Image_12.png", Cutout=true },
            new MatSpec { Key="wrxM_Chassis_Max1.002", Asset="WRX_FloorPan_Textured", Col=new Color(0.8f,0.8f,0.8f), Metallic=0.66f, Smooth=0.51f, Albedo="Image_7.002.png", Normal="Image_8.002.png", Cutout=true },
            new MatSpec { Key="wrxM_Engine_Max1.002", Asset="WRX_Engine_Textured", Col=new Color(0.8f,0.8f,0.8f), Metallic=0.71f, Smooth=0.63f, Albedo="Image_9.002.png", Normal="Image_10.003.png", Cutout=true },
            new MatSpec { Key="wrxM_CarPaintNormal_Max1.001", Asset="WRX_EngineBayPaint_Textured", Col=new Color(0.000f,0.059f,0.434f), Metallic=0.59f, Smooth=0.63f, Normal="Image_10.003.png" },
            new MatSpec { Key="wrxM_Opaque_PlasticRoughBlack_Max1.002", Asset="WRX_Console_BlackRough", Col=new Color(0.012f,0.012f,0.012f), Metallic=0.68f, Smooth=0.53f },
            new MatSpec { Key="wrxM_Opaque_PlasticSmoothBlack_Max1.002", Asset="WRX_RoofTrim_Black", Col=new Color(0.009f,0.009f,0.009f), Metallic=0.66f, Smooth=0.76f },
        };
    }

    static readonly string[] NormalMaps = {
        "Car_Subaru_ImprezaWRX_2010_Interior_NO.png", "Image_10.003.png",
        "Image_8.002.png", "Image_12.png"
    };

    // ------------------------------------------------------------------ steps

    static void Run()
    {
        Say("=== WRX setup start ===");
        EnsureFolders();
        ConfigureTextures();
        ConfigureFbx();
        var mats = CreateMaterials();
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var car = BuildCar(mats);
        SavePrefab(car, PrefabDir + "/WRX_Car2014.prefab");
        UnityEngine.Object.DestroyImmediate(car);
        SetupScene(scene);
        EditorSceneManager.SaveScene(scene);
        RenderPreviews();
        Say("=== WRX setup finished, failed=" + failed + " ===");
        DumpLog();
        File.WriteAllText(Marker, Version);
    }

    static void EnsureFolders()
    {
        foreach (var d in new[] { MatDir, PrefabDir, PrevDir, ScriptDir, "Assets/Editor" })
        {
            if (AssetDatabase.IsValidFolder(d)) continue;
            var parent = Path.GetDirectoryName(d).Replace('\\', '/');
            var leaf = Path.GetFileName(d);
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolders();
            AssetDatabase.CreateFolder(parent, leaf);
            Say("folder created: " + d);
        }
    }

    static void ConfigureTextures()
    {
        int n = 0;
        foreach (var file in Directory.GetFiles(TexDir, "*.png"))
        {
            var ap = file.Replace('\\', '/');
            var imp = AssetImporter.GetAtPath(ap) as TextureImporter;
            if (imp == null) continue;
            bool isNormal = NormalMaps.Contains(Path.GetFileName(file));
            var want = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (imp.textureType != want)
            {
                imp.textureType = want;
                imp.SaveAndReimport();
                n++;
            }
        }
        Say("textures configured (normal maps: " + NormalMaps.Length + ", changed: " + n + ")");
    }

    static void ConfigureFbx()
    {
        foreach (var file in Directory.GetFiles(FbxDir, "*.fbx"))
        {
            var ap = file.Replace('\\', '/');
            var imp = AssetImporter.GetAtPath(ap) as ModelImporter;
            if (imp == null) { Say("NO IMPORTER: " + ap); continue; }
            imp.meshCompression = ModelImporterMeshCompression.Medium;
            imp.importAnimation = false;
            imp.importBlendShapes = false;
            imp.preserveHierarchy = true;
            imp.addCollider = false;
            imp.weldVertices = true;
            imp.optimizeMeshPolygons = true;
            imp.optimizeMeshVertices = true;
            imp.indexFormat = ModelImporterIndexFormat.UInt32;
            imp.importNormals = ModelImporterNormals.Import;
            imp.importTangents = ModelImporterTangents.CalculateMikk;
            imp.globalScale = 1f;
            imp.useFileUnits = true;
            imp.bakeAxisConversion = false;
            imp.sortHierarchyByName = false;
            imp.SaveAndReimport();
            Say("fbx configured: " + Path.GetFileName(ap));
        }
        AssetDatabase.Refresh();
    }

    static Texture2D Tex(string file)
    {
        return AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/" + file);
    }

    static Material CreateMaterial(MatSpec spec)
    {
        var path = MatDir + "/" + spec.Asset + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("Standard"));
            AssetDatabase.CreateAsset(m, path);
            Say("material created: " + spec.Asset);
        }
        m.shader = Shader.Find("Standard");
        m.SetColor("_Color", spec.Col);
        m.SetFloat("_Metallic", spec.Metallic);
        m.SetFloat("_Glossiness", spec.Smooth);
        m.SetFloat("_Smoothness", spec.Smooth);
        // car shells are single-sided: without Cull Off the cabin disappears when
        // looked at from the inside (back faces are culled -> see-through body)
        m.SetFloat("_Cull", spec.DoubleSided ? 0f : 2f);

        if (spec.Emission.maxColorComponent > 0.001f)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", spec.Emission);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        else
        {
            m.DisableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", new Color(0f, 0f, 0f, 1f));
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
        }

        if (!string.IsNullOrEmpty(spec.Albedo))
        {
            var t = Tex(spec.Albedo);
            if (t != null) { m.SetTexture("_MainTex", t); Say("  albedo: " + spec.Albedo + " -> " + spec.Asset); }
            else Say("  MISSING albedo " + spec.Albedo);
        }
        if (!string.IsNullOrEmpty(spec.Normal))
        {
            var t = Tex(spec.Normal);
            if (t != null)
            {
                m.SetTexture("_BumpMap", t);
                m.EnableKeyword("_NORMALMAP");
                m.SetFloat("_BumpScale", 1f);
                Say("  normal: " + spec.Normal + " -> " + spec.Asset);
            }
            else Say("  MISSING normal " + spec.Normal);
        }

        if (spec.Transparent)
        {
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_Mode", 3f);
            m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", spec.ZWrite);
            m.DisableKeyword("_ALPHATEST_ON");
            m.EnableKeyword("_ALPHABLEND_ON");
            m.renderQueue = 3000;
            var c = spec.Col; c.a = spec.Alpha;
            m.SetColor("_Color", c);
        }
        else if (spec.Cutout)
        {
            m.SetOverrideTag("RenderType", "TransparentCutout");
            m.SetFloat("_Mode", 1f);
            m.SetFloat("_Cutoff", 0.5f);
            m.SetInt("_SrcBlend", (int)BlendMode.One);
            m.SetInt("_DstBlend", (int)BlendMode.Zero);
            m.SetInt("_ZWrite", 1);
            m.EnableKeyword("_ALPHATEST_ON");
            m.DisableKeyword("_ALPHABLEND_ON");
            m.renderQueue = 2450;
        }
        EditorUtility.SetDirty(m);
        return m;
    }

    static Dictionary<string, Material> CreateMaterials()
    {
        var map = new Dictionary<string, Material>();
        foreach (var spec in Specs())
        {
            try { map[spec.Key] = CreateMaterial(spec); }
            catch (Exception e) { failed = true; Say("material failed " + spec.Asset + ": " + e.Message); }
        }
        AssetDatabase.SaveAssets();
        Say("materials: " + map.Count);
        return map;
    }

    /// <summary>Replace the materials embedded in the FBX with our own assets.</summary>
    static int ApplyMaterials(GameObject root, Dictionary<string, Material> mats)
    {
        int changed = 0;
        foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            var slots = r.sharedMaterials;
            bool touched = false;
            string name = r.gameObject.name;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] == null) continue;
                Material target = RouteByName(name, mats);
                if (target == null && !mats.TryGetValue(slots[i].name, out target)) continue;
                if (target == null) continue;
                slots[i] = target;
                touched = true;
                changed++;
            }
            if (touched) r.sharedMaterials = slots;
        }
        return changed;
    }

    /// <summary>
    /// The FBX uses one "Tinted_Glass" slot for windows, headlight lenses, taillight lenses
    /// and mirror mounts, so the glass material leaks onto the lights. Route those by name.
    /// </summary>
    static Material RouteByName(string name, Dictionary<string, Material> mats)
    {
        Material m;
        if (name.Contains("Glass"))
        {
            if (mats.TryGetValue("Tinted_Glass", out m)) return m;
        }
        else if (name.Contains("Headlight"))
        {
            if (name.Contains("Bulb"))
            {
                if (mats.TryGetValue("WRX_HeadlightBulb", out m)) return m;
            }
            else if (mats.TryGetValue("WRX_HeadlightLens", out m)) return m;
        }
        else if (name.Contains("Taillight"))
        {
            if (mats.TryGetValue("WRX_TaillightLens", out m)) return m;
        }
        else if (name.Contains("Mirror"))
        {
            if (mats.TryGetValue("chrome", out m)) return m;
        }
        return null;
    }

    static GameObject InstantiateFbx(string name, Dictionary<string, Material> mats)
    {
        var go = AssetDatabase.LoadAssetAtPath<GameObject>(FbxDir + "/" + name + ".fbx");
        if (go == null) { Say("MISSING FBX " + name); return null; }
        var inst = PrefabUtility.InstantiatePrefab(go) as GameObject;
        if (inst == null) return null;
        inst.name = name;
        int n = ApplyMaterials(inst, mats);
        Say(name + ": instantiated, materials replaced: " + n);
        return inst;
    }

    static void SavePrefab(GameObject go, string path)
    {
        var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
        Say("prefab saved: " + Path.GetFileName(path) + (prefab != null ? "" : " FAILED"));
    }

    /// <summary>Find a descendant by name, no matter how deep it is nested.</summary>
    static Transform FindDeep(Transform root, string name)
    {
        if (root == null) return null;
        var direct = root.Find(name);
        if (direct != null) return direct;
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            if (t.name == name) return t;
        return null;
    }

    /// <summary>Top-most ancestor of a node inside the given parent.</summary>
    static Transform TopWithin(Transform node, Transform parent)
    {
        var cur = node;
        while (cur != null && cur.parent != null && cur.parent != parent)
            cur = cur.parent;
        return cur;
    }

    static GameObject BuildCar(Dictionary<string, Material> mats)
    {
        var root = new GameObject("WRX_Car2014");
        var parts = new[] { "WRX_Exterior", "WRX_Interior", "WRX_Chassis", "WRX_Wheels" };
        foreach (var p in parts)
        {
            var inst = InstantiateFbx(p, mats);
            if (inst == null) continue;
            inst.transform.SetParent(root.transform, false);
        }

        var wheelsRoot = root.transform.Find("WRX_Wheels");
        var front = new List<WheelCollider>();
        var rear = new List<WheelCollider>();
        var frontMeshes = new List<Transform>();
        var rearMeshes = new List<Transform>();
        var frontOffsets = new List<Vector3>();
        var rearOffsets = new List<Vector3>();
        var frontRotations = new List<Quaternion>();
        var rearRotations = new List<Quaternion>();

        foreach (var tag in new[] { "FL", "FR", "RL", "RR" })
        {
            if (wheelsRoot == null) break;
            // in the current export the tyre and the bolts are children of the rim
            var tire = FindDeep(wheelsRoot, "Wheel_" + tag + "_Tire");
            if (tire == null) { Say("no tire for " + tag); continue; }
            var rim = FindDeep(wheelsRoot, "Wheel_" + tag + "_Rim");
            var bolts = FindDeep(wheelsRoot, "Wheel_" + tag + "_Bolts");

            var pivot = new GameObject("Wheel_" + tag);
            pivot.transform.SetParent(root.transform, false);
            // the tyre may be nested under the rim, so take its position in car space
            pivot.transform.position = tire.position;

            float radius = 0.33f;
            float width = 0.26f;
            var mf = tire.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                var b = mf.sharedMesh.bounds;
                radius = Mathf.Max(0.05f, b.extents.y);
                width = Mathf.Max(0.05f, b.extents.x * 2f);
            }

            // the wheel mesh cannot be re-parented here: it belongs to the FBX prefab
            // instance and Unity refuses to move such nodes. The controller drives the
            // mesh directly from WheelCollider.GetWorldPose instead.
            var wheelTop = TopWithin(tire, wheelsRoot);
            if (wheelTop == null) { Say("no wheel mesh for " + tag); continue; }
            // hub position/rotation inside the mesh root - the rim is dished, so the mesh
            // origin and the hub do not always coincide
            // hub position in the local space of the mesh root and the orientation of the
            // mesh relative to the collider: the rim is dished, so the mesh origin and the
            // hub do not always coincide (at the RR the node is shifted by ~0.08 m)
            Vector3 hubOffset = wheelTop.worldToLocalMatrix.MultiplyPoint3x4(pivot.transform.position);
            Quaternion hubRotation = wheelTop.rotation * Quaternion.Inverse(pivot.transform.rotation);

            var wc = pivot.AddComponent<WheelCollider>();
            wc.radius = radius;
            wc.suspensionDistance = 0.22f;
            wc.mass = 22f;
            wc.forceAppPointDistance = 0.05f;
            wc.wheelDampingRate = 0.3f;
            var spring = wc.suspensionSpring;
            // the ride height is fully defined by targetPosition: the body sits
            // 0.22 * (1 - target) above the design height (measured in the play test).
            // 0.95 -> the car stands 1 cm above the design height and keeps a little
            // travel, 0.5 would lift the whole car 11 cm above the wheels ("floating").
            spring.spring = 65000f;
            spring.damper = 5200f;
            spring.targetPosition = 0.95f;
            wc.suspensionSpring = spring;

            if (tag == "FL" || tag == "FR")
            {
                front.Add(wc);
                frontMeshes.Add(wheelTop);
                frontOffsets.Add(hubOffset);
                frontRotations.Add(hubRotation);
            }
            else
            {
                rear.Add(wc);
                rearMeshes.Add(wheelTop);
                rearOffsets.Add(hubOffset);
                rearRotations.Add(hubRotation);
            }
            Say("wheel " + tag + ": radius " + radius.ToString("0.000") + " pos " + pivot.transform.localPosition
                + " hubLocal " + hubOffset.ToString("0.0000")
                + " mountRot " + hubRotation.eulerAngles.ToString("0.0"));
        }

        var col = new GameObject("BodyCollider");
        col.transform.SetParent(root.transform, false);
        col.transform.localPosition = new Vector3(0f, 0.5f, 0f);
        var box = col.AddComponent<BoxCollider>();
        box.size = new Vector3(1.75f, 0.85f, 4.2f);

        var rb = root.AddComponent<Rigidbody>();
        rb.mass = 1500f;
        rb.drag = 0.05f;
        rb.angularDrag = 0.6f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.centerOfMass = new Vector3(0f, 0.15f, 0.05f);

        var lod0 = new List<Renderer>();
        var wheelsTransform = root.transform.Find("WRX_Wheels");
        foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (wheelsTransform != null && r.transform.IsChildOf(wheelsTransform)) continue;
            lod0.Add(r);
        }

        var lod1Inst = InstantiateFbx("WRX_LOD1", mats);
        var lod2Inst = InstantiateFbx("WRX_LOD2", mats);
        if (lod1Inst != null) lod1Inst.transform.SetParent(root.transform, false);
        if (lod2Inst != null) lod2Inst.transform.SetParent(root.transform, false);

        List<Renderer> lod1 = new List<Renderer>();
        List<Renderer> lod2 = new List<Renderer>();
        if (lod1Inst != null) lod1.AddRange(lod1Inst.GetComponentsInChildren<MeshRenderer>(true));
        if (lod2Inst != null) lod2.AddRange(lod2Inst.GetComponentsInChildren<MeshRenderer>(true));

        var lodGroup = root.AddComponent<LODGroup>();
        lodGroup.SetLODs(new[]
        {
            new LOD(0.60f, lod0.ToArray()),
            new LOD(0.25f, lod1.ToArray()),
            new LOD(0.08f, lod2.ToArray())
        });
        lodGroup.RecalculateBounds();
        Say("LOD0 " + lod0.Count + " / LOD1 " + lod1.Count + " / LOD2 " + lod2.Count);

        var ctrl = root.AddComponent<WRXCarController>();
        ctrl.frontWheels = front.ToArray();
        ctrl.rearWheels = rear.ToArray();
        ctrl.frontMeshes = frontMeshes.ToArray();
        ctrl.rearMeshes = rearMeshes.ToArray();
        ctrl.frontHubOffset = frontOffsets.ToArray();
        ctrl.rearHubOffset = rearOffsets.ToArray();
        ctrl.frontHubRotation = frontRotations.ToArray();
        ctrl.rearHubRotation = rearRotations.ToArray();

        // место водителя и компонент посадки/высадки (F рядом с машиной)
        var seatPoint = new GameObject("DriverSeat");
        seatPoint.transform.SetParent(root.transform, false);
        seatPoint.transform.localPosition = new Vector3(-0.35f, 0.45f, 0.25f);
        var seat = root.AddComponent<WRXCarSeat>();
        seat.seatPoint = seatPoint.transform;
        Say("car seat added (F - enter/exit)");

        return root;
    }

    static void SetupScene(Scene scene)
    {
        foreach (var old in UnityEngine.Object.FindObjectsOfType<GameObject>())
        {
            if (old == null) continue;
            // destroy only root objects: children die with their parent
            if (old.transform.parent != null) continue;
            string n;
            try { n = old.name; } catch (Exception) { continue; }
            if (n == "WRX_Car2014" || n == "WRX_Ground" || n == "SpawnPlayers" ||
                n == "WRX_TestPlayer" ||
                n.StartsWith("WRX_LOD") || n == "WRX_PreviewCam")
                UnityEngine.Object.DestroyImmediate(old);
        }
        // leftover plane not parented to the ground
        foreach (var pl in UnityEngine.Object.FindObjectsOfType<GameObject>())
        {
            if (pl == null) continue;
            if (pl.name != "Plane") continue;
            if (pl.transform.parent != null) continue;
            UnityEngine.Object.DestroyImmediate(pl);
        }

        var ground = new GameObject("WRX_Ground");
        var plane = GameObject.CreatePrimitive(PrimitiveType.Plane);
        plane.name = "Plane";
        plane.transform.SetParent(ground.transform, false);
        ground.transform.position = Vector3.zero;
        ground.transform.localScale = new Vector3(14f, 1f, 14f);
        var gm = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/WRX_TestGround.mat");
        if (gm == null)
        {
            gm = new Material(Shader.Find("Standard"));
            gm.SetColor("_Color", new Color(0.28f, 0.29f, 0.31f));
            gm.SetFloat("_Glossiness", 0.15f);
            gm.SetFloat("_Metallic", 0f);
            AssetDatabase.CreateAsset(gm, MatDir + "/WRX_TestGround.mat");
        }
        plane.GetComponent<MeshRenderer>().sharedMaterial = gm;
        Say("ground created");

        Light sun = null;
        foreach (var l in UnityEngine.Object.FindObjectsOfType<Light>())
            if (l.type == LightType.Directional) { sun = l; break; }
        if (sun == null)
        {
            var go = new GameObject("Directional Light");
            sun = go.AddComponent<Light>();
            sun.type = LightType.Directional;
        }
        sun.transform.rotation = Quaternion.Euler(42f, -35f, 0f);
        sun.intensity = 1.35f;
        sun.color = new Color(1f, 0.97f, 0.92f);
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 0.7f;

        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.52f, 0.58f, 0.70f);
        RenderSettings.ambientEquatorColor = new Color(0.40f, 0.40f, 0.40f);
        RenderSettings.ambientGroundColor = new Color(0.24f, 0.23f, 0.20f);
        RenderSettings.ambientIntensity = 1f;

        Camera cam = null;
        foreach (var c in UnityEngine.Object.FindObjectsOfType<Camera>())
            if (c.name == "Main Camera") { cam = c; break; }
        if (cam == null)
        {
            var cams = UnityEngine.Object.FindObjectsOfType<Camera>();
            if (cams.Length > 0) cam = cams[0];
        }
        if (cam == null)
        {
            // запасная камера сцены: настоящая камера приезжает вместе
            // с персонажем (DontDestroyOnLoad) и помечена MainCamera
            var go = new GameObject("Main Camera");
            cam = go.AddComponent<Camera>();
        }
        if (cam.CompareTag("MainCamera")) cam.tag = "Untagged";
        if (cam.GetComponent<WRXFallbackCamera>() == null) cam.gameObject.AddComponent<WRXFallbackCamera>();
        cam.fieldOfView = 38f;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 500f;
        cam.transform.position = new Vector3(4.6f, 2.3f, 5.2f);
        cam.transform.LookAt(new Vector3(0f, 0.6f, 0f));

        // точка появления персонажа: CharacterSpawner переносит игрока сюда
        var spawn = new GameObject("SpawnPlayers");
        spawn.transform.position = new Vector3(2.4f, 0f, 0.6f);
        spawn.AddComponent<CharacterSpawner>();
        Say("spawn point with CharacterSpawner added");

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/WRX_Car2014.prefab");
        if (prefab == null) { Say("car prefab missing"); return; }
        var instance = PrefabUtility.InstantiatePrefab(prefab) as GameObject;
        if (instance == null) { Say("FAILED to instantiate car prefab"); return; }
        instance.name = "WRX_Car2014";
        float lift = 0.271f;
        var pivot = instance.transform.Find("Wheel_FL");
        if (pivot != null)
        {
            var wc = pivot.GetComponent<WheelCollider>();
            if (wc != null) lift = wc.radius - pivot.localPosition.y;
        }
        instance.transform.position = new Vector3(0f, lift, 0f);
        Say("car placed at y=" + lift.ToString("0.000"));
    }

    static void RenderPreviews()
    {
        var camGo = new GameObject("WRX_PreviewCam");
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.13f, 0.14f, 0.16f);
        cam.fieldOfView = 38f;
        cam.nearClipPlane = 0.05f;
        int w = 1280, h = 720;
        var rt = new RenderTexture(w, h, 24);
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        var shots = new[]
        {
            new { name = "01_three_quarter", pos = new Vector3(4.6f, 2.3f, 5.2f), look = new Vector3(0f, 0.6f, 0f) },
            new { name = "02_side", pos = new Vector3(7.5f, 1.3f, 0f), look = new Vector3(0f, 0.6f, 0f) },
            new { name = "03_front", pos = new Vector3(0f, 1.2f, 7.5f), look = new Vector3(0f, 0.6f, 0f) },
            new { name = "04_rear", pos = new Vector3(0f, 1.4f, -7.5f), look = new Vector3(0f, 0.6f, 0f) },
            new { name = "05_top", pos = new Vector3(0.01f, 9.5f, -0.4f), look = new Vector3(0f, 0.6f, 0f) },
            new { name = "06_interior", pos = new Vector3(-0.30f, 1.18f, -0.60f), look = new Vector3(0.00f, 0.90f, 2.00f) },
        };
        foreach (var s in shots)
        {
            camGo.transform.position = s.pos;
            camGo.transform.LookAt(s.look);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            var bytes = tex.EncodeToPNG();
            var path = PrevDir + "/" + s.name + ".png";
            File.WriteAllBytes(path, bytes);
            Say("preview written: " + path + " (" + (bytes.Length / 1024) + " KB)");
        }
        RenderTexture.active = null;
        cam.targetTexture = null;
        UnityEngine.Object.DestroyImmediate(camGo);
        UnityEngine.Object.DestroyImmediate(rt);
        UnityEngine.Object.DestroyImmediate(tex);
        AssetDatabase.Refresh();
    }
}
