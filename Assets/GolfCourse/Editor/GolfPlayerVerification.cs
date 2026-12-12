using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>CLI Play Mode acceptance checks against the actual shop and course.</summary>
[InitializeOnLoad]
static class GolfPlayerVerification
{
    static double playReadyAt = -1;
    static GolfPlayerVerification()
    {
        EditorApplication.update += WaitForPlayMode;
    }

    static void WaitForPlayMode()
    {
        if (!SessionState.GetBool("GolfPlayer.VerifyRequested", false) || !EditorApplication.isPlaying
            || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        if (playReadyAt < 0) { playReadyAt = EditorApplication.timeSinceStartup; return; }
        if (EditorApplication.timeSinceStartup - playReadyAt < .5) return;
        EditorApplication.update -= WaitForPlayMode;
        Verify();
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    static void Verify()
    {
        if (!SessionState.GetBool("GolfPlayer.VerifyRequested", false)) return;
        SessionState.SetBool("GolfPlayer.VerifyRequested", false);
        var folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Art/Previews"));
        var report = new StringBuilder();
        Keyboard keyboard = null;
        Mouse mouse = null;
        var backgroundBehavior = InputSystem.settings.backgroundBehavior;
        var editorInputBehavior = InputSystem.settings.editorInputBehaviorInPlayMode;
        try
        {
            // The CLI has no focused Game View. Route test input through player
            // updates, so edge-triggered Space/C use the same frame counters as
            // a focused game. Restore the user's settings below.
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            var player = UnityEngine.Object.FindFirstObjectByType<GolfCapsulePlayer>();
            Require(player != null && player.ViewCamera != null, "Player or camera is missing in Play Mode.");
            // Drive the production Input System reader deterministically, keeping
            // the real CharacterController, colliders, jump and camera code.
            player.enabled = false;
            keyboard = InputSystem.AddDevice<Keyboard>();
            mouse = InputSystem.AddDevice<Mouse>();
            keyboard.MakeCurrent();
            mouse.MakeCurrent();
            const float dt = 1f / 60;
            GolfCapsulePlayer.InputFrame Frame(Vector2 look, params Key[] keys)
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
                InputSystem.QueueStateEvent(mouse, new MouseState { delta = look });
                InputSystem.Update();
                var input = GolfCapsulePlayer.ReadInput();
                player.Simulate(input, dt);
                return input;
            }
            void Step(int count, params Key[] keys)
            {
                for (int i = 0; i < count; i++) Frame(Vector2.zero, keys);
            }
            int mask = Physics.DefaultRaycastLayers & ~(1 << player.gameObject.layer);
            Vector3 Floor(float x, float z)
            {
                Require(Physics.Raycast(new Vector3(x, 80, z), Vector3.down, out var hit, 120, mask), "No floor for test position.");
                return hit.point + Vector3.up * .06f;
            }
            var animator = player.GetComponentInChildren<Animator>();
            Require(animator && !animator.applyRootMotion && player.GetComponentsInChildren<CharacterController>().Length == 1, "Invalid player rig");
            Require(!GameObject.Find("Shop_Architecture") && !GameObject.Find("CapsuleBody"), "Old models remain");
            var store = GameObject.Find("GolfStore").transform;
            var spawn = player.transform.position;
            Step(90);
            var layout = GolfCourseLayout.Read();
            var skin=player.GetComponentInChildren<SkinnedMeshRenderer>();
            var footMesh=new Mesh();
            float worstGap = 0;
            void Feet(string label)
            {
                skin.BakeMesh(footMesh);
                Vector3 low=Vector3.up*999;
                foreach(var vert in footMesh.vertices){
                    var world=skin.transform.TransformPoint(vert);
                    if(world.y<low.y)low=world;
                }
                Require(Physics.Raycast(low+Vector3.up*.36f,Vector3.down,out var hit,1f,mask), "Missing floor under the shoes");
                if (label == "Idle" || label == "Walk")
                    worstGap = Mathf.Max(worstGap, low.y - hit.point.y);
            }
            player.AlignShoes(.1f); Feet("Spawn");
            Render(player.ViewCamera, Path.Combine(folder, "new-shop-spawn.png"));
            player.ViewCamera.transform.position=store.position+new Vector3(12,2.3f,-8);
            player.ViewCamera.transform.LookAt(store.position+new Vector3(3,1,0));
            Render(player.ViewCamera, Path.Combine(folder, "new-shop-side.png"));
            Step(1);
            Require(Mathf.Abs(spawn.x - layout.spawn.x) < .1f && Mathf.Abs(spawn.z - layout.spawn.z) < .1f && player.IsGrounded, "Player does not start safely in front of the shop.");
            Require(!player.IsThirdPerson && Vector3.Dot(player.transform.forward, Vector3.forward) > .99f, "Default view must face the shop in first person.");
            report.AppendLine("Shop-front spawn and default FPS: passed");

            Vector3 open = Floor(0, -90);
            void ResetOpen() { player.Teleport(open, 0); Step(60); }
            void Gait(string state, params Key[] keys)
            {
                for(int i=0;i<52;i++) { Frame(Vector2.zero, keys); animator.Update(dt); player.AlignShoes(dt); if(i>=22&&i%3==0) Feet(state); }
                Require(animator.GetCurrentAnimatorStateInfo(0).IsName(state), "Expected "+state+" at Speed "+animator.GetFloat("Speed"));
                report.AppendLine("Animator " + state + " passed, Speed " + animator.GetFloat("Speed"));
            }
            ResetOpen();
            Gait("Idle"); Gait("Walk",Key.W); Gait("Run",Key.W,Key.LeftShift); Gait("Walk",Key.W); Gait("Idle");
            UnityEngine.Object.DestroyImmediate(footMesh);
            report.AppendLine($"Largest sampled idle/walk gap: {worstGap:F4} m");
            Require(worstGap < .025f, "Shoe gap " + worstGap);
            float Travel(params Key[] keys)
            {
                ResetOpen(); var a = player.transform.position; Step(60, keys);
                return Vector2.Distance(new Vector2(a.x, a.z), new Vector2(player.transform.position.x, player.transform.position.z));
            }
            float walk = Travel(Key.W);
            float run = Travel(Key.W, Key.LeftShift);
            float diagonal = Travel(Key.W, Key.D);
            Require(walk > 4 && walk < 5.1f, "W walking distance is incorrect: " + walk);
            Require(run > walk * 1.6f && run < 9.5f, "Shift does not produce the expected sprint: " + run);
            Require(Mathf.Abs(diagonal - walk) < .25f, "Diagonal movement is faster than straight movement.");
            ResetOpen(); var p = player.transform.position; Step(30, Key.A);
            Require(player.transform.position.x < p.x - 1.8f, "A does not move left.");
            ResetOpen(); p = player.transform.position; Step(30, Key.S);
            Require(player.transform.position.z < p.z - 1.8f, "S does not move backward.");
            report.AppendLine($"WASD: passed; 1 second walk {walk:F2} m, sprint {run:F2} m; normalized diagonal {diagonal:F2} m");

            ResetOpen(); float baseline = player.transform.position.y; float peak = baseline; int jumpEdges = 0;
            float landing = 0;
            for (int i = 0; i < 120; i++)
            {
                if (Frame(Vector2.zero, Key.Space).jump) jumpEdges++;
                peak = Mathf.Max(peak, player.transform.position.y);
                if (i > 1 && landing == 0 && player.IsGrounded) landing = (i + 1) * dt;
            }
            Require(peak - baseline > 1.15f && peak - baseline < 1.55f, "Space jump height is incorrect: " + (peak - baseline));
            Require(player.IsGrounded && jumpEdges == 1, "Held Space causes repeated jumping or landing failed.");
            Require(landing >= .42f && landing <= .49f, "Unexpected jump duration " + landing);
            report.AppendLine($"Space jump passed. Peak {peak - baseline:F2} m, landing {landing:F3} s");
            foreach (int fps in new[] { 30, 90, 144 })
            {
                ResetOpen();
                float start = player.transform.position.y, height = 0;
                int frame;
                for (frame = 1; frame <= fps; frame++)
                {
                    player.Simulate(new GolfCapsulePlayer.InputFrame { jump = frame == 1 }, 1f/fps);
                    height = Mathf.Max(height, player.transform.position.y - start);
                    if (player.IsGrounded) break;
                }
                Require(Mathf.Abs(frame/(float)fps - .45f) < .04f && Mathf.Abs(height - 1.33f) < .03f, "Jump changed at " + fps);
                report.AppendLine($"Jump at {fps} Hz: {frame/(float)fps:F3} s, {height:F3} m");
            }

            ResetOpen(); Frame(new Vector2(100, 20));
            Require(Mathf.Abs(Mathf.DeltaAngle(0, player.transform.eulerAngles.y) - 11) < .1f, "Mouse horizontal look failed.");
            Frame(new Vector2(0, 10000));
            Require(Mathf.Abs(Mathf.DeltaAngle(0, player.ViewCamera.transform.eulerAngles.x)) < 83, "Vertical look is not clamped.");
            ResetOpen(); Step(1, Key.C); Step(2);
            Require(player.IsThirdPerson && Vector3.Distance(player.ViewCamera.transform.position, player.EyePosition) > 3.5f, "C did not enable TPS or camera collides with its own capsule.");
            Require(player.GetComponentInChildren<SkinnedMeshRenderer>().shadowCastingMode == ShadowCastingMode.On, "Golfer is hidden in TPS.");
            Step(1, Key.C); Step(2);
            Require(!player.IsThirdPerson && Vector3.Distance(player.ViewCamera.transform.position, player.EyePosition) < .01f, "C did not restore FPS.");
            Require(player.GetComponentInChildren<SkinnedMeshRenderer>().shadowCastingMode == ShadowCastingMode.ShadowsOnly, "Golfer blocks the FPS camera.");
            report.AppendLine("Mouse look, pitch clamp, C FPS/TPS toggles and character visibility: passed");

            // On the shop porch, look away from the building so the TPS boom
            // would otherwise travel backwards into its facade.
            player.Teleport(store.TransformPoint(0, .51f, 3.06f), 180); Step(2);
            Step(1, Key.C); Step(2);
            float boomDistance = Vector3.Distance(player.ViewCamera.transform.position, player.EyePosition);
            Require(boomDistance < 3.4f && !Physics.CheckSphere(player.ViewCamera.transform.position, .12f, mask, QueryTriggerInteraction.Ignore), "TPS camera clips into the shop wall.");
            Step(1, Key.C); Step(2);
            player.Teleport(spawn, 0); Step(90); Step(300, Key.W);
            float porch = store.InverseTransformPoint(player.transform.position).z;
            Require(porch > 2.4f, "Player walked through the shop wall or closed door.");
            Require(porch < 3.15f, "Player cannot walk up the shop approach and entrance steps. " + player.transform.position);
            report.AppendLine($"TPS wall avoidance and player/shop collision: passed; shortened boom {boomDistance:F2} m");

            if (SessionState.GetBool("GolfBoundary.VerifyRequested", false)) GolfBoundarySetup.VerifyPlayMode(player, report);
            var waterVolume = UnityEngine.Object.FindFirstObjectByType<GolfWaterVolume>();
            var waterPoint = layout.riverSamples[layout.riverSamples.Length / 2];
            Require(waterVolume != null && waterVolume.TryGetSurfaceHeight(waterPoint, out _), "River water body is missing.");
            waterVolume.TryGetSurfaceHeight(waterPoint, out var waterHeight);
            var underwaterEye = new Vector3(waterPoint.x, waterHeight - .7f, waterPoint.z);
            Require(waterVolume.IsUnderwater(underwaterEye) && !waterVolume.IsUnderwater(underwaterEye + Vector3.up * 2), "Water volume does not distinguish above and below the surface.");
            var fogColor = RenderSettings.fogColor; var fogMode = RenderSettings.fogMode;
            player.ViewCamera.transform.position = underwaterEye;
            player.ViewCamera.transform.LookAt(underwaterEye + new Vector3(15, -.3f, 22));
            Render(player.ViewCamera, Path.Combine(folder, "river-underwater-playmode.png"));
            Require(RenderSettings.fogColor == fogColor && RenderSettings.fogMode == fogMode, "Underwater fog leaked outside the water camera.");
            player.ViewCamera.transform.position = underwaterEye + Vector3.up * 2;
            Render(player.ViewCamera, Path.Combine(folder, "river-water-exit.png"));
            Require(VolumeManager.instance.stack.GetComponent<ColorAdjustments>().colorFilter.value.r > .95f,
                "Underwater color filtering leaked onto the dry camera.");
            report.AppendLine("Closed water volume, above/below detection and underwater rendering: passed");
            Vector3 riverFloor = Floor(waterPoint.x, waterPoint.z);
            void ResetFloat() { player.Teleport(riverFloor, 0); Step(240); }
            ResetFloat();
            float depth = waterHeight - player.transform.position.y;
            Require(player.IsSwimming && !player.IsGrounded && depth > 1.05f && depth < 1.4f,
                "Buoyancy did not lift the capsule off the riverbed: " + depth);
            Require(player.EyePosition.y > waterHeight + .2f && player.transform.position.y > riverFloor.y + 1.5f,
                "Player remains on the bed or cannot breathe at the surface.");
            float settled = player.transform.position.y; float drift = 0;
            for (int i = 0; i < 180; i++) { Step(1); drift = Mathf.Max(drift, Mathf.Abs(player.transform.position.y - settled)); }
            Require(drift < .08f, "Floating is unstable or bouncing: " + drift);
            float SwimTravel(params Key[] keys)
            {
                ResetFloat(); var start = player.transform.position; Step(60, keys);
                return Vector2.Distance(new Vector2(start.x, start.z), new Vector2(player.transform.position.x, player.transform.position.z));
            }
            float swim = SwimTravel(Key.W), fastSwim = SwimTravel(Key.W, Key.LeftShift);
            Require(swim > 2.2f && swim < 3.3f && fastSwim > swim * 1.2f && fastSwim < 4.6f, "Water movement/Shift speed failed.");
            ResetFloat(); float swimBase = player.transform.position.y, strokePeak = swimBase;
            Step(1, Key.Space);
            for (int i = 0; i < 60; i++) { Step(1); strokePeak = Mathf.Max(strokePeak, player.transform.position.y); }
            Require(strokePeak - swimBase > .1f && strokePeak - swimBase < .65f, "Space upward swim stroke failed.");
            Vector3 closestShore = layout.shorelineSamples[0]; float bestShore = float.MaxValue;
            foreach (var shore in layout.shorelineSamples)
            {
                float sqr = new Vector2(shore.x - waterPoint.x, shore.z - waterPoint.z).sqrMagnitude;
                if (sqr < bestShore) { bestShore = sqr; closestShore = shore; }
            }
            var outward = closestShore - waterPoint; outward.y = 0; outward.Normalize();
            ResetFloat(); player.Teleport(player.transform.position, Mathf.Atan2(outward.x, outward.z) * Mathf.Rad2Deg);
            Step(300, Key.W); Step(60);
            Require(!player.IsSwimming && player.IsGrounded && !waterVolume.TryGetSurfaceHeight(player.transform.position, out _),
                "Player cannot leave the water and walk onto the bank: " + player.transform.position);
            report.AppendLine($"Buoyancy: bed-to-surface lift passed; floating depth {depth:F2} m, vertical drift {drift:F3} m");
            report.AppendLine($"Water WASD/Shift, Space stroke and bank exit: passed; swim {swim:F2} m/s, fast {fastSwim:F2} m/s");
            if (GameObject.Find("WestRiverCave"))
            {
                player.Teleport(new Vector3(-66, 2.1f, 22.8f), 0);
                void SwimTo(float x, float z)
                {
                    for (int i = 0; i < 260; i++)
                    {
                        var p = player.transform.position;
                        var move = new Vector2(x - p.x, z - p.z);
                        if (move.sqrMagnitude < .12f && player.IsSwimming) return;
                        player.Simulate(new GolfCapsulePlayer.InputFrame { move = move.normalized, sprint = true }, dt);
                    }
                    throw new InvalidOperationException("Cave swim blocked at " + player.transform.position);
                }
                SwimTo(-77, 26.8f); SwimTo(-87, 29); SwimTo(-96, 29);
                player.Simulate(new GolfCapsulePlayer.InputFrame { toggleView = true }, dt);
                Require(player.IsThirdPerson && player.GetComponentInChildren<SkinnedMeshRenderer>().shadowCastingMode == ShadowCastingMode.ShadowsOnly,
                    "The capsule remains lit at the dark end of the cave.");
                player.Simulate(new GolfCapsulePlayer.InputFrame { toggleView = true }, dt);
                SwimTo(-87, 29); SwimTo(-77, 26.8f); SwimTo(-66, 22.8f);
                report.AppendLine("Western cave swim to darkness and back to daylight passed.");
            }
            ResetFloat();
            Render(player.ViewCamera, Path.Combine(folder, "golf-player-floating.png"));
            player.Respawn(); Step(90);
            animator.SetFloat("Speed",0);animator.Play("Idle",0,0);
            for(int i=0;i<60;i++){ animator.Update(dt);player.AlignShoes(dt); }
            Render(player.ViewCamera, Path.Combine(folder, "golf-player-fps.png"));
            Step(1, Key.C); Step(2);
            Render(player.ViewCamera, Path.Combine(folder, "golf-player-tps.png"));
            Step(1, Key.C); Step(2);
            File.WriteAllText(Path.Combine(folder, "player-playmode-validation.txt"), report.ToString());
            Debug.Log("GOLF_PLAYER_PLAYMODE_PASSED\n" + report);
            EditorApplication.Exit(0);
        }
        catch (Exception exception)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "player-playmode-failure.txt"), report + "\n" + exception);
            Debug.LogException(exception);
            EditorApplication.Exit(1);
        }
        finally
        {
            InputSystem.settings.backgroundBehavior = backgroundBehavior;
            InputSystem.settings.editorInputBehaviorInPlayMode = editorInputBehavior;
            if (keyboard != null) InputSystem.RemoveDevice(keyboard);
            if (mouse != null) InputSystem.RemoveDevice(mouse);
        }
    }

    static void Render(Camera camera, string path)
    {
        var rt = new RenderTexture(1500, 950, 24, RenderTextureFormat.ARGB32);
        rt.Create();
        var previous = RenderTexture.active;
        bool asyncShaders = ShaderUtil.allowAsyncCompilation;
        var image = new Texture2D(1500, 950, TextureFormat.RGB24, false);
        try
        {
            ShaderUtil.allowAsyncCompilation = false;
            var request = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
            RenderPipeline.SubmitRenderRequest(camera, request);
            RenderPipeline.SubmitRenderRequest(camera, request);
            RenderTexture.active = rt;
            image.ReadPixels(new Rect(0, 0, 1500, 950), 0, 0);
            image.Apply();
            File.WriteAllBytes(path, image.EncodeToPNG());
        }
        finally
        {
            ShaderUtil.allowAsyncCompilation = asyncShaders;
            RenderTexture.active = previous;
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(image);
        }
    }
}
