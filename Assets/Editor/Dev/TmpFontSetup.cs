#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using TMPro;

namespace Apocrife.EditorTools
{
    /// <summary>
    /// Чинит отображение кириллицы в TMP.
    ///
    /// Статический ассет LiberationSans SDF содержит только те символы, что были
    /// запечены в атлас при его создании — часть кириллицы там отсутствует.
    /// TMP подставляет вместо отсутствующего глифа символ ▪, которого в атласе тоже нет,
    /// поэтому подпись исчезает целиком.
    ///
    /// Решение: создаём динамический ассет из того же TTF (глифы добавляются на лету)
    /// и прописываем его таблицей fallback для статического. Существующий вид текста
    /// не меняется, недостающие символы подхватываются fallback'ом.
    ///
    /// Важно: атлас и материал динамического ассета обязаны быть сохранены как
    /// sub-assets, иначе после перезагрузки ссылка на текстуру битая и глифы
    /// не добавляются (MissingReferenceException в TMP_FontAsset.TryAddCharacterInternal).
    /// </summary>
    public static class TmpFontSetup
    {
        private const string TtfPath = "Assets/TextMesh Pro/Fonts/LiberationSans.ttf";
        private const string StaticPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";
        private const string DynamicPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF Dynamic.asset";

        public static void Ensure()
        {
            TMP_FontAsset dynamic = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(DynamicPath);
            if (dynamic == null) dynamic = CreateDynamic();
            else RepairDynamic(dynamic);

            if (dynamic == null) return;

            TMP_FontAsset stat = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(StaticPath);
            if (stat == null)
            {
                Debug.LogWarning("[TMP] Не найден статический ассет: " + StaticPath);
                return;
            }

            if (stat.fallbackFontAssetTable == null)
                stat.fallbackFontAssetTable = new List<TMP_FontAsset>();

            if (!stat.fallbackFontAssetTable.Contains(dynamic))
            {
                stat.fallbackFontAssetTable.Add(dynamic);
                EditorUtility.SetDirty(stat);
                AssetDatabase.SaveAssets();
                Debug.Log("[TMP] Динамический шрифт добавлен в fallback-таблицу");
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        private static TMP_FontAsset CreateDynamic()
        {
            Font ttf = AssetDatabase.LoadAssetAtPath<Font>(TtfPath);
            if (ttf == null)
            {
                Debug.LogError("[TMP] Не найден исходный шрифт: " + TtfPath);
                return null;
            }

            // простой overload внутри создаёт ассет в Dynamic-режиме (1024x1024, SDFAA)
            TMP_FontAsset font = TMP_FontAsset.CreateFontAsset(ttf);
            if (font == null)
            {
                Debug.LogError("[TMP] Не удалось создать динамический ассет");
                return null;
            }

            font.name = "LiberationSans SDF Dynamic";
            SetSourceFont(font, ttf);

            AssetDatabase.CreateAsset(font, DynamicPath);

            // Атлас и материал — обязательно sub-assets, иначе ссылка на текстуру
            // теряется при перезагрузке и глифы не добавляются
            if (font.atlasTextures != null && font.atlasTextures.Length > 0 && font.atlasTextures[0] != null)
            {
                font.atlasTextures[0].name = font.name + " Atlas";
                AssetDatabase.AddObjectToAsset(font.atlasTextures[0], font);
            }

            if (font.material != null)
            {
                font.material.name = font.name + " Material";
                AssetDatabase.AddObjectToAsset(font.material, font);
            }

            EditorUtility.SetDirty(font);
            AssetDatabase.SaveAssets();

            Debug.Log("[TMP] Создан динамический ассет: " + DynamicPath);
            return font;
        }

        private static void RepairDynamic(TMP_FontAsset font)
        {
            bool needsRepair = (font.atlasTextures == null || font.atlasTextures.Length == 0 || font.atlasTextures[0] == null);
            if (!needsRepair && font.material != null) return;

            Font ttf = AssetDatabase.LoadAssetAtPath<Font>(TtfPath);
            if (ttf != null) SetSourceFont(font, ttf);

            if (font.atlasTextures != null && font.atlasTextures.Length > 0 && font.atlasTextures[0] != null)
                AssetDatabase.AddObjectToAsset(font.atlasTextures[0], font);

            if (font.material != null)
                AssetDatabase.AddObjectToAsset(font.material, font);

            EditorUtility.SetDirty(font);
            AssetDatabase.SaveAssets();
            Debug.Log("[TMP] Динамический ассет починен (добавлены sub-assets)");
        }

        /// <summary>Прописывает исходный шрифт (поля internal — через SerializedObject).</summary>
        private static void SetSourceFont(TMP_FontAsset font, Font ttf)
        {
            SerializedObject so = new SerializedObject(font);
            SetObjectRef(so, "m_SourceFontFile", ttf);
            SetObjectRef(so, "m_SourceFontFile_EditorRef", ttf);

            SerializedProperty guidProp = so.FindProperty("m_SourceFontFileGUID");
            if (guidProp != null)
                guidProp.stringValue = AssetDatabase.AssetPathToGUID(TtfPath);

            SerializedProperty versionProp = so.FindProperty("m_Version");
            if (versionProp != null)
                versionProp.stringValue = "1.1.0";

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetObjectRef(SerializedObject so, string propertyName, Object value)
        {
            SerializedProperty prop = so.FindProperty(propertyName);
            if (prop == null) return;
            prop.objectReferenceValue = value;
        }
    }
}
#endif
