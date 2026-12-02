using UnityEngine;

namespace Bloom
{
    [AddComponentMenu("Bloom/Town Element")]
    [DisallowMultipleComponent]
    public sealed class BloomTownElement : MonoBehaviour
    {
        [Header("Road")]
        [SerializeField, Min(.1f)] private float roadWidth = 2.6f;
        [SerializeField] private bool primaryRoad;

        [Header("House")]
        [SerializeField, Range(0, 3)] private int roofStyle;

        [Header("Equipment case")]
        [SerializeField, Min(0f), Tooltip("Maximum candidate position variation by run seed.")]
        private float lootJitter;

        internal float RoadWidth => roadWidth;
        internal bool PrimaryRoad => primaryRoad;
        internal int RoofStyle => roofStyle;
        internal float LootJitter => lootJitter;
    }
}
