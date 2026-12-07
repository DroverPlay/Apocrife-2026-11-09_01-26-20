using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Apocrife.EditorTools
{
    /// <summary>
    /// Список предметов, снятых с крафта при переходе на модульные рецепты.
    /// Источник истины - Assets/Editor/Inventory/retired_items.json.
    ///
    /// Что происходит с такими предметами:
    ///  - ассет предмета и его иконка удаляются;
    ///  - 3D-модель (префаб в Assets/Car/Subaru2014/parts) остаётся в проекте;
    ///  - при пересборке предметов они не создаются заново.
    ///
    /// Правку json можно делать руками: после этого нужно вызвать RetiredItems.Reload().
    /// </summary>
    public static class RetiredItems
    {
        private const string JsonPath = "Assets/Editor/Inventory/retired_items.json";

        [System.Serializable]
        private class RetiredList
        {
            public string[] ids = new string[0];
        }

        private static HashSet<string> _cached;

        /// <summary>Все id снятых с крафта предметов.</summary>
        public static HashSet<string> All
        {
            get
            {
                if (_cached == null) _cached = Load();
                return _cached;
            }
        }

        /// <summary>Снят ли предмет с крафта.</summary>
        public static bool Contains(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            return All.Contains(id);
        }

        /// <summary>Перечитать json (после ручной правки файла).</summary>
        public static void Reload()
        {
            _cached = null;
        }

        private static HashSet<string> Load()
        {
            HashSet<string> result = new HashSet<string>();

            if (!File.Exists(JsonPath)) return result;

            try
            {
                string json = File.ReadAllText(JsonPath);
                RetiredList list = JsonUtility.FromJson<RetiredList>(json);
                if (list != null && list.ids != null)
                {
                    for (int i = 0; i < list.ids.Length; i++)
                    {
                        string id = list.ids[i];
                        if (!string.IsNullOrEmpty(id)) result.Add(id);
                    }
                }
            }
            catch (System.Exception e)
            {
                Debug.LogError("[Inventory] Не удалось прочитать " + JsonPath + ": " + e.Message);
            }

            return result;
        }
    }
}
