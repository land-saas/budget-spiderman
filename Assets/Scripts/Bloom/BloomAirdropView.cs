using System;
using UnityEngine;

namespace Bloom
{
    internal sealed class BloomAirdropView
    {
        internal const float DescentDuration = 1.8f;
        private const float CollapseDuration = .42f;
        private const float DustDuration = .34f;
        private const float OpenDuration = .16f;
        private const float CrateWidth = 1.36f;
        private const float CanopyWidth = 2.55f;
        private const float FallbackCrateHeight = .76f;
        private const float CrateBounceHeight = .17f;

        private readonly SpriteRenderer parachute, crate;
        private readonly Sprite[] canopyFrames, collapseFrames, crateFrames;
        private readonly BloomShape shadow, dust, closedFallback, openFallback;
        private readonly Color dustColor;
        private readonly float canopyScale;

        internal float OpenedCrateTop
        {
            get
            {
                if (crateFrames.Length == 0) return FallbackCrateHeight * .5f + CrateBounceHeight;
                Bounds opened = BloomItemArt.ContentBounds(crateFrames[crateFrames.Length - 1]);
                return opened.max.y * (CrateWidth / opened.size.x) + CrateBounceHeight;
            }
        }

        internal BloomAirdropView(BloomPaint paint, Transform root)
        {
            canopyFrames = UsableFrames(paint.Theme.AirdropCanopyFrames);
            collapseFrames = UsableFrames(paint.Theme.AirdropCollapseFrames);
            crateFrames = UsableFrames(paint.Theme.AirdropCrateFrames);
            Sprite[] canopySamples = canopyFrames.Length > 0 ? canopyFrames : collapseFrames;
            canopyScale = canopySamples.Length > 0 ? CanopyWidth / BloomItemArt.ContentBounds(canopySamples[0]).size.x : 1f;
            parachute = paint.Group(root, "Airdrop Parachute").gameObject.AddComponent<SpriteRenderer>();
            parachute.sortingOrder = 29;
            crate = paint.Group(root, "Airdrop Crate").gameObject.AddComponent<SpriteRenderer>();
            crate.sortingOrder = 25;
            if (crateFrames.Length == 0)
            {
                var size = new Vector2(1.24f, FallbackCrateHeight);
                closedFallback = paint.Placeholder(root, "Airdrop Closed Crate", BloomVisualKind.ClosedCase,
                    Vector2.zero, size, 25);
                openFallback = paint.Placeholder(root, "Airdrop Open Crate", BloomVisualKind.OpenCase,
                    Vector2.zero, size, 25);
            }
            dustColor = Color.Lerp(paint.Theme.GetColor(BloomVisualKind.Ground), paint.Theme.Reward, .34f);
            shadow = paint.Disc(root, "Airdrop Shadow", Vector2.zero, Vector2.one, Color.black, 23);
            dust = paint.Ring(root, "Airdrop Landing Dust", Vector2.zero, Vector2.one, dustColor, 24);
            Present(0f, false, 0f);
        }

        internal void Present(float elapsed, bool opened, float openElapsed)
        {
            float progress = Mathf.Clamp01(elapsed / DescentDuration);
            bool airborne = progress < 1f;
            float landedTime = Mathf.Max(0f, elapsed - DescentDuration);
            float landing = Mathf.Clamp01(landedTime / DustDuration);
            float sway = Mathf.Sin(elapsed * 5.3f) * .29f * Mathf.Sin(progress * Mathf.PI);
            float height = 4.5f * Mathf.Pow(1f - progress, 1.18f);
            float contact = airborne ? 0f : Mathf.Max(0f, 1f - landing * 2.4f);
            float bounce = airborne ? 0f : Mathf.Sin(landing * Mathf.PI) * (1f - landing) * CrateBounceHeight;
            Vector2 position = new Vector2(sway, height + bounce);
            float swing = sway * 19f;

            PresentCrate(position, swing, contact, opened, openElapsed);
            PresentCanopy(position, swing, airborne, elapsed, landedTime);

            float shadowWidth = Mathf.Lerp(.70f, 1.42f, progress);
            shadow.transform.localScale = new Vector3(shadowWidth, shadowWidth * .40f, 1f);
            shadow.color = new Color(.043f, .041f, .048f, Mathf.Lerp(.27f, .12f, progress));
            dust.enabled = !airborne && landing < 1f;
            if (dust.enabled)
            {
                float width = Mathf.Lerp(1.04f, 2.35f, Mathf.SmoothStep(0f, 1f, landing));
                dust.transform.localScale = new Vector3(width, width * .48f, 1f);
                Color puff = dustColor;
                puff.a *= .67f * (1f - landing);
                dust.color = puff;
            }
        }

        private void PresentCrate(Vector2 position, float swing, float contact, bool opened, float openElapsed)
        {
            if (crateFrames.Length == 0)
            {
                crate.enabled = false;
                closedFallback.enabled = !opened;
                openFallback.enabled = opened;
                var fallback = opened ? openFallback : closedFallback;
                fallback.transform.localPosition = position;
                fallback.transform.localRotation = Quaternion.Euler(0f, 0f, swing);
                return;
            }

            int step = opened ? FrameAtTime(openElapsed, OpenDuration, crateFrames.Length) : 0;
            crate.enabled = true;
            crate.sprite = crateFrames[step];
            float scale = CrateWidth / BloomItemArt.ContentBounds(crate.sprite).size.x;
            crate.transform.localScale = new Vector3(scale * (1f + .23f * contact), scale * (1f - .27f * contact), 1f);
            crate.transform.localPosition = position + Vector2.down * (.10f * contact);
            crate.transform.localRotation = Quaternion.Euler(0f, 0f, swing);
        }

        private void PresentCanopy(Vector2 position, float swing, bool airborne, float elapsed, float landedTime)
        {
            bool falling = airborne && canopyFrames.Length > 0;
            bool collapsing = !airborne && landedTime < CollapseDuration && collapseFrames.Length > 0;
            parachute.enabled = falling || collapsing;
            if (!parachute.enabled) return;

            parachute.sortingOrder = falling ? 29 : 24;
            parachute.sprite = falling
                ? canopyFrames[Mathf.FloorToInt(Mathf.Max(0f, elapsed) * 10f) % canopyFrames.Length]
                : collapseFrames[FrameAtTime(landedTime, CollapseDuration, collapseFrames.Length)];
            float fold = collapsing ? Mathf.Clamp01(landedTime / CollapseDuration) : 0f;
            // Source tiles reserve space for the folded canopy and share the suspension line pivot.
            parachute.transform.localPosition = position + new Vector2(fold * .34f, Mathf.Lerp(.38f, -.20f, fold));
            parachute.transform.localScale = new Vector3(canopyScale, canopyScale * (1f - fold * .17f), 1f);
            parachute.transform.localRotation = Quaternion.Euler(0f, 0f, -swing - fold * 9f);
            parachute.color = new Color(1f, 1f, 1f, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.55f, 1f, fold)));
        }

        private static int FrameAtTime(float elapsed, float duration, int count) =>
            Mathf.Min(count - 1, Mathf.FloorToInt(Mathf.Clamp01(elapsed / duration) * count));

        private static Sprite[] UsableFrames(Sprite[] frames) =>
            frames == null ? Array.Empty<Sprite>() : Array.FindAll(frames, frame => frame != null);
    }
}
