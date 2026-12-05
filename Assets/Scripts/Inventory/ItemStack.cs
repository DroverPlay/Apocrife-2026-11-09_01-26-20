using System;
using UnityEngine;

namespace Apocrife.Inventory
{
    /// <summary>
    /// Стек предметов: ссылка на определение + количество.
    /// </summary>
    [Serializable]
    public class ItemStack
    {
        public ItemDefinition definition;
        public int count;

        public ItemStack() { }

        public ItemStack(ItemDefinition def, int amount)
        {
            definition = def;
            count = amount;
        }

        public bool IsEmpty => definition == null || count <= 0;

        public bool CanStack(ItemDefinition other)
        {
            return definition != null
                   && other != null
                   && definition.id == other.id
                   && definition.maxStack > 1;
        }

        public int Space
        {
            get
            {
                if (definition == null) return 0;
                return Mathf.Max(0, definition.maxStack - count);
            }
        }

        public void Clear()
        {
            definition = null;
            count = 0;
        }
    }
}
