using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Bloom
{
    internal static class BloomLocalEnemyArtImporter
    {
        private const string SourceRoot = "Zombie Apocalypse Tileset/Organized separated sprites/";
        private const string TextureRoot = "Assets/Art/Enemies";
        private const string PrefabRoot = "Assets/Resources/BloomLocalEnemyArt";
        private const int PixelsPerUnit = 16;
        private const int MaximumPngBytes = 128 * 1024;
        private static readonly byte[] PngSignature = { 137, 80, 78, 71, 13, 10, 26, 10 };

        [MenuItem("Bloom/Import Local Enemy Sprites…")]
        private static void ImportFromMenu()
        {
            string path = EditorUtility.OpenFilePanel("Select the original Zombie Apocalypse ZIP", "", "zip");
            if (string.IsNullOrEmpty(path))
                return;

            try
            {
                ImportArchive(path);
                EditorUtility.DisplayDialog("Bloom", "Imported the local Riser and Skimmer sprites.", "OK");
            }
            catch (Exception exception)
            {
                EditorUtility.DisplayDialog("Enemy sprite import failed", exception.Message, "OK");
            }
        }

        internal static void ImportArchive(string path)
        {
            byte[][] riser;
            byte[][] skimmer;
            using (var stream = File.OpenRead(path))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                var entries = archive.Entries.ToLookup(entry => entry.FullName, StringComparer.Ordinal);
                var decoded = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                try
                {
                    riser = ReadFrames(entries, decoded, "Skinny Walking Zombie Animation", 394, 9);
                    skimmer = ReadFrames(entries, decoded, "Turret Zombie Animation Frames", 448, 12);
                }
                finally
                {
                    Object.DestroyImmediate(decoded);
                }
            }

            WriteFrames("Riser", riser);
            WriteFrames("Skimmer", skimmer);
            Directory.CreateDirectory(PrefabRoot);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            SavePrefab("Riser", ImportFrames("Riser", riser.Length), 8.5f);
            SavePrefab("Skimmer", ImportFrames("Skimmer", skimmer.Length), 7f);
        }

        private static byte[][] ReadFrames(ILookup<string, ZipArchiveEntry> entries, Texture2D decoded,
            string group, int firstLayer, int count)
        {
            var frames = new byte[count][];
            for (int i = 0; i < count; i++)
            {
                int layer = firstLayer + i;
                string file = FormattableString.Invariant($"Zombie-Tileset---_{layer:D4}_Capa-{layer + 1}.png");
                var matches = entries[$"{SourceRoot}{group}/{file}"];
                if (matches.Count() != 1)
                    throw new InvalidDataException($"The ZIP should contain one copy of {group}/{file}.");

                var entry = matches.First();
                if (entry.Length < 33 || entry.Length > MaximumPngBytes)
                    throw new InvalidDataException($"Unexpected PNG size for {group}/{file}.");

                using var reader = new BinaryReader(entry.Open());
                byte[] bytes = reader.ReadBytes((int)entry.Length);
                if (bytes.Length != entry.Length || reader.BaseStream.ReadByte() != -1 || !ValidPng(decoded, bytes))
                    throw new InvalidDataException($"Could not read a sprite from {group}/{file}.");

                frames[i] = bytes;
            }
            return frames;
        }

        private static bool ValidPng(Texture2D decoded, byte[] bytes)
        {
            if (!PngSignature.SequenceEqual(bytes.Take(PngSignature.Length)) ||
                bytes[12] != 'I' || bytes[13] != 'H' || bytes[14] != 'D' || bytes[15] != 'R' ||
                bytes[24] != 8 || bytes[25] != 6)
                return false;

            int width = PngDimension(bytes, 16);
            int height = PngDimension(bytes, 20);
            return width > 0 && width <= 128 && height > 0 && height <= 128 &&
                ImageConversion.LoadImage(decoded, bytes) && decoded.width == width && decoded.height == height;
        }

        private static int PngDimension(byte[] bytes, int offset) =>
            (bytes[offset] << 24) | (bytes[offset + 1] << 16) | (bytes[offset + 2] << 8) | bytes[offset + 3];

        private static string TexturePath(string enemy, int index) =>
            FormattableString.Invariant($"{TextureRoot}/{enemy}/Frame-{index:D2}.png");

        private static void WriteFrames(string enemy, byte[][] frames)
        {
            Directory.CreateDirectory($"{TextureRoot}/{enemy}");
            for (int i = 0; i < frames.Length; i++)
            {
                string path = TexturePath(enemy, i);
                if (!File.Exists(path) || !File.ReadAllBytes(path).SequenceEqual(frames[i]))
                    File.WriteAllBytes(path, frames[i]);
            }
        }

        private static Sprite[] ImportFrames(string enemy, int count)
        {
            var sprites = new Sprite[count];
            for (int i = 0; i < count; i++)
            {
                string path = TexturePath(enemy, i);
                if (!(AssetImporter.GetAtPath(path) is TextureImporter importer))
                    throw new IOException($"Unity could not import {path}.");

                if (importer.textureType != TextureImporterType.Sprite ||
                    importer.spriteImportMode != SpriteImportMode.Single || importer.spritePixelsPerUnit != PixelsPerUnit ||
                    importer.filterMode != FilterMode.Point || importer.textureCompression != TextureImporterCompression.Uncompressed ||
                    importer.mipmapEnabled || importer.wrapMode != TextureWrapMode.Clamp ||
                    !importer.alphaIsTransparency || importer.npotScale != TextureImporterNPOTScale.None)
                {
                    importer.textureType = TextureImporterType.Sprite;
                    importer.spriteImportMode = SpriteImportMode.Single;
                    importer.spritePixelsPerUnit = PixelsPerUnit;
                    importer.filterMode = FilterMode.Point;
                    importer.textureCompression = TextureImporterCompression.Uncompressed;
                    importer.mipmapEnabled = false;
                    importer.wrapMode = TextureWrapMode.Clamp;
                    importer.alphaIsTransparency = true;
                    importer.npotScale = TextureImporterNPOTScale.None;
                    importer.SaveAndReimport();
                }

                sprites[i] = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (sprites[i] == null)
                    throw new IOException($"Unity could not load the Sprite at {path}.");
            }
            return sprites;
        }

        private static void SavePrefab(string enemy, Sprite[] sprites, float framesPerSecond)
        {
            string name = $"{enemy} Sprite";
            string path = $"{PrefabRoot}/{name}.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null)
            {
                var existing = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    if (ConfigurePrefab(existing, sprites, framesPerSecond))
                        WritePrefab(existing, path);
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(existing);
                }
                return;
            }

            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var prefab = new GameObject(name);
                SceneManager.MoveGameObjectToScene(prefab, scene);
                ConfigurePrefab(prefab, sprites, framesPerSecond);
                WritePrefab(prefab, path);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        private static bool ConfigurePrefab(GameObject prefab, Sprite[] sprites, float framesPerSecond)
        {
            var renderer = prefab.GetComponent<SpriteRenderer>();
            if (renderer == null)
                renderer = prefab.AddComponent<SpriteRenderer>();
            bool changed = renderer.sprite != sprites[0];
            if (changed)
                renderer.sprite = sprites[0];

            var view = prefab.GetComponent<BloomEnemySpriteView>();
            if (view == null)
            {
                view = prefab.AddComponent<BloomEnemySpriteView>();
                changed = true;
            }

            using var serialized = new SerializedObject(view);
            serialized.FindProperty("spriteRenderer").objectReferenceValue = renderer;
            serialized.FindProperty("framesPerSecond").floatValue = framesPerSecond;
            serialized.FindProperty("sideFacesLeft").boolValue = true;

            int perDirection = sprites.Length / 3;
            AssignFrames(serialized.FindProperty("downFrames"), sprites, 0, perDirection);
            AssignFrames(serialized.FindProperty("sideFrames"), sprites, perDirection, perDirection);
            AssignFrames(serialized.FindProperty("upFrames"), sprites, 2 * perDirection, perDirection);
            return serialized.ApplyModifiedPropertiesWithoutUndo() || changed;
        }

        private static void AssignFrames(SerializedProperty field, Sprite[] sprites, int first, int count)
        {
            if (field.arraySize != count)
                field.arraySize = count;
            for (int i = 0; i < count; i++)
            {
                var frame = field.GetArrayElementAtIndex(i);
                if (frame.objectReferenceValue != sprites[first + i])
                    frame.objectReferenceValue = sprites[first + i];
            }
        }

        private static void WritePrefab(GameObject prefab, string path)
        {
            PrefabUtility.SaveAsPrefabAsset(prefab, path, out bool saved);
            if (!saved)
                throw new IOException($"Unity could not save {path}.");
        }
    }
}
