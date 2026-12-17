using UnityEngine;

namespace GolfPrototype
{
    /// <summary>Unity XZ coordinates of the rings authored in circular_cave_room.py.</summary>
    public static class CaveHall
    {
        public static readonly Vector2 Center = new Vector2(148.5f, -25f);
        public const float WaterLevel = 3.085f;

        public static Vector2 At(float radians, float radius)
        {
            return Center + new Vector2(Mathf.Cos(radians), Mathf.Sin(radians)) * radius;
        }

        public static float ShoreRadius(float radians)
        {
            return 14.6f + 0.48f * Mathf.Sin(3f * radians + 0.5f)
                         + 0.29f * Mathf.Cos(5f * radians - 0.4f)
                         + 0.16f * Mathf.Sin(8f * radians);
        }
    }
}
