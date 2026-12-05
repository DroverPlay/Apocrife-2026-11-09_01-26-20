using System.Collections.Generic;
using UnityEngine;

namespace Apocrife.Inventory
{
    /// <summary>
    /// Реестр всех предметов. Загружает ItemDefinition из Resources/Items и даёт быстрый
    /// доступ по id (id используется в JSON-сохранении, поэтому он не должен меняться).
    /// </summary>
    public static class ItemRegistry
    {
        private static ItemDefinition[] _all;
        private static Dictionary<string, ItemDefinition> _byId;
        private static Dictionary<string, ItemDefinition> _byName;

        public static ItemDefinition[] All
        {
            get
            {
                EnsureLoaded();
                return _all;
            }
        }

        public static int Count
        {
            get
            {
                EnsureLoaded();
                return _all.Length;
            }
        }

        private static void EnsureLoaded()
        {
            if (_all != null) return;

            _all = Resources.LoadAll<ItemDefinition>("Items");
            _byId = new Dictionary<string, ItemDefinition>();
            _byName = new Dictionary<string, ItemDefinition>();

            for (int i = 0; i < _all.Length; i++)
            {
                ItemDefinition def = _all[i];
                if (def == null) continue;

                string key = def.SafeId;
                if (!_byId.ContainsKey(key)) _byId.Add(key, def);
                if (!_byName.ContainsKey(def.name)) _byName.Add(def.name, def);
            }
        }

        /// <summary>Найти предмет по id (или по имени ассета, если id не найден).</summary>
        public static ItemDefinition Get(string idOrName)
        {
            if (string.IsNullOrEmpty(idOrName)) return null;
            EnsureLoaded();

            ItemDefinition found;
            if (_byId.TryGetValue(idOrName, out found)) return found;
            if (_byName.TryGetValue(idOrName, out found)) return found;
            return null;
        }

        /// <summary>Сброс кэша (нужно после пересоздания ассетов в редакторе).</summary>
        public static void Reload()
        {
            _all = null;
            _byId = null;
            _byName = null;
        }
    }
}
