using UnityEngine;

namespace TheWarOfLogistic.Presentation.Data
{
    public enum ResourceCategory
    {
        RawMaterial = 0,
        Processed = 1,
        Food = 2,
        Military = 3
    }

    /// <summary>
    /// Data-driven definition of a game resource (e.g. Timber, Planks, Stone, Bread, Swords).
    /// Adding new resources requires only creating an asset in Assets/_Project/Data, no code changes.
    /// </summary>
    [CreateAssetMenu(fileName = "Resource_New", menuName = "The War of Logistic/Data/Resource Definition")]
    public sealed class ResourceDefinition : ScriptableObject
    {
        [Header("Identity")]
        public string resourceId = "timber";
        public string displayName = "Timber";
        public ResourceCategory category = ResourceCategory.RawMaterial;

        [Header("Logistics")]
        [Min(0.1f)]
        public float carryWeight = 1f;

        [Header("Visuals")]
        public Sprite icon;
        public GameObject carriedPropPrefab;
    }
}
