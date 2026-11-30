using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Bloom
{
    internal static class BloomLocalRepairImporter
    {
        private const string AssetPath = "Assets/Resources/" + BloomItemArt.LocalRepairPath + ".png";
        private static readonly RectInt RepairTile = new RectInt(19, 8, 12, 18);

        [MenuItem("Bloom/Import Local Repair Sprite…")]
        private static void ImportFromMenu()
        {
            string path = EditorUtility.OpenFilePanel("Select iPixl’s items_7.png", "", "png");
            if (string.IsNullOrEmpty(path)) return;

            try
            {
                ImportSheet(path);
                EditorUtility.DisplayDialog("Bloom", "Imported the red repair sprite for this project.", "OK");
            }
            catch (Exception error)
            {
                EditorUtility.DisplayDialog("Repair sprite import failed", error.Message, "OK");
            }
        }

        internal static void ImportSheet(string path)
        {
            long length = new FileInfo(path).Length;
            if (length < 33 || length > 64 * 1024)
                throw new InvalidDataException("Choose iPixl’s 98 × 55 items_7.png sheet.");

            var sheet = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            var repair = new Texture2D(RepairTile.width, RepairTile.height, TextureFormat.RGBA32, false);
            byte[] cropped;
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                if (bytes[0] != 137 || bytes[1] != 'P' || bytes[2] != 'N' || bytes[3] != 'G' ||
                    !ImageConversion.LoadImage(sheet, bytes) || sheet.width != 98 || sheet.height != 55)
                    throw new InvalidDataException("Choose iPixl’s 98 × 55 items_7.png sheet.");

                repair.SetPixels(sheet.GetPixels(RepairTile.x, RepairTile.y, RepairTile.width, RepairTile.height));
                repair.Apply(false);
                cropped = ImageConversion.EncodeToPNG(repair);
            }
            finally
            {
                Object.DestroyImmediate(sheet);
                Object.DestroyImmediate(repair);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(AssetPath));
            File.WriteAllBytes(AssetPath, cropped);
            AssetDatabase.ImportAsset(AssetPath, ImportAssetOptions.ForceSynchronousImport);
            if (!(AssetImporter.GetAtPath(AssetPath) is TextureImporter importer))
                throw new IOException("Unity could not import the red repair sprite.");

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = 64f;
            importer.filterMode = FilterMode.Point;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.SaveAndReimport();
            BloomItemArt.RefreshLocalRepair();
        }
    }
}
