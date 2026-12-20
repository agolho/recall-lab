using UnityEditor;

/// Everything under RecallLab/Resources/Symbols and RecallLab/Art imports as a sprite.
sealed class ArtImport : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        if (!assetPath.Contains("/RecallLab/Resources/") && !assetPath.Contains("/RecallLab/Art/")) return;
        var ti = (TextureImporter)assetImporter;
        ti.textureType = TextureImporterType.Sprite;
        ti.spriteImportMode = SpriteImportMode.Single;
        ti.mipmapEnabled = true;
        ti.alphaIsTransparency = true;
        ti.textureCompression = TextureImporterCompression.CompressedHQ;
    }
}
