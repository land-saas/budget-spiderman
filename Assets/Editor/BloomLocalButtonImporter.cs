using System;
using System.IO;
using System.IO.Compression;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Bloom
{
    internal static class BloomLocalButtonImporter
    {
        private const string ArchiveEntry = "Freebuttons/LongButtons2.png";
        private const string AssetPath = "Assets/Resources/" + BloomButtonArt.ResourcePath + ".png";

        [MenuItem("Bloom/Import Local UI Buttons…")]
        private static void ImportFromMenu()
        {
            string path = EditorUtility.OpenFilePanel("Select ToffeeCraft’s Freebuttons.zip", "", "zip");
            if (string.IsNullOrEmpty(path)) return;

            try
            {
                ImportArchive(path);
                EditorUtility.DisplayDialog("Bloom", "Imported the local button skin. Clear Menu Button Sheet on the Bloom Theme and enter Play mode to preview it.", "OK");
            }
            catch (Exception error)
            {
                EditorUtility.DisplayDialog("Button import failed", error.Message, "OK");
            }
        }

        internal static void ImportArchive(string path)
        {
            using var stream = File.OpenRead(path);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
            ZipArchiveEntry entry = archive.GetEntry(ArchiveEntry);
            if (entry == null || entry.Length < 33 || entry.Length > 16 * 1024)
                throw new InvalidDataException("Select the Freebuttons ZIP containing " + ArchiveEntry + ".");

            using var reader = new BinaryReader(entry.Open());
            byte[] bytes = reader.ReadBytes((int)entry.Length);
            if (bytes.Length != entry.Length || reader.BaseStream.ReadByte() != -1 ||
                bytes[0] != 137 || bytes[1] != 'P' || bytes[2] != 'N' || bytes[3] != 'G' ||
                bytes[12] != 'I' || bytes[13] != 'H' || bytes[14] != 'D' || bytes[15] != 'R' ||
                ReadDimension(bytes, 16) != BloomButtonArt.SheetWidth || ReadDimension(bytes, 20) != BloomButtonArt.SheetHeight)
                throw new InvalidDataException("The button sheet must be a 64 × 48 PNG.");

            var decoded = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!ImageConversion.LoadImage(decoded, bytes) || decoded.width != BloomButtonArt.SheetWidth ||
                    decoded.height != BloomButtonArt.SheetHeight)
                    throw new InvalidDataException("Unity could not decode the supplied button sheet.");
            }
            finally
            {
                Object.DestroyImmediate(decoded);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(AssetPath));
            File.WriteAllBytes(AssetPath, bytes);
            AssetDatabase.ImportAsset(AssetPath, ImportAssetOptions.ForceSynchronousImport);
            if (!(AssetImporter.GetAtPath(AssetPath) is TextureImporter importer))
                throw new IOException("Unity could not import the button texture.");

            importer.filterMode = FilterMode.Point;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.SaveAndReimport();
        }

        private static int ReadDimension(byte[] bytes, int offset) =>
            (bytes[offset] << 24) | (bytes[offset + 1] << 16) | (bytes[offset + 2] << 8) | bytes[offset + 3];
    }
}
