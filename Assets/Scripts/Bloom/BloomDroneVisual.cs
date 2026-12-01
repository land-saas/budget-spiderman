using System;
using UnityEngine;

namespace Bloom
{
    internal sealed class BloomDroneVisual
    {
        internal const float DeathDuration = .48f;
        private const float RotorFramesPerSecond = 22f;

        private readonly bool explosive;
        private readonly float width, referenceSpriteWidth;
        private readonly Color identityColor, hullColor, warningColor;
        private readonly SpriteRenderer sprite, fire;
        private readonly Sprite[] rotors, death, fireFrames;
        private readonly Sprite replacementSprite;
        private readonly BloomShape fallback, status, warning, burst;
        private readonly Vector3 fallbackScale;

        internal Transform Root { get; }

        internal BloomDroneVisual(BloomPaint paint, Transform parent, bool explosive, int order)
        {
            this.explosive = explosive;
            width = explosive ? 1.51f : 1.34f;
            BloomVisualKind kind = explosive ? BloomVisualKind.ExplosiveDrone : BloomVisualKind.RangedDrone;
            var style = paint.Theme.GetStyle(kind);
            identityColor = style.Color;
            hullColor = Color.Lerp(Color.white, identityColor, explosive ? .62f : .43f);
            warningColor = Color.Lerp(identityColor, explosive ? paint.Theme.Warning : paint.Theme.Reward,
                explosive ? .42f : .24f);
            Root = paint.Group(parent, explosive ? "Explosive Drone" : "Ranged Drone");
            sprite = paint.Group(Root, "Drone Sprite").gameObject.AddComponent<SpriteRenderer>();
            sprite.sortingOrder = order;
            fire = paint.Group(Root, "Drone Fire").gameObject.AddComponent<SpriteRenderer>();
            fire.sortingOrder = order + 1;
            fire.enabled = false;
            rotors = UsableFrames(paint.Theme.DroneRotorFrames);
            death = UsableFrames(paint.Theme.DroneDeathFrames);
            fireFrames = UsableFrames(paint.Theme.DroneFireExplosionFrames);
            replacementSprite = style.Sprite;
            Sprite reference = replacementSprite != null ? replacementSprite : rotors.Length > 0 ? rotors[0] :
                death.Length > 0 ? death[0] : null;
            Vector3 referenceSize = reference != null ? BloomItemArt.ContentBounds(reference).size : Vector3.one;
            referenceSpriteWidth = Mathf.Max(referenceSize.x, referenceSize.y);
            if (style.Prefab != null || replacementSprite == null && rotors.Length == 0)
            {
                fallback = paint.Placeholder(Root, "Drone Hull", kind, Vector2.zero, new Vector2(width, width * .67f), order);
                fallbackScale = fallback.transform.localScale;
            }
            status = paint.Disc(Root, "Drone Status", Vector2.zero, Vector2.one * .15f, identityColor, order + 1);
            warning = paint.Ring(Root, "Drone Warning", Vector2.zero, Vector2.one, warningColor, order + 1);
            burst = paint.Disc(Root, "Drone Attack", Vector2.zero, Vector2.one, Color.white, order + 2);
            Root.gameObject.SetActive(false);
        }

        internal void Present(Vector2 position, Vector2 direction, float idleTime, float telegraph, float attack,
            bool active, float bodyScale)
        {
            SetVisible(active);
            if (!active) return;

            Root.position = position;
            fire.enabled = false;
            direction = direction.sqrMagnitude < .0001f ? Vector2.right : direction.normalized;
            float heading = Angle(direction);
            Vector2 side = new Vector2(-direction.y, direction.x);
            float warningStrength = Mathf.Clamp01(telegraph);
            float recoil = Mathf.Clamp01(attack);
            float pulse = .5f + .5f * Mathf.Sin(idleTime * (explosive ? 28f : 20f));
            float lift = Mathf.Sin(idleTime * 6.5f) * .035f;
            float size = width * bodyScale * (1f + (explosive ? .12f : .045f) * warningStrength);
            float bank = (explosive ? 11f : 3f) * warningStrength * (pulse * 2f - 1f);
            Vector2 offset = side * lift - direction * (explosive ? .03f : .19f) * recoil;
            Color tint = Color.Lerp(hullColor, warningColor, warningStrength * .57f);
            tint = Color.Lerp(tint, Color.white, .48f * recoil);

            Sprite frame = replacementSprite;
            if (frame == null && rotors.Length > 0)
                frame = rotors[Mathf.FloorToInt(Mathf.Max(0f, idleTime) * RotorFramesPerSecond) % rotors.Length];
            DrawHull(frame, offset, heading + bank, size, tint);

            status.enabled = true;
            status.transform.localPosition = offset + direction * .11f;
            status.color = Color.Lerp(identityColor, Color.white, .49f * warningStrength + .51f * recoil);

            warning.enabled = warningStrength > 0f;
            if (warningStrength > 0f)
            {
                float diameter = explosive ? size * (1.12f + .21f * warningStrength) : .42f + .30f * warningStrength;
                warning.transform.localPosition = explosive ? offset : offset + direction * .53f;
                warning.transform.localScale = new Vector3(diameter, diameter, 1f);
                warning.color = Alpha(warningColor, (.30f + .30f * pulse) * (.60f + .40f * warningStrength));
            }

            burst.enabled = recoil > 0f;
            if (recoil > 0f)
            {
                float diameter = explosive ? .29f + .36f * recoil : .23f + .21f * recoil;
                burst.transform.localPosition = offset + direction * (explosive ? .14f : size * .52f);
                burst.transform.localScale = new Vector3(diameter, diameter * (explosive ? 1f : .58f), 1f);
                burst.transform.localRotation = Quaternion.Euler(0f, 0f, heading);
                burst.color = Alpha(Color.Lerp(Color.white, identityColor, .36f), recoil);
            }
        }

        internal void ShowDeath(Vector2 position, Vector2 direction, float elapsed, bool visible, float bodyScale)
        {
            SetVisible(visible && elapsed < DeathDuration);
            if (!Root.gameObject.activeSelf) return;

            Root.position = position;
            status.enabled = warning.enabled = burst.enabled = false;
            float progress = Mathf.Clamp01(elapsed / DeathDuration);
            float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.46f, 1f, progress));
            float heading = Angle(direction) + 16f * progress;
            Vector2 drift = Vector2.up * (.11f * progress);
            float size = width * bodyScale * (1.04f + .29f * progress);
            Color tint = Alpha(Color.Lerp(hullColor, Color.white, .37f), fade);
            if (death.Length > 0)
            {
                if (fallback != null) fallback.enabled = false;
                int frame = Mathf.Min(death.Length - 1, Mathf.FloorToInt(progress * death.Length));
                DrawSprite(death[frame], drift, heading, size, tint);
            }
            else
            {
                Sprite frame = replacementSprite != null ? replacementSprite : rotors.Length > 0 ? rotors[0] : null;
                DrawHull(frame, drift, heading, size, tint);
            }

            fire.enabled = fireFrames.Length > 0;
            if (fire.enabled)
            {
                int frame = Mathf.Min(fireFrames.Length - 1, Mathf.FloorToInt(progress * fireFrames.Length));
                fire.sprite = fireFrames[frame];
                fire.color = Alpha(Color.white, 1f - Mathf.InverseLerp(.78f, 1f, progress));
                float fireScale = (explosive ? 2.7f : 1.9f) * bodyScale;
                fire.transform.localScale = new Vector3(fireScale, fireScale, 1f);
            }
        }

        private void DrawHull(Sprite frame, Vector2 offset, float heading, float size, Color tint)
        {
            if (fallback == null)
            {
                DrawSprite(frame, offset, heading, size, tint);
                return;
            }

            sprite.enabled = false;
            fallback.enabled = true;
            fallback.transform.localPosition = offset;
            fallback.transform.localRotation = Quaternion.Euler(0f, 0f, heading);
            fallback.transform.localScale = fallbackScale * (size / width);
            fallback.color = tint;
        }

        private void DrawSprite(Sprite frame, Vector2 offset, float heading, float size, Color tint)
        {
            sprite.enabled = frame != null;
            if (frame == null) return;

            sprite.sprite = frame;
            sprite.color = tint;
            sprite.transform.localPosition = offset;
            sprite.transform.localRotation = Quaternion.Euler(0f, 0f, heading);
            float scale = size / referenceSpriteWidth;
            sprite.transform.localScale = new Vector3(scale, scale, 1f);
        }

        private void SetVisible(bool visible)
        {
            if (Root.gameObject.activeSelf != visible) Root.gameObject.SetActive(visible);
        }

        private static Sprite[] UsableFrames(Sprite[] frames) =>
            frames == null ? Array.Empty<Sprite>() : Array.FindAll(frames, frame => frame != null);

        private static float Angle(Vector2 direction) => Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;

        private static Color Alpha(Color color, float opacity)
        {
            color.a *= opacity;
            return color;
        }
    }
}
