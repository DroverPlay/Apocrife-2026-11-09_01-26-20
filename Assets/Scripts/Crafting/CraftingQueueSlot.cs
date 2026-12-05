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
        public void Refresh(CraftJob job, bool running)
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

            if (nameLabel != null) nameLabel.text = job.recipe.DisplayName;

            if (statusLabel != null)
            {
                statusLabel.text = running
                    ? string.Format("Крафтится · осталось {0:0.#}с", job.RemainingSeconds)
                    : "В очереди";
            }

            if (progressRoot != null) progressRoot.SetActive(running);
            if (progressFill != null && running) progressFill.fillAmount = Mathf.Clamp01(job.progress);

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
