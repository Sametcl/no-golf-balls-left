using System.Collections.Generic;
using UnityEngine;

namespace GolfPrototype
{
    /// <summary>
    /// Golf sopasını gerçek bir golfçü gibi tutturur ve savurtur; diğer aletleri de iki elle kullandırır.
    /// Animasyon kliplerinin üstüne LateUpdate'te çalışır:
    ///  - Dururken   : iki elle kavranmış, sopa başı çimin hemen üstünde hazır duruş
    ///  - Yürürken   : sopa sağ omuzda, sağ elde; sol kol doğal sallanır
    ///  - Sol tık    : yan duruş → geri salınım → vuruş → takip (ayaklar yere basılı, kalça ve göğüs döner)
    ///  - Parmaklar  : HandGrip her boğumu sapa değene kadar kapatır
    ///  - FPS        : eldivenli iki el sopayı kameranın önünde tutar; aşağı bakınca gerçek duruşa geçer
    ///  - Tutucu / kepçe : iki el sapta aralıklı, [E] ile topa uzanır; koşarken çapraz taşınır
    ///  - Tamburlar  : iki elle itilir, tambur zemine (eğime) oturur
    /// Bileşen PlayerToolController tarafından çalışma anında eklenir, sahne kurulumu gerektirmez.
    /// </summary>
    [DefaultExecutionOrder(40)] // FPSController.LateUpdate (bakış + kamera) bittikten sonra
    public class GolfClubPoseAnimator : MonoBehaviour
    {
        public struct FrameState
        {
            public bool ThirdPerson;
            public Vector3 AimForward; // boşsa kameranın yönü kullanılır
            public bool InWater, Airborne, Turning;
            public float Speed;
            public bool Sprinting;
            public Transform Camera;
        }

        private struct Pose
        {
            public Vector3 Grip;    // sopanın tutma noktası (club local 0,0,0)
            public Vector3 Shaft;   // gripten sopa başına doğru
            public Vector3 Toe;     // sopa başının ucu (oyuncudan uzağa bakan taraf)
            public float LeftHand;  // 1 = sol el de kavrıyor
        }

        /// <summary>Aletin ölçüleri ve nasıl kavrandığı (model birimi: sap -Y boyunca iner).</summary>
        private class Hold
        {
            public bool Club, Roller;
            public float Scale;
            public float ElbowOut = 0.22f;     // dirsekler gövdeye yakın sarkar
            public float RightY, LeftY, LeftZ; // ellerin sap üzerindeki yeri
            public float LeftBend;             // sap sol elin altında hafif kırıksa açısı (derece)
            public float RadiusL, RadiusR;     // sapın o noktalardaki yarıçapı (modelden ölçüldü)
            public float ThumbL, ThumbR;       // 1 = baş parmak sap boyunca uzanır, 0 = sapı sarar
            public bool FlipZ;                 // modelin +Z'si oyuncuya bakar
            public float Slip;                 // elin yuvarlak sap etrafında ön kola uyma payı
            // Üçüncü şahıs duruşu (gövdeye göre) ve gövdenin öne eğimi
            public Vector3 BodyGrip = new Vector3(0.020f, 0.521f, 0.201f), BodyShaft = new Vector3(-0.005f, -0.673f, 0.740f);
            public bool ThumbUpL, ThumbUpR;    // dik inen sapta (süpürge gibi) baş parmak sapın üst ucuna bakar
            public float Yaw, FpsYaw;          // tamburlu aletlerde sapın öne göre sola dönüşü (derece)
            public float Lean = 23f, Crouch = 0.027f; // sırt eğimi (derece), dizlerin kırılması (m)
            public Vector3 FpsGrip = new Vector3(0.091f, -0.237f, 0.406f), FpsShaft = new Vector3(-0.137f, 0.367f, 0.920f); // sopanın kameraya göre duruşu
            public float LookFrom = 58f, LookTo = 66f; // FPS: hangi bakış açısında gerçek duruşa geçilir
            public Vector3 FpsShoulderL = new Vector3(-0.19f, -0.36f, 0.06f);
            public Vector3 FpsShoulderR = new Vector3(0.20f, -0.36f, 0.06f);
            public Vector3 FpsRunGrip = new Vector3(0.17f, -0.31f, 0.30f), FpsRunShaft = new Vector3(-0.55f, 0.30f, 0.78f); // koşarken çapraz taşıma
            // [E] ile topa uzanma duruşu (üçüncü şahıs) ve FPS vuruşunda omuzların yeri
            public Vector3 ActGrip = new Vector3(0.07f, 0.64f, 0.20f), ActShaft = new Vector3(-0.07f, -0.58f, 0.82f);
            public Vector3 SwingShoulderL = new Vector3(-0.253f, -0.159f, 0.098f), SwingShoulderR = new Vector3(0.270f, -0.052f, 0.080f);
            // Tambur merkezi: tutma noktasından uzaklık, sapla açı, yarıçap
            public float DrumDist, DrumAngle, DrumRadius, DrumHalf;
        }

        private static readonly Hold ClubHold = new Hold
        {
            FpsRunGrip = new Vector3(0.101f, -0.224f, 0.394f), FpsRunShaft = new Vector3(-0.145f, 0.473f, 0.869f),
            Club = true, Scale = 0.88f, LeftY = 0.080f, RightY = 0.004f, Slip = 0.85f,
            RadiusL = 0.0159f, RadiusR = 0.0149f, ThumbL = 1f, ThumbR = 0.85f,
            FpsShoulderL = new Vector3(-0.208f, -0.188f, 0.012f), FpsShoulderR = new Vector3(0.400f, -0.549f, 0.300f)
        };
        private static readonly Hold GrabberHold = new Hold
        {
            FpsRunGrip = new Vector3(0.143f, -0.252f, 0.324f), FpsRunShaft = new Vector3(-0.227f, -0.319f, 0.920f),
            ActGrip = new Vector3(-0.030f, 0.555f, 0.006f), ActShaft = new Vector3(0.154f, -0.500f, 0.853f),
            Lean = 4.8f, BodyGrip = new Vector3(0.241f, 0.689f, 0.019f), BodyShaft = new Vector3(-0.489f, -0.250f, 0.853f),
            FpsGrip = new Vector3(0.129f, -0.202f, 0.290f), FpsShaft = new Vector3(-0.225f, -0.226f, 0.948f),
            Scale = 0.90f, RightY = 0.03f, LeftY = -0.230f, Slip = 0.85f,
            RadiusL = 0.0126f, RadiusR = 0.0189f, ThumbL = 0.15f, ThumbR = 0.15f,
            FpsShoulderL = new Vector3(-0.248f, -0.459f, 0.274f), FpsShoulderR = new Vector3(0.414f, -0.537f, 0.183f)
        };
        private static readonly Hold ScoopHold = new Hold
        {
            FpsRunGrip = new Vector3(0.189f, -0.282f, 0.306f), FpsRunShaft = new Vector3(-0.806f, 0.283f, 0.520f),
            ActGrip = new Vector3(0.074f, 0.543f, 0.007f), ActShaft = new Vector3(0.075f, -0.427f, 0.901f),
            Lean = 4.3f, BodyGrip = new Vector3(0.241f, 0.694f, -0.027f), BodyShaft = new Vector3(-0.456f, -0.200f, 0.875f),
            FpsGrip = new Vector3(0.138f, -0.216f, 0.248f), FpsShaft = new Vector3(-0.455f, -0.191f, 0.870f),
            Scale = 0.80f, RightY = 0.03f, LeftY = -0.480f, LeftZ = -0.0540f, LeftBend = 8.7f, Slip = 0.85f,
            RadiusL = 0.0202f, RadiusR = 0.0208f, ThumbL = 0.15f, ThumbR = 0.15f,
            FpsShoulderL = new Vector3(-0.350f, -0.475f, 0.293f), FpsShoulderR = new Vector3(0.143f, -0.342f, 0.186f)
        };
        private static readonly Hold MiniRollerHold = new Hold
        {
            ThumbUpR = true, Lean = 7.7f, BodyGrip = new Vector3(0.250f, 0.785f, 0.087f), FpsGrip = new Vector3(0.119f, -0.239f, 0.370f),
            Roller = true, FlipZ = true, Scale = 0.98f, LeftY = -0.32f, LeftZ = 0.0643f, LeftBend = -18.7f, RightY = 0.03f, Yaw = 16f, FpsYaw = 15f, Slip = 0.85f,
            RadiusL = 0.0130f, RadiusR = 0.0205f, ThumbL = 0.15f, ThumbR = 0.15f,
            FpsShoulderL = new Vector3(-0.272f, -0.389f, 0.293f), FpsShoulderR = new Vector3(0.333f, -0.344f, 0.166f),
            LookFrom = 14f, LookTo = 36f, DrumDist = 0.987f, DrumAngle = 17.7f, DrumRadius = 0.100f, DrumHalf = 0.165f
        };
        private static readonly Hold MedRollerHold = new Hold
        {
            ThumbUpR = true, Lean = 7.7f, BodyGrip = new Vector3(0.250f, 0.795f, 0.087f), FpsGrip = new Vector3(0.093f, -0.208f, 0.328f),
            Roller = true, FlipZ = true, Scale = 0.86f, LeftY = -0.32f, LeftZ = 0.0633f, LeftBend = -19.4f, RightY = 0.03f, Yaw = 16f, FpsYaw = 15f, Slip = 0.85f,
            RadiusL = 0.0170f, RadiusR = 0.0225f, ThumbL = 0.15f, ThumbR = 0.15f,
            FpsShoulderL = new Vector3(-0.304f, -0.317f, 0.254f), FpsShoulderR = new Vector3(0.245f, -0.351f, 0.148f),
            LookFrom = 14f, LookTo = 36f, DrumDist = 1.138f, DrumAngle = 18.4f, DrumRadius = 0.144f, DrumHalf = 0.258f
        };

        private struct BodyPose
        {
            public float Stance, HipYaw, ChestYaw, SpinePitch, HipDrop, HipShift, HeelR;
        }

        private class Arm
        {
            public bool Left;
            public Transform Shoulder, Upper, Lower, Hand;
            public Vector3 UpperRestPos;
            public bool Moved;
            public HandGrip Fingers;     // parmak kemiklerini saran çözücü
            public HandGrip.Shape Grip;  // eldeki aletin sapına göre hazır kavrama
            public float Reach = 0.0645f, Depth = 0.027f; // bilekten ve el kemiğinden sapın eksenine
            public float Tilt = 18f;   // sapın avuçtaki çapraz açısı (derece)
            public float Roll;         // elin yuvarlak sap etrafındaki yeri (derece)
            public float Swivel;       // dirseğin omuz-bilek ekseni etrafındaki yeri (derece, + dışa)
            public float Cost;         // son duruşun zorluğu (0 = rahat)
            public bool Settled;       // önceki kareden devam ediyor (yumuşatma için)
        }

        // Sopa modeli: sap -Y boyunca iner, sopa başının ucu +Z'ye bakar (Blender export ölçüleri)
        private const float FpsPitchFollow = 0.72f;

        // ---- Salınım zaman çizelgesi (saniye) ----
        private const float SwingLength = 1.20f;
        public const float ImpactTime = 0.40f;
        private static readonly float[] KT     = { 0.00f, 0.10f, 0.27f, 0.31f, 0.40f, 0.47f, 0.62f, 0.82f, 1.20f };
        private static readonly float[] KArm   = { 0f,    12f,   108f,  110f,  -2f,   -46f,  -112f, -118f, 0f };
        private static readonly float[] KWrist = { 0f,    6f,    74f,   84f,   0f,    -22f,  -74f,  -82f,  0f };
        private static readonly float[] KHip   = { 0f,    4f,    24f,   14f,   -30f,  -44f,  -58f,  -60f,  0f };
        private static readonly float[] KChest = { 0f,    8f,    52f,   54f,   8f,    -16f,  -44f,  -48f,  0f };
        private static readonly float[] KPitch = { 10f,   22f,   22f,   23f,   24f,   21f,   8f,    4f,    6f };
        private static readonly float[] KShift = { 0f,    0.01f, 0.035f,0.02f, -0.03f,-0.045f,-0.06f,-0.06f,0f };

        private readonly FootGrounding feet = new FootGrounding();
        private Transform visual, club;
        private Transform hips, spine, chest, neck, head;
        private Transform upLegL, loLegL, footL, upLegR, loLegR, footR;
        private readonly Arm armL = new Arm { Left = true };
        private readonly Arm armR = new Arm();
        private Vector3 hipsRestPos;
        private bool hipsMoved;
        [System.NonSerialized] private bool ready; // oyun çalışırken kod yenilenirse kurulum yapılmamış sayılır, hata yağdırmaz

        private FPSController fps;
        private Hold hold = ClubHold;
        private float weight;        // 0 = saf animasyon, 1 = golf pozu
        private float carry;         // 0 = hazır duruş, 1 = omuzda taşıma
        private float sprint;
        private float lookDown;
        private float lookTime;
        private bool lookingDown;
        private float swingTime = -1f;
        private float clock, bobPhase;
        private bool impactFired;
        private System.Action onImpact;
        private bool hasFrom, lastThirdPerson;
        private float fromBlend = 0.14f;
        private Pose last, from;
        private bool hasLast;
        private float fromAge;
        private float equip = 1f;            // FPS: alet aşağıdan yukarı çekilir
        private float act, actHold;          // toplama hareketi (0..1)
        private float actYaw;                // topa doğru dönüş (derece)
        // Tamburun zemine oturuşu (dünya ölçüsü)
        private float drumRun = 0.7f, drumLean, drumBank, drumYaw;   // eller ile tambur arası yatay yol, yana kayma, yana yatış ve dönüş (radyan)
        private float seenY, seenBank, stepY, stepBank;              // basamakta tambur ışınlanmaz, kısa sürede çıkar / iner
        private bool seated;
        private MeshFilter poleMesh;                                 // birinci şahısta uzayan sap
        private Mesh poleCopy;
        private Vector3[] poleRest, poleNow;
        private readonly System.Collections.Generic.List<Transform> poleEnds = new System.Collections.Generic.List<Transform>();
        private readonly System.Collections.Generic.List<Vector3> poleEndRest = new System.Collections.Generic.List<Vector3>();
        private float poleExtra;
        private static readonly RaycastHit[] groundHits = new RaycastHit[12];
        private float groundOffset;          // tamburun altındaki zeminin ayaklara göre yüksekliği

        public bool IsSwinging => swingTime >= 0f;

        /// <summary>Takip hareketinin sonuna gelindi; yeni vuruş başlatılabilir.</summary>
        public bool CanSwing => HasClub && weight > 0.5f && (swingTime < 0f || swingTime > 0.80f);

        public bool HasClub => HasTool && hold.Club;

        /// <summary>Elde, pozunu bu bileşenin belirlediği bir alet var.</summary>
        public bool HasTool => ready && club != null;

        public bool Init(FPSController controller, Transform characterVisual)
        {
            fps = controller;
            visual = characterVisual;
            ready = false;
            if (visual == null) return false;

            foreach (Transform t in visual.GetComponentsInChildren<Transform>(true))
            {
                switch (t.name)
                {
                    case "Hips": hips = t; break;
                    case "Spine": spine = t; break;
                    case "Chest": chest = t; break;
                    case "Neck": neck = t; break;
                    case "Head": head = t; break;
                    case "UpperLeg.L": upLegL = t; break;
                    case "LowerLeg.L": loLegL = t; break;
                    case "Foot.L": footL = t; break;
                    case "UpperLeg.R": upLegR = t; break;
                    case "LowerLeg.R": loLegR = t; break;
                    case "Foot.R": footR = t; break;
                    case "Shoulder.L": armL.Shoulder = t; break;
                    case "UpperArm.L": armL.Upper = t; break;
                    case "LowerArm.L": armL.Lower = t; break;
                    case "Hand.L": armL.Hand = t; break;
                    case "Shoulder.R": armR.Shoulder = t; break;
                    case "UpperArm.R": armR.Upper = t; break;
                    case "LowerArm.R": armR.Lower = t; break;
                    case "Hand.R": armR.Hand = t; break;
                }
            }

            ready = hips != null && spine != null && chest != null
                 && armL.Upper != null && armL.Lower != null && armL.Hand != null
                 && armR.Upper != null && armR.Lower != null && armR.Hand != null;
            if (!ready) return false;

            feet.Init(visual, hips, upLegL, loLegL, footL, upLegR, loLegR, footR);
            armL.Fingers = HandGrip.Create(visual, armL.Hand, true);
            armR.Fingers = HandGrip.Create(visual, armR.Hand, false);

            // FPS'te kollar kameraya kadar kalkar; hazır sınır kutusu bunu kapsamadığı için Unity kolları çizmiyordu
            foreach (var smr in visual.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                Bounds b = smr.localBounds;
                b.Expand(1.6f);
                smr.localBounds = b;
            }
            return true;
        }

        /// <summary>Kuşanılan aleti verir; el boşalınca null gönderilir.</summary>
        public void SetTool(Transform toolInstance, ToolId tool)
        {
            club = toolInstance;
            switch (tool)
            {
                case ToolId.Grabber: hold = GrabberHold; break;
                case ToolId.WaterScoopNet: hold = ScoopHold; break;
                case ToolId.MiniRoller: hold = MiniRollerHold; break;
                case ToolId.MedRoller: hold = MedRollerHold; break;
                default: hold = ClubHold; break;
            }
            act = actHold = 0f;
            swingTime = -1f;
            onImpact = null;
            hasFrom = false;
            FindPole();
            if (club == null) return;
            FitHand(armL, hold.RadiusL, hold.ThumbL);
            FitHand(armR, hold.RadiusR, hold.ThumbR);
            club.SetParent(visual, false);
            club.localScale = Vector3.one * hold.Scale;
            armL.Settled = armR.Settled = false;
            equip = 0f;
            if (hasLast) BlendFromLast(0.22f);
        }

        /// <summary>Eli, aletin sapına tam oturacak şekilde hazırlar.</summary>
        private void FitHand(Arm arm, float radius, float thumbAlong)
        {
            if (arm.Fingers == null) return;
            arm.Grip = arm.Fingers.Solve(radius * hold.Scale, thumbAlong);
            arm.Reach = arm.Grip.Reach;
            arm.Depth = arm.Grip.Depth;
        }

        private void BlendFromLast(float duration)
        {
            from = last;
            fromBlend = duration;
            fromAge = 0f;
            hasFrom = true;
        }

        /// <summary>Top toplama hareketi: tutucu/kepçe topa uzanır, tambur ileri itilir.</summary>
        public void PlayCollect(Vector3 ballPosition)
        {
            if (!HasTool || hold.Club) return;
            actHold = 0.13f;
            Vector3 to = ballPosition - visual.position;
            to.y = 0f;
            actYaw = to.sqrMagnitude > 0.04f ? Mathf.Clamp(Vector3.SignedAngle(Flat(visual.forward), to, Vector3.up), -35f, 35f) : 0f;
        }

        public bool StartSwing(System.Action impactCallback)
        {
            if (!CanSwing) return false;
            // Sopa yukarıdayken (omuzda / takipte) başlayan vuruş biraz daha uzun karışır
            BlendFromLast(last.Shaft.y > -0.2f ? 0.26f : 0.14f);
            swingTime = 0f;
            impactFired = false;
            onImpact = impactCallback;
            return true;
        }

        public void CancelSwing()
        {
            swingTime = -1f;
            onImpact = null;
        }

        private void Update()
        {
            RestoreOffsets();
        }

        private void LateUpdate()
        {
            if (!ready || fps == null || !fps.enabled || DevNoclipController.IsNoclipActive) return;
            if (fps.IsDriving)
            {
                CancelSwing();
                weight = 0f;
                feet.Reset();
                feet.Shade();
                SetFingers(armL, 0f);
                SetFingers(armR, 0f);
                return;
            }

            Evaluate(Time.deltaTime, new FrameState
            {
                ThirdPerson = fps.isThirdPerson,
                InWater = fps.IsInWater,
                Speed = fps.HorizontalSpeed,
                Sprinting = fps.IsSprinting,
                Airborne = !fps.FeetOnGround,
                Turning = fps.IsTurningInPlace,
                Camera = fps.playerCamera != null ? fps.playerCamera.transform : null,
                AimForward = fps.playerCamera != null ? fps.AimRay.direction : Vector3.zero
            });
            feet.Shade();
        }

        /// <summary>Animatörün yazmadığı kemik konumlarını bir sonraki kare için geri alır.</summary>
        public void RestoreOffsets()
        {
            if (hipsMoved) { hips.localPosition = hipsRestPos; hipsMoved = false; }
            feet.Restore();
            if (armL.Moved) { armL.Upper.localPosition = armL.UpperRestPos; armL.Moved = false; }
            if (armR.Moved) { armR.Upper.localPosition = armR.UpperRestPos; armR.Moved = false; }
        }

        public void Evaluate(float dt, FrameState s)
        {
            if (!ready) return;
            if (fps != null && fps.HandsBusy)
            {
                CancelSwing();
                weight = equip = act = actHold = 0f;
                hasLast = hasFrom = armL.Settled = armR.Settled = false;
                PlantFeet(dt, s, false);
                var friend = fps.Friend;
                Vector3 centre = friend.PositionInArms();
                SupportFriend(armL, centre, friend);
                SupportFriend(armR, centre, friend);
                return;
            }

            if (PlayerEmoteController.IsAnyEmoting)
            {
                CancelSwing();
                weight = equip = act = actHold = 0f;
                hasLast = hasFrom = armL.Settled = armR.Settled = false;
                PlantFeet(dt, s, false);
                return;
            }

            // Üçüncü şahısta yüzerken kollar yüzme animasyonunda kalır; FPS'te alet elde görünmeye devam eder
            bool active = club != null && (!s.InWater || !s.ThirdPerson);
            if (!active) CancelSwing();
            if (s.ThirdPerson != lastThirdPerson)
            {
                // Kamera modu değişince yarım kalan poz karışmasın
                lastThirdPerson = s.ThirdPerson;
                hasFrom = false;
                lookDown = lookTime = 0f;
                lookingDown = false;
                armL.Settled = armR.Settled = false;
            }

            weight = Mathf.MoveTowards(weight, active ? 1f : 0f, dt * 5f);
            float fingerCurl = club == null ? 0f : 1f;
            equip = Mathf.MoveTowards(equip, 1f, dt * 4.5f);
            fromAge += dt;
            if (club == null) hasLast = false;
            actHold -= dt;
            act = Mathf.MoveTowards(act, actHold > 0f ? 1f : 0f, dt * (actHold > 0f ? 9f : 3.6f));
            if (club == null && weight <= 0.001f)
            {
                SetFingers(armL, 0f);
                SetFingers(armR, 0f);
                PlantFeet(dt, s, false);
                return;
            }

            bool moving = s.Speed > 0.35f;
            carry = Mathf.Lerp(carry, moving ? 1f : 0f, 1f - Mathf.Exp(-(moving ? 5.5f : 4.6f) * dt));
            sprint = Mathf.Lerp(sprint, s.Sprinting && moving ? 1f : 0f, 1f - Mathf.Exp(-7f * dt));
            clock += dt;
            bobPhase += dt * (s.Sprinting ? 11.78f : 10.47f) * Mathf.Clamp01(s.Speed / 3f);

            if (swingTime >= 0f)
            {
                swingTime += dt;
                if (!impactFired && swingTime >= ImpactTime)
                {
                    impactFired = true;
                    var cb = onImpact;
                    onImpact = null;
                    cb?.Invoke();
                }
                if (swingTime >= SwingLength) swingTime = -1f;
            }

            float w = Smooth(weight);

            // --- 1) Ayaklar ve gövde ---
            PlantFeet(dt, s, true);
            float swing = SwingWeight();
            BodyPose body = EvaluateBody(s, swing);
            ApplyBody(body, w, Mathf.Clamp01(carry));

            // --- 2) Sopa hedef pozu (dünya uzayı) ---
            if (club == null) { SetFingers(armL, 0f); SetFingers(armR, 0f); return; }

            Quaternion stance = Quaternion.AngleAxis(body.Stance, Vector3.up);
            Pose target = hold.Club ? BodySpacePose(s, stance, swing) : ToolBodyPose();
            float shoulderLift = 0f;
            if (!s.ThirdPerson && s.Camera != null)
            {
                float pitch = Vector3.SignedAngle(Flat(s.Camera.forward), s.Camera.forward, s.Camera.right);
                if (hold.Roller) lookDown = s.InWater ? 0f : Smooth(Mathf.InverseLerp(hold.LookFrom, hold.LookTo, pitch));
                else
                {
                    // İki duruşun arasında bilek kırılır: arada kalınmaz, eşik geçilince çeyrek saniyede birinden diğerine geçilir
                    if (s.InWater || pitch < hold.LookFrom) lookingDown = false;
                    else if (pitch > hold.LookTo) lookingDown = true;
                    lookTime = Mathf.MoveTowards(lookTime, lookingDown ? 1f : 0f, dt * 4f);
                    lookDown = Smooth(lookTime);
                }
                Pose view = ViewSpacePose(s, swing, pitch);
                view.Grip += Vector3.down * ((1f - equip) * (1f - equip) * 0.28f);
                target = Blend(view, target, lookDown);
                shoulderLift = (1f - lookDown) * w;
            }
            Vector3 push = new Vector3(target.Shaft.x, 0f, target.Shaft.z); // tamburun sürüldüğü yön
            if (hasFrom && fromAge < fromBlend)
            {
                target = Blend(from, target, Smooth(fromAge / fromBlend));
            }

            if (shoulderLift > 0.001f) LiftShouldersToCamera(s.Camera, shoulderLift);

            // Yüzerken / kuşanırken sopa sağ elin kendi hareketini takip eder
            if (w < 0.999f) target = Blend(PoseFromRightHand(), target, w);

            float leftW = target.LeftHand * w;
            KeepWithinReach(ref target, leftW, w);
            if (hold.Roller)
            {
                if (s.InWater) { seated = false; StretchPole(0f); }
                else
                {
                    if (push.sqrMagnitude < 0.01f) push = Flat(visual.forward);
                    Pose held = target;
                    for (int i = 0; i < 2; i++)
                    {
                        SeatRoller(ref target, push.normalized, s, dt, i == 1);
                        if (i > 0) continue;
                        // Küçük taşmayı omuz ve parmaklar karşılar; elleri yalnızca fazlası kaydırır, yoksa koşarken bilek zıplar
                        Vector3 before = target.Grip;
                        KeepWithinReach(ref target, leftW, w);
                        Vector3 shift = target.Grip - before;
                        target.Grip = before + shift * Mathf.Max(0f, 1f - 0.04f / Mathf.Max(shift.magnitude, 0.0001f));
                    }
                    // Kuşanırken eldeki duruştan zemine iner
                    if (w < 0.999f) target = Blend(held, target, w);
                }
            }
            last = target;
            hasLast = true;

            // --- 3) Sopa + kollar ---
            Quaternion clubRot = ClubRotation(target);
            float sc = visual.lossyScale.y;
            club.SetPositionAndRotation(target.Grip, clubRot);

            SolveArm(armR, target, w, sc, dt);
            SolveArm(armL, target, leftW, sc, dt);
            SetFingers(armR, fingerCurl);
            SetFingers(armL, leftW);
        }

        /// <summary>Ayakları gerçek zemine bastırır; ayakta dururken insan gibi hafif dışa dönük ve aralıklı durur.</summary>
        private void PlantFeet(float dt, FrameState s, bool holding)
        {
            float stand = s.Turning || s.Speed > 0.35f || swingTime >= 0f ? 0f : 1f;
            feet.Apply(dt, s.InWater || s.Airborne, stand, holding && hold.Club ? 0.035f : 0.012f, s.Speed);
        }

        // =====================================================================
        // POZLAR
        // =====================================================================
        private float SwingWeight()
        {
            if (swingTime < 0f) return 0f;
            return Smooth(swingTime / 0.12f) * (1f - Smooth((swingTime - 0.84f) / (SwingLength - 0.84f)));
        }

        private BodyPose EvaluateBody(FrameState s, float swing)
        {
            float breathe = Mathf.Sin(clock * 1.7f);
            if (!hold.Club)
            {
                float a = Smooth(act), fp = s.ThirdPerson ? 1f : Mathf.Lerp(0.35f, 1f, lookDown); // aşağı bakınca gövde de gerçek duruşa geçer
                // Uzun sap tutan biri gibi hafif yan durur: sol omuz önde, arka el kalçanın yanında
                return new BodyPose
                    {
                        Stance = 24f * (1f - carry) * fp,
                        ChestYaw = (hold.Roller ? 16f + 24f * carry : Mathf.Lerp(Mathf.Lerp(16f, 34f, carry), 8f, sprint)) * fp + (hold.Roller ? 0f : actYaw * 0.5f * a * fp),
                        SpinePitch = (hold.Lean + breathe * 0.6f + 17f * a) * fp,
                        HipDrop = (0.010f * (1f - carry) + 0.045f * a) * fp
                    };
            }
            var b = new BodyPose { SpinePitch = (hold.Lean + breathe * 0.6f) * (1f - carry), HipDrop = hold.Crouch * (1f - carry) };
            if (swing <= 0f) { if (!s.ThirdPerson) b.SpinePitch *= Mathf.Lerp(0.4f, 1f, lookDown); return b; }

            float t = swingTime;
            // Vuruş kameranın baktığı yöne gider: gövde kameraya göre hizalı değilse farkı duruşa ekle
            Vector3 aimDir = s.AimForward != Vector3.zero || s.Camera == null ? s.AimForward : s.Camera.forward;
            float aim = aimDir != Vector3.zero ? Vector3.SignedAngle(Flat(visual.forward), Flat(aimDir), Vector3.up) : 0f;
            float planted = 1f - 0.75f * carry; // koşarken vurursa bacaklar koşmaya devam etsin
            var k = new BodyPose
            {
                Stance = (72f * (s.ThirdPerson ? 1f : 0.35f) + aim) * planted,
                HipYaw = Curve(KHip, t) * planted,
                ChestYaw = Curve(KChest, t),
                SpinePitch = Curve(KPitch, t),
                HipDrop = 0.035f * planted,
                HipShift = Curve(KShift, t) * planted,
                HeelR = Mathf.Clamp01((t - 0.42f) / 0.16f) * (1f - Smooth((t - 0.86f) / 0.28f)) * planted
            };
            if (!s.ThirdPerson)
            {
                // Birinci şahısta kamera sabit kalır; gövde hafif döner
                k.HipYaw *= 0.35f; k.ChestYaw *= 0.4f; k.SpinePitch *= 0.4f; k.HipDrop *= 0.4f;
            }
            return Lerp(b, k, swing);
        }

        /// <summary>Üçüncü şahıs (ve FPS'te aşağı bakınca) gövdeye göre sopa pozu.</summary>
        private Pose BodySpacePose(FrameState s, Quaternion stance, float swing)
        {
            float breathe = Mathf.Sin(clock * 1.7f);
            // Ara sıra yapılan küçük bilek oynatması (golfçülerin "waggle"ı)
            float waggleGate = Mathf.Clamp01(Mathf.Sin(clock * 0.55f) * 4f - 3f);
            float waggle = Mathf.Sin(clock * 5.2f) * 0.05f * waggleGate;

            var idle = new Pose
            {
                Grip = hold.BodyGrip + new Vector3(0f, breathe * 0.004f, 0f),
                Shaft = (hold.BodyShaft.normalized + new Vector3(waggle, 0f, 0f)).normalized,
                Toe = new Vector3(0f, hold.BodyShaft.z, -hold.BodyShaft.y),
                LeftHand = 1f
            };

            float step = Mathf.Sin(bobPhase);
            float bounce = Mathf.Abs(step);
            var shoulder = new Pose
            {
                Grip = new Vector3(0.185f, 0.865f + bounce * 0.012f + sprint * 0.02f, 0.275f + step * 0.012f), // sap omzun üstünden geçer
                Shaft = new Vector3(0.27f + step * 0.03f, 0.55f + bounce * 0.05f, -0.80f).normalized,
                Toe = new Vector3(0.20f, -0.80f, -0.50f).normalized, // yumruk ön kolun ucunda dik durur, bilek kırılmaz
                LeftHand = 0f
            };

            float c = Smooth(carry);
            var pose = new Pose
            {
                Grip = Vector3.Lerp(idle.Grip, shoulder.Grip, c) + new Vector3(0.10f, 0.02f, 0.05f) * (4f * c * (1f - c)),
                Shaft = Arc(idle.Shaft, new Vector3(0.80f, 0.25f, 0.55f).normalized, shoulder.Shaft, c),
                Toe = Arc(idle.Toe.normalized, new Vector3(0.10f, 0.95f, -0.30f).normalized, shoulder.Toe, c),
                LeftHand = 1f - Smooth(c * 2.2f)
            };
            // Göğüs hareketini (nefes, yürüyüş salınımı) sopaya da taşı
            pose = ToWorld(pose, visual.position, visual.rotation, visual.lossyScale.y);

            if (swing > 0f)
            {
                Quaternion frame = visual.rotation * stance;
                float sc = visual.lossyScale.y;
                Vector3 mid = (armL.Upper.position + armR.Upper.position) * 0.5f;
                Vector3 centre = Quaternion.Inverse(frame) * (mid - visual.position) / sc;
                centre.x *= 0.4f;
                Vector3 address = new Vector3(0f, hold.BodyGrip.y + 0.015f, hold.BodyGrip.z + 0.06f);
                Pose sp = SwingPose(centre, address, new Vector3(0f, hold.BodyShaft.y, hold.BodyShaft.z), Vector3.right);
                sp = ToWorld(sp, visual.position, frame, sc);
                pose = Blend(pose, sp, swing);
            }
            return pose;
        }

        /// <summary>Sopa dışındaki aletlerin gövdeye göre pozu (üçüncü şahıs ve FPS'te aşağı bakış).</summary>
        private Pose ToolBodyPose()
        {
            float breathe = Mathf.Sin(clock * 1.7f);
            float step = Mathf.Sin(bobPhase), bounce = Mathf.Abs(step);
            float a = Smooth(act), c = Smooth(carry), run = Smooth(sprint);
            float sc = visual.lossyScale.y;
            Pose pose;

            if (hold.Roller)
            {
                Vector3 grip = hold.BodyGrip + new Vector3(step * 0.006f * c, breathe * 0.003f + bounce * 0.008f * c, 0.02f * c + 0.07f * a);
                pose = Turned(RollerPose(grip, RollerTilt(grip.y - groundOffset - hold.DrumRadius * hold.Scale)), hold.Yaw);
            }
            else
            {
                var ready = new Pose
                {
                    Grip = hold.BodyGrip + new Vector3(step * 0.008f * c, breathe * 0.004f + bounce * 0.010f * c, 0f),
                    Shaft = (hold.BodyShaft.normalized + new Vector3(step * 0.02f * c, bounce * 0.03f * c, 0f)).normalized,
                    Toe = Vector3.up,
                    LeftHand = 1f
                };
                // Koşarken gövdenin önünde çapraz taşınır
                var port = new Pose
                {
                    Grip = new Vector3(0.13f, 0.62f + bounce * 0.015f, 0.17f + step * 0.012f),
                    Shaft = new Vector3(-0.66f, 0.56f + bounce * 0.04f, 0.50f).normalized,
                    Toe = new Vector3(0.45f, 0.72f, -0.2f),
                    LeftHand = 1f
                };
                pose = Blend(ready, port, run);
                if (a > 0f)
                {
                    Quaternion yaw = Quaternion.AngleAxis(actYaw, Vector3.up);
                    var reach = new Pose
                    {
                        Grip = yaw * hold.ActGrip,
                        Shaft = yaw * hold.ActShaft.normalized,
                        Toe = Vector3.up,
                        LeftHand = 1f
                    };
                    pose = Blend(pose, reach, a);
                }
            }
            return ToWorld(pose, visual.position, visual.rotation, sc);
        }

        /// <summary>Tutma noktası ile tambur merkezi arasındaki düşüşe göre sapın dikeyle açısı (radyan).</summary>
        private float RollerTilt(float drop)
        {
            float len = hold.DrumDist * hold.Scale;
            return Mathf.Acos(Mathf.Clamp(drop / len, -0.2f, 0.97f)) - hold.DrumAngle * Mathf.Deg2Rad;
        }

        private static Pose RollerPose(Vector3 grip, float tilt)
        {
            float cos = Mathf.Cos(tilt), sin = Mathf.Sin(tilt);
            return new Pose { Grip = grip, Shaft = new Vector3(0f, -cos, sin), Toe = new Vector3(0f, sin, cos), LeftHand = 1f };
        }

        private static Pose Turned(Pose p, float left)
        {
            Quaternion turn = Quaternion.Euler(0f, -left, 0f);
            p.Shaft = turn * p.Shaft;
            p.Toe = turn * p.Toe;
            return p;
        }

        /// <summary>
        /// Tamburu gerçek bir silindir gibi zemine oturtur: iki ucu da zemine değer, yana eğimde alet yokuşla birlikte yatar.
        /// Eller yerinde kalır; sapın yönü, yatışı ve gerekirse ellerin yüksekliği zemine göre bulunur.
        /// </summary>
        private void SeatRoller(ref Pose p, Vector3 ahead, FrameState s, float dt, bool final)
        {
            float sc = visual.lossyScale.y, size = hold.Scale * sc;
            float r = hold.DrumRadius * size, half = hold.DrumHalf * size, natural = hold.DrumDist * size;
            float feet = visual.position.y;
            Vector3 side = Vector3.Cross(Vector3.up, ahead);
            if (!seated) { drumBank = drumYaw = drumLean = 0f; drumRun = natural * 0.7f; }

            float centre = feet + r, length = natural;
            bool ground = false;
            bool fpsPole = !s.ThirdPerson && s.Camera != null && poleMesh != null;
            float longest = natural + (fpsPole ? 1.25f * sc : 0f);
            float reach = fpsPole ? FreeAhead(p.Grip, ahead, side * half, feet, ViewReach * sc, s.Airborne) : 0f;
            float triedRun = 0f, triedMiss = 0f;
            for (int i = 0; i < 9; i++)
            {
                Vector3 at = p.Grip + ahead * drumRun + side * drumLean;
                Vector3 axle = side * Mathf.Cos(drumYaw) + ahead * Mathf.Sin(drumYaw);
                ground = RestOn(at, axle, r, half, feet, s.Airborne, out float y, out float bank);
                if (!ground) { y = feet + r; bank = 0f; }
                // Havadayken tambur en fazla biraz sarkar, sonra oyuncuyla birlikte kalkar
                float lowest = feet + r - 0.42f * sc;
                if (s.Airborne && y < lowest) { y = lowest; bank = 0f; ground = false; }

                if (i == 0 && !final)
                {
                    // Sürekli zeminde birebir takip; yalnızca basamak gibi ani sıçramalar yumuşatılır
                    if (seated)
                    {
                        float dy = y - seenY, db = bank - seenBank;
                        stepY = (stepY - (dy - Mathf.Clamp(dy, -9f * dt, 9f * dt))) * Mathf.Exp(-20f * dt);
                        stepBank = (stepBank - (db - Mathf.Clamp(db, -9f * dt, 9f * dt))) * Mathf.Exp(-20f * dt);
                    }
                    else stepY = stepBank = 0f;
                    seated = true;
                }
                seenY = y; seenBank = bank;
                centre = y + stepY;
                if (s.Airborne) centre = Mathf.Max(centre, lowest);
                drumBank = bank + stepBank;

                // Dik inişte eller alçalır, dik çıkışta yükselir: sap zemine yetişsin
                p.Grip.y = Mathf.Clamp(p.Grip.y, centre + 0.06f * sc, centre + longest * 0.90f);
                float drop = p.Grip.y - centre;

                // Alet yokuşa dik durmak için yana kayar; sığmayan kısmı tamburun hafif dönmesiyle karşılanır
                float lean = drop * Mathf.Tan(drumBank);
                drumLean = Mathf.Clamp(lean, -0.20f * sc, 0.20f * sc);
                length = natural;
                if (fpsPole)
                {
                    // Birinci şahıs: sap teleskop gibi uzar, tambur yerden kalkmadan görüş alanının altında kalır
                    float down = Vector3.SignedAngle(Flat(s.Camera.forward), s.Camera.forward, s.Camera.right) + ViewDrop;
                    float eye = Mathf.Max(0.2f, s.Camera.position.y - centre);
                    float far = down < 5f ? 9f : down > 89f ? 0f : eye / Mathf.Tan(down * Mathf.Deg2Rad);
                    float run = Mathf.Min(far - Vector3.Dot(p.Grip - s.Camera.position, ahead), reach);
                    if (run > 0f) length = Mathf.Clamp(Mathf.Sqrt(run * run + drop * drop + drumLean * drumLean), natural, longest);
                    // Aşağı bakıldıkça tambur zaten görünür: sap kendi boyuna döner
                    length = Mathf.Lerp(length, natural, lookDown);
                }
                float want = Mathf.Sqrt(Mathf.Max(0.04f * sc * sc, length * length - drop * drop - drumLean * drumLean));
                // Yokuşta tambur ilerledikçe zemin de değişir: iki denemeden doğru yer kestirilir
                float miss = want - drumRun, was = drumRun;
                float bendOf = i > 0 && Mathf.Abs(was - triedRun) > 1e-5f ? (miss - triedMiss) / (was - triedRun) : -1f;
                drumRun = Mathf.Clamp(was - miss / Mathf.Min(bendOf, -0.15f), 0.2f * sc, longest);
                triedRun = was; triedMiss = miss;
                float flat = Mathf.Sqrt(drumRun * drumRun + drumLean * drumLean);
                drumYaw = Mathf.Asin(Mathf.Clamp(lean / flat, -0.7f, 0.7f)) - Mathf.Atan2(drumLean, drumRun);
                if (i > 1 && Mathf.Abs(miss) < 0.0008f) break;
            }

            Vector3 toDrum = (ahead * drumRun + side * drumLean + Vector3.down * (p.Grip.y - centre)).normalized;
            Vector3 a = (side * Mathf.Cos(drumYaw) + ahead * Mathf.Sin(drumYaw)) * Mathf.Cos(drumBank) + Vector3.up * Mathf.Sin(drumBank);
            a = Vector3.ProjectOnPlane(a, toDrum).normalized;

            // Sap uzadıkça tambur saptan aynı uzaklıkta kalır, aradaki açı küçülür
            float off = hold.DrumDist * Mathf.Sin(hold.DrumAngle * Mathf.Deg2Rad) * size;
            float bend = Mathf.Asin(Mathf.Clamp01(off / length));
            p.Shaft = Quaternion.AngleAxis(bend * Mathf.Rad2Deg, a) * toDrum;
            p.Toe = Quaternion.AngleAxis(-90f, a) * p.Shaft;
            groundOffset = Mathf.Clamp((centre - r - feet) / sc, -0.6f, 0.6f);
            if (final) StretchPole((length * Mathf.Cos(bend) - hold.DrumDist * size * Mathf.Cos(hold.DrumAngle * Mathf.Deg2Rad)) / size);
        }

        private const float ViewDrop = 25f, ViewReach = 2.2f; // derece, metre

        /// <summary>Silindirin verilen yerde zemine değdiği yükseklik ve yana yatışı.</summary>
        private bool RestOn(Vector3 at, Vector3 axle, float r, float half, float feet, bool airborne, out float y, out float bank)
        {
            y = 0f; bank = 0f;
            Vector3 fore = Vector3.Cross(axle, Vector3.up);
            float lift = r * Mathf.Sqrt(1f + Sq(Mathf.Tan(drumBank)));
            float w = half * Mathf.Cos(drumBank);
            bool l = Under(at - axle * w, fore, r, lift, feet, airborne, out float left);
            bool m = Under(at, fore, r, lift, feet, airborne, out float mid);
            bool q = Under(at + axle * w, fore, r, lift, feet, airborne, out float right);
            if (!l && !m && !q) return false;
            if (!m) mid = l && q ? Mathf.Min(left, right) : l ? left : right;
            if (!l) left = mid;
            if (!q) right = mid;
            float t = Mathf.Clamp((right - left) / (2f * w), -0.9f, 0.9f);
            bank = Mathf.Atan(t);
            y = Mathf.Max(mid, Mathf.Max(left + t * w, right - t * w));
            return true;
        }

        private bool Under(Vector3 p, Vector3 fore, float r, float lift, float feet, bool airborne, out float y)
        {
            float d = r * 0.6f;
            y = 0f;
            if (!GroundAt(p, feet, airborne, out float h)) return false;
            float f = GroundAt(p + fore * d, feet, airborne, out float hf) ? hf : h;
            float b = GroundAt(p - fore * d, feet, airborne, out float hb) ? hb : h;
            float slope = Mathf.Clamp((f - b) / (2f * d), -1.2f, 1.2f);
            y = Mathf.Max(h + Mathf.Sqrt(lift * lift + Sq(r * slope)), Mathf.Max(f, b) + r * 0.8f);
            return true;
        }

        /// <summary>Yürünebilir zeminin yüksekliği; duvar, çit, araba gibi engeller zemin sayılmaz.</summary>
        private bool GroundAt(Vector3 p, float feet, bool airborne, out float y)
        {
            y = 0f;
            float sc = visual.lossyScale.y;
            float far = new Vector2(p.x - visual.position.x, p.z - visual.position.z).magnitude;
            float high = feet + 0.30f * sc + far * 0.95f, low = feet - (airborne ? 2.2f : 0.45f * sc + far * 0.95f);
            int n = Physics.RaycastNonAlloc(new Vector3(p.x, high + 0.02f, p.z), Vector3.down, groundHits, high + 0.02f - low, ~(1 << 4), QueryTriggerInteraction.Ignore);
            bool found = false;
            for (int i = 0; i < n; i++)
            {
                if (groundHits[i].normal.y < 0.3f || IsOwn(groundHits[i].transform)) continue;
                if (!found || groundHits[i].point.y > y) { y = groundHits[i].point.y; found = true; }
            }
            return found;
        }

        /// <summary>Uzayan sap duvara, uçuruma ya da suya girmesin: eller önünde kesintisiz zemin nereye kadar gidiyor?</summary>
        private float FreeAhead(Vector3 grip, Vector3 ahead, Vector3 half, float feet, float max, bool airborne)
        {
            const float Step = 0.2f;
            float before = 0f, free = 0f;
            for (float d = 0.3f; d <= max + 0.01f; d += Step)
            {
                if (!GroundAt(grip + ahead * d, feet, airborne, out float h)) break;
                if (d > 0.35f && Mathf.Abs(h - before) > Step * 1.1f) break;
                // Tamburun iki ucunun altı da dolu olsun
                if (!GroundAt(grip + ahead * d + half, feet, airborne, out float a) || !GroundAt(grip + ahead * d - half, feet, airborne, out float b)) break;
                if (Mathf.Max(Mathf.Abs(a - h), Mathf.Abs(b - h)) > half.magnitude * 1.1f) break;
                before = h;
                free = d;
            }
            return free;
        }

        // Oyuncunun kendisi ve golf arabası zemin sayılmaz
        private bool IsOwn(Transform t) => t.IsChildOf(fps != null ? fps.transform : visual) || t.GetComponentInParent<GolfCartController>() != null;

        private void FindPole()
        {
            poleMesh = null; poleExtra = 0f; seated = false;
            poleEnds.Clear(); poleEndRest.Clear();
            if (poleCopy != null) Destroy(poleCopy);
            poleCopy = null;
            if (club == null || !hold.Roller) return;
            foreach (MeshFilter mf in club.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf.name.Contains("Frame") || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                poleMesh = mf;
                mf.sharedMesh = poleCopy = Instantiate(mf.sharedMesh);
                poleRest = poleCopy.vertices;
                poleNow = poleCopy.vertices;
            }
            foreach (Transform t in club)
                if (t.localPosition.y < -0.4f) { poleEnds.Add(t); poleEndRest.Add(t.localPosition); }
        }

        /// <summary>Ellerin önündeki düz boruyu uzatır; çatal ve tambur olduğu gibi ileri gider.</summary>
        private void StretchPole(float extra)
        {
            extra = poleMesh == null ? 0f : Mathf.Max(0f, extra);
            if (Mathf.Abs(extra - poleExtra) < 0.0005f && (extra > 0f || poleExtra == 0f)) return;
            poleExtra = extra;
            for (int i = 0; i < poleRest.Length; i++)
            {
                poleNow[i] = poleRest[i];
                if (poleRest[i].y < -0.4f) poleNow[i].y -= extra;
            }
            poleCopy.vertices = poleNow;
            poleCopy.RecalculateBounds();
            for (int i = 0; i < poleEnds.Count; i++) poleEnds[i].localPosition = poleEndRest[i] + Vector3.down * extra;
        }

        private Pose ToolViewPose(float step, float bounce, float breathe)
        {
            float a = Smooth(act), run = Smooth(sprint);
            float bx = step * 0.010f * carry, by = breathe * 0.003f - bounce * 0.012f * carry;
            if (hold.Roller)
            {
                // Sap sağ alttan ortaya doğru gider: eller görünür, sapın ucu nişanı kapatmaz
                Pose push = RollerPose(hold.FpsGrip + new Vector3(bx, by - 0.03f * run, 0.06f * a), RollerTilt(0.29f + 0.04f * run));
                return Turned(push, hold.FpsYaw);
            }

            bool scoop = hold == ScoopHold;
            var idle = new Pose
            {
                Grip = hold.FpsGrip + new Vector3(bx, by, 0f),
                Shaft = hold.FpsShaft.normalized,
                Toe = Vector3.up,
                LeftHand = 1f
            };
            var runPose = new Pose
            {
                Grip = hold.FpsRunGrip + new Vector3(step * 0.016f, -bounce * 0.018f, 0f),
                Shaft = (hold.FpsRunShaft.normalized + new Vector3(0f, step * 0.03f, 0f)).normalized,
                Toe = new Vector3(0.3f, 0.9f, -0.1f),
                LeftHand = 1f
            };
            Pose pose = Blend(idle, runPose, run);
            if (a > 0f)
            {
                // [E]: nişangâhtaki topa doğru uzan
                pose = Blend(pose, new Pose
                {
                    Grip = new Vector3(0.10f, -0.22f, idle.Grip.z + 0.17f),
                    Shaft = new Vector3(-0.10f, scoop ? -0.24f : -0.12f, 0.97f).normalized,
                    Toe = Vector3.up,
                    LeftHand = 1f
                }, a);
            }
            return pose;
        }

        /// <summary>Birinci şahıs: alet kameranın önünde, iki elle.</summary>
        private Pose ViewSpacePose(FrameState s, float swing, float pitch)
        {
            float step = Mathf.Sin(bobPhase), bounce = Mathf.Abs(Mathf.Cos(bobPhase));
            float breathe = Mathf.Sin(clock * 1.7f);

            var idle = new Pose
            {
                Grip = hold.FpsGrip + new Vector3(step * 0.010f * carry, breathe * 0.003f - bounce * 0.012f * carry, 0f),
                Shaft = hold.FpsShaft.normalized, // sopa önde dik durur: bilekler düz kalır
                Toe = new Vector3(0.10f, 0.86f, -0.50f),
                LeftHand = 1f
            };
            var run = new Pose
            {
                Grip = hold.FpsRunGrip + new Vector3(step * 0.016f, -bounce * 0.018f, 0f),
                Shaft = (hold.FpsRunShaft.normalized + new Vector3(0f, step * 0.04f, 0f)).normalized,
                Toe = new Vector3(0.3f, 0.6f, -0.5f),
                LeftHand = 1f
            };
            Pose pose = hold.Club ? Blend(idle, run, Smooth(sprint)) : ToolViewPose(step, bounce, breathe);

            if (swing > 0f)
            {
                Pose sp = ViewSwingPose(idle);
                pose = Blend(pose, sp, swing);
            }

            Vector3 flat = Flat(s.Camera.forward);
            Quaternion yaw = flat.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(flat, Vector3.up) : visual.rotation;
            // Aşağı bakarken sopa kamerayla birlikte tam eğilmez, gövdede kalır
            float follow = pitch < 0f ? pitch : pitch * FpsPitchFollow;
            return ToWorld(pose, s.Camera.position, yaw * Quaternion.Euler(follow, 0f, 0f), visual.lossyScale.y);
        }

        /// <summary>FPS salınımı: eller görüş alanında kalır; sopa sağda yükselir, önden geçer, solda biter.</summary>
        private Pose ViewSwingPose(Pose address)
        {
            float arm = Curve(KArm, swingTime) / 110f;
            float shaft = (Curve(KArm, swingTime) + Curve(KWrist, swingTime)) / 195f * 112f * Mathf.Deg2Rad;
            float u = Mathf.Abs(arm);
            Vector3 grip = new Vector3(0.02f, address.Grip.y - 0.01f, address.Grip.z)
                         + new Vector3(0.21f * arm, 0.11f * u * u, 0.01f * u);
            Vector3 a = new Vector3(-0.03f, -0.42f, 0.90f).normalized;
            Vector3 side = new Vector3(shaft >= 0f ? 0.72f : -0.72f, 0.69f, 0f).normalized;
            float sn = Mathf.Abs(Mathf.Sin(shaft));
            Vector3 dir = (a * Mathf.Cos(shaft) + side * sn).normalized;
            Vector3 toe = Vector3.Slerp(new Vector3(0f, 0.9f, 0.42f), new Vector3(-Mathf.Sign(shaft) * 0.55f, 0.5f, -0.6f), sn);
            return new Pose { Grip = grip, Shaft = dir, Toe = toe, LeftHand = 1f };
        }

        /// <summary>
        /// Çift sarkaç golf salınımı: eller göğüs merkezi etrafında eğik bir düzlemde döner,
        /// bilekler geri salınımda kırılır ve vuruş anında açılır (lag → release).
        /// </summary>
        private Pose SwingPose(Vector3 centre, Vector3 addressGrip, Vector3 addressShaft, Vector3 back)
        {
            float arm = Curve(KArm, swingTime) * Mathf.Deg2Rad;
            float shaft = arm + Curve(KWrist, swingTime) * Mathf.Deg2Rad;

            Vector3 down = addressGrip - centre;
            float r = down.magnitude;
            down /= r;
            Vector3 side = Vector3.ProjectOnPlane(back, down).normalized;
            Vector3 through = new Vector3(-side.x, side.y, side.z); // takip tarafı da yukarı çıkar
            Vector3 handSide = arm >= 0f ? side : through;
            Vector3 grip = centre + r * (down * Mathf.Cos(arm) + handSide * Mathf.Abs(Mathf.Sin(arm)));
            grip.y += 0.02f * Mathf.Sin(arm) * Mathf.Sin(arm);

            addressShaft.Normalize();
            Vector3 sSide = Vector3.ProjectOnPlane(back, addressShaft).normalized;
            Vector3 dir = addressShaft * Mathf.Cos(shaft) + sSide * Mathf.Sin(shaft);
            Vector3 normal = Vector3.Cross(addressShaft, sSide).normalized;

            // Sopa yüzü salınımla birlikte açılıp kapanır: toe, düzlem normaline ~90° bilek rotasyonuyla döner
            Vector3 toeAddress = Vector3.Cross(sSide, addressShaft).normalized;
            if (toeAddress.y < 0f) toeAddress = -toeAddress;
            float roll = Mathf.Clamp(arm * Mathf.Rad2Deg / 100f, -1f, 1f) * 70f;
            Vector3 toe = Quaternion.AngleAxis(roll, dir) * toeAddress;
            if (Mathf.Abs(Vector3.Dot(toe, dir)) > 0.98f) toe = normal;

            return new Pose { Grip = grip, Shaft = dir.normalized, Toe = toe, LeftHand = 1f };
        }

        private Pose PoseFromRightHand()
        {
            // Elin doğal tutuşu: sap avuçtan çapraz geçer
            const float a = 18f * Mathf.Deg2Rad;
            Transform h = armR.Hand;
            float sc = visual.lossyScale.y;
            Vector3 f = h.up, thumb = -h.forward, palm = -h.right;
            Vector3 p = h.position + (f * armR.Reach + palm * armR.Depth) * sc;
            Vector3 shaft = (thumb * Mathf.Cos(a) + f * Mathf.Sin(a)).normalized;
            return new Pose
            {
                Shaft = shaft,
                Toe = (-f * Mathf.Cos(a) + thumb * Mathf.Sin(a)).normalized,
                Grip = p + shaft * (hold.RightY * hold.Scale * sc),
                LeftHand = 0f
            };
        }

        // =====================================================================
        // GÖVDE
        // =====================================================================
        private void ApplyBody(BodyPose b, float w, float moving)
        {
            Vector3 up = visual.up;
            float sc = visual.lossyScale.y;
            Quaternion stance = Quaternion.AngleAxis(b.Stance * w, up);

            bool plantFeet = footL != null && footR != null && loLegL != null && loLegR != null;
            Vector3 fL = Vector3.zero, fR = Vector3.zero;
            Quaternion rL = Quaternion.identity, rR = Quaternion.identity;
            if (plantFeet)
            {
                fL = visual.position + stance * (footL.position - visual.position);
                fR = visual.position + stance * (footR.position - visual.position);
                rL = stance * footL.rotation;
                rR = stance * footR.rotation;
            }

            Vector3 right = stance * visual.right, fwd = stance * visual.forward;
            hipsRestPos = hips.localPosition;
            hipsMoved = true;
            hips.position += (-up * b.HipDrop + right * b.HipShift - fwd * (b.HipDrop * 0.9f)) * (sc * w);
            hips.rotation = Quaternion.AngleAxis((b.Stance + b.HipYaw) * w, up) * hips.rotation;

            if (plantFeet)
            {
                if (b.HeelR > 0.001f)
                {
                    // Takipte sağ topuk kalkar, ağırlık sol ayağa geçer
                    fR += (up * 0.055f + fwd * 0.01f - right * 0.02f) * (b.HeelR * sc * w);
                    rR = Quaternion.AngleAxis(-38f * b.HeelR * w, up) * Quaternion.AngleAxis(32f * b.HeelR * w, right) * rR;
                }
                SolveTwoBone(upLegL, loLegL, footL, fL, upLegL.position + (fwd - right * 0.15f) * sc, 1f);
                SolveTwoBone(upLegR, loLegR, footR, fR, upLegR.position + (fwd + right * 0.15f) * sc, 1f);
                footL.rotation = rL;
                footR.rotation = rR;
                if (Mathf.Abs(b.Stance * w) > 0.5f) feet.Reseat(stance, fL, rL, fR, rR); // dönünce ayak başka bir noktaya basar
            }

            Vector3 bendAxis = Quaternion.AngleAxis(b.HipYaw * 0.4f * w, up) * right;
            float yaw = (b.ChestYaw) * w;
            spine.rotation = Quaternion.AngleAxis(yaw * 0.4f, up) * Quaternion.AngleAxis(b.SpinePitch * 0.55f * w, bendAxis) * spine.rotation;
            chest.rotation = Quaternion.AngleAxis(yaw * 0.6f, up) * Quaternion.AngleAxis(b.SpinePitch * 0.45f * w, bendAxis) * chest.rotation;

            float turned = yaw + (hold.Club ? 0f : b.Stance * w);
            if (head != null && !hold.Club && Mathf.Abs(turned) > 0.5f)
            {
                // Göğüs yana dönse de yüz ileri bakar
                if (neck != null) neck.rotation = Quaternion.AngleAxis(-turned * 0.4f, up) * neck.rotation;
                head.rotation = Quaternion.AngleAxis(-turned * 0.6f, up) * head.rotation;
            }

            // Baş topa kilitli kalır: gövde dönüşünü geri al, vuruştan sonra hedefe dön
            if (head != null && hold.Club && Mathf.Abs(b.Stance) > 0.5f)
            {
                float follow = swingTime > 0.48f ? Smooth((swingTime - 0.48f) / 0.22f) : 0f;
                float undo = -(b.HipYaw + b.ChestYaw) * Mathf.Lerp(0.85f, 0f, follow) * w;
                if (neck != null) neck.rotation = Quaternion.AngleAxis(undo * 0.4f, up) * neck.rotation;
                head.rotation = Quaternion.AngleAxis(undo * 0.6f, up)
                              * Quaternion.AngleAxis(Mathf.Lerp(14f, -b.SpinePitch, follow) * w * Mathf.Clamp01(b.Stance / 40f), right)
                              * head.rotation;
            }
        }

        private void LiftShouldersToCamera(Transform cam, float amount)
        {
            Quaternion yaw = Quaternion.LookRotation(Flat(cam.forward), Vector3.up);
            float pitch = Vector3.SignedAngle(Flat(cam.forward), cam.forward, cam.right);
            Quaternion rot = yaw * Quaternion.Euler(pitch < 0f ? pitch : pitch * FpsPitchFollow, 0f, 0f);
            float sc = visual.lossyScale.y;
            float swing = SwingWeight();
            MoveShoulder(armL, cam.position + rot * Vector3.Lerp(hold.FpsShoulderL, hold.SwingShoulderL, swing) * sc, amount);
            MoveShoulder(armR, cam.position + rot * Vector3.Lerp(hold.FpsShoulderR, hold.SwingShoulderR, swing) * sc, amount);
        }

        private static void MoveShoulder(Arm arm, Vector3 target, float amount)
        {
            arm.UpperRestPos = arm.Upper.localPosition;
            arm.Moved = true;
            arm.Upper.position = Vector3.Lerp(arm.Upper.position, target, amount);
        }

        // =====================================================================
        // KOLLAR
        // =====================================================================
        /// <summary>Elin saptaki yeri: kavrama noktası, sapın oradaki ekseni ve parmakların doğal yönü.</summary>
        private void HandleAt(Arm arm, Pose p, float sc, out Vector3 point, out Vector3 along, out Vector3 natural)
        {
            Vector3 toe = Vector3.ProjectOnPlane(p.Toe, p.Shaft).normalized;
            point = p.Grip - p.Shaft * ((arm.Left ? hold.LeftY : hold.RightY) * hold.Scale * sc);
            along = p.Shaft;
            if (arm.Left && hold.LeftZ != 0f)
            {
                // Sap burada hafif kırık: el kırık parçanın eksenine oturur
                point += toe * (hold.LeftZ * hold.Scale * sc);
                float k = hold.LeftBend * Mathf.Deg2Rad;
                along = p.Shaft * Mathf.Cos(k) - toe * Mathf.Sin(k);
                toe = toe * Mathf.Cos(k) + p.Shaft * Mathf.Sin(k);
            }
            natural = -toe;
            if (arm.Left ? hold.ThumbUpL : hold.ThumbUpR) along = -along;
        }

        private static void HandPose(Arm arm, Vector3 point, Vector3 along, Vector3 natural, float roll, float tilt, float sc,
            out Vector3 wrist, out Vector3 fingers, out Vector3 thumb)
            => HandPose(arm.Left, arm.Reach, arm.Depth, point, along, natural, roll, tilt, sc, out wrist, out fingers, out thumb);

        internal static void HandPose(bool left, float reach, float depth, Vector3 point, Vector3 along, Vector3 natural, float roll, float tilt, float sc,
            out Vector3 wrist, out Vector3 fingers, out Vector3 thumb)
        {
            Vector3 f = Quaternion.AngleAxis(roll, along) * natural;
            float a = tilt * Mathf.Deg2Rad;
            fingers = (f * Mathf.Cos(a) + along * Mathf.Sin(a)).normalized;
            thumb = (along * Mathf.Cos(a) - f * Mathf.Sin(a)).normalized;
            Vector3 x = Vector3.Cross(fingers, -thumb); // Hand +X
            wrist = point - (fingers * reach + (left ? x : -x) * depth) * sc;
        }

        private void HandTarget(Arm arm, Pose p, float sc, out Vector3 wrist, out Vector3 fingers, out Vector3 thumb)
        {
            HandleAt(arm, p, sc, out Vector3 point, out Vector3 along, out Vector3 natural);
            HandPose(arm, point, along, natural, arm.Roll, arm.Tilt, sc, out wrist, out fingers, out thumb);
        }

        /// <summary>
        /// Bu dirsek ve el duruşu insan kolu için ne kadar zor? (0 = rahat, 1 ≈ sınırda)
        /// Bilek: yana en çok ~25°, öne/arkaya ~45°. Ön kol: baş parmak, dirseğin büküldüğü yönden en çok ~70° döner;
        /// kol düzleştikçe omuz da döndüğü için pay artar.
        /// </summary>
        private float Strain(Arm arm, Vector3 wrist, Vector3 elbow, Vector3 along, Vector3 natural, float roll, float side, out float tilt)
            => Strain(arm.Upper.position, wrist, elbow, along, natural, roll, side, chest.right, visual.up, out tilt);

        internal static float Strain(Vector3 shoulder, Vector3 wrist, Vector3 elbow, Vector3 along, Vector3 natural, float roll, float side,
            Vector3 chestRight, Vector3 up, out float tilt)
        {
            Vector3 forearm = (wrist - elbow).normalized, upper = (elbow - shoulder).normalized;
            Vector3 f = Quaternion.AngleAxis(roll, along) * natural;
            float ahead = Vector3.Dot(forearm, along), across = Vector3.Dot(forearm, f), off = Vector3.Dot(forearm, Vector3.Cross(along, f));
            float beta = Mathf.Atan2(across, ahead) * Mathf.Rad2Deg;             // ön kol ile sap arasındaki açı (el düzleminde)
            tilt = Mathf.Clamp(90f - beta, HandGrip.TiltMin, HandGrip.TiltMax);  // sap avuçtan çapraz geçerek farkın bir kısmını alır
            float dev = beta - (90f - tilt), flex = Mathf.Asin(Mathf.Clamp(off, -1f, 1f)) * Mathf.Rad2Deg;

            float a = tilt * Mathf.Deg2Rad;
            Vector3 thumb = along * Mathf.Cos(a) - f * Mathf.Sin(a);
            float bend = Vector3.Angle(upper, forearm);
            Vector3 neutral = Vector3.ProjectOnPlane(-upper, forearm) + Vector3.ProjectOnPlane(chestRight * -side + up, forearm) * 0.12f;
            float twist = Vector3.SignedAngle(neutral, Vector3.ProjectOnPlane(thumb, forearm), forearm) * -side; // + = avuç aşağı
            float room = Mathf.Lerp(120f, 45f, Smooth(bend / 80f));

            float d = dev / (dev < 0f ? 26f : 18f), x = flex / 40f, t = Mathf.Max(0f, Mathf.Abs(twist - 15f) - room) / 30f;
            return d * d + x * x + t * t + (roll / 120f) * (roll / 120f) * 0.15f;
        }

        private void KeepWithinReach(ref Pose p, float leftW, float rightW)
        {
            float sc = visual.lossyScale.y;
            for (int i = 0; i < 6; i++)
            {
                Vector3 shift = Overreach(armR, p, sc) * rightW + Overreach(armL, p, sc) * leftW;
                if (shift.sqrMagnitude < 1e-7f) break;
                p.Grip += shift;
            }
        }

        private Vector3 Overreach(Arm arm, Pose p, float sc)
        {
            HandTarget(arm, p, sc, out Vector3 wrist, out _, out _);
            float max = (Vector3.Distance(arm.Upper.position, arm.Lower.position) + Vector3.Distance(arm.Lower.position, arm.Hand.position)) * 0.985f;
            Vector3 d = wrist - arm.Upper.position;
            float len = d.magnitude;
            float min = max * 0.36f; // el omza yapışırsa dirsek katlanamaz
            return len > max ? -d / len * (len - max) : len < min ? d / Mathf.Max(len, 0.001f) * (min - len) : Vector3.zero;
        }

        private void SupportFriend(Arm arm, Vector3 centre, FriendCarryController friend)
        {
            float w = friend.ArmWeight;
            float side = arm.Left ? -1f : 1f;
            Vector3 outward = transform.right * side;
            Vector3 forward = transform.forward;
            // Grip both sides of the upright golfer just below the shoulders.
            Vector3 wrist = centre + outward * 0.166f - forward * 0.105f
                + (forward * 0.16f + Vector3.up * 0.18f) * friend.Push;
            if (!fps.isThirdPerson)
            {
                Vector3 shoulder = arm.Upper.position;
                Vector3 reach = wrist - shoulder;
                float length = Vector3.Distance(shoulder, arm.Lower.position) + Vector3.Distance(arm.Lower.position, arm.Hand.position);
                MoveShoulder(arm, shoulder + reach - Vector3.ClampMagnitude(reach, length * 0.94f), w);
            }
            Vector3 pole = arm.Upper.position + outward * 0.36f - Vector3.up * 0.6f;
            SolveTwoBone(arm.Upper, arm.Lower, arm.Hand, wrist, pole, w);
            // Hand local +Y follows the fingers, +X (left) / -X (right) faces out of the palm.
            Quaternion palm = Quaternion.LookRotation(-Vector3.up, forward - outward * 0.28f);
            arm.Hand.rotation = Quaternion.Slerp(arm.Hand.rotation, palm, w);
        }

        private void SolveArm(Arm arm, Pose p, float w, float sc, float dt)
        {
            if (w <= 0.001f) { arm.Settled = false; return; }
            float side = arm.Left ? -1f : 1f;
            Quaternion handBefore = arm.Hand.rotation;

            bool rear = !arm.Left && !hold.Club; // uzun sapta arka dirsek geriye çıkar
            Vector3 rest = (rear ? chest.right * 0.30f - visual.up * 0.32f - chest.forward * 0.60f : chest.right * (side * hold.ElbowOut) - visual.up * 0.55f - chest.forward * 0.25f) * sc;
            HandleAt(arm, p, sc, out Vector3 point, out Vector3 along, out Vector3 natural);

            // Dirseğin ve elin sap üzerindeki yeri birlikte aranır: bilek ve ön kol en rahat hangi duruştaysa
            float swivel = arm.Swivel, roll = arm.Roll, tilt = arm.Tilt, spread = lastThirdPerson ? 0.5f : 1.0f;
            for (int pass = 0; pass < 2; pass++)
            {
                HandPose(arm, point, along, natural, roll, tilt, sc, out Vector3 wr, out _, out _);
                float best = float.MaxValue, atS = 0f, atR = 0f;
                for (float q = SwivelMin; q <= SwivelMax + 0.1f; q += 15f)
                    for (float r = -160f; r <= 180f; r += 20f) Try(q, r);
                for (float step = 8f; step > 0.9f; step *= 0.5f)
                {
                    float q = atS, r = atR;
                    Try(q - step, r); Try(q + step, r); Try(atS, r - step); Try(atS, r + step);
                }
                swivel = atS;
                roll = atR;
                arm.Cost = Strain(arm, wr, ElbowAt(arm, wr, rest, side * swivel), along, natural, roll, side, out tilt);

                void Try(float q, float r)
                {
                    q = Mathf.Clamp(q, SwivelMin, SwivelMax);
                    float cost = Strain(arm, wr, ElbowAt(arm, wr, rest, side * q), along, natural, r, side, out _) + (q / 75f) * (q / 75f) * spread;
                    if (arm.Settled) cost += Sq(Mathf.DeltaAngle(arm.Roll, r) / 90f) * (hold.Roller ? 0.3f : 0.08f); // eşit iki duruş arasında gidip gelmesin
                    if (cost < best) { best = cost; atS = q; atR = r; }
                }
            }
            bool fast = swingTime >= 0f || act > 0f;
            arm.Swivel = Mathf.Lerp(arm.Swivel, swivel, arm.Settled ? 1f - Mathf.Exp(-(fast ? 26f : 14f) * dt) : 1f);
            float k = arm.Settled ? 1f - Mathf.Exp(-(fast ? 70f : 16f) * dt) : 1f;
            arm.Roll = Mathf.DeltaAngle(0f, Mathf.LerpAngle(arm.Roll, roll, k));
            arm.Tilt = Mathf.Lerp(arm.Tilt, tilt, k);
            arm.Settled = true;

            HandPose(arm, point, along, natural, arm.Roll, arm.Tilt, sc, out Vector3 wrist, out Vector3 fingers, out Vector3 thumb);
            SolveTwoBone(arm.Upper, arm.Lower, arm.Hand, wrist, ElbowAt(arm, wrist, rest, side * arm.Swivel), w);

            // Ön kol, baş parmak yönüne doğru döner (bilekte burulma olmaz)
            Vector3 axis = (arm.Hand.position - arm.Lower.position).normalized;
            Vector3 now = Vector3.ProjectOnPlane(-arm.Hand.forward, axis);
            Vector3 want = Vector3.ProjectOnPlane(thumb, axis);
            if (now.sqrMagnitude > 0.001f && want.sqrMagnitude > 0.001f)
            {
                float twist = Vector3.SignedAngle(now, want, axis);
                arm.Lower.rotation = Quaternion.AngleAxis(twist * w, axis) * arm.Lower.rotation;
            }
            Quaternion grip = Quaternion.LookRotation(-thumb, fingers);
            arm.Hand.rotation = Quaternion.Slerp(handBefore, grip, w);
        }

        private const float SwivelMin = -40f, SwivelMax = 80f;

        /// <summary>Bilek hedefteyken dirseğin yeri: doğal sarkma yönünden, omuz-bilek ekseni etrafında dönmüş.</summary>
        private static Vector3 ElbowAt(Arm arm, Vector3 wrist, Vector3 rest, float swivel)
            => ElbowAt(arm.Upper.position, Vector3.Distance(arm.Upper.position, arm.Lower.position), Vector3.Distance(arm.Lower.position, arm.Hand.position), wrist, rest, swivel);

        internal static Vector3 ElbowAt(Vector3 a, float l1, float l2, Vector3 wrist, Vector3 rest, float swivel)
        {
            Vector3 to = wrist - a;
            float dist = Mathf.Clamp(to.magnitude, Mathf.Abs(l1 - l2) + 0.004f, l1 + l2 - 0.002f);
            Vector3 dir = to.normalized;
            float cos = Mathf.Clamp((l1 * l1 + dist * dist - l2 * l2) / (2f * l1 * dist), -1f, 1f);
            Vector3 bend = Vector3.ProjectOnPlane(rest, dir).normalized;
            return a + (dir * cos + Quaternion.AngleAxis(swivel, dir) * bend * Mathf.Sqrt(Mathf.Max(0f, 1f - cos * cos))) * l1;
        }

        internal static void SolveTwoBone(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 pole, float w)
        {
            Vector3 a = upper.position;
            float l1 = Vector3.Distance(a, lower.position), l2 = Vector3.Distance(lower.position, end.position);
            Vector3 to = target - a;
            float dist = to.magnitude;
            if (l1 < 0.001f || l2 < 0.001f || dist < 0.001f) return;
            Vector3 dir = to / dist;
            dist = Mathf.Clamp(dist, Mathf.Abs(l1 - l2) + 0.004f, l1 + l2 - 0.002f);

            float cos = Mathf.Clamp((l1 * l1 + dist * dist - l2 * l2) / (2f * l1 * dist), -1f, 1f);
            Vector3 bend = Vector3.ProjectOnPlane(pole - a, dir);
            if (bend.sqrMagnitude < 1e-6f) bend = Vector3.ProjectOnPlane(Vector3.down, dir);
            bend.Normalize();

            Vector3 elbowDir = dir * cos + bend * Mathf.Sqrt(Mathf.Max(0f, 1f - cos * cos));
            Quaternion q1 = Quaternion.FromToRotation(lower.position - a, elbowDir);
            upper.rotation = Quaternion.Slerp(Quaternion.identity, q1, w) * upper.rotation;
            Quaternion q2 = Quaternion.FromToRotation(end.position - lower.position, a + dir * dist - lower.position);
            lower.rotation = Quaternion.Slerp(Quaternion.identity, q2, w) * lower.rotation;
        }

        private void SetFingers(Arm arm, float curl)
        {
            arm.Fingers?.Apply(arm.Grip, arm.Tilt, Mathf.Clamp01(curl));
        }

        // =====================================================================
        // YARDIMCILAR
        // =====================================================================
        private Quaternion ClubRotation(Pose p)
        {
            Vector3 toe = Vector3.ProjectOnPlane(p.Toe, p.Shaft);
            if (toe.sqrMagnitude < 1e-5f) toe = Vector3.Cross(p.Shaft, Vector3.right);
            return Quaternion.LookRotation(hold.FlipZ ? -toe.normalized : toe.normalized, -p.Shaft);
        }

        private static Pose ToWorld(Pose p, Vector3 origin, Quaternion rot, float scale)
        {
            p.Grip = origin + rot * p.Grip * scale;
            p.Shaft = rot * p.Shaft;
            p.Toe = rot * p.Toe;
            return p;
        }

        private static Pose Blend(Pose a, Pose b, float t)
        {
            return new Pose
            {
                Grip = Vector3.Lerp(a.Grip, b.Grip, t),
                Shaft = Vector3.Slerp(a.Shaft, b.Shaft, t).normalized,
                Toe = Vector3.Slerp(a.Toe, b.Toe, t),
                LeftHand = Mathf.Lerp(a.LeftHand, b.LeftHand, t)
            };
        }

        private static BodyPose Lerp(BodyPose a, BodyPose b, float t)
        {
            return new BodyPose
            {
                Stance = Mathf.Lerp(a.Stance, b.Stance, t),
                HipYaw = Mathf.Lerp(a.HipYaw, b.HipYaw, t),
                ChestYaw = Mathf.Lerp(a.ChestYaw, b.ChestYaw, t),
                SpinePitch = Mathf.Lerp(a.SpinePitch, b.SpinePitch, t),
                HipDrop = Mathf.Lerp(a.HipDrop, b.HipDrop, t),
                HipShift = Mathf.Lerp(a.HipShift, b.HipShift, t),
                HeelR = Mathf.Lerp(a.HeelR, b.HeelR, t)
            };
        }

        private static Vector3 Arc(Vector3 a, Vector3 mid, Vector3 b, float t)
        {
            return Vector3.Slerp(Vector3.Slerp(a, mid, t), Vector3.Slerp(mid, b, t), t).normalized;
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward;
        }

        private static float Sq(float v) => v * v;

        private static float Smooth(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        /// <summary>Monoton kübik (PCHIP) anahtar kare eğrisi: yumuşak ama taşma yapmaz.</summary>
        private static float Curve(float[] v, float t)
        {
            int n = KT.Length;
            if (t <= KT[0]) return v[0];
            if (t >= KT[n - 1]) return v[n - 1];
            int i = 0;
            while (i < n - 2 && t > KT[i + 1]) i++;
            float h = KT[i + 1] - KT[i];
            float u = (t - KT[i]) / h;
            float m0 = Tangent(v, i), m1 = Tangent(v, i + 1);
            float u2 = u * u, u3 = u2 * u;
            return (2f * u3 - 3f * u2 + 1f) * v[i] + (u3 - 2f * u2 + u) * h * m0
                 + (-2f * u3 + 3f * u2) * v[i + 1] + (u3 - u2) * h * m1;
        }

        private static float Tangent(float[] v, int i)
        {
            if (i == 0 || i == KT.Length - 1) return 0f;
            float a = (v[i] - v[i - 1]) / (KT[i] - KT[i - 1]);
            float b = (v[i + 1] - v[i]) / (KT[i + 1] - KT[i]);
            return a * b <= 0f ? 0f : 2f * a * b / (a + b);
        }
    }
}
