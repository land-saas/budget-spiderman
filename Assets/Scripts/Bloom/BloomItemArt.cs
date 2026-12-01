using UnityEngine;

namespace Bloom
{
    internal static class BloomItemArt
    {
        internal const string LocalRepairPath = "BloomLocalItemArt/Repair Kit";
        private static Sprite localRepair;
        private static bool localRepairLoaded;

        internal static Sprite SpriteFor(BloomItem item, BloomTheme theme) => SpriteFor(VisualFor(item), theme);

        internal static Sprite SpriteFor(BloomVisualKind kind, BloomTheme theme)
        {
            if (kind == BloomVisualKind.Repair && theme.UseLocalRepairSprite)
            {
                if (!localRepairLoaded)
                {
                    localRepair = Resources.Load<Sprite>(LocalRepairPath);
                    localRepairLoaded = true;
                }
                if (localRepair != null) return localRepair;
            }
            return theme.GetStyle(kind).Sprite;
        }

        internal static void RefreshLocalRepair() => localRepairLoaded = false;

        internal static BloomVisualKind VisualFor(BloomItem item) => item switch
        {
            BloomItem.Reel => BloomVisualKind.Reel,
            BloomItem.Coil => BloomVisualKind.Coil,
            BloomItem.Capacitor => BloomVisualKind.Capacitor,
            BloomItem.MiniMap => BloomVisualKind.MiniMap,
            BloomItem.AreaMap => BloomVisualKind.AreaMap,
            BloomItem.Pouch => BloomVisualKind.BagPatch,
            BloomItem.Shotgun => BloomVisualKind.Shotgun,
            BloomItem.Hammer => BloomVisualKind.Hammer,
            BloomItem.Crowbar => BloomVisualKind.Crowbar,
            BloomItem.FireAxe => BloomVisualKind.FireAxe,
            _ => BloomVisualKind.Repair
        };
    }
}
