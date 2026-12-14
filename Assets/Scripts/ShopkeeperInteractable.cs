using UnityEngine;
using UnityEngine.InputSystem;

namespace GolfPrototype
{
    public class ShopkeeperInteractable : MonoBehaviour
    {
        [Header("Interaction")]
        public float interactDistance = 5.2f;
        public float lookAtDistance = 9.0f;
        public float turnSpeed = 4.0f;
        public string npcName = "Golf Satıcısı";
        public bool animateIdle = true;

        private Transform playerTransform;
        private FPSController fpsController;
        private Vector3 baseLocalPos;
        private Quaternion baseRotation;
        private bool isPlayerNear;
        private bool openedByDoor;

        private void Start()
        {
            baseLocalPos = transform.localPosition;
            baseRotation = transform.rotation;

            fpsController = FindFirstObjectByType<FPSController>();
            if (fpsController != null)
            {
                playerTransform = fpsController.transform;
            }
        }

        private void Update()
        {
            // Gentle idle breathing animation (only for animated NPCs, not static door triggers)
            if (animateIdle)
            {
                float breathe = Mathf.Sin(Time.time * 2.1f) * 0.025f;
                transform.localPosition = baseLocalPos + new Vector3(0f, breathe, 0f);
            }

            if (playerTransform == null)
            {
                fpsController = FindFirstObjectByType<FPSController>();
                if (fpsController != null) playerTransform = fpsController.transform;
                if (playerTransform == null) return;
            }

            float dist = Vector3.Distance(transform.position, playerTransform.position);

            // Smoothly turn toward approaching player (only for animated NPCs)
            if (animateIdle)
            {
                if (dist <= lookAtDistance)
                {
                    Vector3 toPlayer = playerTransform.position - transform.position;
                    toPlayer.y = 0f;
                    if (toPlayer.sqrMagnitude > 0.01f)
                    {
                        Quaternion targetRot = Quaternion.LookRotation(toPlayer.normalized, Vector3.up);
                        transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * turnSpeed);
                    }
                }
                else
                {
                    transform.rotation = Quaternion.Slerp(transform.rotation, baseRotation, Time.deltaTime * 2f);
                }
            }

            bool nowNear = dist <= interactDistance;
            if (nowNear != isPlayerNear)
            {
                isPlayerNear = nowNear;
                if (GolfShopUI.Instance != null)
                {
                    GolfShopUI.Instance.SetInteractPrompt(isPlayerNear, $"[E] {npcName} — Mağazayı Aç");
                }
            }

            var kb = Keyboard.current;
            if (kb == null || GolfShopUI.Instance == null) return;

            if (isPlayerNear && !PlayerToolController.IsTargetingBall && kb.eKey.wasPressedThisFrame)
            {
                bool willOpen = !GolfShopUI.Instance.IsOpen;
                GolfShopUI.Instance.SetShopOpen(willOpen);
                openedByDoor = willOpen;
            }
            else if (GolfShopUI.Instance.IsOpen && kb.escapeKey.wasPressedThisFrame)
            {
                GolfShopUI.Instance.SetShopOpen(false);
                openedByDoor = false;
            }
            else if (openedByDoor && GolfShopUI.Instance.IsOpen && dist > interactDistance + 2.5f)
            {
                GolfShopUI.Instance.SetShopOpen(false);
                openedByDoor = false;
            }
            else if (!GolfShopUI.Instance.IsOpen)
            {
                openedByDoor = false;
            }
        }
    }
}
