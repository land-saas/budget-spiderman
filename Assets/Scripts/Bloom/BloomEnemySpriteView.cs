using System;
using UnityEngine;

namespace Bloom
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SpriteRenderer))]
    public sealed class BloomEnemySpriteView : MonoBehaviour
    {
        private enum Facing { Down, Side, Up }

        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private Sprite[] downFrames = Array.Empty<Sprite>();
        [SerializeField] private Sprite[] sideFrames = Array.Empty<Sprite>();
        [SerializeField] private Sprite[] upFrames = Array.Empty<Sprite>();
        [SerializeField, Range(1f, 24f)] private float framesPerSecond = 10f;
        [SerializeField] private bool sideFacesLeft = true;

        private Facing facing;
        private bool mirrored;
        private Sprite idleSprite;
        private Color normalTint;
        private bool initialized;

        internal void ResetPose()
        {
            facing = Facing.Down;
            mirrored = false;
        }

        internal void Present(Vector2 direction, bool moving, bool arriving, bool hit, float time, float phase)
        {
            if (!InitializeRenderer()) return;

            if (direction.sqrMagnitude > .09f * .09f)
            {
                float horizontal = Mathf.Abs(direction.x);
                float vertical = Mathf.Abs(direction.y);
                // Leave a small angular margin so diagonal movement does not alternate between two poses.
                float sideThreshold = facing == Facing.Side ? .82f : 1.15f;
                if (horizontal >= vertical * sideThreshold)
                {
                    facing = Facing.Side;
                    mirrored = sideFacesLeft ? direction.x > 0f : direction.x < 0f;
                }
                else
                    facing = direction.y > 0f ? Facing.Up : Facing.Down;
            }

            Sprite[] frames = facing switch
            {
                Facing.Side => sideFrames,
                Facing.Up => upFrames,
                _ => downFrames
            };
            Sprite sprite = idleSprite;
            if (frames != null && frames.Length > 0)
            {
                int frame = moving ? Mathf.FloorToInt((time + phase) * Mathf.Clamp(framesPerSecond, 1f, 24f)) % frames.Length : 0;
                sprite = frames[Mathf.Max(0, frame)] ?? idleSprite;
            }
            if (spriteRenderer.sprite != sprite)
                spriteRenderer.sprite = sprite;

            bool flip = facing == Facing.Side && mirrored;
            if (spriteRenderer.flipX != flip)
                spriteRenderer.flipX = flip;

            Color tint = hit ? Color.Lerp(normalTint, new Color(1f, .64f, .61f, normalTint.a), .74f) : normalTint;
            if (arriving)
                tint.a *= .52f;
            if (spriteRenderer.color != tint)
                spriteRenderer.color = tint;
        }

        internal void PresentDeath(Sprite frame, bool flip, float opacity)
        {
            if (!InitializeRenderer()) return;
            spriteRenderer.sprite = frame;
            spriteRenderer.flipX = flip;
            Color tint = normalTint;
            tint.a *= opacity;
            spriteRenderer.color = tint;
        }

        private bool InitializeRenderer()
        {
            if (initialized) return true;
            if (spriteRenderer == null) spriteRenderer = GetComponent<SpriteRenderer>();
            if (spriteRenderer == null) return false;
            idleSprite = spriteRenderer.sprite ?? FirstFrame(downFrames) ?? FirstFrame(sideFrames) ?? FirstFrame(upFrames);
            normalTint = spriteRenderer.color;
            initialized = true;
            return true;
        }

        private static Sprite FirstFrame(Sprite[] frames)
        {
            if (frames != null)
                foreach (Sprite frame in frames)
                    if (frame != null)
                        return frame;
            return null;
        }
    }
}
