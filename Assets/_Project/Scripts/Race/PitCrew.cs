using System.Collections.Generic;
using PitLaneDreams.Car;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PitLaneDreams.Race
{
    public enum CrewStation { GunFL, GunFR, GunRL, GunRR, FrontJack, RearJack }
    public enum StopPhase { Idle, JackUp, Wheels, JackDown, Release, Released }

    /// <summary>
    /// The player team's pit crew: garage prep between stops (tyre blankets, spare front and rear wings) and the pit stop itself
    /// (jacks, four wheel guns, tyre carriers, front / rear wing change). A human mechanic works one station with timing
    /// mini-games (hold SPACE, release in the green); bots do the rest. Also drives the 3D crew at the box.
    /// </summary>
    public class PitCrew : MonoBehaviour
    {
        public class Corner
        {
            public int stage;          // 0 nut off, 1 wheel swap, 2 nut on, 3 done
            public float timer, duration;
            public bool slow;
        }

        public static readonly string[] StationNames = { "GUN FL", "GUN FR", "GUN RL", "GUN RR", "JACK F", "JACK R" };

        public CrewStation Station
        {
            get => (CrewStation)PlayerPrefs.GetInt("pld.station", (int)CrewStation.GunRL);
            set => PlayerPrefs.SetInt("pld.station", (int)value);
        }

        // garage prep
        public float BlanketTemp { get; private set; } = 78f;
        public float SpareNose { get; private set; }       // spare front wing prep 0..1 (ready = quick swap)
        public float SpareRear { get; private set; }       // spare rear wing prep 0..1
        public const float BlanketLo = 72f, BlanketHi = 90f;

        // stop
        public StopPhase Phase { get; private set; }
        public float StopClock { get; private set; }
        public readonly Corner[] Corners = { new Corner(), new Corner(), new Corner(), new Corner() };
        public bool FrontUp { get; private set; }
        public bool RearUp { get; private set; }
        public float NoseProgress { get; private set; } = 1f;
        public float RearWingProgress { get; private set; } = 1f;
        public string Callout { get; private set; } = "";
        public readonly List<float> StopHistory = new List<float>();

        // QTE for the human station
        public bool QteActive { get; private set; }
        public bool QteHolding { get; private set; }
        public float QteNeedle { get; private set; }
        public Vector2 QteWindow { get; private set; } = new Vector2(0.55f, 0.72f);
        public string QteLabel { get; private set; } = "";
        public string QteHint { get; private set; } = "";
        public float QteFlash { get; private set; }
        public bool QteLastOk { get; private set; }

        RaceSession _session;
        RaceCar _car;
        float _jackTimerF, _jackTimerR, _dropTimer, _dtLast, _marksDelay;

        /// <summary>No car closing in the fast lane behind our box (release light).</summary>
        public bool LaneClear { get; private set; } = true;

        bool Traffic(RaceCar us)
        {
            var track = us.Timer.Track;
            foreach (var o in _session.Cars)
            {
                if (o == us || o.Pit == PitPhase.None || o.Pit == PitPhase.Stopped) continue;
                int d = track.Wrap(us.BoxIndex - o.Timer.Index);
                if (d > track.Count / 2) continue;                      // already past us
                if (d * track.SampleSpacing < 35f && o.Car.SpeedMs > 3f) return true;
            }
            return false;
        }
        bool _humanJackDone;
        readonly List<Animator> _mechanics = new List<Animator>();
        readonly List<Vector3> _idlePos = new List<Vector3>();
        Quaternion _idleRot;
        System.Random _rng = new System.Random();

        bool Human => RaceSession.LocalRole == CrewRole.Mechanic;
        float Rand(float a, float b) => a + (float)_rng.NextDouble() * (b - a);

        public void Init(RaceSession session, RaceCar car, GameObject mechanicPrefab)
        {
            _session = session;
            _car = car;
            if (!mechanicPrefab || !car.Box) return;
            // six crew waiting in front of the garage, facing the pit lane
            var box = car.BoxPose();
            var right = box.rotation * Vector3.right;
            var fwd = box.rotation * Vector3.forward;
            _idleRot = Quaternion.LookRotation(-right, Vector3.up);
            for (int k = 0; k < 6; k++)
            {
                var p = box.position + right * 4.2f + fwd * ((k - 2.5f) * 1.3f);
                var m = Instantiate(mechanicPrefab, p, _idleRot, transform);
                m.name = "Crew_" + StationNames[k].Replace(" ", "");
                var la = m.GetComponent<Livery.LiveryApplier>();
                var carLivery = car.GetComponent<Livery.LiveryApplier>();
                if (la && carLivery) la.team = carLivery.team;
                _mechanics.Add(m.GetComponent<Animator>());
                _idlePos.Add(p);
            }
        }

        /// <summary>Garage prep between stops; stepped by the session.</summary>
        public void Tick(float dt)
        {
            if (_car == null) return;
            bool stopping = _car.Pit == PitPhase.Stopped && Phase != StopPhase.Idle && Phase != StopPhase.Released;
            var kb = Keyboard.current;
            bool space = Human && kb != null && kb.spaceKey.isPressed;

            // ----------------------------------------------------- garage prep (between stops)
            if (!stopping)
            {
                if (Human)
                {
                    BlanketTemp += (space ? 7f : 0f) * dt;
                    if (kb != null && kb.rKey.wasPressedThisFrame) SpareNose = Mathf.Min(1f, SpareNose + 0.05f);
                    if (kb != null && kb.tKey.wasPressedThisFrame) SpareRear = Mathf.Min(1f, SpareRear + 0.04f);
                }
                else
                {
                    BlanketTemp += (BlanketTemp < 80f ? 6f : 0f) * dt;
                    SpareNose = Mathf.Min(1f, SpareNose + dt / 45f);
                    SpareRear = Mathf.Min(1f, SpareRear + dt / 60f);
                }
                BlanketTemp -= (BlanketTemp - 30f) * 0.035f * dt;
                BlanketTemp = Mathf.Clamp(BlanketTemp, 30f, 120f);
            }
            QteFlash -= dt;
            if (Phase == StopPhase.Released && _car.Pit != PitPhase.Stopped) Phase = StopPhase.Idle;
        }

        /// <summary>Called every frame by the session while our car sits in the box.</summary>
        public void Service(RaceCar c, float dt)
        {
            var kb = Keyboard.current;
            bool human = Human;
            bool space = human && kb != null && kb.spaceKey.isPressed;
            bool spaceDown = human && kb != null && kb.spaceKey.wasPressedThisFrame;

            if (Phase == StopPhase.Idle || Phase == StopPhase.Released)
            {
                Phase = StopPhase.JackUp;
                StopClock = 0f;
                FrontUp = RearUp = false;
                _humanJackDone = false;
                _jackTimerF = Rand(0.18f, 0.3f);
                _jackTimerR = Rand(0.2f, 0.32f);
                NoseProgress = c.ChangeNose ? 0f : 1f;
                RearWingProgress = c.ChangeRearWing ? 0f : 1f;
                foreach (var k in Corners)
                {
                    k.stage = 0;
                    k.timer = 0;
                    k.slow = Rand(0f, 1f) < 0.06f;
                    k.duration = BotDuration(0, k.slow);
                }
                QteActive = false;
                Callout = "JACK UP";
                // missing the marks costs time: the crew has to shove the car into position first
                _marksDelay = c.MarksError > 6f ? 2.5f : c.MarksError > 1.5f ? 0.5f + (c.MarksError - 1.5f) * 0.2f : 0f;
                PoseCrew(true);
            }
            StopClock += dt;
            _dtLast = dt;

            switch (Phase)
            {
                case StopPhase.JackUp:
                {
                    if (StopClock < _marksDelay) { Callout = "PUSH IT ON THE MARKS"; break; }
                    Callout = "JACK UP";
                    bool humanFront = human && Station == CrewStation.FrontJack;
                    bool humanRear = human && Station == CrewStation.RearJack;
                    if (humanFront || humanRear)
                    {
                        Qte("JACK " + (humanFront ? "FRONT" : "REAR"), "PRESS [SPACE] TO LIFT", false);
                        if (spaceDown) { if (humanFront) FrontUp = true; else RearUp = true; QteOk(); }
                    }
                    if (!humanFront) { _jackTimerF -= dt; if (_jackTimerF <= 0) FrontUp = true; }
                    if (!humanRear) { _jackTimerR -= dt; if (_jackTimerR <= 0) RearUp = true; }
                    if (FrontUp && RearUp) { Phase = StopPhase.Wheels; Callout = "WHEELS"; QteActive = false; }
                    break;
                }
                case StopPhase.Wheels:
                {
                    bool allDone = true;
                    for (int i = 0; i < 4; i++)
                    {
                        var k = Corners[i];
                        if (k.stage >= 3) continue;
                        allDone = false;
                        bool mine = human && (int)Station == i && k.stage != 1;
                        if (mine) HumanGun(k, i, space);
                        else
                        {
                            k.timer += dt;
                            if (k.timer >= k.duration) Advance(k);
                        }
                    }
                    if (c.ChangeNose) NoseProgress = Mathf.Min(1f, NoseProgress + dt / (SpareNose >= 0.99f ? 2.4f : 4.2f));
                    if (c.ChangeRearWing) RearWingProgress = Mathf.Min(1f, RearWingProgress + dt / (SpareRear >= 0.99f ? 4.5f : 7.5f));
                    if (allDone && NoseProgress >= 1f && RearWingProgress >= 1f)
                    {
                        Phase = StopPhase.JackDown;
                        Callout = "JACK DOWN";
                        _dropTimer = Rand(0.12f, 0.22f);
                        QteActive = false;
                    }
                    break;
                }
                case StopPhase.JackDown:
                {
                    bool humanJack = human && (Station == CrewStation.FrontJack || Station == CrewStation.RearJack);
                    if (humanJack && !_humanJackDone)
                    {
                        Qte("DROP THE CAR", "PRESS [SPACE] - ALL WHEELS ON", false);
                        if (spaceDown) { _humanJackDone = true; _dropTimer = 0f; QteOk(); }
                    }
                    else _dropTimer -= dt;
                    if (_dropTimer <= 0f && (!humanJack || _humanJackDone))
                    {
                        FrontUp = RearUp = false;
                        Phase = StopPhase.Release;
                        QteActive = false;
                        Callout = "RELEASE";
                    }
                    break;
                }
                case StopPhase.Release:
                {
                    // the release light: bots wait for a clear lane, a human mechanic makes the call (unsafe = penalty)
                    LaneClear = !Traffic(c);
                    bool go;
                    if (human)
                    {
                        Qte("RELEASE THE CAR", LaneClear ? "LANE CLEAR - PRESS [SPACE]!" : "CAR COMING IN THE FAST LANE - WAIT!", false);
                        go = spaceDown;
                        if (go && !LaneClear)
                        {
                            c.PenaltySeconds += 5f;
                            _session.Say(CrewRole.Mechanic, "UNSAFE RELEASE - 5 SECOND PENALTY", true);
                        }
                    }
                    else go = LaneClear;
                    if (go)
                    {
                        Phase = StopPhase.Released;
                        QteActive = false;
                        Callout = StopClock < 2.6f ? "GREAT STOP!" : "GO GO GO";
                        StopHistory.Add(StopClock);
                        if (c.ChangeNose) SpareNose = 0f;
                        if (c.ChangeRearWing) SpareRear = 0f;
                        _session.CompleteStop(c, StopClock, BlanketTemp);
                        PoseCrew(false);
                    }
                    break;
                }
            }
        }

        float BotDuration(int stage, bool slow) => stage switch
        {
            0 => Rand(0.32f, 0.48f),
            1 => Rand(0.55f, 0.78f),
            _ => Rand(0.3f, 0.45f) + (slow ? Rand(0.9f, 2.2f) : 0f),
        };

        void Advance(Corner k)
        {
            k.stage++;
            k.timer = 0f;
            if (k.stage < 3) k.duration = BotDuration(k.stage, k.slow);
        }

        // hold SPACE: the needle runs; release inside the green window to seat / undo the nut
        void HumanGun(Corner k, int corner, bool space)
        {
            string name = new[] { "FRONT LEFT", "FRONT RIGHT", "REAR LEFT", "REAR RIGHT" }[corner];
            Qte("WHEEL GUN - " + name + (k.stage == 0 ? " - NUT OFF" : " - NUT ON"), "HOLD [SPACE] - RELEASE IN GREEN", true);
            if (space)
            {
                if (!QteHolding) { QteHolding = true; QteNeedle = 0f; }
                QteNeedle += _dtLast / 0.75f;
                if (QteNeedle >= 1f) { QteHolding = false; QteFail(); }
            }
            else if (QteHolding)
            {
                QteHolding = false;
                if (QteNeedle >= QteWindow.x && QteNeedle <= QteWindow.y) { Advance(k); QteOk(); NewWindow(); }
                else QteFail();
            }
        }

        void Qte(string label, string hint, bool needle)
        {
            if (!QteActive) NewWindow();
            QteActive = true;
            QteLabel = label;
            QteHint = hint;
            if (!needle) QteNeedle = 0f;
        }

        void NewWindow()
        {
            float a = Rand(0.45f, 0.68f);
            QteWindow = new Vector2(a, a + Rand(0.14f, 0.2f));
        }

        void QteOk() { QteLastOk = true; QteFlash = 0.5f; }
        void QteFail() { QteLastOk = false; QteFlash = 0.6f; QteNeedle = 0f; }

        // ----------------------------------------------------------------- 3D crew
        static readonly string[] Sockets = { "Crew_FL", "Crew_FR", "Crew_RL", "Crew_RR", "Crew_FrontJack", "Crew_RearJack" };

        void PoseCrew(bool atCar)
        {
            for (int k = 0; k < _mechanics.Count; k++)
            {
                var anim = _mechanics[k];
                if (!anim) continue;
                var t = anim.transform;
                if (atCar && _car.Visuals)
                {
                    var s = _car.Visuals.GetSocket(Sockets[k]);
                    if (!s) continue;
                    var toCar = _car.transform.position - s.position;
                    toCar.y = 0f;
                    t.SetPositionAndRotation(s.position, toCar.sqrMagnitude > 0.01f ? Quaternion.LookRotation(toCar) : s.rotation);
                    Play(anim, k < 4 ? "WheelGun_Kneel" : "Jack_Pull");
                }
                else
                {
                    t.SetPositionAndRotation(_idlePos[k], _idleRot);
                    Play(anim, StopClock < 2.6f && StopClock > 0f ? "Celebrate" : "Idle");
                }
            }
        }

        static void Play(Animator a, string state)
        {
            if (a && a.runtimeAnimatorController && a.HasState(0, Animator.StringToHash(state))) a.CrossFade(state, 0.12f);
        }
    }
}
