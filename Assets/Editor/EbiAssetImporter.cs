using UnityEditor;
using UnityEngine;

namespace EbiHakoniwa.Editor
{
    /// <summary>
    /// Enforces crisp point-filtered uncompressed pixel-art import settings under Resources/Sprites and Prototypes.
    /// </summary>
    public class EbiAssetImporter : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            string path = assetPath.Replace("\\", "/");
            if (!path.Contains("Assets/Resources/Sprites/") && !path.Contains("Assets/Resources/Prototypes/"))
                return;

            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = 64f;
            importer.filterMode = path.Contains("Assets/Resources/Prototypes/")
                ? FilterMode.Bilinear
                : FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.alphaIsTransparency = true;
            importer.isReadable = true;
        }
    }
}
