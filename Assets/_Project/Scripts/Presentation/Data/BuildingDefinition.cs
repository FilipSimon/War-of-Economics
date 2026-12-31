using System;
using UnityEngine;

namespace TheWarOfLogistic.Presentation.Data
{
    [Serializable]
    public struct ResourceCostEntry
    {
        public ResourceDefinition resource;
        [Min(1)]
        public int amount;
    }

    public enum BuildingCategory
    {
        Logistics = 0,
        Gathering = 1,
        Production = 2,
        Housing = 3,
        Military = 4
    }

    /// <summary>
    /// Data-driven definition of a placeable building.
    /// Swapping placeholder meshes for final AI/3D models only requires changing the prefab reference here.
    /// </summary>
    [CreateAssetMenu(fileName = "Building_New", menuName = "The War of Logistic/Data/Building Definition")]
    public sealed class BuildingDefinition : ScriptableObject
    {
        [Header("Identity")]
        public string buildingId = "sawmill";
        public string displayName = "Sawmill";
        public BuildingCategory category = BuildingCategory.Production;

        [Header("Square Grid Footprint")]
        public Vector2Int footprintSize = new Vector2Int(2, 2);
        [Min(0.1f)]
        public float maxSlopeDelta = 0.6f;

        [Header("Construction")]
        public ResourceCostEntry[] constructionCosts;
        [Min(1f)]
        public float constructionTimeSeconds = 10f;

        [Header("Visuals")]
        public Sprite icon;
        public GameObject buildingPrefab;
        public GameObject constructionSitePrefab;
    }
}
