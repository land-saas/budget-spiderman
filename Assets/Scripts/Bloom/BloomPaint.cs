using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Bloom
{
    internal sealed class BloomShape
    {
        private static readonly int TintProperty = Shader.PropertyToID("_Color");
        private static readonly MaterialPropertyBlock TintBlock = new MaterialPropertyBlock();
        private readonly Transform root;
        private readonly MeshRenderer renderer;
        private Color tint = Color.white;

        internal BloomShape(MeshRenderer renderer) : this(renderer.transform, renderer)
        {
        }

        internal BloomShape(Transform root, MeshRenderer renderer = null)
        {
            this.root = root;
            this.renderer = renderer;
        }

        internal Transform transform => root;

        internal bool enabled
        {
            get => renderer != null ? renderer.enabled : root.gameObject.activeSelf;
            set
            {
                if (renderer != null) renderer.enabled = value;
                else if (root.gameObject.activeSelf != value) root.gameObject.SetActive(value);
            }
        }

        internal Color color
        {
            get => tint;
            set
            {
                if (tint.Equals(value)) return;
                tint = value;
                if (renderer == null) return;
                TintBlock.SetColor(TintProperty, tint);
                renderer.SetPropertyBlock(TintBlock);
            }
        }
    }

    internal sealed class BloomPaint
    {
        private const int WipeSegments = 20;
        internal static readonly Color Mint = new Color32(124, 250, 198, 255);
        internal static readonly Color Gold = new Color32(255, 192, 96, 255);
        internal static readonly Color Ink = new Color32(15, 20, 34, 255);
        internal static readonly Color White = new Color32(246, 244, 229, 255);

        internal Transform Root { get; }
        internal BloomTheme Theme { get; }

        private readonly Material flat;
        private readonly Material primitiveFlat;
        private readonly Material chestOutline;
        private readonly Mesh line;
        private readonly Mesh circle;
        private readonly Mesh outline;
        private readonly Mesh arc;
        private readonly Vector3[] wipeVertices = new Vector3[(WipeSegments + 1) * 2];
        private Mesh meleeWipe;

        internal BloomPaint(Transform root, BloomTheme theme)
        {
            Theme = theme;
            Root = Group(root, "Bloom World");
            var shader = Resources.Load<Shader>("Shaders/FlatInk");
            if (shader == null) throw new InvalidOperationException("Bloom requires the FlatInk shader.");
            flat = new Material(shader) { name = "Bloom Geometry", hideFlags = HideFlags.HideAndDontSave };
            var primitiveShader = Resources.Load<Shader>("Shaders/BloomPrimitive");
            if (primitiveShader == null) throw new InvalidOperationException("Bloom requires the primitive shader.");
            primitiveFlat = new Material(primitiveShader) { name = "Bloom Primitive", hideFlags = HideFlags.HideAndDontSave };
            var chestShader = Resources.Load<Shader>("Shaders/BloomChestOutline");
            if (chestShader != null && chestShader.isSupported)
                chestOutline = new Material(chestShader) { name = "Bloom Chest Outline", hideFlags = HideFlags.HideAndDontSave };
            line = Polygon("Line", new[] { new Vector2(-.5f, -.5f), new Vector2(.5f, -.5f),
                new Vector2(.5f, .5f), new Vector2(-.5f, .5f) });
            const int sides = 64;
            var disc = new Vector2[sides];
            for (int i = 0; i < sides; i++)
            {
                float angle = i * (Mathf.PI * 2 / sides);
                disc[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * .5f;
            }
            circle = Polygon("Disc", disc);
            outline = Annulus("Ring", disc, closed: true);

            var sweep = new Vector2[37];
            for (int i = 0; i < sweep.Length; i++)
            {
                float angle = Mathf.Lerp(-75f, 75f, i / (float)(sweep.Length - 1)) * Mathf.Deg2Rad;
                sweep[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * .5f;
            }
            arc = Annulus("Arc", sweep, closed: false);
        }

        internal Transform Group(Transform parent, string name)
        {
            var child = new GameObject(name);
            child.transform.SetParent(parent, false);
            return child.transform;
        }

        internal BloomShape Disc(Transform parent, string name, Vector2 position, Vector2 size,
            Color color, int order, float angle = 0f)
        {
            return Shape(circle, parent, name, position, size, color, order, angle);
        }

        internal BloomShape Ring(Transform parent, string name, Vector2 position, Vector2 size,
            Color color, int order, float angle = 0f)
        {
            return Shape(outline, parent, name, position, size, color, order, angle);
        }

        internal BloomShape Capsule(Transform parent, string name, Vector2 position, Vector2 size,
            Color color, int order)
        {
            var mesh = Resources.GetBuiltinResource<Mesh>("Capsule.fbx");
            if (mesh == null) throw new InvalidOperationException("Unity's built-in Capsule mesh is unavailable.");
            var root = Group(parent, name);
            root.localPosition = position;
            root.localScale = new Vector3(size.x, size.y, 1f);
            var shape = Shape(mesh, root, "Capsule", Vector2.zero, Vector2.one, Color.white, order, 0f);
            var meshSize = mesh.bounds.size;
            shape.transform.localScale = new Vector3(1f / meshSize.x, 1f / meshSize.y, .06f);
            var renderer = shape.transform.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = primitiveFlat;
            return new BloomShape(root, renderer) { color = color };
        }

        internal BloomShape Segment(Transform parent, string name, Vector2 a, Vector2 b,
            float width, Color color, int order)
        {
            var renderer = Shape(line, parent, name, Vector2.zero, Vector2.one, color, order, 0);
            PlaceSegment(renderer, a, b, width);
            return renderer;
        }

        internal BloomShape Stroke(Transform parent, string name, BloomVisualKind kind, Vector2 a, Vector2 b,
            float width, int order)
        {
            var renderer = Placeholder(parent, name, kind, Vector2.zero, Vector2.one, order);
            PlaceSegment(renderer, a, b, width);
            return renderer;
        }

        internal Transform GrappleHook(Transform parent, string name, int order)
        {
            Transform hook = Group(parent, name);
            Color steel = Theme.GetColor(BloomVisualKind.AimMarker);
            Color edge = new Color(.055f, .075f, .105f, steel.a);
            Color lowerSteel = Color.Lerp(steel, edge, .20f);
            HookStroke(hook, "Shank", new Vector2(-.44f, 0f), new Vector2(.095f, 0f), .075f, steel, edge, order);
            var collar = new Vector2(-.355f, 0f);
            Disc(hook, "Collar edge", collar, Vector2.one * .159f, edge, order);
            Disc(hook, "Collar", collar, Vector2.one * .112f, lowerSteel, order + 2);

            // Two swept-back prongs leave open spaces on either side of the shank.
            var profile = new[]
            {
                new Vector2(.075f, .015f), new Vector2(.030f, .146f), new Vector2(-.102f, .234f),
                new Vector2(-.244f, .214f), new Vector2(-.330f, .124f)
            };
            for (int side = -1; side <= 1; side += 2)
            {
                string prong = side > 0 ? "Upper prong" : "Lower prong";
                Color tint = side > 0 ? steel : lowerSteel;
                for (int i = 0; i < profile.Length - 1; i++)
                {
                    Vector2 a = new Vector2(profile[i].x, profile[i].y * side);
                    Vector2 b = new Vector2(profile[i + 1].x, profile[i + 1].y * side);
                    float width = i == profile.Length - 2 ? .046f : .072f;
                    HookStroke(hook, prong + " " + i, a, b, width, tint, edge, order);
                }
            }
            return hook;
        }

        private void HookStroke(Transform parent, string name, Vector2 a, Vector2 b, float width,
            Color tint, Color edge, int order)
        {
            Segment(parent, name + " edge", a, b, width + .032f, edge, order);
            Disc(parent, name + " joint edge", a, Vector2.one * (width + .032f), edge, order);
            Segment(parent, name, a, b, width, tint, order + 1);
            Disc(parent, name + " joint", a, Vector2.one * width, tint, order + 1);
        }

        internal BloomShape Placeholder(Transform parent, string name, BloomVisualKind kind, Vector2 position,
            Vector2 size, int order)
        {
            var style = Theme.GetStyle(kind);
            var replacement = style.Prefab;
            if (replacement != null)
                return Prefab(parent, name, position, size, order, replacement, style.PrefabScale);
            var sprite = BloomItemArt.SpriteFor(kind, Theme);
            if (sprite != null)
                return SpriteShape(parent, name, position, size, order, sprite, kind);
            if (style.Shape == BloomPrimitive.Capsule)
                return Capsule(parent, name, position, size, style.Color, order);
            Mesh mesh = style.Shape switch
            {
                BloomPrimitive.Square => line,
                BloomPrimitive.Ring => outline,
                BloomPrimitive.Arc => arc,
                _ => circle
            };
            return Shape(mesh, parent, name, position, size, style.Color, order, 0f);
        }

        private BloomShape SpriteShape(Transform parent, string name, Vector2 position, Vector2 size, int order, Sprite sprite,
            BloomVisualKind kind)
        {
            var root = Group(parent, name);
            root.localPosition = position;
            Vector3 sourceSize = BloomItemArt.ContentBounds(sprite).size;
            bool chest = kind is BloomVisualKind.ClosedCase or BloomVisualKind.OpenCase;
            if (chest)
            {
                var other = Theme.GetStyle(kind == BloomVisualKind.ClosedCase ? BloomVisualKind.OpenCase : BloomVisualKind.ClosedCase).Sprite;
                if (other != null) sourceSize = Vector3.Max(sourceSize, BloomItemArt.ContentBounds(other).size);
            }
            float scale = Mathf.Min(size.x / sourceSize.x, size.y / sourceSize.y);
            root.localScale = new Vector3(scale, scale, 1f);
            var renderer = root.gameObject.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.sortingOrder = order;
            if (chest && chestOutline != null && HasOutlineGutter(sprite))
                renderer.sharedMaterial = chestOutline;
            return new BloomShape(root);
        }

        private static bool HasOutlineGutter(Sprite sprite)
        {
            var texture = sprite.texture;
            Rect canvas = sprite.rect;
            if (sprite.packed || texture.filterMode != FilterMode.Point ||
                canvas != new Rect(0f, 0f, texture.width, texture.height))
                return false;

            Rect content = BloomItemArt.ContentRect(sprite);
            return content.xMin >= 1f && content.yMin >= 1f &&
                content.xMax <= canvas.xMax - 1f && content.yMax <= canvas.yMax - 1f;
        }

        private BloomShape Prefab(Transform parent, string name, Vector2 position, Vector2 size,
            int order, GameObject prefab, Vector2 prefabScale)
        {
            var root = Group(parent, name);
            root.localPosition = position;
            root.localScale = new Vector3(size.x, size.y, 1f);

            var child = Object.Instantiate(prefab, root).transform;
            child.localPosition = Vector3.zero;
            child.localScale = Vector3.Scale(child.localScale, new Vector3(prefabScale.x, prefabScale.y, 1f));
            foreach (var collider in child.GetComponentsInChildren<Collider2D>(true))
                collider.enabled = false;
            foreach (var body in child.GetComponentsInChildren<Rigidbody2D>(true))
                body.simulated = false;
            foreach (var renderer in child.GetComponentsInChildren<Renderer>(true))
                renderer.sortingOrder += order;

            return new BloomShape(root);
        }

        internal static void PlaceSegment(BloomShape renderer, Vector2 a, Vector2 b, float width)
        {
            var line = b - a;
            var transform = renderer.transform;
            transform.localPosition = (a + b) * 0.5f;
            transform.localScale = new Vector3(line.magnitude, width, 1);
            transform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(line.y, line.x) * Mathf.Rad2Deg);
        }

        internal BloomShape MeleeWipe(Transform parent, string name, Color color, int order)
        {
            if (meleeWipe == null)
            {
                meleeWipe = new Mesh { name = "Melee wipe", hideFlags = HideFlags.HideAndDontSave };
                meleeWipe.MarkDynamic();
                UpdateMeleeWipe(10f, 1f);
                var triangles = new int[WipeSegments * 6];
                for (int i = 0; i < WipeSegments; i++)
                {
                    int vertex = i * 2;
                    int triangle = i * 6;
                    triangles[triangle] = vertex;
                    triangles[triangle + 1] = vertex + 1;
                    triangles[triangle + 2] = vertex + 2;
                    triangles[triangle + 3] = vertex + 1;
                    triangles[triangle + 4] = vertex + 3;
                    triangles[triangle + 5] = vertex + 2;
                }
                meleeWipe.triangles = triangles;
                meleeWipe.bounds = new Bounds(Vector3.zero, new Vector3(1f, 1f, .02f));
            }
            return Shape(meleeWipe, parent, name, Vector2.zero, Vector2.one, color, order, 0f);
        }

        internal void UpdateMeleeWipe(float degrees, float facing)
        {
            if (meleeWipe == null) return;
            float sweep = degrees * Mathf.Deg2Rad * facing;
            for (int i = 0; i <= WipeSegments; i++)
            {
                float t = (float)i / WipeSegments;
                float angle = (t - 1f) * sweep;
                var radial = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                float outer = Mathf.Lerp(.45f, .50f, t);
                float thickness = .004f + .11f * Mathf.Sin(t * Mathf.PI) * Mathf.Lerp(.40f, 1f, t);
                wipeVertices[i * 2] = radial * outer;
                wipeVertices[i * 2 + 1] = radial * (outer - thickness);
            }
            meleeWipe.SetVertices(wipeVertices);
        }

        internal void Dispose()
        {
            Object.Destroy(line);
            Object.Destroy(circle);
            Object.Destroy(outline);
            Object.Destroy(arc);
            Object.Destroy(meleeWipe);
            Object.Destroy(flat);
            Object.Destroy(primitiveFlat);
            Object.Destroy(chestOutline);
        }

        private BloomShape Shape(Mesh mesh, Transform parent, string name, Vector2 position,
            Vector2 size, Color color, int order, float angle)
        {
            var transform = Group(parent, name);
            transform.localPosition = position;
            transform.localScale = new Vector3(size.x, size.y, 1);
            transform.localRotation = Quaternion.Euler(0, 0, angle);
            transform.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = transform.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = flat;
            renderer.sortingOrder = order;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            return new BloomShape(renderer) { color = color };
        }

        private static Mesh Polygon(string name, Vector2[] outline)
        {
            var vertices = new Vector3[outline.Length];
            var triangles = new int[(outline.Length - 2) * 3];
            for (int i = 0; i < outline.Length; i++)
                vertices[i] = outline[i];
            for (int i = 1; i < outline.Length - 1; i++)
            {
                int index = (i - 1) * 3;
                triangles[index] = 0;
                triangles[index + 1] = i;
                triangles[index + 2] = i + 1;
            }
            return MeshFrom(name, vertices, triangles);
        }

        private static Mesh Annulus(string name, Vector2[] perimeter, bool closed)
        {
            var vertices = new Vector3[perimeter.Length * 2];
            var triangles = new int[(closed ? perimeter.Length : perimeter.Length - 1) * 6];
            for (int i = 0; i < perimeter.Length; i++)
            {
                int outer = i * 2;
                int next = (outer + 2) % vertices.Length;
                vertices[outer] = perimeter[i];
                vertices[outer + 1] = perimeter[i] * .885f;
                int triangle = i * 6;
                if (triangle == triangles.Length) break;
                triangles[triangle] = outer;
                triangles[triangle + 1] = next;
                triangles[triangle + 2] = outer + 1;
                triangles[triangle + 3] = outer + 1;
                triangles[triangle + 4] = next;
                triangles[triangle + 5] = next + 1;
            }
            return MeshFrom(name, vertices, triangles);
        }

        private static Mesh MeshFrom(string name, Vector3[] vertices, int[] triangles)
        {
            var colors = new Color32[vertices.Length];
            Array.Fill(colors, new Color32(255, 255, 255, 255));
            var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            mesh.vertices = vertices;
            mesh.colors32 = colors;
            mesh.triangles = triangles;
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
