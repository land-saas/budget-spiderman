using System;
using UnityEngine;

namespace Bloom
{
    internal enum BloomVisualKind
    {
        Player, Grip, Riser, Skimmer, EliteRiser, EliteSkimmer, Warden,
        HostileShot, Melee, Telegraph, Impact, Fuel, ClosedCase, OpenCase,
        Repair, Reel, Coil, Capacitor, Transport, BoardingZone, Ground,
        Boundary, Divider, Rope, AimMarker, MiniMap, AreaMap, BagPatch, Shotgun, Hammer,
        RangedDrone, ExplosiveDrone, Crowbar, FireAxe, HeartCore, WeaponGrip, StaminaCore,
        SquareBagPatch, StripBagPatch, TeeBagPatch, Pistol, Carbine
    }

    internal enum BloomPrimitive { Circle, Square, Ring, Capsule, Arc }

    [Serializable]
    internal sealed class BloomVisualStyle
    {
        [SerializeField] private BloomVisualKind kind;
        [SerializeField] private BloomPrimitive shape;
        [SerializeField] private Color color;
        [SerializeField, Tooltip("Optional visual prefab. Its root is centered on the gameplay object.")]
        private GameObject prefab;
        [SerializeField, Tooltip("Optional 2D world sprite and inventory icon. A visual prefab takes priority in the world.")]
        private Sprite sprite;
        [SerializeField, Tooltip("Changes the prefab's visual size independently of collision.")]
        private Vector2 prefabScale = Vector2.one;

        internal BloomVisualKind Kind => kind;
        internal BloomPrimitive Shape => shape;
        internal Color Color => color;
        internal Sprite Sprite => sprite;
        internal GameObject Prefab => prefab != null ? prefab : kind switch
        {
            BloomVisualKind.Riser => Resources.Load<GameObject>("BloomLocalEnemyArt/Riser Sprite"),
            BloomVisualKind.Skimmer => Resources.Load<GameObject>("BloomLocalEnemyArt/Skimmer Sprite"),
            _ => null
        };
        internal Vector2 PrefabScale => prefabScale;

        internal BloomVisualStyle(BloomVisualKind kind, BloomPrimitive shape, Color color, GameObject prefab = null,
            Sprite sprite = null)
        {
            this.kind = kind;
            this.shape = shape;
            this.color = color;
            this.prefab = prefab;
            this.sprite = sprite;
        }
    }

    [CreateAssetMenu(fileName = "Bloom Theme", menuName = "Bloom/Theme")]
    public sealed class BloomTheme : ScriptableObject
    {
        [Header("Camera")]
        [SerializeField] private Color background = new Color32(13, 16, 22, 255);

        [Header("Typography")]
        [SerializeField] private Font menuFont;
        [SerializeField] private Font hudFont;

        [Header("Interface")]
        [SerializeField, Tooltip("192 × 192 pixel button atlas. Clear this field to use an imported local button skin.")]
        private Texture2D menuButtonSheet;
        [SerializeField] private Color text = new Color32(246, 244, 229, 255);
        [SerializeField] private Color muted = new Color32(156, 174, 197, 255);
        [SerializeField] private Color guide = new Color32(90, 115, 139, 205);
        [SerializeField] private Color accent = new Color32(124, 250, 198, 255);
        [SerializeField] private Color warning = new Color32(255, 115, 124, 255);
        [SerializeField] private Color reward = new Color32(255, 192, 96, 255);
        [SerializeField] private Color overlay = new Color(.024f, .038f, .07f, .89f);
        [SerializeField, Range(0f, 1f), Tooltip("Opacity of the toolbar slot background. Zero makes the slot fill clear.")]
        private float toolbarFillOpacity = .2f;
        [SerializeField] private BloomBackpackPalette backpackPalette = BloomBackpackPalette.Copper;
        [SerializeField, Tooltip("Use imported local art for repair kits when available.")]
        private bool useLocalRepairSprite;

        [Header("Vitals meters")]
        [SerializeField] private Sprite meterFrame;
        [SerializeField] private Sprite staminaFill;
        [SerializeField] private Sprite experienceFill;

        [Header("Weapon effects")]
        [SerializeField, Tooltip("Ordered Shotgun flash frames. Use a left-center pivot so each frame starts at the muzzle.")]
        private Sprite[] shotgunMuzzleFrames = Array.Empty<Sprite>();
        [SerializeField, Tooltip("Ordered AK Carbine flash frames. Use a left-center pivot.")]
        private Sprite[] carbineMuzzleFrames = Array.Empty<Sprite>();

        [Header("Drone animation")]
        [SerializeField, Tooltip("Looping rotor frames shared by both Drone enemies.")]
        private Sprite[] droneRotorFrames = Array.Empty<Sprite>();
        [SerializeField, Tooltip("Drone breakup frames in playback order.")]
        private Sprite[] droneDeathFrames = Array.Empty<Sprite>();
        [SerializeField, Tooltip("Pixel fire frames over the drone breakup.")]
        private Sprite[] droneFireExplosionFrames = Array.Empty<Sprite>();

        [Header("Zombie death animation")]
        [SerializeField] private Sprite[] riserDeathFrames = Array.Empty<Sprite>();
        [SerializeField] private Sprite[] skimmerDeathFrames = Array.Empty<Sprite>();

        [Header("Airdrop animation")]
        [SerializeField, Tooltip("Looping parachute frames. Set the pivot at the ends of the chute lines.")]
        private Sprite[] airdropCanopyFrames = Array.Empty<Sprite>();
        [SerializeField, Tooltip("Parachute collapse frames in playback order. Keep the same pivot as the canopy frames.")]
        private Sprite[] airdropCollapseFrames = Array.Empty<Sprite>();
        [SerializeField, Tooltip("Crate frames in closed-to-open playback order.")]
        private Sprite[] airdropCrateFrames = Array.Empty<Sprite>();

        [Header("World placeholders")]
        [SerializeField] private BloomVisualStyle[] visuals = DefaultStyles();

        private static readonly BloomVisualStyle[] defaults = DefaultStyles();

        internal Color Background => background;
        internal Font MenuFont => menuFont;
        internal Font HudFont => hudFont;
        internal Texture2D MenuButtonSheet => menuButtonSheet;
        internal Color Text => text;
        internal Color Muted => muted;
        internal Color Guide => guide;
        internal Color Accent => accent;
        internal Color Warning => warning;
        internal Color Reward => reward;
        internal Color Overlay => overlay;
        internal float ToolbarFillOpacity => Mathf.Clamp01(toolbarFillOpacity);
        internal BloomBackpackPalette BackpackPalette => backpackPalette;
        internal bool UseLocalRepairSprite => useLocalRepairSprite;
        internal Sprite MeterFrame => meterFrame;
        internal Sprite StaminaFill => staminaFill;
        internal Sprite ExperienceFill => experienceFill;
        internal Sprite[] ShotgunMuzzleFrames => shotgunMuzzleFrames;
        internal Sprite[] CarbineMuzzleFrames => carbineMuzzleFrames;
        internal Sprite[] DroneRotorFrames => droneRotorFrames;
        internal Sprite[] DroneDeathFrames => droneDeathFrames;
        internal Sprite[] DroneFireExplosionFrames => droneFireExplosionFrames;
        internal Sprite[] RiserDeathFrames => riserDeathFrames;
        internal Sprite[] SkimmerDeathFrames => skimmerDeathFrames;
        internal Sprite[] AirdropCanopyFrames => airdropCanopyFrames;
        internal Sprite[] AirdropCollapseFrames => airdropCollapseFrames;
        internal Sprite[] AirdropCrateFrames => airdropCrateFrames;

        internal Color GetColor(BloomVisualKind kind) => GetStyle(kind).Color;

#if UNITY_EDITOR || BLOOM_PLAYTEST
        internal void SetTestPrefab(BloomVisualKind kind, GameObject prefab)
        {
            var style = GetStyle(kind);
            visuals[(int)kind] = new BloomVisualStyle(kind, style.Shape, style.Color, prefab, style.Sprite);
        }
#endif

        internal BloomVisualStyle GetStyle(BloomVisualKind kind)
        {
            int index = (int)kind;
            if (visuals != null)
            {
                if (index < visuals.Length && visuals[index]?.Kind == kind)
                    return visuals[index];
                foreach (var style in visuals)
                    if (style?.Kind == kind) return style;
            }
            return defaults[index];
        }

        private static BloomVisualStyle[] DefaultStyles()
        {
            return new[]
            {
                Style(BloomVisualKind.Player, BloomPrimitive.Capsule, 0x7CFAC6),
                Style(BloomVisualKind.Grip, BloomPrimitive.Circle, 0x63DAB5),
                Style(BloomVisualKind.Riser, BloomPrimitive.Square, 0xEB777E),
                Style(BloomVisualKind.Skimmer, BloomPrimitive.Circle, 0xF4A788),
                Style(BloomVisualKind.EliteRiser, BloomPrimitive.Square, 0xB0A1EF),
                Style(BloomVisualKind.EliteSkimmer, BloomPrimitive.Circle, 0xB0A1EF),
                Style(BloomVisualKind.Warden, BloomPrimitive.Circle, 0xBF8BE5),
                Style(BloomVisualKind.HostileShot, BloomPrimitive.Circle, 0xFF745F),
                Style(BloomVisualKind.Melee, BloomPrimitive.Arc, 0xD6EEE9, .80f),
                Style(BloomVisualKind.Telegraph, BloomPrimitive.Square, 0xFF737C),
                Style(BloomVisualKind.Impact, BloomPrimitive.Circle, 0xF6F4E5),
                Style(BloomVisualKind.Fuel, BloomPrimitive.Circle, 0xFFC060),
                Style(BloomVisualKind.ClosedCase, BloomPrimitive.Square, 0xA3AEBE),
                Style(BloomVisualKind.OpenCase, BloomPrimitive.Square, 0x737D8C),
                Style(BloomVisualKind.Repair, BloomPrimitive.Circle, 0x94D9F2),
                Style(BloomVisualKind.Reel, BloomPrimitive.Circle, 0xC69BF1),
                Style(BloomVisualKind.Coil, BloomPrimitive.Circle, 0xD7B0FA),
                Style(BloomVisualKind.Capacitor, BloomPrimitive.Circle, 0xABAAFF),
                Style(BloomVisualKind.Transport, BloomPrimitive.Square, 0x80C9CA),
                Style(BloomVisualKind.BoardingZone, BloomPrimitive.Ring, 0x9FB2C1, .42f),
                Style(BloomVisualKind.Ground, BloomPrimitive.Square, 0x91B4C8),
                Style(BloomVisualKind.Boundary, BloomPrimitive.Square, 0x50718D, .70f),
                Style(BloomVisualKind.Divider, BloomPrimitive.Square, 0x91B4C8),
                Style(BloomVisualKind.Rope, BloomPrimitive.Square, 0xF6F4E5),
                Style(BloomVisualKind.AimMarker, BloomPrimitive.Ring, 0xF6F4E5),
                Style(BloomVisualKind.MiniMap, BloomPrimitive.Ring, 0x74E1C3),
                Style(BloomVisualKind.AreaMap, BloomPrimitive.Square, 0xCFDF8B),
                Style(BloomVisualKind.BagPatch, BloomPrimitive.Square, 0x80C9CA),
                Style(BloomVisualKind.Shotgun, BloomPrimitive.Square, 0xE6B388),
                Style(BloomVisualKind.Hammer, BloomPrimitive.Square, 0xCFDEF0),
                Style(BloomVisualKind.RangedDrone, BloomPrimitive.Square, 0x73DFF1),
                Style(BloomVisualKind.ExplosiveDrone, BloomPrimitive.Square, 0xFF9567),
                Style(BloomVisualKind.Crowbar, BloomPrimitive.Square, 0xA6D7E6),
                Style(BloomVisualKind.FireAxe, BloomPrimitive.Square, 0xF19D78),
                Style(BloomVisualKind.HeartCore, BloomPrimitive.Circle, 0xD86A55),
                Style(BloomVisualKind.WeaponGrip, BloomPrimitive.Capsule, 0xC88C53),
                Style(BloomVisualKind.StaminaCore, BloomPrimitive.Square, 0x79CFC5),
                Style(BloomVisualKind.SquareBagPatch, BloomPrimitive.Square, 0xB9C387),
                Style(BloomVisualKind.StripBagPatch, BloomPrimitive.Square, 0x9FBFC9),
                Style(BloomVisualKind.TeeBagPatch, BloomPrimitive.Square, 0xCAA9D3),
                Style(BloomVisualKind.Pistol, BloomPrimitive.Square, 0xAABFD3),
                Style(BloomVisualKind.Carbine, BloomPrimitive.Square, 0xD0A77C)
            };
        }

        private static BloomVisualStyle Style(BloomVisualKind kind, BloomPrimitive shape, int hex, float alpha = 1f)
        {
            var color = new Color32((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex, (byte)Mathf.RoundToInt(alpha * 255f));
            return new BloomVisualStyle(kind, shape, color);
        }
    }
}
