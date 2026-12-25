using System;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonKit
{
    /// <summary>Категории модулей набора.</summary>
    public enum DungeonCategory
    {
        Floor,
        Column,
        WallStraight,
        WallDoor,
        WallWindow,
        WallHalf,
        Ceiling,
        Stairs,
        DoorLeaf,
        WallBars,
        Chest,
        Torch,
        Prop
    }

    [Serializable]
    public class DungeonKitEntry
    {
        public string id;
        public DungeonCategory category;
        public GameObject prefab;
        [Min(0.01f)] public float weight = 1f;
        public string variantGroup;
    }

    /// <summary>
    /// Каталог модулей Dungeon Kit. Создаётся автоматически пунктом меню
    /// DungeonKit -> 1. Setup Project (Models, Prefabs, Catalog).
    /// </summary>
    [CreateAssetMenu(menuName = "DungeonKit/Catalog", fileName = "DungeonKitCatalog")]
    public class DungeonKitCatalog : ScriptableObject
    {
        public float cellSize = 2.0f;
        public float wallHeight = 3.0f;
        public List<DungeonKitEntry> entries = new List<DungeonKitEntry>();

        public List<DungeonKitEntry> GetEntries(DungeonCategory category)
        {
            var result = new List<DungeonKitEntry>();
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                if (e != null && e.category == category && e.prefab != null)
                    result.Add(e);
            }
            return result;
        }

        public bool HasAny(DungeonCategory category)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                if (e != null && e.category == category && e.prefab != null)
                    return true;
            }
            return false;
        }
    }
}
