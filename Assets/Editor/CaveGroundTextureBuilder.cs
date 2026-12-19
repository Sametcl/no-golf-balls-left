using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Updates only the cave shell's dirt slot, retaining its underwater sand blend.</summary>
public static class CaveGroundTextureBuilder
{
    public const string TextureFolder = "Assets/Textures/Cave/WalkwaySoil/";
    public const string AlbedoPath = TextureFolder + "CaveWalkway_Albedo.png";
    public const string NormalPath = TextureFolder + "CaveWalkway_HeightSource.png";
    public const string MaterialPath = "Assets/Materials/Cave/SurfaceContinuity/Mat_Cave_Dirt_Continuous.mat";
    // One source image covers 4.5 metres: the larger embedded stones remain human-scale.
    public const float TileMetres = 4.5f;
    public static bool Available => System.IO.File.Exists(AlbedoPath) && System.IO.File.Exists(NormalPath);

    static void PrepareHeightSource()
    {
        // Technical height derivation only: keep the supplied albedo pixels untouched.
        // A periodic low-pass removes high-frequency grain that otherwise looks embossed.
        var image = new Texture2D(2, 2, TextureFormat.RGB24, false);
        if (!ImageConversion.LoadImage(image, System.IO.File.ReadAllBytes(AlbedoPath)))
            throw new InvalidOperationException("Cannot decode supplied ground albedo.");
        int w=image.width,h=image.height;
        var pixels=image.GetPixels32();var values=new float[w*h];var buffer=new float[w*h];
        for(int i=0;i<values.Length;i++)values[i]=pixels[i].r*.299f+pixels[i].g*.587f+pixels[i].b*.114f;
        const int radius=4,diameter=radius*2+1;
        for(int pass=0;pass<3;pass++)
        {
            for(int y=0;y<h;y++)
            {
                float sum=0;for(int j=-radius;j<=radius;j++)sum+=values[y*w+(j+w)%w];
                for(int x=0;x<w;x++)
                {
                    buffer[y*w+x]=sum/diameter;
                    sum+=values[y*w+(x+radius+1)%w]-values[y*w+(x-radius+w)%w];
                }
            }
            for(int x=0;x<w;x++)
            {
                float sum=0;for(int j=-radius;j<=radius;j++)sum+=buffer[((j+h)%h)*w+x];
                for(int y=0;y<h;y++)
                {
                    values[y*w+x]=sum/diameter;
                    sum+=buffer[((y+radius+1)%h)*w+x]-buffer[((y-radius+h)%h)*w+x];
                }
            }
        }
        // Albedo brightness is not physical height: compress its range to avoid deep craters.
        for(int i=0;i<pixels.Length;i++){byte v=(byte)Mathf.Clamp(Mathf.RoundToInt(128+(values[i]-128)*.20f),0,255);pixels[i]=new Color32(v,v,v,255);}
        image.SetPixels32(pixels);image.Apply();
        byte[] bytes=image.EncodeToPNG();UnityEngine.Object.DestroyImmediate(image);
        if(!System.IO.File.ReadAllBytes(NormalPath).SequenceEqual(bytes))System.IO.File.WriteAllBytes(NormalPath,bytes);
    }

    static Texture2D Import(string path, bool normal)
    {
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        if (importer == null) throw new InvalidOperationException("Missing ground texture: " + path);
        importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        importer.convertToNormalmap = normal;
        importer.heightmapScale = .25f;
        importer.normalmapFilter = TextureImporterNormalFilter.Standard;
        importer.sRGBTexture = !normal;
        importer.alphaSource = TextureImporterAlphaSource.None;
        importer.wrapMode = TextureWrapMode.Repeat;
        importer.filterMode = FilterMode.Trilinear;
        importer.mipmapEnabled = true;
        importer.anisoLevel = 8;
        importer.maxTextureSize = 2048;
        importer.textureCompression = TextureImporterCompression.CompressedHQ;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    public static void Apply(Transform cave)
    {
        if (!Available) return;
        var shell = cave.GetComponentsInChildren<MeshRenderer>(true).Single(r => r.name == "Cave_Shell");
        var slots = shell.sharedMaterials;
        int dirtSlot = Array.FindIndex(slots, m => m && (m.name == "Mat_Cave_Dirt" || m.name == "Mat_Cave_Dirt_Continuous"));
        if (dirtSlot < 0) throw new InvalidOperationException("Cave shell dirt material slot not found; refusing to replace another surface.");
        var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (!material || material.shader.name != "Golf/Cave Ground Transition")
            throw new InvalidOperationException("Apply Fix Cave Floor And Dome first; the shore transition material is required.");

        PrepareHeightSource();
        material.SetTexture("_BaseMap", Import(AlbedoPath, false));
        material.SetTexture("_BumpMap", Import(NormalPath, true));
        material.SetTextureScale("_BaseMap", Vector2.one);
        material.SetTextureScale("_BumpMap", Vector2.one);
        material.SetColor("_BaseColor", Color.white);
        material.SetFloat("_DesaturateBase", 0);
        material.SetFloat("_TextureContrast", 1);
        material.SetFloat("_TileScale", 1f / TileMetres);
        material.SetFloat("_DualScaleBlend", 0);
        material.SetFloat("_MacroContrast", 0);
        material.SetFloat("_BumpScale", .68f);
        material.SetFloat("_Metallic", 0);
        material.SetFloat("_Smoothness", .26f);
        material.SetFloat("_WetSmoothness", .38f);
        material.SetFloat("_WetnessRange", .62f);
        material.SetFloat("_WetAlbedoDarken", .05f);
        // The source already contains moss and soil relief; unrelated old maps must not repaint it.
        material.SetFloat("_MossAmount", 0);
        material.SetFloat("_OcclusionStrength", 0);
        material.SetFloat("_ReceiveShadows", 1);
        material.enableInstancing = true;
        EditorUtility.SetDirty(material);

        // Preserve other material slots and renderer lighting settings.
        if (slots[dirtSlot] != material)
        {
            slots[dirtSlot] = material;
            shell.sharedMaterials = slots;
            PrefabUtility.RecordPrefabInstancePropertyModifications(shell);
        }
        CaveWalkwayReliefBuilder.Apply(cave,shell,dirtSlot);
    }

    [MenuItem("Golf Prototype/Apply Cave Ground Texture")]
    public static void Rebuild()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play Mode before applying cave ground texture.");
        var cave = GameObject.Find("Cave_Root");
        if (!cave) throw new InvalidOperationException("Open the cave scene first.");
        Apply(cave.transform);
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(cave.scene);
        EditorSceneManager.SaveScene(cave.scene);
        Debug.Log("[CaveGround] Soil detail enhanced with normal strength .68 and subtle baked walkway relief. Matte soil, gentle shoreline dampness and existing texture retained; shell collider follows the surface.");
    }
}
