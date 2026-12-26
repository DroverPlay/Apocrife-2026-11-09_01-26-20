using UnityEngine;
using Apocrife.Interaction;

namespace Apocrife.Inventory
{
    /// <summary>
    /// Подбираемый предмет в мире.
    ///
    /// Подбор теперь только по нажатию клавиши E, когда предмет попал под прицел.
    /// Если у ItemDefinition нет 3D-префаба, создаётся простой цветной кубик-заглушка.
    /// </summary>
    public class ItemPickup : InteractionTarget
    {
        public ItemDefinition definition;
        public int amount = 1;

        [Tooltip("Сетевой id предмета, выброшенного/созданного во время игры (пусто у предметов из сцены)")]
        public string networkId = "";

        [Tooltip("Визуальный индикатор подсветки (объект с рендерером)")]
        public GameObject highlight;

        public static ItemPickup Spawn(ItemDefinition def, int amount, Vector3 position, Quaternion rotation)
        {
            if (def == null || amount <= 0) return null;

            GameObject go;
            if (def.worldPrefab != null)
            {
                go = Instantiate(def.worldPrefab, position, rotation);
            }
            else
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "Pickup_" + def.SafeId;
                go.transform.position = position;
                go.transform.rotation = rotation;
                go.transform.localScale = Vector3.one * 0.25f;

                Renderer r = go.GetComponent<Renderer>();
                if (r != null)
                {
                    r.sharedMaterial = CreateMaterialFor(def);
                }

                Collider col = go.GetComponent<Collider>();
                if (col != null) col.isTrigger = true;
            }

            // Если у префаба нет коллайдера, луч взаимодействия его не найдёт —
            // добавляем триггер, чтобы выброшенный предмет гарантированно подбирался.
            if (go.GetComponentInChildren<Collider>() == null)
            {
                BoxCollider box = go.AddComponent<BoxCollider>();
                box.isTrigger = true;
            }

            ItemPickup pickup = go.GetComponent<ItemPickup>();
            if (pickup == null) pickup = go.AddComponent<ItemPickup>();

            pickup.definition = def;
            pickup.amount = amount;
            pickup.RefreshLabel();
            return pickup;
        }

        private static Material CreateMaterialFor(ItemDefinition def)
        {
            Color color = Color.gray;
            switch (def.category)
            {
                case ItemCategory.Material: color = new Color(0.6f, 0.6f, 0.65f); break;
                case ItemCategory.Part: color = new Color(0.2f, 0.4f, 0.8f); break;
                case ItemCategory.Armor: color = new Color(0.3f, 0.7f, 0.35f); break;
                case ItemCategory.Tool: color = new Color(0.9f, 0.6f, 0.2f); break;
            }

            Shader shader = Shader.Find("Standard");
            if (shader == null) shader = Shader.Find("Unlit/Color");

            Material mat = new Material(shader);
            mat.color = color;
            return mat;
        }

        public override bool IsAvailable => base.IsAvailable && definition != null;

        public override string Prompt
        {
            get
            {
                string what = definition != null ? definition.DisplayName : "предмет";

                if (interactKey == KeyCode.None) return "Подобрать " + what;
                return "Нажмите " + interactKey.ToString() + " чтобы подобрать " + what;
            }
        }

        /// <summary>Подбор по клавише.</summary>
        public override bool Interact()
        {
            if (OnlineSession.IsOnline)
                return OnlineWorldSync.RequestPickup(this);

            return Collect();
        }

        public override void SetHighlighted(bool highlighted)
        {
            if (highlight != null) highlight.SetActive(highlighted);
        }

        /// <summary>
        /// Предмет поднят мышью: коллайдеры отключены, чтобы он не цеплял
        /// лучи взаимодействия, пока его переносят в инвентарь.
        /// </summary>
        public void SetCarried(bool carried)
        {
            Collider[] cols = GetComponentsInChildren<Collider>();
            for (int i = 0; i < cols.Length; i++) cols[i].enabled = !carried;
        }

        /// <summary>Обновить подпись подсказки под текущий предмет.</summary>
        public void RefreshLabel()
        {
            if (definition == null) return;
            actionLabel = "подобрать " + definition.DisplayName;
        }

        private bool Collect()
        {
            PlayerInventory inv = PlayerInventory.Instance;
            if (inv == null || definition == null) return false;

            int left = inv.TryAdd(definition, amount);
            amount = left;

            if (amount <= 0)
            {
                Destroy(gameObject);
                return true;
            }

            Debug.Log("[Inventory] Подобрано: " + definition.DisplayName);
            return false;
        }
    }
}
