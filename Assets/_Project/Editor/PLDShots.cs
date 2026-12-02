using System.Collections.Generic;
using System.IO;
using System.Linq;
using PitLaneDreams.Audio;
using PitLaneDreams.Car;
using PitLaneDreams.Livery;
using PitLaneDreams.Race;
using PitLaneDreams.Render;
using PitLaneDreams.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PitLaneDreams.EditorTools
{
    /// <summary>
    /// Renders showcase screenshots of a simulated race without entering Play mode: the race runs in a preview
    /// scene (physics stepped by hand), the HUD / crew screens are drawn on a camera canvas and composited over
    /// the 3D view. Output: ArtSource/shots/*.png.
    /// </summary>
    public static class PLDShots
    {
        const int W = 1920, H = 1080;
        static Scene _scene;
        static Camera _cam3D, _camUI;
        static readonly List<GameObject> _ui = new List<GameObject>();
        static WeatherFx _weather;
        static Light _sun;
        static string OutDir => Path.GetFullPath(Path.Combine(Application.dataPath, "../ArtSource/shots"));

        [MenuItem("Pit Lane Dreams/Render Showcase Shots", priority = 20)]
        public static void RenderAll() => Render(Run);

        /// <summary>Effects and damage: rain spray, sparks / debris after contact, the damage readouts.</summary>
        [MenuItem("Pit Lane Dreams/Render FX Shots", priority = 21)]
        public static void RenderFx() => Render(RunFx);

        static void Render(System.Action body)
        {
            Directory.CreateDirectory(OutDir);
            var mode = Physics.simulationMode;
            int oldRole = PlayerPrefs.GetInt("pld.role", 0);
            var fixedDt = Time.fixedDeltaTime;
            _scene = EditorSceneManager.NewPreviewScene();
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                RaceSession.LocalRole = CrewRole.Driver;
                body();
            }
            finally
            {
                if (_weather) { _weather.Restore(); _weather = null; }
                foreach (var go in _ui) if (go) Object.DestroyImmediate(go);
                _ui.Clear();
                EditorSceneManager.ClosePreviewScene(_scene);
                Physics.simulationMode = mode;
                Time.fixedDeltaTime = fixedDt;
                TeamCommands.Transport = new LocalTransport();
                PlayerPrefs.SetInt("pld.role", oldRole);
            }
        }

        /// <summary>Quick cockpit framing check: one car, cockpit camera, optional steering lock (-1..1).</summary>
        public static string RenderCockpit(Vector3 eyeOffset, float pitch, float fov, float steer, string name = "cockpit_test")
        {
            Directory.CreateDirectory(OutDir);
            var mode = Physics.simulationMode;
            _scene = EditorSceneManager.NewPreviewScene();
            try
            {
                Physics.simulationMode = SimulationMode.Script;
                var track = Add((GameObject)Object.Instantiate(Load<GameObject>("Track_Kingsfield t:Prefab")));
                var sunGo = Add(new GameObject("Sun"));
                var sun = sunGo.AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.intensity = 1.2f;
                sun.shadows = LightShadows.Soft;
                sunGo.transform.rotation = Quaternion.Euler(48, -30, 0);
                var slot = track.GetComponentsInChildren<Transform>().First(t => t.name == "Socket_Grid_01");
                var car = Add((GameObject)Object.Instantiate(Load<GameObject>("PLD_Car t:Prefab"), slot.position, slot.rotation));
                var vis = car.GetComponent<CarVisuals>();
                vis.Setup();
                foreach (var n in new[] { "SteeringWheel_Screen", "SteeringWheel_LEDs", "Paddle_Up", "Paddle_Down", "Paddle_Clutch_L", "Paddle_Clutch_R" })
                {
                    var t = vis.Find(n);
                    if (t && vis.steeringWheel) t.SetParent(vis.steeringWheel, true);
                }
                var arms = car.AddComponent<CockpitArms>();
                arms.Init(vis);
                vis.UpdateVisuals(0f, steer, steer * 18f, 1f);
                arms.Step();
                _cam3D = Add(new GameObject("Cam3D")).AddComponent<Camera>();
                _cam3D.scene = _scene;
                _cam3D.farClipPlane = 3000f;
                _camUI = Add(new GameObject("CamUI")).AddComponent<Camera>();
                _camUI.scene = _scene;
                _camUI.cullingMask = 1 << 5;
                _camUI.clearFlags = CameraClearFlags.SolidColor;
                _camUI.backgroundColor = new Color(0, 0, 0, 0);
                var rig = _cam3D.gameObject.AddComponent<CarCameraRig>();
                rig.Setup();
                rig.eyeOffset = eyeOffset;
                rig.cockpitPitch = pitch;
                rig.cockpitFov = fov;
                rig.Attach(car.transform, vis);
                rig.view = CameraView.Cockpit;
                rig.Apply();
                Shot(name, rig);
                return Path.Combine(OutDir, name + ".png");
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(_scene);
                Physics.simulationMode = mode;
            }
        }

        /// <summary>Main menu (and its settings page) over the garage backdrop.</summary>
        public static void RenderMenu()
        {
            Directory.CreateDirectory(OutDir);
            var urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            float scale = urp ? urp.renderScale : 1f;
            var filter = urp ? urp.upscalingFilter : default;
            int msaa = urp ? urp.msaaSampleCount : 1;
            _scene = EditorSceneManager.OpenPreviewScene("Assets/_Project/Scenes/MainMenu.unity");
            try
            {
                var roots = _scene.GetRootGameObjects();
                var cam = roots.Select(r => r.GetComponentInChildren<Camera>()).First(c => c);
                cam.scene = _scene;
                _cam3D = cam;
                _cam3D.cullingMask = ~(1 << 5);
                _camUI = Add(new GameObject("CamUI")).AddComponent<Camera>();
                _camUI.scene = _scene;
                _camUI.transform.position = new Vector3(0, -5000, 0);
                _camUI.cullingMask = 1 << 5;
                _camUI.clearFlags = CameraClearFlags.SolidColor;
                _camUI.backgroundColor = new Color(0, 0, 0, 0);
                foreach (var la in roots.SelectMany(r => r.GetComponentsInChildren<LiveryApplier>(true))) la.Apply();
                // pose the crew (animators don't tick in edit mode)
                var ms = roots.Select(r => r.GetComponent<MenuScene>()).FirstOrDefault(m => m);
                if (ms && ms.crew != null)
                    for (int i = 0; i < ms.crew.Length; i++)
                    {
                        var an = ms.crew[i];
                        if (!an || an.runtimeAnimatorController == null) continue;
                        var clip = an.runtimeAnimatorController.animationClips.FirstOrDefault(c => c.name == ms.crewStates[i]);
                        if (clip) clip.SampleAnimation(an.gameObject, clip.length * 0.35f);
                    }
                var menu = roots.Select(r => r.GetComponent<GameMenu>()).First(m => m);
                CaptureUI(() => menu.Build());
                foreach (var go in _ui)
                    foreach (var g in go.GetComponentsInChildren<MonoBehaviour>(true))
                        if (g is Ring || g is PixelIcon) ((UnityEngine.UI.Graphic)g).SetVerticesDirty();
                menu.Tick();
                var rig = cam.gameObject.AddComponent<CarCameraRig>();
                ShotNoRig("09_main_menu");
                menu.ShowSettings(true);
                ShotNoRig("10_settings");
                Object.DestroyImmediate(rig);
            }
            finally
            {
                foreach (var go in _ui) if (go) Object.DestroyImmediate(go);
                _ui.Clear();
                EditorSceneManager.ClosePreviewScene(_scene);
                if (urp) { urp.renderScale = scale; urp.upscalingFilter = filter; urp.msaaSampleCount = msaa; }
            }
        }

        static void ShotNoRig(string name)
        {
            var rig = _cam3D.GetComponent<CarCameraRig>();
            if (rig) rig.enabled = false;
            SetUI(true);
            Canvas.ForceUpdateCanvases();
            var rt3 = RenderTexture.GetTemporary(W, H, 24, RenderTextureFormat.ARGB32);
            var rtU = RenderTexture.GetTemporary(W, H, 24, RenderTextureFormat.ARGB32);
            Clear(rt3, Color.black);
            Clear(rtU, new Color(0, 0, 0, 0));
            _cam3D.targetTexture = rt3;
            _cam3D.Render();
            _camUI.targetTexture = rtU;
            _camUI.Render();
            Compose(rt3, rtU, name);
            _cam3D.targetTexture = null;
            _camUI.targetTexture = null;
            RenderTexture.ReleaseTemporary(rt3);
            RenderTexture.ReleaseTemporary(rtU);
        }

        static void Compose(RenderTexture rt3, RenderTexture rtU, string name)
        {
            var a = Read(rt3);
            var b = Read(rtU);
            var outPx = a.GetPixels32();
            var ui = b.GetPixels32();
            for (int i = 0; i < outPx.Length; i++)
            {
                float al = ui[i].a / 255f;
                var bg = outPx[i];
                outPx[i] = new Color32((byte)Mathf.Min(255, ui[i].r + bg.r * (1 - al)), (byte)Mathf.Min(255, ui[i].g + bg.g * (1 - al)),
                                       (byte)Mathf.Min(255, ui[i].b + bg.b * (1 - al)), 255);
            }
            a.SetPixels32(outPx);
            File.WriteAllBytes(Path.Combine(OutDir, name + ".png"), a.EncodeToPNG());
            Object.DestroyImmediate(a);
            Object.DestroyImmediate(b);
        }

        static T Load<T>(string filter) where T : Object =>
            AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(AssetDatabase.FindAssets(filter)[0]));

        static (RaceSession session, List<RaceCar> cars, RaceCar player, PitCrew crew, CarCameraRig rig) BuildRace()
        {
            var trackPrefab = Load<GameObject>("Track_Kingsfield t:Prefab");
            var carPrefab = Load<GameObject>("PLD_Car t:Prefab");
            var mechPrefab = Load<GameObject>("PLD_Mechanic t:Prefab");
            var json = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/_Project/Data/Tracks/Kingsfield.json");
            var teams = new[] { "Red", "Blue", "Green", "Yellow" }.Select(k => AssetDatabase.LoadAssetAtPath<TeamLivery>($"Assets/_Project/Data/Teams/Team_{k}.asset")).ToArray();

            var track = Add((GameObject)Object.Instantiate(trackPrefab));
            var sunGo = Add(new GameObject("Sun"));
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.2f;
            sun.shadows = LightShadows.Soft;
            sunGo.transform.rotation = Quaternion.Euler(48, -30, 0);
            _sun = sun;

            var data = TrackData.Load(json);
            var line = new RacingLine(data);
            var all = track.GetComponentsInChildren<Transform>();
            var boxes = all.Where(t => t.name.StartsWith("Socket_PitBox_")).OrderBy(t => t.name).ToList();
            var session = Add(new GameObject("Session")).AddComponent<RaceSession>();
            session.MakeCurrent();
            var cars = new List<RaceCar>();
            for (int g = 0; g < 8; g++)
            {
                var slot = all.First(t => t.name == $"Socket_Grid_{g:00}");
                var team = teams[(g + 1) % 4];
                if (g == 3) team = teams[0];
                var rc = Spawn(carPrefab, slot, team, g == 3, data, line, boxes[4 + g * 2]);
                cars.Add(rc);
            }
            var player = cars[3];
            var crew = Add(new GameObject("PitCrew")).AddComponent<PitCrew>();
            crew.Init(session, player, mechPrefab);
            session.Init(data, line, 8, crew);
            foreach (var c in cars) session.Register(c);
            foreach (var c in cars) c.Car.SetFuel(8 * CarController.FuelPerLap + 2f);

            // cameras
            _cam3D = Add(new GameObject("Cam3D")).AddComponent<Camera>();
            _cam3D.scene = _scene;
            _cam3D.farClipPlane = 3000f;
            _cam3D.cullingMask = ~(1 << 5);
            _cam3D.clearFlags = CameraClearFlags.Skybox;
            _camUI = Add(new GameObject("CamUI")).AddComponent<Camera>();
            _camUI.scene = _scene;
            _camUI.transform.position = new Vector3(0, -5000, 0);
            _camUI.cullingMask = 1 << 5;
            _camUI.clearFlags = CameraClearFlags.SolidColor;
            _camUI.backgroundColor = new Color(0, 0, 0, 0);
            var rig = _cam3D.gameObject.AddComponent<CarCameraRig>();
            rig.Setup();
            rig.Attach(player.transform, player.Visuals);
            return (session, cars, player, crew, rig);
        }

        static void Run()
        {
            var (session, cars, player, crew, rig) = BuildRace();

            // ---------------- briefing (setup) panel
            var setup = Add(new GameObject("SetupHost")).AddComponent<RaceSetupPanel>();
            CaptureUI(() => setup.Init(session));
            Tick(setup);
            rig.view = CameraView.ChaseFar;
            Sim(session, cars, 0.2f);
            Shot("01_briefing", rig);
            SetUI(false);

            TeamCommands.SetupFuel(session.RecommendedFuelKg);
            TeamCommands.ConfirmSetup();
            setup.Refresh();
            // ---------------- race: grid, lights, a few corners
            var hudHost = Add(new GameObject("HudHost"));
            var hud = hudHost.AddComponent<RaceHUD>();
            CaptureUI(() => hud.Init(player.Car, player.Timer, rig));
            Sim(session, cars, 4.5f);
            rig.view = CameraView.Chase;
            Tick(hud);
            Shot("02_start_lights", rig);
            Sim(session, cars, 40f);
            rig.view = CameraView.Chase;
            Tick(hud);
            Shot("03_hud_chase", rig);
            rig.view = CameraView.Cockpit;
            rig.Apply();
            Tick(hud);
            Shot("04_hud_cockpit", rig);
            rig.view = CameraView.TCam;
            rig.Apply();
            Tick(hud);
            Shot("05_hud_tcam", rig);
            rig.view = CameraView.Chase;
            rig.Apply();

            // ---------------- crew screens
            var crewHost = Add(new GameObject("CrewHost"));
            var screens = crewHost.AddComponent<CrewScreens>();
            CaptureUI(() => screens.Init(session, player, rig, hud));
            screens.SetRole(CrewRole.Strategist);
            Tick(screens);
            Shot("06_strategist", rig);
            session.TriggerFault(CarFault.ErsSensor);
            screens.SetRole(CrewRole.Engineer);
            Sim(session, cars, 1f);
            Tick(screens);
            Shot("07_engineer", rig);
            session.FixFault(false);

            // ---------------- a pit stop for the mechanic screen
            screens.SetRole(CrewRole.Mechanic);
            player.BoxRequested = true;
            player.NextCompound = TyreCompound.Hard;
            for (int i = 0; i < 400 && !(player.Pit == PitPhase.Stopped && crew.Phase == StopPhase.Wheels && crew.StopClock > 0.8f); i++)
                Sim(session, cars, 0.5f);
            Tick(screens);
            Shot("08_mechanic_pitstop", rig);
        }

        static void RunFx()
        {
            var (session, cars, player, crew, rig) = BuildRace();
            TeamCommands.ConfirmSetup();
            var hud = Add(new GameObject("HudHost")).AddComponent<RaceHUD>();
            CaptureUI(() => hud.Init(player.Car, player.Timer, rig));
            Sim(session, cars, 30f);

            // ---------------- weather: fair-weather clouds, then the storm rolls in
            _weather = Add(new GameObject("Weather")).AddComponent<WeatherFx>();
            _weather.Init(session, _cam3D, _sun);
            rig.view = CameraView.ChaseFar;
            rig.Apply();
            Sim(session, cars, 0.5f);
            Tick(hud);
            Shot("12_weather_dry", rig);
            session.ForceWeather(0.9f, 0.8f);
            foreach (var c in cars) c.Car.FitTyres(TyreCompound.Wet, 60f);
            Sim(session, cars, 12f);
            Tick(hud);
            Shot("13_weather_storm_chase", rig);
            rig.view = CameraView.TCam;
            rig.Apply();
            Shot("13b_weather_storm_tcam", rig);
            rig.view = CameraView.Cockpit;
            rig.Apply();
            Shot("13c_weather_storm_cockpit", rig);
            _weather.Restore();
            Object.DestroyImmediate(_weather.gameObject);
            _weather = null;

            // ---------------- contact: front + rear wing, a puncture, sparks and carbon everywhere
            session.ForceWeather(0f, 0f);
            Sim(session, cars, 1f);
            var car = player.Car;
            car.damageScale = 1f;
            var t = player.transform;
            car.Hit(t.TransformPoint(0.2f, 0.2f, 2.5f), 16000f);
            car.Hit(t.TransformPoint(-0.1f, 0.6f, -2.2f), 15000f);
            car.Puncture(0);
            car.Hit(t.TransformPoint(0.8f, 0.2f, 0f), 9000f);
            Sim(session, cars, 0.12f);
            rig.view = CameraView.Chase;
            rig.Apply();
            Tick(hud);
            Shot("14_fx_damage_chase", rig);

            var screens = Add(new GameObject("CrewHost")).AddComponent<CrewScreens>();
            CaptureUI(() => screens.Init(session, player, rig, hud));
            screens.SetRole(CrewRole.Engineer);
            Tick(screens);
            Shot("15_engineer_damage", rig);
            screens.SetRole(CrewRole.Strategist);
            Tick(screens);
            Shot("16_strategist_damage", rig);
        }

        static RaceCar Spawn(GameObject prefab, Transform slot, TeamLivery team, bool player, TrackData data, RacingLine line, Transform box)
        {
            var car = Add((GameObject)Object.Instantiate(prefab, slot.position - slot.forward * RaceBootstrap.GridSetback, slot.rotation));
            car.name = player ? "PlayerCar" : "Car_" + team.livery.tag;
            var la = car.GetComponent<LiveryApplier>();
            la.team = team;
            la.Apply();
            foreach (var t in car.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 2;
            var vis = car.GetComponent<CarVisuals>();
            var bc = car.AddComponent<BoxCollider>();
            bc.center = new Vector3(0f, 0.36f, 0.1f);
            bc.size = new Vector3(1.45f, 0.5f, 4.9f);
            car.AddComponent<Rigidbody>();
            var cc = car.AddComponent<CarController>();
            var timer = car.AddComponent<LapTimer>();
            var ai = car.AddComponent<AIDriver>();
            var rc = car.AddComponent<RaceCar>();
            vis.Setup();
            cc.Setup();
            ai.Setup();
            cc.Init(vis);
            rc.Bind();
            timer.Init(data, 8);
            ai.Line = line;
            ai.pace = player ? 0.97f : 0.95f + Random.value * 0.03f;
            var lv = team.livery;
            rc.teamName = lv.teamName;
            rc.tag = lv.tag;
            rc.number = lv.number;
            var col = (Color)(Color32)lv.primary * 1.35f;
            rc.teamColor = new Color(col.r, col.g, col.b, 1f);
            rc.isPlayerTeam = player;
            rc.Box = box;
            rc.BoxIndex = data.Nearest(box.position);
            rc.BoxOffset = data.LateralOffset(box.position, rc.BoxIndex);
            cc.WearRate = 1.5f;
            cc.FitTyres(player ? TyreCompound.Medium : TyreCompound.Soft, 80f);
            if (player)
            {
                car.AddComponent<SteeringWheelDisplay>().Init(cc, timer, vis);
                car.AddComponent<CockpitArms>().Init(vis);
            }
            car.AddComponent<CarFx>().Init(cc, vis);
            return rc;
        }

        static GameObject Add(GameObject go)
        {
            if (go.transform.parent == null) SceneManager.MoveGameObjectToScene(go, _scene);
            return go;
        }

        /// <summary>Runs UI construction, then moves any new canvases into the preview scene as camera canvases.</summary>
        static void CaptureUI(System.Action build)
        {
            var active = SceneManager.GetActiveScene();
            var before = new HashSet<GameObject>(active.GetRootGameObjects());
            build();
            foreach (var go in active.GetRootGameObjects())
            {
                if (before.Contains(go)) continue;
                if (go.GetComponent<UnityEngine.EventSystems.EventSystem>()) { Object.DestroyImmediate(go); continue; }
                SceneManager.MoveGameObjectToScene(go, _scene);
                var canvas = go.GetComponent<Canvas>();
                if (canvas)
                {
                    canvas.renderMode = RenderMode.ScreenSpaceCamera;
                    canvas.worldCamera = _camUI;
                    canvas.planeDistance = 10f;
                    foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 5;
                }
                _ui.Add(go);
            }
        }

        static void SetUI(bool on)
        {
            foreach (var go in _ui) if (go && go.GetComponent<Canvas>()) go.GetComponent<Canvas>().enabled = on;
        }

        static void Tick(Component c)
        {
            for (int i = 0; i < 3; i++)
            {
                if (c is RaceHUD hud) hud.Refresh();
                else if (c is RaceSetupPanel sp) sp.Refresh();
                else if (c is CrewScreens cs) cs.Refresh();
                foreach (var go in _ui)
                    if (go) foreach (var g in go.GetComponentsInChildren<MonoBehaviour>(false))
                    {
                        if (g is Minimap || g is HoleBackground || g is WaveGraph) ((UnityEngine.UI.Graphic)g).SetVerticesDirty();
                        else if (g is CrewScreen screen) screen.Refresh();
                        else if (g is PText pt) pt.SetVerticesDirty();
                    }
            }
        }

        static void Sim(RaceSession session, List<RaceCar> cars, float seconds)
        {
            const float dt = 0.01f;
            var phys = _scene.GetPhysicsScene();
            for (float t = 0; t < seconds; t += dt)
            {
                session.Tick(dt);
                foreach (var c in cars) { c.Timer.Tick(dt); c.AI.Tick(dt); }
                foreach (var c in cars) c.Car.Simulate(dt);
                phys.Simulate(dt);
                foreach (var c in cars) c.Visuals.UpdateVisuals(c.Car.SpeedMs, c.Car.SteerInput, c.Car.SteerAngle, dt);
                foreach (var c in cars) { var fx = c.GetComponent<CarFx>(); if (fx) fx.Step(dt); }
                if (_weather) _weather.Step(dt);
            }
            foreach (var c in cars) { var d = c.GetComponent<SteeringWheelDisplay>(); if (d) d.Refresh(); }
        }

        static void Shot(string name, CarCameraRig rig)
        {
            SetUI(true);
            for (int i = 0; i < 30; i++) rig.Step();
            Canvas.ForceUpdateCanvases();
            var rt3 = RenderTexture.GetTemporary(W, H, 24, RenderTextureFormat.ARGB32);
            var rtU = RenderTexture.GetTemporary(W, H, 24, RenderTextureFormat.ARGB32);
            var rect = _cam3D.rect;
            Clear(rt3, Color.black);
            Clear(rtU, new Color(0, 0, 0, 0));
            _cam3D.targetTexture = rt3;
            _cam3D.Render();
            _camUI.targetTexture = rtU;
            _camUI.Render();
            var a = Read(rt3);
            var b = Read(rtU);
            var outPx = a.GetPixels32();
            var ui = b.GetPixels32();
            // outside the 3D viewport the crew screens are opaque anyway; composite UI over the 3D view
            for (int i = 0; i < outPx.Length; i++)
            {
                // the UI target starts transparent, so its colour is effectively premultiplied by alpha
                float al = ui[i].a / 255f;
                var bg = outPx[i];
                outPx[i] = new Color32((byte)Mathf.Min(255, ui[i].r + bg.r * (1 - al)), (byte)Mathf.Min(255, ui[i].g + bg.g * (1 - al)),
                                       (byte)Mathf.Min(255, ui[i].b + bg.b * (1 - al)), 255);
            }
            a.SetPixels32(outPx);
            File.WriteAllBytes(Path.Combine(OutDir, name + ".png"), a.EncodeToPNG());
            Object.DestroyImmediate(a);
            Object.DestroyImmediate(b);
            _cam3D.targetTexture = null;
            _camUI.targetTexture = null;
            _cam3D.rect = rect;
            RenderTexture.ReleaseTemporary(rt3);
            RenderTexture.ReleaseTemporary(rtU);
            Debug.Log($"[PLD] shot {name}");
        }

        static void Clear(RenderTexture rt, Color c)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            GL.Clear(true, true, c);
            RenderTexture.active = prev;
        }

        static Texture2D Read(RenderTexture rt)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            return tex;
        }
    }
}
