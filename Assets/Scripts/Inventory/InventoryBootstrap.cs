using UnityEngine;

namespace Apocrife.Inventory
{
    /// <summary>
    /// Автоматически поднимает инвентарь и его UI при старте сцены,
    /// чтобы не нужно было вручную расставлять объекты в сцене.
    /// </summary>
    public static class InventoryBootstrap
    {
        private const string UiPrefabPath = "Inventory/InventoryUI";

        private static bool _initialized;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Init()
        {
            if (_initialized) return;
            if (PlayerInventory.Instance != null) return;

            _initialized = true;

            GameObject system = new GameObject("InventorySystem");
            Object.DontDestroyOnLoad(system);
            system.AddComponent<PlayerInventory>();

            GameObject prefab = Resources.Load<GameObject>(UiPrefabPath);
            if (prefab != null)
            {
                GameObject ui = Object.Instantiate(prefab);
                ui.name = "InventoryUI";
                Object.DontDestroyOnLoad(ui);
            }
            else
            {
                Debug.LogWarning("[Inventory] Не найден префаб UI: Resources/" + UiPrefabPath +
                                 " (сгенерируй через Apocrife > Inventory > Сгенерировать предметы и UI)");
            }
        }
    }
}
