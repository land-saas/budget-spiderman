using System.Collections.Generic;
using UnityEngine;

namespace Bloom
{
    internal static class BloomItemArt
    {
        internal const string LocalRepairPath = "BloomLocalItemArt/Repair Kit";
        private static readonly Dictionary<Sprite, PixelContent> contents = new();
        private static Sprite localRepair;
        private static bool localRepairLoaded;

        private readonly struct PixelContent
        {
            internal readonly Rect Rect;
            internal readonly Bounds Bounds;
            internal readonly Vector2? RightTip;

            internal PixelContent(Rect rect, Bounds bounds, Vector2? rightTip)
            {
                Rect = rect;
                Bounds = bounds;
                RightTip = rightTip;
            }
        }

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

        internal static void RefreshLocalRepair()
        {
            if (localRepair != null) contents.Remove(localRepair);
            localRepairLoaded = false;
        }

        internal static Rect ContentRect(Sprite sprite) => sprite.packed ? sprite.textureRect : Content(sprite).Rect;
        internal static Bounds ContentBounds(Sprite sprite) => Content(sprite).Bounds;
        internal static Vector2? RightTip(Sprite sprite) => Content(sprite).RightTip;

        private static PixelContent Content(Sprite sprite)
        {
            if (contents.TryGetValue(sprite, out PixelContent content)) return content;
            Rect rect = sprite.rect;
            content = new PixelContent(rect, sprite.bounds, null);
            Texture2D texture = sprite.texture;
            if (!texture.isReadable || sprite.packed)
            {
                contents.Add(sprite, content);
                return content;
            }

            // The canvas is square, but layout and attachment points follow the opaque artwork.
            Color32[] pixels = texture.GetPixels32();
            int left = (int)rect.xMin, bottom = (int)rect.yMin;
            int right = (int)rect.xMax, top = (int)rect.yMax;
            int minX = right, minY = top, maxX = left - 1, maxY = bottom - 1;
            int tipBottom = top, tipTop = bottom - 1;
            for (int y = bottom; y < top; y++)
                for (int x = left; x < right; x++)
                {
                    if (pixels[y * texture.width + x].a < 128) continue;
                    minX = Mathf.Min(minX, x);
                    minY = Mathf.Min(minY, y);
                    maxY = Mathf.Max(maxY, y);
                    if (x > maxX)
                    {
                        maxX = x;
                        tipBottom = tipTop = y;
                    }
                    else if (x == maxX)
                        tipTop = y;
                }

            if (maxX >= minX)
            {
                Rect visible = Rect.MinMaxRect(minX, minY, maxX + 1, maxY + 1);
                Vector2 origin = rect.position + sprite.pivot;
                float units = sprite.pixelsPerUnit;
                var bounds = new Bounds((visible.center - origin) / units, visible.size / units);
                var tip = new Vector2(visible.xMax, (tipBottom + tipTop + 1) * .5f);
                content = new PixelContent(visible, bounds, (tip - origin) / units);
            }
            contents.Add(sprite, content);
            return content;
        }

        internal static BloomVisualKind VisualFor(BloomItem item) => item switch
        {
            BloomItem.Reel => BloomVisualKind.Reel,
            BloomItem.Coil => BloomVisualKind.Coil,
            BloomItem.Capacitor => BloomVisualKind.Capacitor,
            BloomItem.MiniMap => BloomVisualKind.MiniMap,
            BloomItem.AreaMap => BloomVisualKind.AreaMap,
            BloomItem.Pouch => BloomVisualKind.BagPatch,
            BloomItem.PouchSquare => BloomVisualKind.SquareBagPatch,
            BloomItem.PouchStrip => BloomVisualKind.StripBagPatch,
            BloomItem.PouchTee => BloomVisualKind.TeeBagPatch,
            BloomItem.Shotgun => BloomVisualKind.Shotgun,
            BloomItem.Pistol => BloomVisualKind.Pistol,
            BloomItem.Carbine => BloomVisualKind.Carbine,
            BloomItem.Hammer => BloomVisualKind.Hammer,
            BloomItem.Crowbar => BloomVisualKind.Crowbar,
            BloomItem.FireAxe => BloomVisualKind.FireAxe,
            BloomItem.HeartCore => BloomVisualKind.HeartCore,
            BloomItem.StaminaCore => BloomVisualKind.StaminaCore,
            _ => BloomVisualKind.Repair
        };
    }
}
