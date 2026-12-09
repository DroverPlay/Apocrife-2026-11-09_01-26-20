using System;
using System.Collections.Generic;
using UnityEngine;

namespace Apocrife.CarAssembly
{
    /// <summary>
    /// Название предмета по его id - для подсказок интерфейса сборки.
    ///
    /// Зачем: в подсказке "В руках: ..." не должно быть сырых id
    /// ("part_Wheel"). Игрок должен видеть человеческое название.
    ///
    /// Определения предметов лежат в Resources/Items, поэтому их можно
    /// найти по id. Результат кэшируется - обращение к Resources не должно
    /// происходить каждый кадр.
    /// </summary>
    public static class CarAssemblyItemNames
    {
        private static readonly Dictionary<string, string> Cache =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Название предмета по его id. Если предмет не найден - возвращается
        /// сам id (чтобы подсказка не была пустой).
        /// </summary>
        public static string GetDisplayName(string itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return string.Empty;

            string cached;
            if (Cache.TryGetValue(itemId, out cached)) return cached;

            string name = itemId;

            try
            {
                Apocrife.Inventory.ItemDefinition def =
                    Resources.Load<Apocrife.Inventory.ItemDefinition>("Items/" + itemId);

                if (def != null && !string.IsNullOrEmpty(def.displayName))
                    name = def.displayName;
            }
            catch (Exception)
            {
                // если предметы недоступны - показываем id
            }

            Cache[itemId] = name;
            return name;
        }
    }
}
