using UnityEditor;

/// <summary>
/// Automatically imports every PNG placed in Assets/Resources/UI/Icons/ with
/// crisp Kaiser Trilinear mipmaps, Single Sprite mode, and Uncompressed quality
/// so small HUD & Shop icons NEVER look pixelated.
/// </summary>
public class HudIconImportPostprocessor : AssetPostprocessor
{
    private void OnPreprocessTexture()
    {
        if (string.IsNullOrEmpty(assetPath)) return;
        if (!assetPath.StartsWith("Assets/Resources/UI/Icons/")) return;
        if (!assetPath.EndsWith(".png")) return;

        var ti = assetImporter as TextureImporter;
        if (ti != null)
        {
            GolfPrototypeBuilder.ApplyCrispHudIconImportSettings(ti);
        }
    }
}
