using UnityEngine;

namespace GolfPrototype
{
    public class WaterAnimator : MonoBehaviour
    {
        public bool isWaterfall = false;
        public float bobAmplitude = 0.03f;
        public float bobSpeed = 1.6f;
        public Vector2 uvScrollSpeed = new Vector2(0f, -0.35f);

        private Vector3 startLocalPos;
        private Renderer rend;
        private Vector2 uvOffset;

        private void Start()
        {
            startLocalPos = transform.localPosition;
            rend = GetComponent<Renderer>();
        }

        private void Update()
        {
            if (!isWaterfall && bobAmplitude > 0f)
            {
                float yOff = Mathf.Sin(Time.time * bobSpeed) * bobAmplitude;
                transform.localPosition = startLocalPos + new Vector3(0f, yOff, 0f);
            }

            if (rend != null && rend.material != null)
            {
                uvOffset += uvScrollSpeed * Time.deltaTime;
                if (rend.material.HasProperty("_BaseMap"))
                {
                    rend.material.SetTextureOffset("_BaseMap", uvOffset);
                }
            }
        }
    }
}
