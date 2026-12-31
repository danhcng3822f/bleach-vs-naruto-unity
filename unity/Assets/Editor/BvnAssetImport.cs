using UnityEditor;
using UnityEngine;

namespace Bvn.Editor
{
    public sealed class BvnAssetImport : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            string normalized = assetPath.Replace('\\', '/');
            if (!normalized.Contains("Assets/Resources/BVN/")) return;
            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = 1f;
            importer.mipmapEnabled = false;
            importer.isReadable = false;
            importer.alphaIsTransparency = true;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.maxTextureSize = 2048;
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.Uncompressed;

            // Keep UI, faces, and bitmap font pixel-exact (~82 MB raw total);
            // compress high-volume sprite/effect/map atlases on Android so the
            // AAR/APK stays well below the 4 GB ZIP limit and mobile RAM budgets.
            bool keepSharp = normalized.Contains("/UI/")
                || normalized.Contains("/Faces/")
                || normalized.Contains("/Font/");
            if (!keepSharp)
            {
                var android = importer.GetPlatformTextureSettings("Android");
                android.overridden = true;
                android.maxTextureSize = 2048;
                android.format = TextureImporterFormat.ASTC_6x6;
                android.textureCompression = TextureImporterCompression.Compressed;
                android.compressionQuality = 50;
                android.allowsAlphaSplitting = false;
                importer.SetPlatformTextureSettings(android);
            }
        }
    }
}
