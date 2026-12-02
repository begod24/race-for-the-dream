using System;
using System.Collections.Generic;
using System.Linq;
using PitLaneDreams.Car;
using UnityEngine;

namespace PitLaneDreams.Race
{
    public enum SessionState { Setup, Grid, Racing, Finished }

    /// <summary>A radio call shown on the driver's HUD and the crew screens.</summary>
    public struct RadioCall
    {
        public CrewRole from;
        public string text;
        public float time;
        public bool urgent;
    }

    /// <summary>
    /// The shared race state every role reads and writes (later replicated over the network): cars and standings,
    /// start lights, weather and track wetness, the player team's strategy, faults for the engineer, the radio,
    /// and the bots that fill crew roles nobody is playing.
    /// </summary>
    public class RaceSession : MonoBehaviour
    {
        public static RaceSession Instance { get; private set; }
        public static CrewRole LocalRole
        {
            get => (CrewRole)PlayerPrefs.GetInt("pld.role", 0);
            set => PlayerPrefs.SetInt("pld.role", (int)value);
        }

        public readonly List<RaceCar> Cars = new List<RaceCar>();
        public RaceCar Player { get; private set; }
        public TrackData Track { get; private set; }
        public RacingLine Line { get; private set; }
        public int Laps { get; private set; }
        public SessionState State { get; private set; } = SessionState.Setup;
        public int LightsOn { get; private set; }
        public float RaceClock { get; private set; }
        public PitCrew Crew { get; private set; }

        /// <summary>Pit-lane speed limit (arcade: 50 km/h everywhere between the lines).</summary>
        public float PitLimitKmh { get; set; } = 50f;
        public const int PitLineIn = 18;          // samples after the split where the limit starts

        // weather
        public float Rain { get; private set; }               // 0..1 intensity now
        public float Wetness { get; private set; }            // 0..1 track
        public float RainEta { get; private set; } = -1f;     // seconds until rain arrives (-1 = none forecast)
        public float RainForecastIntensity { get; private set; }
        public Vector2 RainCloudUv { get; private set; } = new Vector2(1.3f, 0.6f);   // radar blob in minimap space
        /// <summary>0 = clear sky .. 1 = heavy overcast; builds before the rain arrives.</summary>
        public float CloudCover { get; private set; } = 0.2f;
        public float AirTemp { get; private set; } = 24f;
        public float TrackTemp { get; private set; } = 36f;
        public WeatherPlan Plan { get; private set; }
        public enum WeatherPlan { Dry, Shower, LateStorm, WetStart }
        float _rainStart = -1f, _rainEnd = -1f, _rainPeak, _sunHeat, _baseCloud = 0.2f;
        bool _hasRain;

        /// <summary>Car damage from the settings: off / reduced / full.</summary>
        public static float DamageScale => PlayerPrefs.GetInt("pld.damage", 1) switch { 0 => 0f, 2 => 1f, _ => 0.5f };

        // engineer
        public CarFault ActiveFault => Player ? Player.Car.Fault : CarFault.None;
        public float FaultAge { get; private set; }
        float _nextFault;

        // radio
        public readonly List<RadioCall> Radio = new List<RadioCall>();
        public event Action<RadioCall> OnRadio;
        public event Action OnLightsOut;

        float _gridTimer, _lightsOutAt, _dt;
        System.Random _rng;

        public static bool RoleIsHuman(CrewRole r) => TeamRoster.IsHuman(r);

        void Awake() => MakeCurrent();

        public void MakeCurrent()
        {
            Instance = this;
            _rng = new System.Random(Environment.TickCount);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            TeamCommands.Transport.Received -= Apply;
        }

        // ---------------------------------------------------------------- pre-race setup (fuel load, start tyre)
        public float SetupFuelKg { get; private set; }
        public TyreCompound SetupTyre { get; private set; } = TyreCompound.Medium;
        public float MinimumFuelKg => Laps * CarController.FuelPerLap + CarController.FuelSampleKg;
        public float RecommendedFuelKg => Mathf.Round((MinimumFuelKg + 0.8f) * 2f) / 2f;
        public const float MaxFuelKg = 40f;
        float _setupTimer;

        void UpdateSetup(float dt)
        {
            foreach (var c in Cars) { c.Car.HoldBrake = true; c.Timer.Running = false; }
            // nobody human is deciding (e.g. co-op mechanic only): the bot strategist confirms its own plan
            if (!TeamRoster.LocalDecidesSetup && !TeamRoster.IsHuman(CrewRole.Strategist) && (_setupTimer += dt) > 2f) ConfirmSetup();
        }

        void ConfirmSetup()
        {
            if (State != SessionState.Setup) return;
            if (Player)
            {
                Player.Car.SetFuel(SetupFuelKg);
                Player.Car.FitTyres(SetupTyre, 80f);
                Player.NextCompound = SetupTyre == TyreCompound.Medium ? TyreCompound.Hard : TyreCompound.Medium;
                if (Wetness > 0.25f) Player.NextCompound = TyreCompound.Medium;
                // a human driver sits on the grid in neutral and selects first gear themselves
                if (RoleIsHuman(CrewRole.Driver)) Player.Car.ForceGear(0);
            }
            if (Wetness > 0.25f)
                foreach (var c in Cars)
                    if (c != Player) c.Car.FitTyres(Wetness > 0.65f ? TyreCompound.Wet : TyreCompound.Inter, 60f);
            foreach (var c in Cars) _gridPos[c] = c.transform.position;
            State = SessionState.Grid;
            Say(CrewRole.Strategist, $"PLAN: {SetupFuelKg:0.0} KG FUEL, {SetupTyre.ToString().ToUpper()} START");
        }

        // ---------------------------------------------------------------- team commands (local now, networked later)
        void Apply(TeamCommand cmd)
        {
            var p = Player;
            switch (cmd.type)
            {
                case CommandType.CallBox:
                    if (!p) break;
                    p.BoxRequested = cmd.i == 1;
                    Say(cmd.from, p.BoxRequested ? $"BOX THIS LAP - {p.NextCompound.ToString().ToUpper()} READY" : "STAY OUT, STAY OUT", p.BoxRequested);
                    break;
                case CommandType.NextCompound: if (p) p.NextCompound = (TyreCompound)cmd.i; break;
                case CommandType.ChangeNose: if (p) p.ChangeNose = cmd.i == 1 && p.SpareFrontWings > 0; break;
                case CommandType.ChangeRearWing: if (p) p.ChangeRearWing = cmd.i == 1 && p.SpareRearWings > 0; break;
                case CommandType.TeamOrder:
                    if (!p) break;
                    p.Order = (TeamOrder)cmd.i;
                    Say(cmd.from, p.Order switch
                    {
                        TeamOrder.Push => "PUSH NOW - FULL ATTACK",
                        TeamOrder.SaveTyres => "SAVE TYRES - SMOOTH INPUTS",
                        TeamOrder.Harvest => "HARVEST - LIFT AND COAST, CHARGE ERS",
                        _ => "BALANCED PACE",
                    });
                    break;
                case CommandType.ErsMode: if (p) { p.Car.Ers = (ErsMode)cmd.i; Say(cmd.from, $"ERS {p.Car.Ers.ToString().ToUpper()}"); } break;
                case CommandType.EngineMode: if (p) { p.Car.Engine = (EngineMode)cmd.i; Say(cmd.from, $"ENGINE {EngineName(p.Car.Engine)}"); } break;
                case CommandType.BrakeBias: if (p) p.Car.brakeBias = Mathf.Clamp(p.Car.brakeBias + cmd.f, 0.50f, 0.66f); break;
                case CommandType.Radio: Say(cmd.from, cmd.s, cmd.i == 1); break;
                case CommandType.FixFault: FixFault(true); break;
                case CommandType.FaultMiss: Say(CrewRole.Engineer, "NO LOCK - RETUNING"); break;
                case CommandType.SelectStation: if (Crew) Crew.Station = (CrewStation)cmd.i; break;
                case CommandType.SetupFuel: SetupFuelKg = Mathf.Clamp(cmd.f, 2f, MaxFuelKg); break;
                case CommandType.SetupTyre: SetupTyre = (TyreCompound)cmd.i; break;
                case CommandType.ConfirmSetup: ConfirmSetup(); break;
            }
        }

        int _fuelCall;

        void UpdateFuelCalls()
        {
            if (!Player || Player.Finished) return;
            int left = Mathf.Max(0, Laps - Player.Timer.Lap + 1) ;
            float lapLeft = left - Player.Timer.Distance / Track.length_m;
            float margin = Player.Car.FuelKg - CarController.FuelSampleKg - lapLeft * CarController.FuelPerLap;
            int level = Player.Car.OutOfFuel ? 3 : margin < -1f ? 2 : margin < 0f ? 1 : 0;
            if (level > _fuelCall)
                Say(CrewRole.Engineer, level == 3 ? "NO FUEL! ERS ONLY - BRING IT HOME" : level == 2 ? "FUEL CRITICAL - ENGINE SAVE, LIFT AND COAST" : "FUEL MARGIN NEGATIVE - SAVE A LITTLE", true);
            _fuelCall = Mathf.Max(_fuelCall, level);
        }

        public float FuelMarginKg(RaceCar c)
        {
            float lapLeft = Mathf.Max(0f, Laps - c.Timer.Lap + 1 - c.Timer.Distance / Track.length_m);
            return c.Car.FuelKg - CarController.FuelSampleKg - lapLeft * CarController.FuelPerLap;
        }

        public static string EngineName(EngineMode m) => m == EngineMode.Lean ? "SAVE" : m == EngineMode.Push ? "ATTACK" : "STANDARD";

        // ---------------------------------------------------------------- sporting rules (arcade versions of the real ones)
        readonly Dictionary<RaceCar, Vector3> _gridPos = new Dictionary<RaceCar, Vector3>();
        readonly HashSet<RaceCar> _jumped = new HashSet<RaceCar>();

        public void Penalise(RaceCar c, float seconds, string why)
        {
            c.PenaltySeconds += seconds;
            if (c.isPlayerTeam) Say(CrewRole.Engineer, $"{why} - {seconds:0} SECOND PENALTY", true);
        }

        void CheckFinishRules(RaceCar c)
        {
            if (c.Car.FuelKg < CarController.FuelSampleKg) Penalise(c, 10f, "NO FUEL SAMPLE");
            bool wetRace = _maxWetness > 0.3f;
            var dry = new HashSet<int>();
            foreach (var st in c.Stints) if (st.x <= (int)TyreCompound.Hard) dry.Add(st.x);
            bool usedWet = c.Stints.Exists(st => st.x > (int)TyreCompound.Hard);
            if (!wetRace && !usedWet && dry.Count < 2) Penalise(c, 10f, "TWO-COMPOUND RULE");
        }

        float _maxWetness;

        public void Init(TrackData track, RacingLine line, int laps, PitCrew crew)
        {
            TeamCommands.Transport.Received -= Apply;
            TeamCommands.Transport.Received += Apply;
            State = SessionState.Setup;
            Track = track;
            Line = line;
            Laps = laps;
            Crew = crew;
            _nextFault = Rand(70f, 120f);
            PlanWeather(laps * line.LapTime(0.95f));
            _gridTimer = 0f;
            SetupFuelKg = RecommendedFuelKg;
            _lightsOutAt = 5f + 1.2f + Rand(0.2f, 1.6f);
        }

        /// <summary>Weather plan for the race: dry, a mid-race shower, a late storm, or a wet start that dries.</summary>
        public void PlanWeather(float raceLen, WeatherPlan? force = null)
        {
            float roll = Rand(0f, 1f);
            Plan = force ?? (roll < 0.42f ? WeatherPlan.Dry : roll < 0.75f ? WeatherPlan.Shower : roll < 0.88f ? WeatherPlan.LateStorm : WeatherPlan.WetStart);
            _hasRain = Plan != WeatherPlan.Dry;
            switch (Plan)
            {
                case WeatherPlan.Shower:
                    _rainStart = raceLen * Rand(0.3f, 0.55f);
                    _rainEnd = _rainStart + raceLen * Rand(0.2f, 0.4f);
                    _rainPeak = Rand(0.4f, 0.8f);
                    break;
                case WeatherPlan.LateStorm:
                    _rainStart = raceLen * Rand(0.6f, 0.78f);
                    _rainEnd = raceLen * 1.5f;
                    _rainPeak = Rand(0.8f, 1f);
                    break;
                case WeatherPlan.WetStart:
                    _rainStart = -120f;
                    _rainEnd = raceLen * Rand(0.12f, 0.25f);
                    _rainPeak = Rand(0.35f, 0.6f);
                    Wetness = Rand(0.45f, 0.7f);
                    Rain = _rainPeak;
                    break;
            }
            // temperatures: cloud cover keeps the asphalt close to the air, sun heats it up to +20C
            _baseCloud = Plan == WeatherPlan.Dry ? Rand(0.05f, 0.4f) : Rand(0.2f, 0.45f);
            CloudCover = TargetCloud();
            AirTemp = Mathf.Round(Rand(15f, 31f));
            _sunHeat = Plan == WeatherPlan.WetStart ? Rand(2f, 6f) : Rand(8f, 20f);
            TrackTemp = Mathf.Round(TargetTrackTemp());
        }

        /// <summary>Set the weather right now (tutorial / debug / screenshots): rain from now on, a given track wetness.</summary>
        public void ForceWeather(float rain, float wetness)
        {
            _hasRain = rain > 0f;
            Plan = _hasRain ? WeatherPlan.Shower : WeatherPlan.Dry;
            _rainStart = RaceClock - 60f;
            _rainEnd = RaceClock + 3600f;
            _rainPeak = rain;
            Rain = rain;
            Wetness = wetness;
            CloudCover = TargetCloud();
        }

        float TargetCloud()
        {
            float approach = RainEta > 0f && RainEta < 480f ? 1f - RainEta / 480f : 0f;
            return Mathf.Clamp01(Mathf.Max(_baseCloud, Rain * 1.4f + 0.25f * (Rain > 0.02f ? 1f : 0f), approach * 0.85f, Wetness * 0.55f));
        }

        float TargetTrackTemp() => Mathf.Lerp(AirTemp + _sunHeat, AirTemp - 2f, Mathf.Max(Mathf.InverseLerp(0.3f, 1f, CloudCover), Wetness));

        /// <summary>Planned rain intensity at a race-clock time (what the radar "knows").</summary>
        public float RainAt(float t)
        {
            if (!_hasRain || t <= _rainStart || t >= _rainEnd) return 0f;
            return _rainPeak * Mathf.Min((t - _rainStart) / 40f, (_rainEnd - t) / 40f, 1f);
        }

        /// <summary>Forecast for the strategist: chance of rain (%) in <paramref name="aheadSec"/> seconds.</summary>
        public int RainChance(float aheadSec)
        {
            float t = RaceClock + aheadSec;
            float uncertainty = Mathf.Clamp01(aheadSec / 900f);
            if (RainAt(t) > 0.04f) return Mathf.RoundToInt(Mathf.Lerp(96f, 70f, uncertainty));
            float near = Mathf.Min(RainAt(t - 120f), 1f) + Mathf.Min(RainAt(t + 120f), 1f);
            if (near > 0f) return Mathf.RoundToInt(Mathf.Lerp(45f, 35f, uncertainty));
            return Mathf.RoundToInt(5f + 10f * uncertainty);
        }

        public void Register(RaceCar car)
        {
            Cars.Add(car);
            if (car.isPlayerTeam) Player = car;
            car.Car.damageScale = DamageScale;
            car.Car.OnDamage += (part, added, level) => DamageReport(car, part, level);
            car.Car.OnPuncture += w => PunctureReport(car, w);
            // track limits: three strikes, then 5 seconds (and again every third time after)
            car.Timer.OnTrackLimits += () =>
            {
                int n = car.Timer.TrackLimitWarnings;
                if (n % 3 == 0) Penalise(car, 5f, "TRACK LIMITS");
                else if (car.isPlayerTeam) Say(CrewRole.Engineer, $"TRACK LIMITS WARNING {n % 3}/3");
            };
        }

        float Rand(float a, float b) => a + (float)_rng.NextDouble() * (b - a);

        public void Say(CrewRole from, string text, bool urgent = false)
        {
            var call = new RadioCall { from = from, text = text, time = Clock, urgent = urgent };
            Radio.Add(call);
            if (Radio.Count > 30) Radio.RemoveAt(0);
            OnRadio?.Invoke(call);
        }

        /// <summary>Session clock (scaled time since the session started); used for stops so tests can step it.</summary>
        public float Clock { get; private set; }
        public static float Now => Instance ? Instance.Clock : Time.time;

        void Update() => Tick(Time.deltaTime);

        public void Tick(float dt)
        {
            if (Track == null) return;
            Clock += dt;
            _dt = dt;
            switch (State)
            {
                case SessionState.Setup: UpdateSetup(dt); break;
                case SessionState.Grid: UpdateGrid(dt); break;
                case SessionState.Racing:
                case SessionState.Finished: RaceClock += dt; break;
            }
            UpdateWeather(dt);
            UpdateStandings();
            if (State >= SessionState.Racing)
            {
                if (State == SessionState.Racing) { UpdateStrategyBots(); UpdateFaults(dt); UpdateFuelCalls(); }
                UpdatePits();
            }
            if (Crew) Crew.Tick(dt);
        }

        // ---------------------------------------------------------------- start
        void UpdateGrid(float dt)
        {
            _gridTimer += dt;
            foreach (var c in Cars)
            {
                c.Car.HoldBrake = true;
                c.Timer.Running = false;
                // jump start: creeping more than a metre off the grid box before lights out
                if (_gridPos.TryGetValue(c, out var g) && (c.transform.position - g).sqrMagnitude > 1f) _jumped.Add(c);
            }
            LightsOn = Mathf.Clamp(Mathf.FloorToInt(_gridTimer - 1f) + 1, 0, 5);
            if (_gridTimer < 1f) LightsOn = 0;
            if (_gridTimer >= _lightsOutAt)
            {
                LightsOn = 0;
                State = SessionState.Racing;
                foreach (var c in Cars)
                {
                    c.Car.HoldBrake = false;
                    c.Timer.Running = true;
                    if (c.AI) c.AI.OnLightsOut();
                    c.StartStint(c.Car.Compound);
                }
                OnLightsOut?.Invoke();
                foreach (var c in _jumped) Penalise(c, 5f, "JUMP START");
            }
        }

        // ---------------------------------------------------------------- standings
        void UpdateStandings()
        {
            foreach (var c in Cars)
            {
                float rd = c.Timer.RaceDistance;
                int mark = Mathf.FloorToInt(Mathf.Max(0f, rd) / 100f);
                while (State >= SessionState.Racing && c.MarkTimes.Count <= mark && !c.Finished) c.MarkTimes.Add(RaceClock);
                if (!c.Finished && c.Timer.Finished)
                {
                    c.Finished = true;
                    c.FinishTime = RaceClock;
                    CheckFinishRules(c);
                    if (State == SessionState.Racing) State = SessionState.Finished;
                }
            }
            var order = Cars.OrderByDescending(c => c.Finished ? 1e9f - c.FinishTime - c.PenaltySeconds : c.Timer.RaceDistance).ToList();
            for (int p = 0; p < order.Count; p++)
            {
                var c = order[p];
                c.Position = p + 1;
                if (p == 0) { c.GapToLeader = 0f; c.Interval = 0f; continue; }
                c.GapToLeader = Gap(c, order[0]);
                c.Interval = Gap(c, order[p - 1]);
            }
            // after the leader finishes, everybody else finishes when they next cross the line
            if (State == SessionState.Finished)
                foreach (var c in Cars)
                {
                    if (c.Finished) continue;
                    if (!_lapAtFlag.TryGetValue(c, out int lap)) _lapAtFlag[c] = c.Timer.Lap;
                    else if (c.Timer.Lap > lap) { c.Finished = true; c.FinishTime = RaceClock; c.Timer.Running = false; CheckFinishRules(c); }
                }
        }

        readonly Dictionary<RaceCar, int> _lapAtFlag = new Dictionary<RaceCar, int>();

        static float Gap(RaceCar car, RaceCar ahead)
        {
            int k = car.MarkTimes.Count - 1;
            if (k < 0 || k >= ahead.MarkTimes.Count) return 0f;
            return Mathf.Max(0f, car.MarkTimes[k] - ahead.MarkTimes[k]);
        }

        public List<RaceCar> Standings() => Cars.OrderBy(c => c.Position).ToList();

        // ---------------------------------------------------------------- weather
        void UpdateWeather(float dt)
        {
            float t = RaceClock;
            float target = RainAt(t);
            if (_hasRain)
            {
                RainEta = t < _rainStart ? _rainStart - t : -1f;
                RainForecastIntensity = _rainPeak;
                // the radar cloud drifts in from the east as the shower approaches
                float approach = Mathf.Clamp01(1f - (_rainStart - t) / 360f);
                float leave = Mathf.Clamp01((t - _rainEnd) / 200f);
                RainCloudUv = new Vector2(Mathf.Lerp(1.5f, 0.5f, approach) - leave * 1.2f, 0.55f);
            }
            Rain = Mathf.MoveTowards(Rain, target, dt * 0.05f);
            float wetRate = Rain > 0.05f ? Rain * 0.012f : -0.004f - Cars.Count * 0.0004f;
            Wetness = Mathf.Clamp01(Wetness + wetRate * dt);
            _maxWetness = Mathf.Max(_maxWetness, Wetness);
            CloudCover = Mathf.MoveTowards(CloudCover, TargetCloud(), dt * 0.015f);
            // track temperature follows the sun and the clouds (falls fast in the rain)
            float tt = TargetTrackTemp();
            TrackTemp = Mathf.MoveTowards(TrackTemp, tt, dt * (tt < TrackTemp ? 0.06f + Rain * 0.1f : 0.02f));
            foreach (var c in Cars) { c.Car.TrackWetness = Wetness; c.Car.TrackTempC = TrackTemp; }
        }

        // ---------------------------------------------------------------- strategy bots (AI teams + the player team
        // when nobody plays strategist)
        void UpdateStrategyBots()
        {
            foreach (var c in Cars)
            {
                if (c.Finished || c.Pit != PitPhase.None || c.BoxRequested) continue;
                bool human = c.isPlayerTeam && RoleIsHuman(CrewRole.Strategist);
                if (human) continue;
                int lap = c.Timer.Lap, left = Laps - lap + 1;
                if (left <= 1) continue;
                var comp = c.Car.Compound;
                bool slick = comp <= TyreCompound.Hard;
                bool needWets = slick && Wetness > 0.32f;
                bool needSlicks = !slick && Wetness < 0.16f && Rain < 0.05f;
                bool worn = c.Car.AvgWear > 0.68f && left > 1;
                bool planned = c.PlannedStopLap > 0 && lap >= c.PlannedStopLap && c.Stops == 0;
                var car = c.Car;
                bool damaged = car.AnyPuncture || (car.FrontWingDamage > 0.45f && c.SpareFrontWings > 0) || (car.RearWingDamage > 0.45f && c.SpareRearWings > 0);
                if (needWets || needSlicks || worn || planned || damaged)
                {
                    c.NextCompound = Wetness > 0.65f ? TyreCompound.Wet : Wetness > 0.25f ? TyreCompound.Inter
                        : left <= 5 ? TyreCompound.Soft : left <= 9 ? TyreCompound.Medium : TyreCompound.Hard;
                    if (!needWets && !needSlicks && left <= 1 && !car.AnyPuncture) continue;
                    c.ChangeNose = car.FrontWingDamage > 0.25f && c.SpareFrontWings > 0;
                    c.ChangeRearWing = car.RearWingDamage > 0.3f && c.SpareRearWings > 0;
                    c.BoxRequested = true;
                    if (c.isPlayerTeam)
                        Say(CrewRole.Strategist, $"BOX THIS LAP - {c.NextCompound.ToString().ToUpper()}{(c.ChangeNose ? " + FRONT WING" : "")}{(c.ChangeRearWing ? " + REAR WING" : "")}", true);
                }
                if (!c.isPlayerTeam || !human)
                    c.Order = left <= 3 ? TeamOrder.Push : c.Car.AvgWear > 0.5f ? TeamOrder.SaveTyres : TeamOrder.Balanced;
            }
            // engineer bot: ERS for the player car when neither driver-engineer is human
            if (Player && !RoleIsHuman(CrewRole.Engineer) && !RoleIsHuman(CrewRole.Driver) && Player.AI) Player.AI.manageEnergy = true;
        }

        // ---------------------------------------------------------------- pit lane
        void UpdatePits()
        {
            int len = Track.PitLength;
            foreach (var c in Cars)
            {
                int i = c.Timer.Index;
                if (i < 0) continue;
                c.Car.PitLimitKmh = PitLimitKmh;
                int toPit = Track.Wrap(Track.PitStart - i);
                int j = Track.PitIndex(i);
                bool humanDriving = c.isPlayerTeam && RoleIsHuman(CrewRole.Driver);
                if (c.Pit == PitPhase.None)
                {
                    if (!humanDriving && c.BoxRequested && toPit < 70 && toPit > 2) { c.Pit = PitPhase.Entering; c.DriveThrough = false; c.ManualPit = false; }
                    // a human driver drives the pit lane: limiter, speed limit and the box marks are on them
                    if (humanDriving && j >= 0 && j < 22 && c.Timer.LateralOffset > Track.HalfWidth(i, true) + 1.5f)
                    {
                        c.Pit = PitPhase.InLane;
                        c.ManualPit = true;
                        c.DriveThrough = !c.BoxRequested;
                        c.SpeedingFlagged = false;
                        Say(CrewRole.Engineer, c.BoxRequested ? $"PIT LIMITER - {PitLimitKmh:0} KMH. BOX ON THE RIGHT" : "PIT LANE - LIMITER ON", true);
                    }
                }
                else if (c.ManualPit)
                {
                    if (j < 0 && c.Pit != PitPhase.Stopped) { c.Pit = PitPhase.None; c.ManualPit = false; }
                    else if (c.Pit == PitPhase.InLane && c.BoxRequested && !c.DriveThrough) ManualStop(c, i);
                }

                // speed limit between the lines
                bool limitZone = j >= PitLineIn && j <= len - PitLineIn && c.Pit != PitPhase.None;
                if (limitZone && !c.SpeedingFlagged && c.Car.SpeedKmh > PitLimitKmh + 2.5f)
                {
                    c.SpeedingFlagged = true;
                    c.PenaltySeconds += 5f;
                    if (c.isPlayerTeam) Say(CrewRole.Engineer, "PIT LANE SPEEDING - 5 SECOND PENALTY", true);
                }
                if (c.Pit == PitPhase.None) c.SpeedingFlagged = false;

                if (c.Pit == PitPhase.Stopped && c.StoppedAt > 0f)
                {
                    if (c.isPlayerTeam && Crew) Crew.Service(c, _dt);
                    else ServiceAi(c);
                }
                if (c.Pit == PitPhase.Leaving && c.ManualPit) c.Car.HoldBrake = false;
            }
        }

        /// <summary>Human driver: stopping in the box zone parks the car on its marks (accuracy matters).</summary>
        void ManualStop(RaceCar c, int i)
        {
            int d = Track.Wrap(c.BoxIndex - i);
            if (d > Track.Count / 2) d -= Track.Count;
            float along = d * Track.SampleSpacing;
            float lateral = c.Timer.LateralOffset;
            bool inBoxLane = lateral > c.BoxOffset - 4.5f;
            bool slow = c.Car.SpeedKmh < 9f;
            bool overshot = along < -7f && inBoxLane;
            if ((inBoxLane && slow && Mathf.Abs(along) < 7f) || overshot)
            {
                c.MarksError = overshot ? 8f : Mathf.Abs(along) + Mathf.Abs(lateral - c.BoxOffset) * 0.5f;
                c.Pit = PitPhase.Stopped;
                c.Car.HoldBrake = true;
                c.Car.Teleport(c.BoxPose());
                c.StoppedAt = Clock;
                Say(CrewRole.Mechanic, overshot ? "OVERSHOT! PUSHING YOU BACK" : c.MarksError < 1.5f ? "PERFECT MARKS!" : "OFF THE MARKS - GO GO", c.MarksError >= 1.5f);
            }
        }

        readonly Dictionary<RaceCar, float> _aiStopDuration = new Dictionary<RaceCar, float>();

        void ServiceAi(RaceCar c)
        {
            if (!_aiStopDuration.TryGetValue(c, out float dur))
            {
                dur = Rand(2.1f, 3.0f) + (Rand(0f, 1f) < 0.08f ? Rand(0.8f, 2.5f) : 0f) + (c.ChangeNose ? 3.5f : 0f) + (c.ChangeRearWing ? 6f : 0f);
                _aiStopDuration[c] = dur;
            }
            if (Clock - c.StoppedAt < dur) return;
            _aiStopDuration.Remove(c);
            CompleteStop(c, dur, 80f);
        }

        /// <summary>Fit the new set, record the stop and release the car.</summary>
        public void CompleteStop(RaceCar c, float duration, float tyreTemp)
        {
            c.Car.FitTyres(c.NextCompound, tyreTemp);           // also fixes punctures
            if (c.ChangeNose && c.SpareFrontWings > 0) { c.Car.Repair(DamagePart.FrontWing); c.SpareFrontWings--; }
            if (c.ChangeRearWing && c.SpareRearWings > 0) { c.Car.Repair(DamagePart.RearWing); c.SpareRearWings--; }
            c.Stops++;
            c.LastStopTime = duration;
            c.BestStopTime = Mathf.Min(c.BestStopTime, duration);
            c.BoxRequested = false;
            c.ChangeNose = false;
            c.ChangeRearWing = false;
            c.StartStint(c.NextCompound);
            c.ReleaseRequested = true;
            c.StoppedAt = 0f;
            if (c.ManualPit) { c.Pit = PitPhase.Leaving; c.Car.HoldBrake = false; c.ReleaseRequested = false; }
            if (c.isPlayerTeam) Say(CrewRole.Mechanic, $"GO GO GO - {duration:0.00}S", false);
        }

        // ---------------------------------------------------------------- damage (radio for our car)
        readonly Dictionary<(RaceCar, DamagePart), int> _damageSaid = new Dictionary<(RaceCar, DamagePart), int>();
        static readonly string[] WheelNames = { "FRONT LEFT", "FRONT RIGHT", "REAR LEFT", "REAR RIGHT" };

        void DamageReport(RaceCar c, DamagePart part, float level)
        {
            if (!c.isPlayerTeam) return;
            int bucket = level >= 0.7f ? 3 : level >= 0.4f ? 2 : level >= 0.12f ? 1 : 0;
            _damageSaid.TryGetValue((c, part), out int said);
            if (bucket <= said) return;
            _damageSaid[(c, part)] = bucket;
            int pct = Mathf.RoundToInt(level * 100);
            string text = part switch
            {
                DamagePart.FrontWing => c.SpareFrontWings > 0 ? $"FRONT WING DAMAGE {pct}% - NEW NOSE READY IF YOU BOX" : $"FRONT WING DAMAGE {pct}% - NO SPARES LEFT",
                DamagePart.RearWing => level > 0.5f ? $"REAR WING BROKEN {pct}% - X-MODE LOST" : $"REAR WING DAMAGE {pct}% - LESS REAR GRIP",
                DamagePart.Floor => $"FLOOR DAMAGE {pct}% - DOWNFORCE LOSS, CAN'T FIX IT",
                _ => $"SUSPENSION DAMAGE {pct}% - CAR WILL PULL, CAN'T FIX IT",
            };
            Say(CrewRole.Engineer, text, bucket >= 2);
        }

        void PunctureReport(RaceCar c, int wheel)
        {
            if (!c.isPlayerTeam) return;
            Say(CrewRole.Engineer, $"PUNCTURE {WheelNames[wheel]}! BOX BOX - BRING IT HOME SLOWLY", true);
        }

        // ---------------------------------------------------------------- engineer faults (player car only)
        void UpdateFaults(float dt)
        {
            if (!Player) return;
            var car = Player.Car;
            if (car.Fault != CarFault.None)
            {
                FaultAge += dt;
                // the bot engineer resets it by itself, slower than a good human
                if (!RoleIsHuman(CrewRole.Engineer) && FaultAge > 11f) FixFault(false);
                return;
            }
            _nextFault -= dt;
            if (_nextFault > 0f) return;
            _nextFault = Rand(80f, 140f);
            car.Fault = (CarFault)_rng.Next(1, 5);
            FaultAge = 0f;
            FaultSignal = new Vector2(Rand(0.3f, 0.9f), Rand(0f, 1f));
            Say(CrewRole.Engineer, FaultText(car.Fault) + " - WORKING ON IT", true);
        }

        /// <summary>Target frequency / phase of the engineer's "match the signal" puzzle.</summary>
        public Vector2 FaultSignal { get; private set; }

        public static string FaultText(CarFault f) => f switch
        {
            CarFault.ErsSensor => "ERS SENSOR GLITCH",
            CarFault.BrakeByWire => "BRAKE-BY-WIRE FAULT",
            CarFault.GearboxSensor => "GEARBOX SENSOR",
            CarFault.EngineMap => "ENGINE MAP ERROR",
            _ => "ALL SYSTEMS OK",
        };

        /// <summary>Start a specific fault now (debug / tutorial / screenshots).</summary>
        public void TriggerFault(CarFault f)
        {
            if (!Player) return;
            Player.Car.Fault = f;
            FaultAge = 0f;
            FaultSignal = new Vector2(Rand(0.3f, 0.9f), Rand(0f, 1f));
            Say(CrewRole.Engineer, FaultText(f) + " - WORKING ON IT", true);
        }

        public void FixFault(bool byHuman)
        {
            if (!Player || Player.Car.Fault == CarFault.None) return;
            Player.Car.Fault = CarFault.None;
            Say(CrewRole.Engineer, byHuman ? $"FIXED IN {FaultAge:0.0}S - FULL POWER" : "SYSTEM RESET - ALL GOOD");
            FaultAge = 0f;
        }

        // ---------------------------------------------------------------- helpers for the screens
        /// <summary>Simple outcome model for the strategist: projected finishing position if we box now vs stay out.</summary>
        public (int boxPos, int stayPos, float boxGain) Predict(TyreCompound next)
        {
            if (!Player) return (1, 1, 0);
            float lap = Line.LapTime(0.95f);
            int left = Mathf.Max(1, Laps - Player.Timer.Lap + 1);
            const float pitLoss = 22f;
            var car = Player.Car;
            float wearNow = car.AvgWear;
            float stay = 0f, box = pitLoss;
            for (int k = 0; k < left; k++)
            {
                float w = wearNow + k * 1f / CarController.CompoundLifeLaps(car.Compound);
                float wearGrip = 1f - 0.07f * w - (w > 0.75f ? (w - 0.75f) * 1.3f : 0f);
                stay += lap * (1f - CarController.CompoundGrip(car.Compound) * wearGrip * CarController.WetGripFor(car.Compound, Wetness)) * 0.8f;
                float wn = k * 1f / CarController.CompoundLifeLaps(next);
                float wearNext = 1f - 0.07f * wn - (wn > 0.75f ? (wn - 0.75f) * 1.3f : 0f);
                box += lap * (1f - CarController.CompoundGrip(next) * wearNext * CarController.WetGripFor(next, Wetness)) * 0.8f;
            }
            int Proj(float loss)
            {
                int pos = 1;
                float myGap = Player.GapToLeader + loss;
                foreach (var c in Cars)
                    if (c != Player && c.GapToLeader < myGap) pos++;
                return Mathf.Min(pos, Cars.Count);
            }
            return (Proj(box - stay > 0 ? box - stay : 0f), Proj(stay - box > 0 ? stay - box : 0f), stay - box);
        }
    }
}
