using System;
using System.Linq;
using GolfPrototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>Restrained, low-opacity native URP moss decals from the imported pack.</summary>
public static class CaveMossDecalBuilder
{
    public static bool Available=>System.IO.File.Exists("Assets/Materials/Cave/MossDecals/Mat_CaveMoss2.mat");
    public static void Apply(Transform cave,MeshCollider shell)
    {
        foreach(string name in new[]{"PC_Renderer","Mobile_Renderer"})
        {
            var data=AssetDatabase.LoadAssetAtPath<UniversalRendererData>($"Assets/Settings/{name}.asset");
            var feature=data.rendererFeatures.OfType<DecalRendererFeature>().FirstOrDefault();
            if(!feature)
            {
                feature=ScriptableObject.CreateInstance<DecalRendererFeature>();feature.name="Cave Moss Decals";
                AssetDatabase.AddObjectToAsset(feature,data);data.rendererFeatures.Add(feature);
                var serialized=new SerializedObject(feature);
                serialized.FindProperty("m_Settings.technique").intValue=2; // ScreenSpace: no additional DBuffer normal prepass.
                serialized.FindProperty("m_Settings.maxDrawDistance").floatValue=38;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            feature.SetActive(true);
            var rendererData=new SerializedObject(data);var map=rendererData.FindProperty("m_RendererFeatureMap");
            map.arraySize=data.rendererFeatures.Count;
            for(int i=0;i<map.arraySize;i++)
            {
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(data.rendererFeatures[i],out string featureGuid,out long fileId);
                map.GetArrayElementAtIndex(i).longValue=fileId;
            }
            rendererData.ApplyModifiedPropertiesWithoutUndo();data.SetDirty();EditorUtility.SetDirty(data);
        }
        var mats=new Material[2];int[] ids={2,5};
        for(int i=0;i<2;i++)
        {
            var material=AssetDatabase.LoadAssetAtPath<Material>($"Assets/Materials/Cave/MossDecals/Mat_CaveMoss{ids[i]}.mat");
            string texturePath=$"Assets/Textures/Cave/MossDecals/MossRock{ids[i]}_Albedo.png";
            var importer=(TextureImporter)AssetImporter.GetAtPath(texturePath);
            if(!importer.alphaIsTransparency||importer.maxTextureSize!=2048||importer.textureCompression!=TextureImporterCompression.CompressedHQ)
            {
                importer.alphaIsTransparency=true;importer.sRGBTexture=true;importer.mipmapEnabled=true;
                importer.maxTextureSize=2048;importer.anisoLevel=4;importer.textureCompression=TextureImporterCompression.CompressedHQ;importer.SaveAndReimport();
            }
            material.SetTexture("Base_Map",AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath));
            string normalPath=$"Assets/Textures/Cave/MossDecals/MossRock{ids[i]}_Normal.png";
            var normalImporter=(TextureImporter)AssetImporter.GetAtPath(normalPath);
            if(normalImporter.textureType!=TextureImporterType.NormalMap||normalImporter.maxTextureSize!=2048)
            {
                normalImporter.textureType=TextureImporterType.NormalMap;normalImporter.sRGBTexture=false;
                normalImporter.maxTextureSize=2048;normalImporter.anisoLevel=4;normalImporter.textureCompression=TextureImporterCompression.CompressedHQ;normalImporter.SaveAndReimport();
            }
            material.SetTexture("Normal_Map",AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath));
            material.SetTexture("_ShadowTex",null);material.SetFloat("Normal_Blend",.38f);
            material.enableInstancing=true;EditorUtility.SetDirty(material);mats[i]=material;
        }
        var previous=cave.Find("MossDecals");if(previous)UnityEngine.Object.DestroyImmediate(previous.gameObject);
        var root=new GameObject("MossDecals").transform;root.SetParent(cave,false);
        // Replace the previous procedural stains so opacity does not accumulate.
        var blend=cave.Find("Vegetation/Moss_SurfaceTransitions");
        if(blend){blend.gameObject.SetActive(false);PrefabUtility.RecordPrefabInstancePropertyModifications(blend.gameObject);}
        var vegetation=cave.Find("Vegetation");
        if(vegetation)foreach(var child in vegetation.Cast<Transform>().ToArray())
            if(child.name.StartsWith("Moss_Cushion_")||child.name.StartsWith("Moss_Spread_"))
                UnityEngine.Object.DestroyImmediate(child.gameObject);
        var random=new System.Random(18122026);int count=0;
        float Range(float a,float b)=>Mathf.Lerp(a,b,(float)random.NextDouble());
        Vector3 At(float angle,float radius,float y){var p=CaveHall.At(angle*Mathf.Deg2Rad,radius);return new Vector3(p.x,y,p.y);}
        void Patch(Vector3 surface,Vector3 normal,float width,float height,float opacity,bool wall)
        {
            var go=new GameObject((wall?"WallMoss_":"GroundMoss_")+(++count).ToString("00"));go.transform.SetParent(root,true);
            // A shallow volume projects only into its receiving surface.
            go.transform.SetPositionAndRotation(surface+normal*.04f,Quaternion.LookRotation(-normal,wall?Vector3.up:Vector3.forward)*Quaternion.Euler(0,0,wall?Range(-18,18):Range(-180,180)));
            var decal=go.AddComponent<DecalProjector>();decal.material=mats[count%4==0?1:0];
            decal.size=new Vector3(width,height,wall?.18f:.14f);decal.pivot=new Vector3(0,0,decal.size.z*.5f);
            decal.fadeFactor=opacity;decal.drawDistance=38;decal.fadeScale=.75f;
            decal.startAngleFade=45;decal.endAngleFade=75;
        }
        foreach(float angle in new[]{7f,34f,67f,98f,132f,220f,251f,282f,315f,345f})
        {
            var ray=new Ray(At(angle,18.35f,6.2f),Vector3.down);
            if(shell.Raycast(ray,out var floor,7)&&floor.point.y>CaveHall.WaterLevel+.3f)
                Patch(floor.point,floor.normal,Range(3.3f,4.4f),Range(1.8f,2.5f),Range(.65f,.78f),false);
        }
        foreach(float angle in new[]{22f,87f,146f,214f,277f,332f})
        {
            var p=At(angle+2,17.65f,6.2f);
            if(shell.Raycast(new Ray(p,Vector3.down),out var floor,7)&&floor.point.y>3.5f)
                Patch(floor.point,floor.normal,3.0f,2.0f,.70f,false);
        }
        foreach(float angle in new[]{14f,57f,103f,139f,222f,263f,304f,343f})
        {
            var radial=(At(angle,1,0)-At(angle,0,0)).normalized;
            if(shell.Raycast(new Ray(At(angle,16.9f,4.25f),radial),out var wall,5))
                Patch(wall.point,wall.normal,Range(2.8f,3.8f),Range(1.2f,1.6f),Range(.46f,.58f),true);
        }
        AssetDatabase.SaveAssets();Debug.Log($"[CaveMoss] {count} detailed 2K native URP moss decals with original normals; obsolete flat moss clumps removed.");
    }
    [MenuItem("Golf Prototype/Apply Subtle Cave Moss")]
    public static void Rebuild()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Run outside Play Mode");
        var cave=GameObject.Find("Cave_Root");var shell=cave.GetComponentsInChildren<MeshCollider>().First(c=>c.name=="Cave_Shell");
        Apply(cave.transform,shell);EditorSceneManager.MarkSceneDirty(cave.scene);EditorSceneManager.SaveScene(cave.scene);
    }
}
