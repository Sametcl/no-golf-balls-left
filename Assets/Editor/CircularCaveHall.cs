using System;
using UnityEditor;
using UnityEngine;
using GolfPrototype;

public static partial class CaveAtmosphereBuilder
{
    private static GameObject LoadCavePrefab(string name)
    {
        return AssetDatabase.LoadAssetAtPath<GameObject>($"{CavePrefabsFolder}/{name}.prefab");
    }

    private static void BuildCircularHall(Transform props, Transform lights, MeshCollider shell)
    {
        Vector3 Surface(float angle, float radius, bool ceiling = false)
        {
            Vector2 xz = CaveHall.At(angle * Mathf.Deg2Rad, radius);
            var origin = new Vector3(xz.x, 6.25f, xz.y);
            if (!shell.Raycast(new Ray(origin, ceiling ? Vector3.up : Vector3.down), out var hit, 16f))
                throw new InvalidOperationException($"Missing cave surface at {xz} (ceiling={ceiling})");
            return hit.point;
        }

        GameObject Place(GameObject prefab, string name, Vector3 point, float yaw, Vector3 scale)
        {
            return InstantiateProp(prefab, name, props, point, Quaternion.Euler(0, yaw, 0), scale,
                StaticEditorFlags.OccludeeStatic);
        }

        var lantern = LoadCavePrefab("Prop_LanternPost");
        var crate = LoadCavePrefab("Prop_CaveCrate");
        var rock = LoadCavePrefab("Prop_CaveBoulder");
        var amber = new Color(1f, 0.68f, 0.32f);
        // The inlet lies at 180 degrees. Leave the middle of each bank free for walking.
        float[] lanternAngles = { 22, 87, 146, 214, 277, 332 };
        for (int i = 0; i < lanternAngles.Length; i++)
        {
            float angle = lanternAngles[i];
            Vector3 foot = Surface(angle, 18.05f);
            var post = Place(lantern, $"Prop_LanternPost_{i + 1:00}", foot - Vector3.up * 0.04f,
                -angle, Vector3.one);
            Vector3 bulb = post.transform.TransformPoint(new Vector3(-0.72f, 2.55f, 0));
            CreatePointLight(lights, $"Light_Lantern_{i + 1:00}", bulb, amber, 16.5f, 18f);
            if (i == 2 || i == 3)
                CreateHeroSpotShadowLight(lights, $"Light_LanternShadowSpot_{i + 1:00}", bulb,
                    amber, 4.8f, 10.2f, 110f);
            Place(crate, $"Prop_CaveCrate_{i + 1:00}", Surface(angle + 8, 18.35f), i * 47 + 12,
                Vector3.one * (i % 2 == 0 ? 1.08f : 0.86f));
            Place(rock, $"Prop_CaveBoulder_{i + 1:00}", Surface(angle - 8, 18.55f), i * 65,
                new Vector3(1.1f, 0.8f, 1.25f));
        }

        var dock = LoadCavePrefab("Prop_WoodDock");
        float[] dockAngles = { 92, 244, 327 };
        for (int i = 0; i < dockAngles.Length; i++)
        {
            float angle = dockAngles[i];
            Vector3 root = Surface(angle, CaveHall.ShoreRadius(angle * Mathf.Deg2Rad) + 0.94f);
            Place(dock, $"Prop_WoodDock_{i + 1:00}", root, -angle, Vector3.one);
        }

        var crystals = CaveReferenceProps.Prefab("Prop_ReferenceCrystal", "Mat_Crystal_Blue");
        var clusters = new (float angle, float shoreOffset, float scale)[]
        {
            (12, .35f, 1.10f), (61, -.20f, 1.04f), (115, .45f, 1.20f), (151, -.12f, 1.25f),
            (209, .25f, 1.32f), (259, -.18f, 1.08f), (303, .38f, 1.26f), (344, -.15f, 1.12f)
        };
        for (int i = 0; i < clusters.Length; i++)
        {
            var (angle, offset, scale) = clusters[i];
            float radius = CaveHall.ShoreRadius(angle * Mathf.Deg2Rad) + offset;
            Vector3 foot = Surface(angle, radius) - Vector3.up * 0.08f;
            Place(crystals, $"Prop_CrystalCluster_{i + 1:00}", foot, i * 79, Vector3.one * scale);
            if (i % 2 == 0)
                CreatePointLight(lights, $"Light_Crystal_{i + 1:00}", foot + Vector3.up * 1.65f,
                    new Color(0.14f, 0.70f, 1f), 6.5f, 10f);
        }
        // The original submerged fill lights follow the pool, clear of the island.
        for (int i = 0; i < 4; i++)
        {
            Vector2 point = CaveHall.At((i * 90f + 43f) * Mathf.Deg2Rad, 10.2f);
            CreatePointLight(lights, $"Light_UW_Lagoon_{i + 1:00}", new Vector3(point.x, 1.25f, point.y),
                new Color(0.24f, 0.76f, 0.88f), 11.5f, 14.5f);
        }
        Vector3 poolCrystal=Surface(61,12f);poolCrystal.y=CaveHall.WaterLevel-.13f;
        Place(crystals,"Prop_PoolCrystal",poolCrystal,65,Vector3.one*.82f);

        var pillar = LoadCavePrefab("Prop_Pillar");
        var stalactite = CaveReferenceProps.Prefab("Prop_ReferenceStalactite", "Mat_Cave_Rock");
        var stalagmite = CaveReferenceProps.Prefab("Prop_ReferenceStalagmite", "Mat_Cave_Rock");
        float[] pillarAngles = { 48, 111, 237, 316 };
        for (int i = 0; i < pillarAngles.Length; i++)
        {
            float angle = pillarAngles[i];
            float radius=new[]{12.3f,14.2f,14f,13.5f}[i];
            Vector3 floor = Surface(angle, radius);
            float height = Surface(angle, radius, true).y - floor.y;
            Place(pillar, $"Prop_Pillar_{i + 1:00}", floor - Vector3.up * 0.24f, angle,
                new Vector3(0.60f, (height + 0.52f) / 10.6f, 0.60f));
        }
        for (int i = 0; i < 42; i++)
        {
            float angle = 6f + i * 360f/42 + Mathf.Sin(i*3.7f)*2;
            float r = i % 3 == 0 ? 13.9f : 17.1f;
            Vector3 roof=Surface(angle,r,true);
            float maxHeight=roof.y-Surface(angle,r).y-2.4f;
            float length=Mathf.Min(maxHeight,2.3f+.65f*(i%4));
            Place(stalactite, $"Prop_Stalactite_{i + 1:00}",roof+Vector3.up*.12f,
                i*67,new Vector3(.75f+.17f*(i%3),length/3.6f,.75f+.17f*(i%3)));
        }
        foreach(float a in new[]{67f,122f,255f,291f})
        {
            float r=CaveHall.ShoreRadius(a*Mathf.Deg2Rad)-.75f;
            Place(stalagmite,"Prop_WaterStalagmite",Surface(a,r),a,new Vector3(.65f,.61f,.65f));
            Place(stalagmite,"Prop_StalagmiteCompanion",Surface(a+3,r+.35f),a+70,new Vector3(.36f,.31f,.36f));
        }

        Place(CaveReferenceProps.Prefab("Prop_IslandRims","Mat_Cave_StonePath"),"Prop_IslandRims",new Vector3(CaveHall.Center.x,0,CaveHall.Center.y),0,Vector3.one);

        var pedestal = Place(CaveReferenceProps.Prefab("Prop_HeroCrate","Mat_Cave_Wood",true), "Prop_IslandPedestal", Surface(0, 0), 16f, Vector3.one);
        var box = pedestal.GetComponent<BoxCollider>();
        Bounds bounds = pedestal.GetComponent<MeshFilter>().sharedMesh.bounds;
        box.center = bounds.center;
        box.size = bounds.size;
        Vector3 lid = pedestal.transform.TransformPoint(new Vector3(bounds.center.x, bounds.max.y, bounds.center.z));
        var showcase = (GameObject)PrefabUtility.InstantiatePrefab(CaveReferenceProps.Showcase(), props);
        showcase.transform.SetPositionAndRotation(lid, pedestal.transform.rotation);
        showcase.transform.localScale = Vector3.one * 1.65f;
        // Keep the original fog dispersal and reveal interaction. A thin mist lets the
        // player read the golden ball from the tunnel before opening the case.
        var fog = showcase.GetComponent<GoldenBallShowcaseController>().domeFogParticles;
        var emission = fog.emission;
        emission.rateOverTime = 3.2f;
        var main = fog.main;
        main.startColor = new Color(0.86f, 0.94f, 1f, 0.17f);
        PrefabUtility.RecordPrefabInstancePropertyModifications(fog);
        PrefabUtility.RecordPrefabInstancePropertyModifications(showcase.transform);
        PrefabUtility.RecordPrefabInstancePropertyModifications(box);
        CreatePointLight(lights, "Light_Island_Gold", lid + new Vector3(-0.48f, 1.32f, 0.28f),
            new Color(1f, 0.71f, 0.29f), 12f, 10.5f);
        CreatePointLight(lights, "Light_Island_WarmFill", lid + new Vector3(-2.8f, 1.45f, -1.25f),
            new Color(1f, 0.75f, 0.45f), 22f, 8.5f);
        CreatePointLight(lights, "Light_VaultFill", new Vector3(CaveHall.Center.x, 9.4f, CaveHall.Center.y),
            new Color(0.28f, 0.46f, 0.64f), 17f, 28f);
        CaveCeilingLightingBuilder.Apply(props.parent, shell);
        CaveVegetationBuilder.Build(props.parent, shell);
        CaveFurnitureBuilder.Build(props.parent, shell);
    }
}
