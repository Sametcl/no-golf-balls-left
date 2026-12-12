using System;
using System.IO;
using UnityEngine;

[Serializable] public class GolfBridgeLayout
{
    public string name;
    public Vector3 center;
    public Vector3 direction;
    public float span;
}

[Serializable] public class GolfCourseLayout
{
    public Vector3 shop, spawn, pondCenter;
    public GolfBridgeLayout[] bridges;
    public Vector3[] riverSamples, restoredSamples, shorelineSamples;
    public int mountainMassifs;
    public float[] mountainDistances;
    public int trees, fenceSections, fenceChunks, forestCards, nearPines;
    public static GolfCourseLayout Read() => JsonUtility.FromJson<GolfCourseLayout>(File.ReadAllText("Assets/GolfCourse/Models/course-layout.json"));
}
