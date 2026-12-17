using System;
using System.Linq;
using GolfPrototype;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Connected wall gardens, vault drapes, root links and low ground margins.</summary>
public static class CaveIvyCompositionBuilder
{
    public static void Compose(Transform cave,MeshCollider shell,GameObject[] prefabs)
    {
        var previous=cave.Find("SuppliedIvy");if(previous)UnityEngine.Object.DestroyImmediate(previous.gameObject);
        var legacy=cave.Find("Vegetation");
        if(legacy)foreach(var child in legacy.Cast<Transform>().ToArray())
            if(child.name.StartsWith("Vine_")||child.name.StartsWith("Root_"))UnityEngine.Object.DestroyImmediate(child.gameObject);
        var root=new GameObject("SuppliedIvy").transform;root.SetParent(cave,false);
        Transform Group(string name,Transform parent=null){var t=new GameObject(name).transform;t.SetParent(parent?parent:root,false);return t;}
        var walls=Group("WallGardens");var ceiling=Group("CeilingCanopies");var ground=Group("GroundMargins");
        var roots=Group("RootConnections");var accents=Group("FormationAccents");var entrance=Group("EntranceDrapes");
        var random=new System.Random(19122026);float Range(float a,float b)=>Mathf.Lerp(a,b,(float)random.NextDouble());
        var broadFan=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Cave/Vegetation/Vine_Wall_Fan.prefab");
        var broadCreeper=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Cave/Vegetation/Vine_Wall_Creeper.prefab");
        Vector3 Radial(float angle){float a=angle*Mathf.Deg2Rad;return new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));}
        Vector3 At(float angle,float radius,float y){var p=CaveHall.At(angle*Mathf.Deg2Rad,radius);return new Vector3(p.x,y,p.y);}
        Vector3 Roof(float angle,float radius)
        {
            if(!shell.Raycast(new Ray(At(angle,radius,4.85f),Vector3.up),out var hit,17))throw new InvalidOperationException("Missing canopy roof "+angle+" / "+radius);
            return hit.point;
        }
        RaycastHit Wall(float angle,float y)
        {
            if(!shell.Raycast(new Ray(At(angle,14.8f,y),Radial(angle)),out var hit,8))throw new InvalidOperationException("Missing ivy wall "+angle+" / "+y);
            return hit;
        }
        Vector3 Floor(float angle,float radius)
        {
            if(!shell.Raycast(new Ray(At(angle,radius,6.3f),Vector3.down),out var hit,8))throw new InvalidOperationException("Missing ivy margin floor");
            return hit.point;
        }
        int plants=0,rootCount=0;
        GameObject Place(GameObject prefab,Transform parent,string role,Vector3 p,Quaternion q,Vector3 scale)
        {
            var go=(GameObject)PrefabUtility.InstantiatePrefab(prefab,parent);go.name=role+"_"+(++plants).ToString("000");
            go.transform.SetPositionAndRotation(p,q);go.transform.localScale=scale;
            PrefabUtility.RecordPrefabInstancePropertyModifications(go.transform);return go;
        }
        void WallPlant(int variant,Transform parent,string role,float angle,float height,float scale,float lean=0)
        {
            var hit=Wall(angle,height);var inward=new Vector3(hit.normal.x,0,hit.normal.z).normalized;
            var p=hit.point+inward*.13f;
            if(variant>=2)
            {
                var origin=hit.point+inward*.24f;origin.y=6.3f;
                if(!shell.Raycast(new Ray(origin,Vector3.down),out var floor,8))throw new InvalidOperationException("Root skirt floor missing");
                p.y=floor.point.y+.035f;
            }
            Place(prefabs[variant],parent,role,p,Quaternion.LookRotation(-inward)*Quaternion.Euler(0,Range(-2,2),lean),Vector3.one*scale);
        }
        void Canopy(float angle,float radius,float scale,bool longTail=false)
        {
            if(longTail&&angle>262&&angle<278&&radius<16.5f)return; // Reference-view hero sightline stays open.
            var p=Roof(angle,radius)+Vector3.up*.08f;
            int variant=longTail?(plants%2):4+plants%2;
            Place(prefabs[variant],ceiling,longTail?"VaultTail":"VaultCanopy",p,
                Quaternion.LookRotation(Radial(angle))*Quaternion.Euler(0,Range(-9,9),Range(-5,5)),Vector3.one*scale);
        }
        void GroundPatch(float angle,float radius,float scale,float yaw)
        {
            var p=Floor(angle,radius)-Vector3.up*.015f;
            if(p.y<CaveHall.WaterLevel+.6f)return; // Keep the inlet's descending wet ramp clear.
            Place(prefabs[6+plants%2],ground,"GroundCreep",p,Quaternion.Euler(0,yaw,0),Vector3.one*scale);
        }
        void WallCover(Transform garden,float angle,float y,float scale)
        {
            var hit=Wall(angle,y);var inward=new Vector3(hit.normal.x,0,hit.normal.z).normalized;
            Place(plants%2==0?broadFan:broadCreeper,garden,"BroadWallCover",hit.point+inward*.17f,
                Quaternion.LookRotation(-inward)*Quaternion.Euler(0,Range(-2,2),Range(-15,15)),Vector3.one*scale);
        }
        var rootPrefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Cave/Vegetation/Root_CeilingSwag.prefab");
        void Root(string name,Vector3 p,Quaternion rotation,Vector3 scale)
        {
            var go=(GameObject)PrefabUtility.InstantiatePrefab(rootPrefab,roots);go.name=name+"_"+(++rootCount).ToString("00");
            go.transform.SetPositionAndRotation(p,rotation);go.transform.localScale=scale;
            PrefabUtility.RecordPrefabInstancePropertyModifications(go.transform);
        }
        void RoofLink(float angle,float radius,float halfAngle,float sag)
        {
            Vector3 a=Roof(angle-halfAngle,radius)+Vector3.up*.07f,b=Roof(angle+halfAngle,radius)+Vector3.up*.07f;
            Vector3 delta=b-a,up=Vector3.ProjectOnPlane(Vector3.up,delta).normalized;
            Root("CeilingRootLink",(a+b)*.5f,Quaternion.LookRotation(Vector3.Cross(delta.normalized,up),up),new Vector3(delta.magnitude/5.4f,sag,.85f));
        }
        // Eight broad, asymmetric gardens. Each has upper canopy, trailing columns
        // and a lower skirt instead of a regularly spaced row of isolated cards.
        float[] zones={12,53,96,138,212,253,295,337};
        for(int i=0;i<zones.Length;i++)
        {
            float center=zones[i];var garden=Group("WallGarden_"+(i+1).ToString("00"),walls);
            for(int j=0;j<2;j++)
            {
                float angle=center+(j-.5f)*10.6f+Range(-1.1f,1.1f);
                float top=Mathf.Min(9.35f,Roof(angle,18.3f).y-.22f)-Range(0,.35f);
                WallPlant((i+j)%2,garden,"UpperDrape",angle,top,Range(.96f,1.23f),Range(-7,7));
            }
            float cascade=center+(i%2==0?-3.3f:3.8f);
            WallPlant(i%2,garden,"LowerCascade",cascade,Range(7.45f,7.85f),Range(.91f,1.05f),Range(-9,9));
            WallCover(garden,center-3.8f,Range(9.0f,9.3f),Range(1.02f,1.18f));
            WallCover(garden,center+4.3f,Range(7.65f,8.0f),Range(1.02f,1.15f));
            WallCover(garden,center+.5f,Range(8.55f,8.9f),Range(1.08f,1.24f));
            for(int j=0;j<2;j++)WallPlant(2+(i+j)%2,garden,"RootSkirt",center+(j==0?-7.1f:6.2f),4.35f,Range(.93f,1.16f),Range(-6,6));
            var trunk=Wall(center,6.55f);Vector3 inward=new Vector3(trunk.normal.x,0,trunk.normal.z).normalized;
            float floorY=Floor(center,18.6f).y,topY=Mathf.Min(9.3f,Roof(center,18.3f).y-.12f);
            var stem=trunk.point+inward*.21f;stem.y=(floorY+topY)*.5f;
            Root("WallRootTrunk",stem,Quaternion.LookRotation(-inward)*Quaternion.Euler(0,0,i%2==0?90:-90),new Vector3((topY-floorY)/5.4f,.86f,.7f));
            if(i%2==0)Root("WallRootBranch",stem+inward*.08f+Vector3.up*.2f,Quaternion.LookRotation(-inward)*Quaternion.Euler(0,0,-63),new Vector3(.66f,.65f,.6f));
            for(int j=0;j<3;j++)
            {
                if(j==1)
                {
                    var p=Roof(center+2.5f,18.2f)-Vector3.up*.19f;
                    Place(broadFan,ceiling,"BroadVaultGrowth",p,Quaternion.LookRotation(Radial(center+2.5f))*Quaternion.Euler(110,0,0),Vector3.one*Range(.95f,1.15f));
                }
                else Canopy(center+(j-1)*7.8f,Range(16.8f,18.0f),Range(.93f,1.23f));
                GroundPatch(center+(j-1)*6.6f,Range(17.55f,18.05f),Range(.9f,1.23f),90-center+Range(-24,24));
            }
            if(i%2==0)Place(broadFan,ground,"BroadGroundGrowth",Floor(center+4,18.35f)+Vector3.up*.035f,
                Quaternion.LookRotation(Radial(center+4))*Quaternion.Euler(90,0,0),new Vector3(.79f,.72f,.72f));
            if(i!=4)Canopy(center+Range(-3,3),16.4f,Range(.76f,.96f),true);
            RoofLink(center,16.9f,10.5f,Range(.7f,1.05f));
            if(i%2==0)RoofLink(center+3.5f,18.0f,8.2f,.8f);
        }
        // Lower foliage also spreads around lantern feet and wall-side rocks,
        // leaving the inner walking lane and the water's edge legible.
        foreach(float lamp in new[]{22f,87f,146f,214f,277f,332f})
        {
            GroundPatch(lamp-2.5f,17.9f,Range(.88f,1.15f),Range(0,360));
            GroundPatch(lamp+4,18.15f,Range(.85f,1.1f),Range(0,360));
        }
        // Reference-like overhead growth reaches inward from the rim. Short
        // patches stay above the pool; hanging accents flank the hero sightline.
        foreach(float a in new[]{15f,48f,82f,116f,148f,213f,247f,285f,320f,350f})
            Canopy(a,Range(12.8f,14.2f),Range(1.02f,1.24f));
        foreach(float a in new[]{34f,96f,143f,231f,292f,338f})RoofLink(a,13.8f,16.5f,Range(.9f,1.25f));
        var longIvy=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Cave/Vegetation/Vine_Hanging_Long.prefab");
        foreach(float a in new[]{35f,127f,231f,320f})
            Place(longIvy,ceiling,"OverheadLeafTrail",Roof(a,13.8f)+Vector3.up*.04f,
                Quaternion.LookRotation(Radial(a)),Vector3.one*Range(1.02f,1.18f));
        // Frame the inlet shoulders, with no curtain across the river opening.
        foreach(float a in new[]{159f,201f})
        {
            var p=Roof(a,18.0f)+Vector3.up*.07f;
            Place(prefabs[4+plants%2],entrance,"ArchCanopy",p,Quaternion.LookRotation(Radial(a)),Vector3.one*1.05f);
            WallPlant(plants%2,entrance,"ArchSideDrape",a,Mathf.Min(p.y-.1f,8.95f),1.02f,a<180?-10:10);
            WallCover(entrance,a,Mathf.Min(p.y-.12f,8.95f),1.08f);
        }
        // Fit the existing winding root assets to the real formations. They follow
        // the peripheral rock geometry rather than floating at a guessed height.
        var pillarWrap=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Cave/Vegetation/Vine_Pillar.prefab");
        var hangingWrap=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Cave/Vegetation/Vine_Stalactite_Wrap.prefab");
        var standingWrap=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Cave/Vegetation/Vine_Stalagmite.prefab");
        foreach(var pillar in cave.GetComponentsInChildren<Transform>().Where(t=>t.name.StartsWith("Prop_Pillar_")).ToArray())
        {
            var renderer=pillar.GetComponent<Renderer>();if(!renderer)continue;var b=renderer.bounds;
            var p=pillar.position;p.y=Mathf.Max(b.min.y+.7f,b.max.y-5.0f);
            var wrapped=Place(pillarWrap,accents,"PillarRootWrap",p,Quaternion.Euler(0,pillar.eulerAngles.y,0),new Vector3(.93f,.96f,.93f));
            var direction=(new Vector3(p.x,0,p.z)-new Vector3(CaveHall.Center.x,0,CaveHall.Center.y)).normalized;
            var leaves=p;leaves.y=Mathf.Min(b.max.y-.4f,9.2f);leaves-=direction*.38f;
            Place(prefabs[plants%2],accents,"PillarLeafTrail",leaves,Quaternion.LookRotation(direction),new Vector3(.38f,.83f,.7f));
        }
        int formation=0;
        foreach(var t in cave.GetComponentsInChildren<Transform>().ToArray())
        {
            bool hanging=t.name.StartsWith("Ceiling_Stalactite_");bool standing=t.name=="Prop_WaterStalagmite";
            if(!hanging&&!standing)continue;
            if(hanging&&formation++%3!=0)continue;
            var filter=t.GetComponent<MeshFilter>();if(!filter)continue;
            float height=filter.sharedMesh.bounds.size.y*t.lossyScale.y;
            float radius=Mathf.Max(.28f,filter.sharedMesh.bounds.extents.x)*t.lossyScale.x;
            Place(standing?standingWrap:hangingWrap,accents,standing?"StalagmiteWrap":"StalactiteWrap",t.position,t.rotation,
                new Vector3(radius/(standing?.35f:.4f),height/3.6f,radius/(standing?.35f:.4f)));
        }
        foreach(var renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=true;
            PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
        }
        Debug.Log($"[IvyComposition] {plants} plant placements, {rootCount} anchored root connections, eight layered wall gardens; original cave surfaces/lights preserved.");
    }
}
