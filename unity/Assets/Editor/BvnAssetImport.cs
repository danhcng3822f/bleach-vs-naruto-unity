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

            // Keep UI, faces, cut-in portraits, map previews, and bitmap font pixel-exact.
            bool keepSharp = normalized.Contains("/UI/")
                || normalized.Contains("/Faces/")
                || normalized.Contains("/BsFaces/")
                || normalized.Contains("/Maps/Previews/")
                || normalized.Contains("/Font/");
            if (keepSharp) return;

            // Every atlas_*.png is verified multiple-of-4 (748 files, 5.27 GiB raw RGBA32).
            // Use DXT5Crunched on Standalone (Linux/Windows) to shrink unpacked disk size
            // from ~5.5 GB to ~450-550 MB and cut runtime VRAM by 4x.
            if (normalized.Contains("/atlas_"))
            {
                var standalone = importer.GetPlatformTextureSettings("Standalone");
                standalone.overridden = true;
                standalone.maxTextureSize = 2048;
                standalone.format = TextureImporterFormat.DXT5Crunched;
                standalone.textureCompression = TextureImporterCompression.Compressed;
                standalone.crunchedCompression = true;
                standalone.compressionQuality = 50;
                importer.SetPlatformTextureSettings(standalone);
            }

            // Compress high-volume sprite/effect/map atlases on Android so the
            // AAR/APK stays well below the 4 GB ZIP limit and mobile RAM budgets.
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
