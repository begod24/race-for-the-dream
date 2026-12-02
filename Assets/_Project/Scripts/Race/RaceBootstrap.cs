using System.Collections.Generic;
using System.Linq;
using PitLaneDreams.Audio;
using PitLaneDreams.Car;
using PitLaneDreams.Livery;
using PitLaneDreams.Render;
using PitLaneDreams.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PitLaneDreams.Race
{
    /// <summary>
    /// Sets up a race in a track scene: the session, the player's car and AI rivals on the grid with their pit
    /// boxes, the pit crew at our box, cameras and the look, the driver HUD, the crew screens and the pause menu.
    /// </summary>
    public class RaceBootstrap : MonoBehaviour
    {
        public GameObject carPrefab;
        public GameObject mechanicPrefab;
        public TextAsset trackJson;
        public TeamLivery playerTeam;
        [Tooltip("All teams in garage order (garage k belongs to teams[k % count])")]
        public TeamLivery[] teams;
        public int gridSlot = 3;
        public int cars = 8;
        public const float GridSetback = 1.45f;

        public static int RaceLaps
        {
            get => PlayerPrefs.GetInt("pld.laps", 8);
            set => PlayerPrefs.SetInt("pld.laps", value);
        }

        CarInput _input;
        CarCameraRig _rig;
        GameMenu _pause;
        RaceSession _session;
        CarController _player;

        void Start()
        {
            var track = TrackData.Load(trackJson);
            var line = new RacingLine(track);
            int laps = RaceLaps;
            Physics.defaultSolverIterations = 10;
            Time.fixedDeltaTime = 0.01f;            // 100 Hz car physics

            // clear static display cars / the staged pit stop from the scene dressing
            foreach (var v in FindObjectsByType<CarVisuals>(FindObjectsSortMode.None)) Destroy(v.gameObject);
            foreach (var a in FindObjectsByType<Animator>(FindObjectsSortMode.None))
                if (a.name.StartsWith("PLD_Mechanic")) Destroy(a.gameObject);

            TeamCommands.Transport = new LocalTransport();     // fresh command channel per race (online: a Netcode transport)
            _session = gameObject.AddComponent<RaceSession>();
            var all = FindObjectsByType<Transform>(FindObjectsSortMode.None);
            var grid = Enumerable.Range(0, 20).Select(g => all.FirstOrDefault(t => t.name == $"Socket_Grid_{g:00}")).ToArray();
            var boxes = all.Where(t => t.name.StartsWith("Socket_PitBox_")).OrderBy(t => t.name).ToList();
            var used = new HashSet<Transform>();
            if (teams == null || teams.Length == 0) teams = new[] { playerTeam };
            var rng = new System.Random();

            RaceCar playerCar = null;
            int rival = 1;
            for (int g = 0; g < Mathf.Min(cars, grid.Length); g++)
            {
                if (!grid[g]) continue;
                bool isPlayer = g == Mathf.Clamp(gridSlot, 0, cars - 1);
                var team = isPlayer ? playerTeam : teams[rival++ % teams.Length];
                int teamIdx = System.Array.IndexOf(teams, team);
                var box = PickBox(boxes, used, teamIdx, teams.Length);
                // the slot socket sits at the box's front line: park the car with its nose just behind it
                var pose = new Pose(grid[g].position - grid[g].forward * GridSetback + Vector3.up * 0.05f, grid[g].rotation);
                var rc = SpawnCar(team, pose, isPlayer, track, line, laps, box, rng);
                if (isPlayer) playerCar = rc;
            }
            if (!playerCar) return;

            var crew = new GameObject("PitCrew").AddComponent<PitCrew>();
            crew.Init(_session, playerCar, mechanicPrefab);
            _session.Init(track, line, laps, crew);
            foreach (var rc in FindObjectsByType<RaceCar>(FindObjectsSortMode.None).OrderBy(r => r.isPlayerTeam ? 0 : 1)) _session.Register(rc);

            // cameras, look, weather
            var cam = Camera.main;
            _rig = cam.GetComponent<CarCameraRig>() ?? cam.gameObject.AddComponent<CarCameraRig>();
            if (PlayerPrefs.GetInt("pld.cockpitStart", 0) == 1) PlayerPrefs.SetInt("pld.cameraView", (int)CameraView.Cockpit);
            _rig.Attach(playerCar.transform, playerCar.Visuals);
            RenderStyle.Apply(cam);
            gameObject.AddComponent<WeatherFx>().Init(_session, cam);

            var hud = gameObject.AddComponent<RaceHUD>();
            hud.Init(_player, playerCar.Timer, _rig);
            gameObject.AddComponent<CrewScreens>().Init(_session, playerCar, _rig, hud);
            gameObject.AddComponent<RaceSetupPanel>().Init(_session);

            _pause = gameObject.AddComponent<GameMenu>();
            _pause.mode = GameMenu.Mode.Pause;
            _pause.OnSettingsChanged += () =>
            {
                playerCar.GetComponent<PlayerDriver>().ApplySettings();
                _rig.Attach(playerCar.transform, playerCar.Visuals);
                RenderStyle.Apply(cam);
            };
        }

        static Transform PickBox(List<Transform> boxes, HashSet<Transform> used, int teamIdx, int teamCount)
        {
            // garages alternate teams along the pit lane; prefer the ones near the middle
            Transform best = null;
            float bestScore = float.MaxValue;
            for (int k = 0; k < boxes.Count; k++)
            {
                if (used.Contains(boxes[k])) continue;
                float score = Mathf.Abs(k - boxes.Count * 0.5f) + (teamIdx >= 0 && k % teamCount != teamIdx ? 1000f : 0f);
                if (score < bestScore) { bestScore = score; best = boxes[k]; }
            }
            if (best) used.Add(best);
            return best;
        }

        RaceCar SpawnCar(TeamLivery team, Pose pose, bool isPlayer, TrackData track, RacingLine line, int laps, Transform box, System.Random rng)
        {
            var car = Instantiate(carPrefab, pose.position, pose.rotation);
            var lv = team ? team.livery : new LiveryData();
            car.name = isPlayer ? "PlayerCar" : $"Car_{lv.tag}_{lv.number}";
            if (team && car.TryGetComponent<LiveryApplier>(out var livery)) livery.team = team;
            foreach (var t in car.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 2;   // ignore own wheel rays

            var visuals = car.GetComponent<CarVisuals>();
            ParentWheelParts(visuals);
            var body = car.AddComponent<BoxCollider>();
            body.center = new Vector3(0f, 0.36f, 0.1f);
            body.size = new Vector3(1.45f, 0.5f, 4.9f);
            car.AddComponent<Rigidbody>();
            var controller = car.AddComponent<CarController>();
            controller.Init(visuals);
            controller.WearRate = Mathf.Clamp(12f / laps, 0.8f, 3f);
            var timer = car.AddComponent<LapTimer>();
            timer.Init(track, laps);
            var ai = car.AddComponent<AIDriver>();
            ai.Line = line;
            ai.pace = isPlayer ? 0.97f : 0.93f + (float)rng.NextDouble() * 0.05f;
            ai.reaction = 0.15f + (float)rng.NextDouble() * 0.3f;
            var rc = car.AddComponent<RaceCar>();
            rc.Bind();
            rc.teamName = lv.teamName;
            rc.tag = lv.tag;
            rc.number = lv.number;
            rc.teamColor = (Color)(Color32)lv.primary * 1.35f;
            rc.teamColor = new Color(rc.teamColor.r, rc.teamColor.g, rc.teamColor.b, 1f);
            rc.isPlayerTeam = isPlayer;
            if (box)
            {
                rc.Box = box;
                rc.BoxIndex = track.Nearest(box.position);
                rc.BoxOffset = track.LateralOffset(box.position, rc.BoxIndex);
            }
            var start = isPlayer ? TyreCompound.Medium : rng.NextDouble() < 0.5 ? TyreCompound.Soft : TyreCompound.Medium;
            controller.FitTyres(start, 80f);
            if (CarController.CompoundLifeLaps(start) / controller.WearRate < laps)
                rc.PlannedStopLap = Mathf.Max(2, Mathf.RoundToInt(laps * (0.4f + (float)rng.NextDouble() * 0.2f)));

            var src = car.AddComponent<AudioSource>();
            src.playOnAwake = false;
            car.AddComponent<CarFx>().Init(controller, visuals);
            var audio = car.AddComponent<EngineAudio>();
            audio.isPlayer = isPlayer;
            audio.volume = isPlayer ? 0.55f : 0.35f;

            if (isPlayer)
            {
                _player = controller;
                _input = car.AddComponent<CarInput>();
                car.AddComponent<PlayerDriver>();
                car.AddComponent<SteeringWheelDisplay>().Init(controller, timer, visuals);
                car.AddComponent<CockpitArms>().Init(visuals);
                ai.driving = RaceSession.LocalRole != CrewRole.Driver;
            }
            return rc;
        }

        /// <summary>Screen, LEDs and paddles are exported next to the wheel; parent them so they turn with it.</summary>
        static void ParentWheelParts(CarVisuals v)
        {
            if (!v.steeringWheel) return;
            foreach (var n in new[] { "SteeringWheel_Screen", "SteeringWheel_LEDs", "Paddle_Up", "Paddle_Down", "Paddle_Clutch_L", "Paddle_Clutch_R" })
            {
                var t = v.Find(n);
                if (t && t.parent != v.steeringWheel) t.SetParent(v.steeringWheel, true);
            }
        }

        void Update()
        {
            var kb = Keyboard.current;
            bool pausePressed = (_input && _input.Pause) || (RaceSession.LocalRole != CrewRole.Driver && kb != null && kb.escapeKey.wasPressedThisFrame);
            if (pausePressed && _pause) _pause.TogglePause();
            if (_input == null || RaceSession.LocalRole != CrewRole.Driver) return;
            if (_input.CycleCamera && _rig && Time.timeScale > 0f) _rig.Cycle();
            if (_rig) _rig.lookBack = _input.LookBack;
        }
    }
}
