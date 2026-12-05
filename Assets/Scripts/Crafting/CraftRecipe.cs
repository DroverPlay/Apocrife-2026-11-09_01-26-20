using System;
using System.Collections.Generic;
using UnityEngine;
using Apocrife.Inventory;

namespace Apocrife.Crafting
{
    /// <summary>Ингредиент рецепта: предмет + количество.</summary>
    [Serializable]
    public class CraftIngredient
    {
        public ItemDefinition item;
        public int count = 1;

        public CraftIngredient() { }

        public CraftIngredient(ItemDefinition def, int amount)
        {
            item = def;
            count = amount;
        }
    }

    /// <summary>
    /// Рецепт крафта. Лежит как ассет в Resources/Crafting/Recipes.
    /// Один рецепт = один результат + список ингредиентов + время крафта.
    /// </summary>
    [CreateAssetMenu(fileName = "NewRecipe", menuName = "Apocrife/Crafting/Recipe", order = 20)]
    public class CraftRecipe : ScriptableObject
    {
        [Header("Идентификация")]
        public string id = "recipe_new";
        public string displayName = "Новый рецепт";

        [TextArea(2, 4)]
        public string description = "";

        [Tooltip("Группа для сортировки в UI крафта (Полуфабрикаты, Детали, Инструменты)")]
        public string category = "Детали";

        [Header("Результат")]
        public ItemDefinition result;
        public int resultAmount = 1;

        [Header("Ингредиенты")]
        public List<CraftIngredient> ingredients = new List<CraftIngredient>();

        [Header("Условия")]
        [Tooltip("Требуется верстак (станция) поблизости")]
        public bool requiresWorkbench = true;

        [Tooltip("Минимальный уровень верстака, на котором можно скрафтить (1..3)")]
        public int requiredStationLevel = 1;

        [Tooltip("По завершении крафта повышает уровень верстака вместо выдачи предмета")]
        public bool upgradesStation = false;

        [Tooltip("Время крафта в секундах")]
        public float craftTime = 3f;

        public string DisplayName => string.IsNullOrEmpty(displayName) ? name : displayName;

        /// <summary>Список требований в формате, который понимает инвентарь.</summary>
        public List<ItemRequirement> BuildRequirements()
        {
            List<ItemRequirement> list = new List<ItemRequirement>();
            for (int i = 0; i < ingredients.Count; i++)
            {
                if (ingredients[i] == null || ingredients[i].item == null) continue;
                list.Add(new ItemRequirement(ingredients[i].item, ingredients[i].count));
            }
            return list;
        }
    }
}
