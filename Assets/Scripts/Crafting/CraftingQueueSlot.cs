using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Apocrife.Crafting
{
    /// <summary>
    /// Один слот очереди крафта в окне верстака.
    /// Показывает, что крафтится сейчас, что ждёт, и позволяет отменить задание.
    /// Количество слотов = уровень верстака.
    /// </summary>
    public class CraftingQueueSlot : MonoBehaviour
    {
        public Image background;
        public TextMeshProUGUI nameLabel;
        public TextMeshProUGUI statusLabel;
        public Image progressFill;
        public GameObject progressRoot;
        public Button cancelButton;

        private CraftingUI _ui;
        private int _index = -1;

        public int Index => _index;

        public void Bind(CraftingUI ui, int index)
        {
            _ui = ui;
            _index = index;

            if (cancelButton != null)
            {
                cancelButton.onClick.RemoveAllListeners();
                cancelButton.onClick.AddListener(OnCancelClicked);
            }
        }

        /// <summary>Обновить содержимое слота по текущему заданию.</summary>
        /// <param name="job">Задание в этом слоте (null - слот свободен).</param>
        /// <param name="running">Крафтится ли это задание прямо сейчас.</param>
        /// <param name="copyNumber">Номер копии среди одинаковых рецептов (1..copyTotal).</param>
        /// <param name="copyTotal">Сколько всего копий такого рецепта стоит в очереди.</param>
        public void Refresh(CraftJob job, bool running, int copyNumber = 1, int copyTotal = 1)
        {
            if (job == null || job.recipe == null)
            {
                if (nameLabel != null) nameLabel.text = "Свободно";
                if (statusLabel != null) statusLabel.text = "";
                if (progressRoot != null) progressRoot.SetActive(false);
                if (cancelButton != null) cancelButton.gameObject.SetActive(false);
                if (background != null) background.color = new Color(0.12f, 0.13f, 0.15f, 0.9f);
                return;
            }

            if (nameLabel != null)
            {
                nameLabel.text = copyTotal > 1
                    ? string.Format("{0}  ×{1}", job.recipe.DisplayName, copyTotal)
                    : job.recipe.DisplayName;
            }

            if (statusLabel != null)
            {
                if (running)
                {
                    statusLabel.text = string.Format("Крафтится · осталось {0:0.#}с", job.RemainingSeconds);
                }
                else if (copyTotal > 1)
                {
                    statusLabel.text = string.Format("В очереди · копия {0} из {1}", copyNumber, copyTotal);
                }
                else
                {
                    statusLabel.text = "В очереди";
                }
            }

            // у каждого слота свой прогресс: у крафтящегося он растёт,
            // у ожидающих пока нулевой
            if (progressRoot != null) progressRoot.SetActive(true);
            if (progressFill != null) progressFill.fillAmount = Mathf.Clamp01(job.progress);

            if (cancelButton != null) cancelButton.gameObject.SetActive(true);

            if (background != null)
            {
                background.color = running
                    ? new Color(0.18f, 0.26f, 0.2f, 0.95f)
                    : new Color(0.15f, 0.16f, 0.19f, 0.95f);
            }
        }

        private void OnCancelClicked()
        {
            if (_ui != null) _ui.CancelQueueSlot(_index);
        }
    }
}
