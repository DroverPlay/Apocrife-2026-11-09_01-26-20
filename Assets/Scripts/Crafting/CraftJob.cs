using System.Collections.Generic;
using UnityEngine;
using Apocrife.Inventory;

namespace Apocrife.Crafting
{
    /// <summary>
    /// Одно задание в очереди крафта.
    ///
    /// Сырьё списывается при постановке в очередь и возвращается при отмене.
    /// Задания выполняются последовательно: первое в списке крафтится,
    /// остальные ждут своей очереди.
    /// </summary>
    public class CraftJob
    {
        /// <summary>Что крафтим.</summary>
        public CraftRecipe recipe;

        /// <summary>Прогресс 0..1.</summary>
        public float progress;

        /// <summary>Верстак, на котором начат крафт. null - крафт без станции (в инвентаре).</summary>
        public CraftingStation station;

        /// <summary>Списанное сырьё - вернётся при отмене.</summary>
        public readonly List<ItemRequirement> reserved = new List<ItemRequirement>();

        /// <summary>Владелец задания в онлайне (ActorNumber игрока; 0 - локальное/офлайн).</summary>
        public int ownerActor;

        /// <summary>Сетевой идентификатор задания (для синхронизации очереди).</summary>
        public int jobId;

        /// <summary>Сцена и путь станции (для сетевой синхронизации очереди).</summary>
        public string stationScene = string.Empty;
        public string stationPath = string.Empty;

        public CraftJob(CraftRecipe target, CraftingStation at)
        {
            recipe = target;
            station = at;
            progress = 0f;
        }

        /// <summary>Сколько секунд осталось до готовности.</summary>
        public float RemainingSeconds
        {
            get
            {
                if (recipe == null) return 0f;
                float total = Mathf.Max(0.1f, recipe.craftTime);
                return Mathf.Max(0f, total * (1f - Mathf.Clamp01(progress)));
            }
        }
    }
}
