using System;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Apocrife.Inventory;

namespace Apocrife.Crafting
{
    /// <summary>
    /// Строка одного рецепта: иконка результата, название,
    /// список сырья (есть/нужно), кнопка крафта и полоса прогресса.
    ///
    /// Используется и в окне верстака, и в простом крафте внутри инвентаря -
    /// поэтому не зависит от конкретного окна, а получает обработчик крафта снаружи.
    /// </summary>
    public class CraftingRecipeRow : MonoBehaviour
    {
        public Image icon;
        public TextMeshProUGUI nameLabel;
        public TextMeshProUGUI ingredientsLabel;
        public Button craftButton;
        public TextMeshProUGUI buttonLabel;
        public Image progressFill;
        public GameObject progressRoot;

        public CraftRecipe Recipe { get; private set; }

        private Action<CraftingRecipeRow> _onCraft;

        public void Bind(CraftRecipe recipe, Action<CraftingRecipeRow> onCraft)
        {
            _onCraft = onCraft;
            Recipe = recipe;

            if (nameLabel != null) nameLabel.text = recipe.DisplayName;

            if (icon != null)
            {
                if (recipe.result != null && recipe.result.icon != null)
                {
                    icon.sprite = recipe.result.icon;
                    icon.enabled = true;
                }
                else
                {
                    icon.sprite = null;
                    icon.enabled = false;
                }
            }

            if (craftButton != null)
            {
                craftButton.onClick.RemoveAllListeners();
                craftButton.onClick.AddListener(OnCraftClicked);
            }

            if (buttonLabel != null)
            {
                buttonLabel.text = recipe.craftTime > 0.1f
                    ? string.Format("Крафт {0:0.#}с", recipe.craftTime)
                    : "Крафт";
            }
        }

        private void OnCraftClicked()
        {
            if (_onCraft != null) _onCraft(this);
        }

        /// <summary>Обновить содержимое строки: сырьё, доступность кнопки, прогресс.</summary>
        public void Refresh(bool canCraft, string reason, PlayerInventory inventory)
        {
            if (ingredientsLabel != null)
                ingredientsLabel.text = BuildIngredientsText(inventory);

            // состояние в очереди
            bool running = false;
            bool queued = false;
            float progress = 0f;
            int position = -1;

            CraftingManager manager = CraftingManager.Instance;
            if (manager != null)
                manager.GetRecipeState(Recipe, out running, out queued, out progress, out position);

            if (craftButton != null)
            {
                craftButton.interactable = canCraft && !queued;

                ColorBlock colors = craftButton.colors;
                colors.normalColor = canCraft && !queued ? new Color(0.25f, 0.55f, 0.3f, 1f) : new Color(0.22f, 0.22f, 0.24f, 1f);
                colors.highlightedColor = canCraft && !queued ? new Color(0.32f, 0.68f, 0.38f, 1f) : new Color(0.26f, 0.26f, 0.28f, 1f);
                colors.disabledColor = new Color(0.18f, 0.18f, 0.2f, 1f);
                craftButton.colors = colors;
            }

            if (buttonLabel != null)
            {
                if (running) buttonLabel.text = "Крафт...";
                else if (queued) buttonLabel.text = "В очереди (" + (position + 1) + ")";
                else if (!canCraft && !string.IsNullOrEmpty(reason)) buttonLabel.text = reason;
                else buttonLabel.text = "Скрафтить";
            }

            if (progressRoot != null) progressRoot.SetActive(running);
            if (progressFill != null && running) progressFill.fillAmount = Mathf.Clamp01(progress);
        }

        private void Awake()
        {
            // Список ингредиентов не должен вылезать за кнопку:
            // текст собирается одним абзацем (перенос по словам) и TMP сам подбирает
            // кегль под ширину строки - длинные списки остаются внутри кнопки.
            if (ingredientsLabel == null) return;

            ingredientsLabel.enableAutoSizing = true;
            ingredientsLabel.fontSizeMin = 12f;
            ingredientsLabel.fontSizeMax = 16f;
            ingredientsLabel.overflowMode = TextOverflowModes.Overflow;
            ingredientsLabel.enableWordWrapping = true;
            ingredientsLabel.alignment = TextAlignmentOptions.TopLeft;
        }

        private string BuildIngredientsText(PlayerInventory inventory)
        {
            if (Recipe == null || Recipe.ingredients.Count == 0) return "Без сырья";

            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < Recipe.ingredients.Count; i++)
            {
                CraftIngredient ing = Recipe.ingredients[i];
                if (ing == null || ing.item == null) continue;

                int have = inventory != null ? inventory.CountOf(ing.item) : 0;
                bool enough = have >= ing.count;

                if (sb.Length > 0) sb.Append("  ·  ");
                sb.Append("<color=#");
                sb.Append(enough ? "7DD87D" : "E06A6A");
                sb.Append('>');
                sb.Append(ing.item.DisplayName);
                sb.Append("  ");
                sb.Append(have);
                sb.Append('/');
                sb.Append(ing.count);
                sb.Append("</color>");
            }

            return sb.ToString();
        }
    }
}
