using System;
using PitLaneDreams.Race;
using UnityEngine;

namespace PitLaneDreams.Car
{
    public enum ErsMode { Harvest, Balanced, Deploy, Overtake }
    public enum EngineMode { Lean, Standard, Push }
    public enum CarFault { None, ErsSensor, BrakeByWire, GearboxSensor, EngineMap }
    /// <summary>Damageable parts. Wings can be swapped for spares in a stop; floor and suspension damage stays.</summary>
    public enum DamagePart { FrontWing, RearWing, Floor, Suspension }

    /// <summary>
    /// 2026 car with an F1-game feel: ray-cast suspension with anti-roll, slip-angle tyre model with a forgiving
    /// peak/fall-off, axle-split downforce with active aero (Z/X-mode), 8-speed gearbox, 50/50 power unit
    /// (400 kW ICE + 350 kW ERS with the 290-345 km/h taper), fuel, tyre temperature and wear, brake temps,
    /// front-wing damage, wet track grip, off-track surfaces and driver assists (steering, ABS, TC, stability).
    /// Call <see cref="Simulate"/> every physics step (done in FixedUpdate; tests can call it directly).
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class CarController : MonoBehaviour
    {
        const float G = 9.81f, Rho = 1.2f;

        [Header("Mass & aero")]
        public float dryMass = 772f;
        public Vector3 centreOfMass = new Vector3(0f, 0.24f, -0.12f);
        public float clAZ = 3.6f, clAX = 1.9f;          // downforce coefficient * area (Z-mode / X-mode)
        public float cdAZ = 1.15f, cdAX = 0.70f;        // drag coefficient * area
        [Range(0.3f, 0.6f)] public float aeroFront = 0.47f;

        [Header("Suspension (per wheel)")]
        public float restLength = 0.12f;
        public float springRate = 140000f;
        public float damperRate = 6500f;
        public float antiRoll = 40000f;
        public float frontAxleZ = 1.75f, rearAxleZ = -1.65f;

        [Header("Tyres")]
        public float gripMu = 1.85f;
        public float peakSlipFront = 0.095f, peakSlipRear = 0.105f;    // rad: the front peaks first = gentle understeer at the limit
        public float slideGripFront = 0.80f, slideGripRear = 0.86f;
        public float maxLock = 22f;

        [Header("Power unit (50/50)")]
        public float icePowerKw = 400f;
        public float ersPowerKw = 350f;
        public float batteryKj = 4000f;
        public float brakeForce = 42000f;
        [Range(0.45f, 0.7f)] public float brakeBias = 0.57f;

        [Header("Gearbox")]
        public float[] gearTopSpeedKmh = { 95, 135, 170, 205, 240, 275, 310, 345 };
        public float idleRpm = 4000f, maxRpm = 12000f, shiftRpm = 11600f;
        public bool automatic = true;

        [Header("Assists (0 = off .. 1 = full)")]
        [Range(0, 1)] public float steeringAssist = 1f;
        [Range(0, 1)] public float stabilityAssist = 0.6f;
        [Range(0, 2)] public int tractionControl = 2;
        public bool abs = true;

        [Header("Damage")]
        [Tooltip("0 = off, 0.5 = reduced, 1 = full (from the settings)")]
        public float damageScale = 0.5f;
        public float reverseTopKmh = 24f;

        public event Action<int> OnGearChanged;
        public event Action<float> OnImpact;
        /// <summary>Any contact (point, impulse): sparks / debris.</summary>
        public event Action<Vector3, float> OnContact;
        /// <summary>A part took damage (part, amount added, new level).</summary>
        public event Action<DamagePart, float, float> OnDamage;
        /// <summary>A tyre was punctured (wheel index FL, FR, RL, RR).</summary>
        public event Action<int> OnPuncture;

        // ------------------------------------------------------------------ telemetry
        public float SpeedKmh { get; private set; }
        public float SpeedMs { get; private set; }
        /// <summary>-1 = R, 0 = N, 1..8 forward (sequential: R - N - 1 - 2 ...).</summary>
        public int Gear { get; private set; } = 1;
        public float Rpm { get; private set; }
        public float ShiftLightFraction => Mathf.InverseLerp(9000f, shiftRpm, Rpm);
        public float Battery01 => _batteryKj / batteryKj;
        public bool XMode { get; private set; }
        public ErsMode Ers { get; set; } = ErsMode.Balanced;
        public EngineMode Engine { get; set; } = EngineMode.Standard;
        public float ThrottleInput { get; private set; }
        public float BrakeInput { get; private set; }
        public float SteerInput { get; private set; }
        public float SteerAngle { get; private set; }
        public bool Grounded { get; private set; }
        public bool XModeAllowed { get; set; } = true;
        public float IceKw { get; private set; }
        public float ErsKw { get; private set; }
        /// <summary>ERS energy deployed / harvested this lap, as % of a full battery (engineer screen).</summary>
        public float ErsDeployedLap { get; private set; }
        public float ErsHarvestedLap { get; private set; }
        public bool Boosting => Ers == ErsMode.Overtake && ErsKw > 1f;
        public float PitLimitKmh { get; set; } = 50f;
        /// <summary>Fuel on board (no refuelling: the load is chosen before the start). Heavier = slower.</summary>
        public float FuelKg { get; private set; } = 20f;
        public const float FuelPerLap = 1.35f;          // standard engine mode, racing pace
        public const float FuelSampleKg = 1f;           // must be left at the flag (FIA sample)
        public bool OutOfFuel => FuelKg <= 0f;
        public float LateralG { get; private set; }
        public float LongitudinalG { get; private set; }
        public float BodySlipDeg { get; private set; }
        /// <summary>Damage 0..1 per <see cref="DamagePart"/>.</summary>
        public readonly float[] Damage = new float[4];
        public readonly bool[] Punctured = new bool[4];
        public float FrontWingDamage { get => Damage[0]; set => Damage[0] = Mathf.Clamp01(value); }
        public float RearWingDamage { get => Damage[1]; set => Damage[1] = Mathf.Clamp01(value); }
        public float FloorDamage => Damage[2];
        public float SuspensionDamage => Damage[3];
        public bool AnyPuncture => Punctured[0] || Punctured[1] || Punctured[2] || Punctured[3];
        public bool Reverse => Gear == -1;
        public bool Neutral => Gear == 0;
        public string GearLabel => Gear == -1 ? "R" : Gear == 0 ? "N" : Gear.ToString();
        /// <summary>Track surface temperature (C): tyre heating, cooling and wear.</summary>
        public float TrackTempC { get; set; } = 32f;
        public CarFault Fault { get; set; }
        public bool PitLimiter { get; set; }
        public bool HoldBrake { get; set; }
        public float PaceTrim { get; set; } = 1f;            // power multiplier (team orders for AI)
        public float WearRate { get; set; } = 1f;            // race-length scaling
        public float TrackWetness { get; set; }
        public float AiSteerAngle { get; set; } = float.NaN; // degrees; when set it bypasses the player assists
        public TrackData Track { get; set; }
        public int TrackIndex { get; set; }

        public TyreCompound Compound { get; private set; } = TyreCompound.Soft;
        public float TyreAgeLaps { get; set; }
        public readonly float[] TyreTemp = { 80, 80, 80, 80 };
        public readonly float[] TyreWear = new float[4];
        public readonly float[] BrakeTemp = { 300, 300, 300, 300 };
        public readonly float[] WheelSlip = new float[4];     // 0 = grip .. 1+ = sliding / locking / spinning
        /// <summary>0 = rolling .. 1 = full lock-up / wheelspin / big slide: what makes tyre smoke.</summary>
        public readonly float[] WheelSkid = new float[4];
        public readonly int[] WheelSurface = new int[4];      // 0 track, 1 kerb, 2 grass/gravel
        public readonly float[] WheelCompression = new float[4];
        public float AvgWear => (TyreWear[0] + TyreWear[1] + TyreWear[2] + TyreWear[3]) * 0.25f;
        public float MaxSlip { get; private set; }
        public bool OnKerb { get; private set; }
        public bool OffTrack { get; private set; }

        Rigidbody _rb;
        CarVisuals _visuals;
        Transform[] _wheels;
        readonly RaycastHit[] _hits = new RaycastHit[4];
        readonly bool[] _hasHit = new bool[4];
        float _batteryKj;
        float _shiftCooldown;
        float _pullSign = 1f;
        Vector3 _lastVel;

        public void Init(CarVisuals visuals)
        {
            _visuals = visuals;
            _wheels = visuals.wheels;
        }

        void Awake() => Setup();

        public void Setup()
        {
            _rb = GetComponent<Rigidbody>();
            _rb.mass = dryMass + FuelKg;
            _rb.linearDamping = 0f;
            _rb.angularDamping = 0.8f;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            _rb.centerOfMass = centreOfMass;
            // roughly a real F1 car: pitch ~1300, yaw ~1450, roll ~320 kg m^2 (a box collider gives far too little roll)
            _rb.inertiaTensor = new Vector3(1300f, 1450f, 320f);
            _rb.inertiaTensorRotation = Quaternion.identity;
            _batteryKj = batteryKj * 0.6f;
            if (_visuals == null) Init(GetComponent<CarVisuals>());
        }

        public void SetInputs(float throttle, float brake, float steer)
        {
            ThrottleInput = Mathf.Clamp01(throttle);
            BrakeInput = Mathf.Clamp01(brake);
            SteerInput = Mathf.Clamp(steer, -1f, 1f);
        }

        public void ShiftUp() => SetGear(Gear + 1);
        public void ShiftDown() => SetGear(Gear - 1);
        public void SetXMode(bool on) => XMode = on && XModeAllowed;

        void SetGear(int g)
        {
            g = Mathf.Clamp(g, -1, gearTopSpeedKmh.Length);
            float cooldown = Fault == CarFault.GearboxSensor ? 0.45f : 0.10f;
            if (g == Gear || _shiftCooldown > 0f) return;
            if (g == -1 && SpeedKmh > 3f) return;                          // reverse only at a standstill
            if (Gear == -1 && g == 0 && SpeedKmh > 3f) return;             // ...and out of it
            Gear = g;
            _shiftCooldown = cooldown;
            OnGearChanged?.Invoke(Gear);
        }

        /// <summary>Put the box straight into a gear (grid in N, AI / pit autopilot into 1st).</summary>
        public void ForceGear(int g)
        {
            Gear = Mathf.Clamp(g, -1, gearTopSpeedKmh.Length);
            OnGearChanged?.Invoke(Gear);
        }

        /// <summary>Fit a new set (pit stop). Temperature comes from the blankets.</summary>
        public void FitTyres(TyreCompound compound, float startTemp)
        {
            Compound = compound;
            TyreAgeLaps = 0;
            for (int i = 0; i < 4; i++) { TyreWear[i] = 0f; TyreTemp[i] = startTemp; Punctured[i] = false; }
            if (_visuals) { _visuals.SetCompound(compound); _visuals.SetDamage(this); }
        }

        // ------------------------------------------------------------------ damage
        public void AddDamage(DamagePart part, float amount)
        {
            amount *= damageScale;
            if (amount <= 0f) return;
            int k = (int)part;
            float before = Damage[k];
            Damage[k] = Mathf.Clamp01(before + amount);
            if (Damage[k] - before < 0.001f) return;
            if (_visuals) _visuals.SetDamage(this);
            OnDamage?.Invoke(part, Damage[k] - before, Damage[k]);
        }

        public void Puncture(int wheel)
        {
            if (damageScale <= 0f || Punctured[wheel]) return;
            Punctured[wheel] = true;
            if (_visuals) _visuals.SetDamage(this);
            OnPuncture?.Invoke(wheel);
        }

        /// <summary>Fit a spare (pit stop) or reset everything (new race).</summary>
        public void Repair(DamagePart part)
        {
            Damage[(int)part] = 0f;
            if (_visuals) _visuals.SetDamage(this);
        }

        public void RepairAll()
        {
            for (int i = 0; i < 4; i++) { Damage[i] = 0f; Punctured[i] = false; }
            if (_visuals) _visuals.SetDamage(this);
        }

        public void ResetLapEnergy() { ErsDeployedLap = 0f; ErsHarvestedLap = 0f; }
        public void SetFuel(float kg) { FuelKg = Mathf.Max(0f, kg); if (_rb) _rb.mass = dryMass + FuelKg; }
        public void SetBattery01(float f) => _batteryKj = Mathf.Clamp01(f) * batteryKj;

        public void Teleport(Pose pose)
        {
            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
            _rb.position = pose.position;
            _rb.rotation = pose.rotation;
            transform.SetPositionAndRotation(pose.position, pose.rotation);
            Gear = 1;
        }

        void FixedUpdate() => Simulate(Time.fixedDeltaTime);

        /// <summary>Maximum front-wheel angle the steering assist allows: just past the grip peak at this speed.</summary>
        public float SteerLimit(float speed)
        {
            float wheelbase = frontAxleZ - rearAxleZ;
            float down = 0.5f * Rho * clAZ * speed * speed;
            float aLat = gripMu * (G + down / Mathf.Max(1f, _rb ? _rb.mass : 790f)) * GripFactorAverage();
            float kinematic = Mathf.Atan(wheelbase * aLat / Mathf.Max(1f, speed * speed)) * Mathf.Rad2Deg;
            // just past the angle that gives peak cornering (skid-pad tuned: kinematic + ~1 deg)
            float assisted = Mathf.Clamp((kinematic + peakSlipFront * Mathf.Rad2Deg * 0.2f) * 1.1f, 2.5f, maxLock);
            float raw = Mathf.Lerp(maxLock, 6.5f, Mathf.InverseLerp(10f, 85f, speed));
            return Mathf.Lerp(raw, assisted, steeringAssist);
        }

        float GripFactorAverage()
        {
            float s = 0;
            for (int i = 0; i < 4; i++) s += TyreGrip(i);
            return s * 0.25f;
        }

        public void Simulate(float dt)
        {
            if (_wheels == null || dt <= 0f) return;
            _shiftCooldown -= dt;
            var v = _rb.linearVelocity;
            var up = transform.up;
            float fwdSpeed = Vector3.Dot(v, transform.forward);
            SpeedMs = Mathf.Abs(fwdSpeed);
            SpeedKmh = SpeedMs * 3.6f;
            if (BrakeInput > 0.3f || !XModeAllowed || RearWingDamage > 0.5f || Gear < 1) XMode = false;   // a broken rear flap can't open

            // accelerations for the camera / HUD (body frame)
            var acc = (v - _lastVel) / dt;
            _lastVel = v;
            var accLocal = transform.InverseTransformDirection(acc);
            LateralG = Mathf.Lerp(LateralG, accLocal.x / G, 1f - Mathf.Exp(-dt * 10f));
            LongitudinalG = Mathf.Lerp(LongitudinalG, accLocal.z / G, 1f - Mathf.Exp(-dt * 10f));
            var vLocal = transform.InverseTransformDirection(v);
            BodySlipDeg = SpeedMs > 4f ? Mathf.Atan2(vLocal.x, Mathf.Abs(vLocal.z)) * Mathf.Rad2Deg : 0f;

            // ---------------------------------------------------------- gearbox
            if (Gear >= 1)
            {
                float top = gearTopSpeedKmh[Gear - 1];
                Rpm = Mathf.Lerp(idleRpm, maxRpm, Mathf.Clamp01(SpeedKmh / top));
                if (HoldBrake && ThrottleInput > 0.05f) Rpm = Mathf.Lerp(Rpm, 10500f, ThrottleInput);
            }
            else if (Gear == 0) Rpm = Mathf.MoveTowards(Rpm, Mathf.Lerp(idleRpm, maxRpm - 300f, ThrottleInput), dt * (ThrottleInput > 0.05f ? 30000f : 14000f));   // free revs
            else Rpm = Mathf.Lerp(idleRpm, 9000f, Mathf.Clamp01(SpeedKmh / reverseTopKmh) * 0.7f + ThrottleInput * 0.3f);
            // the automatic box only works 1..8: N, R and the first selection are the driver's
            if (automatic && Gear >= 1)
            {
                float low = Gear > 1 ? gearTopSpeedKmh[Gear - 2] * 0.55f : 0f;
                if (Rpm > shiftRpm && Gear < gearTopSpeedKmh.Length) SetGear(Gear + 1);
                else if (Gear > 1 && SpeedKmh < low) SetGear(Gear - 1);
            }

            // ---------------------------------------------------------- power unit, fuel, battery
            float ersKw = Ers switch
            {
                ErsMode.Harvest => 0f,
                ErsMode.Balanced => ersPowerKw * 0.5f,
                ErsMode.Deploy => ersPowerKw * 0.8f,
                _ => ersPowerKw,
            };
            if (Fault == CarFault.ErsSensor) ersKw *= 0.4f;
            ersKw *= Mathf.Clamp01((345f - SpeedKmh) / 55f);                 // 2026 taper above 290 km/h
            if (_batteryKj <= 0f) ersKw = 0f;
            float iceKw = icePowerKw * (Engine == EngineMode.Lean ? 0.93f : Engine == EngineMode.Push ? 1.03f : 1f);
            if (FuelKg <= 0f) iceKw = 0f;                                      // out of fuel: ERS only
            if (Fault == CarFault.EngineMap) iceKw *= 0.9f;
            float throttle = HoldBrake ? 0f : ThrottleInput;
            if (PitLimiter && SpeedKmh > PitLimitKmh - 1f) throttle = 0f;
            IceKw = iceKw * throttle;
            ErsKw = ersKw * throttle;
            float powerKw = (IceKw + ErsKw) * PaceTrim;
            if (Rpm >= maxRpm - 50f) powerKw *= 0.2f;                        // limiter
            float gearFactor = Mathf.Lerp(0.6f, 1f, Mathf.InverseLerp(idleRpm, 10500f, Rpm));
            float driveForce = powerKw * 1000f / Mathf.Max(6f, SpeedMs) * gearFactor;
            if (Gear == 0) { driveForce = 0f; IceKw *= 0.05f; ErsKw = 0f; }      // neutral: revs only
            else if (Reverse)
            {
                // reverse: gentle, capped push backwards (no ERS)
                float back = Mathf.Max(0f, -fwdSpeed) * 3.6f;
                driveForce = -9000f * throttle * Mathf.Clamp01((reverseTopKmh - back) / 6f);
                IceKw *= 0.1f;
                ErsKw = 0f;
            }
            float burn = Engine == EngineMode.Lean ? 0.036f : Engine == EngineMode.Push ? 0.047f : 0.041f;   // ~1.35 kg per lap
            FuelKg = Mathf.Max(0f, FuelKg - IceKw * dt * burn * 1e-3f);
            _rb.mass = dryMass + FuelKg;
            // game balance: a full battery lasts about a lap of Balanced; the boost (overtake) drains it fast
            float used = ErsKw * dt * (Ers == ErsMode.Overtake ? 0.55f : 0.3f);
            _batteryKj -= used;
            float harvestKw = BrakeInput * 350f + (throttle < 0.05f ? 60f : 0f) + (Ers == ErsMode.Harvest ? 120f * throttle : 0f);
            harvestKw *= Engine == EngineMode.Lean ? 1.4f : Engine == EngineMode.Push ? 0.8f : 1f;
            float before = _batteryKj;
            _batteryKj = Mathf.Clamp(_batteryKj + harvestKw * dt, 0f, batteryKj);
            ErsDeployedLap += used / batteryKj * 100f;
            ErsHarvestedLap += (_batteryKj - before) / batteryKj * 100f;

            // ---------------------------------------------------------- steering
            float steerAngle;
            if (!float.IsNaN(AiSteerAngle)) steerAngle = Mathf.Clamp(AiSteerAngle, -maxLock, maxLock);
            else if (fwdSpeed < 1f) steerAngle = SteerInput * maxLock;                  // parking / reversing: full lock
            else
            {
                steerAngle = SteerInput * SteerLimit(SpeedMs);
                // counter-steer help when the rear steps out (like the F1 games' assisted steering) - a nudge,
                // capped so it never takes the corner away from the driver
                float slide = Mathf.Sign(BodySlipDeg) * Mathf.Max(0f, Mathf.Abs(BodySlipDeg) - 4f);
                float help = Mathf.Clamp(slide * 0.5f * Mathf.Max(steeringAssist, stabilityAssist), -6f, 6f);
                steerAngle = Mathf.Clamp(steerAngle + help, -maxLock, maxLock);
            }
            // bent suspension: the car pulls towards the damaged side
            steerAngle = Mathf.Clamp(steerAngle + _pullSign * SuspensionDamage * 2.2f, -maxLock, maxLock);
            SteerAngle = steerAngle;

            // ---------------------------------------------------------- aero (split between the axles)
            float q = 0.5f * Rho * v.sqrMagnitude;
            float floorLoss = 1f - 0.22f * FloorDamage;
            float downF = q * (XMode ? clAX : clAZ) * aeroFront * (1f - 0.55f * FrontWingDamage) * floorLoss;
            float downR = q * (XMode ? clAX : clAZ) * (1f - aeroFront) * (1f - 0.5f * RearWingDamage) * floorLoss;
            float wet = TrackWetness;

            // ---------------------------------------------------------- wheels
            var physics = gameObject.scene.GetPhysicsScene();
            int grounded = 0;
            MaxSlip = 0f;
            OnKerb = OffTrack = false;
            float brakeTotal = BrakeInput * brakeForce * (Fault == CarFault.BrakeByWire ? 0.8f : 1f);
            float bias = Fault == CarFault.BrakeByWire ? brakeBias - 0.08f : brakeBias;
            // pass 1: ray-cast every wheel so the anti-roll bars see both sides of the axle this step
            for (int i = 0; i < 4; i++)
            {
                var w = _wheels[i];
                _hasHit[i] = false;
                if (!w) continue;
                float radius = i < 2 ? _visuals.wheelRadiusFront : _visuals.wheelRadiusRear;
                Vector3 origin = w.position + up * restLength;
                if (physics.Raycast(origin, -up, out var h, restLength + radius + 0.05f, ~(1 << 2), QueryTriggerInteraction.Ignore))
                {
                    _hasHit[i] = true;
                    _hits[i] = h;
                    WheelCompression[i] = restLength + radius - h.distance;
                }
                else WheelCompression[i] = 0f;
            }
            for (int i = 0; i < 4; i++)
            {
                var w = _wheels[i];
                if (!w) continue;
                bool front = i < 2;
                if (!_hasHit[i])
                {
                    WheelSlip[i] = 0f;
                    WheelSkid[i] = 0f;
                    continue;
                }
                var hit = _hits[i];
                grounded++;
                float compression = WheelCompression[i];
                float spring = Mathf.Max(0f, compression) * springRate;
                // damper on the hub's actual vertical speed (no one-step lag), capped so it can't fling the car
                float compSpeed = -Vector3.Dot(_rb.GetPointVelocity(w.position), up);
                float damper = Mathf.Clamp(compSpeed * damperRate, -spring - 2000f, 25000f);
                float arb = (compression - WheelCompression[i ^ 1]) * antiRoll * (_hasHit[i ^ 1] ? 1f : 0f);
                float suspension = Mathf.Max(0f, spring + damper + arb);
                _rb.AddForceAtPosition(up * suspension, w.position);
                float load = Mathf.Max(0f, spring + damper * 0.3f + arb);

                // surface
                int surface = 0;
                if (Track != null)
                {
                    float off = Track.LateralOffset(hit.point, TrackIndex);
                    float half = Track.HalfWidth(TrackIndex, off > 0);
                    bool pitSide = off > 0 && Track.PitIndex(TrackIndex) >= 0 && off < 26f;
                    float a = Mathf.Abs(off);
                    surface = a <= half + 0.1f || pitSide ? 0 : a <= half + 1.3f ? 1 : 2;
                }
                WheelSurface[i] = surface;
                if (surface == 1) OnKerb = true;
                if (surface == 2) OffTrack = true;

                Vector3 wheelFwd = front ? Quaternion.AngleAxis(steerAngle, up) * transform.forward : transform.forward;
                Vector3 wheelRight = Vector3.Cross(hit.normal, wheelFwd).normalized;
                wheelFwd = Vector3.Cross(wheelRight, hit.normal);
                Vector3 pv = _rb.GetPointVelocity(hit.point);
                float lat = Vector3.Dot(pv, wheelRight);
                float lon = Vector3.Dot(pv, wheelFwd);
                float wheelMass = load / G;

                float mu = gripMu * TyreGrip(i) * WetGrip(wet) * (surface == 2 ? 0.55f : surface == 1 ? 0.96f : 1f)
                           * (Punctured[i] ? 0.3f : 1f) * (1f - 0.08f * SuspensionDamage);
                float maxGrip = mu * load;

                // lateral: slip angle through a smooth peak and a gentle fall-off
                float alpha = Mathf.Atan2(lat, Mathf.Max(Mathf.Abs(lon), 2.5f));
                float peak = front ? peakSlipFront : peakSlipRear;
                float shape = SlipCurve(alpha / peak, front ? slideGripFront : slideGripRear);
                float fy = -shape * maxGrip;
                float stop = Mathf.Abs(lat) * wheelMass / dt;                         // never overshoot in one step
                fy = Mathf.Clamp(fy, -stop, stop);

                // longitudinal: drive (rear), brakes, rolling
                float fx = 0f, slip = Mathf.Abs(alpha) / peak;
                float skid = Mathf.Clamp01((slip - 2.2f) * 0.5f);                    // a proper slide, not just working the tyre
                float avail = Mathf.Sqrt(Mathf.Max(0f, maxGrip * maxGrip * 1.05f - fy * fy));
                if (!front && driveForce != 0f)
                {
                    float d = Mathf.Abs(driveForce) * 0.5f;
                    // TC keeps the rears just under the limit so the car still turns on the throttle
                    float tcLimit = tractionControl == 2 ? 0.88f : tractionControl == 1 ? 1.0f : 9f;
                    if (d > avail * tcLimit) d = avail * tcLimit;
                    if (d > avail)                                                     // wheelspin eats lateral grip, progressively
                    {
                        float spin = d / Mathf.Max(1f, avail);
                        fy *= Mathf.Lerp(1f, 0.5f, Mathf.Clamp01((spin - 1f) / 1.5f));
                        d = avail * 0.92f;
                        slip = Mathf.Max(slip, spin);
                        skid = Mathf.Max(skid, Mathf.Clamp01((spin - 1.05f) * 2f));
                    }
                    fx += Mathf.Sign(driveForce) * d;
                }
                float brake = brakeTotal * (front ? bias : 1f - bias) * 0.5f;
                if (brake > 0f && Mathf.Abs(lon) > 0.3f)
                {
                    if (abs) brake = Mathf.Min(brake, avail * 0.97f);
                    else if (brake > avail)                                           // lock-up: no steering
                    {
                        fy *= 0.35f;
                        brake = maxGrip * 0.8f;
                        slip = Mathf.Max(slip, 1.6f);
                        skid = 1f;
                    }
                    fx -= Mathf.Sign(lon) * Mathf.Min(brake, Mathf.Abs(lon) * wheelMass / dt);
                    BrakeTemp[i] += brake * Mathf.Abs(lon) * dt * 2.2e-5f;
                }
                else if ((BrakeInput > 0.1f || HoldBrake) && throttle < 0.1f)
                    fx -= Mathf.Clamp(lon * wheelMass / dt, -maxGrip, maxGrip);             // hold still
                fx -= lon * (surface == 2 ? 0.10f : Punctured[i] ? 0.06f : 0.012f) * load * 0.02f;   // rolling + grass / flat-tyre drag
                var f = new Vector2(fy, fx);
                if (f.magnitude > maxGrip * 1.02f) f = f.normalized * maxGrip;
                _rb.AddForceAtPosition(wheelRight * f.x + wheelFwd * f.y, hit.point + up * 0.08f);

                WheelSlip[i] = slip;
                WheelSkid[i] = skid;
                MaxSlip = Mathf.Max(MaxSlip, slip);
                UpdateTyre(i, Mathf.Abs(f.x * lat) + Mathf.Abs(fx) * 0.4f, load, maxGrip > 1f ? f.magnitude / maxGrip : 0f, dt);
            }
            Grounded = grounded > 0;
            // the plank grinds through gravel at speed
            if (OffTrack && SpeedKmh > 120f) AddDamage(DamagePart.Floor, dt * 0.012f * SpeedKmh / 200f);

            // ---------------------------------------------------------- aero, drag
            if (Grounded)
            {
                _rb.AddForceAtPosition(-up * downF, transform.TransformPoint(0f, 0.2f, frontAxleZ));
                _rb.AddForceAtPosition(-up * downR, transform.TransformPoint(0f, 0.2f, rearAxleZ));
            }
            float drag = q * (XMode ? cdAX : cdAZ) * (1f + FrontWingDamage * 0.05f + RearWingDamage * 0.08f + FloorDamage * 0.03f);
            if (v.sqrMagnitude > 0.01f) _rb.AddForce(-v.normalized * drag);

            // ---------------------------------------------------------- stability assist: limit yaw beyond what the
            // front tyres ask for, and damp spins
            if (Grounded && fwdSpeed > 6f && stabilityAssist > 0f)
            {
                float wheelbase = frontAxleZ - rearAxleZ;
                float yaw = Vector3.Dot(_rb.angularVelocity, up);
                float target = SpeedMs * Mathf.Tan(steerAngle * Mathf.Deg2Rad) / wheelbase;
                float maxYaw = gripMu * (G + (downF + downR) / _rb.mass) / SpeedMs * 1.15f;
                target = Mathf.Clamp(target, -maxYaw, maxYaw);
                float err = yaw - target;
                bool oversteer = Mathf.Sign(err) == Mathf.Sign(yaw) && Mathf.Abs(yaw) > Mathf.Abs(target);
                if (oversteer)
                {
                    float excess = Mathf.Sign(err) * Mathf.Max(0f, Mathf.Abs(err) - 0.05f);
                    _rb.AddTorque(-up * excess * _rb.inertiaTensor.y * 7f * stabilityAssist);
                }
            }

            // ---------------------------------------------------------- brake cooling
            for (int i = 0; i < 4; i++)
                BrakeTemp[i] = Mathf.Max(250f, BrakeTemp[i] - (BrakeTemp[i] - 250f) * (0.08f + SpeedMs * 0.0025f) * dt);
        }

        /// <summary>Normalised slip curve: rises to 1 at x = ±1, then fades to <paramref name="slide"/>.</summary>
        static float SlipCurve(float x, float slide)
        {
            float a = Mathf.Abs(x);
            float f = a <= 1f ? a * (2f - a) : Mathf.Lerp(1f, slide, Mathf.Clamp01((a - 1f) / 2.5f));
            return Mathf.Sign(x) * f;
        }

        // ------------------------------------------------------------------ tyres
        public static (float lo, float hi) Window(TyreCompound c) => c switch
        {
            TyreCompound.Soft => (85f, 105f),
            TyreCompound.Medium => (90f, 110f),
            TyreCompound.Hard => (95f, 115f),
            TyreCompound.Inter => (65f, 90f),
            _ => (55f, 80f),
        };

        public static float CompoundGrip(TyreCompound c) => c switch
        {
            TyreCompound.Soft => 1f,
            TyreCompound.Medium => 0.975f,
            TyreCompound.Hard => 0.95f,
            TyreCompound.Inter => 0.88f,
            _ => 0.82f,
        };

        public static float CompoundLifeLaps(TyreCompound c) => c switch
        {
            TyreCompound.Soft => 6f,
            TyreCompound.Medium => 9f,
            TyreCompound.Hard => 13f,
            _ => 8f,
        };

        /// <summary>Grip multiplier from the compound, temperature window and wear (with the cliff after 75%).</summary>
        public float TyreGrip(int i)
        {
            var (lo, hi) = Window(Compound);
            float t = TyreTemp[i];
            float outside = t < lo ? lo - t : t > hi ? t - hi : 0f;
            float temp = Mathf.Clamp(1f - outside * 0.0045f, 0.8f, 1f);
            float w = TyreWear[i];
            float wear = 1f - 0.07f * w - (w > 0.75f ? (w - 0.75f) * 1.3f : 0f);
            return CompoundGrip(Compound) * temp * wear;
        }

        /// <summary>Grip factor for the current track wetness and tyre type.</summary>
        public float WetGrip(float wet) => WetGripFor(Compound, wet);

        public static float WetGripFor(TyreCompound compound, float wet)
        {
            switch (compound)
            {
                case TyreCompound.Inter: return 0.92f + 0.12f * (1f - Mathf.Abs(wet - 0.5f) * 2f) - (wet < 0.1f ? 0.04f : 0f);
                case TyreCompound.Wet: return 0.86f + 0.16f * wet;
                default: return 1f - 0.58f * wet;
            }
        }

        void UpdateTyre(int i, float slipPower, float load, float usage, float dt)
        {
            // the tyres sit on the track: a hot track keeps them warm (and wears them), a cold one cools them
            float ambient = Mathf.Lerp(TrackTempC - 4f, 16f, TrackWetness);
            float heat = slipPower * 5.2e-5f + load * SpeedMs * 8.6e-7f;
            if (WheelSlip[i] > 1.3f) heat += 2.5f;                                            // locking / spinning
            float cool = (TyreTemp[i] - ambient) * (0.003f + SpeedMs * 0.00006f) * (1f + TrackWetness * 2.5f);
            TyreTemp[i] = Mathf.Clamp(TyreTemp[i] + (heat - cool) * dt, ambient, 150f);
            float slick = Compound <= TyreCompound.Hard ? 1f : 0f;
            float dryPenalty = slick > 0 ? 1f : Mathf.Lerp(2.4f, 1f, Mathf.Clamp01(TrackWetness * 2.5f));   // inters/wets cook on a dry track
            float life = CompoundLifeLaps(Compound) * 100f * 0.62f;                                       // seconds of average use
            float rate = (0.3f + 1.7f * usage * usage) / life * dryPenalty * WearRate * 0.4f;
            if (WheelSlip[i] > 1.4f) rate *= 1.6f;
            rate *= 1f + Mathf.Max(0f, TrackTempC - 34f) * 0.025f;                                         // hot asphalt eats rubber
            if (Punctured[i]) rate *= 4f;
            TyreWear[i] = Mathf.Clamp01(TyreWear[i] + rate * dt);
            if (TyreWear[i] >= 0.985f && SpeedKmh > 60f) Puncture(i);                                      // run it to the canvas...
        }

        void OnCollisionEnter(Collision c) => Hit(c.GetContact(0).point, c.impulse.magnitude, c.collider);

        void OnCollisionStay(Collision c)
        {
            // scraping along a wall: a stream of sparks, a little floor/suspension wear
            if (SpeedKmh < 30f || c.contactCount == 0) return;
            OnContact?.Invoke(c.GetContact(0).point, 1500f);
        }

        /// <summary>Contact damage by where the car was hit (also used by tests).</summary>
        public void Hit(Vector3 point, float impulse, Collider other = null)
        {
            OnContact?.Invoke(point, impulse);
            if (impulse < 3500f) return;
            OnImpact?.Invoke(impulse);
            var local = transform.InverseTransformPoint(point);
            if (local.z > 1.7f) AddDamage(DamagePart.FrontWing, impulse / 30000f);
            else if (local.z < -1.9f) AddDamage(DamagePart.RearWing, impulse / 26000f);
            else
            {
                bool nearFront = Mathf.Abs(local.z - frontAxleZ) < 0.7f, nearRear = Mathf.Abs(local.z - rearAxleZ) < 0.7f;
                if ((nearFront || nearRear) && Mathf.Abs(local.x) > 0.45f)
                {
                    // wheel-to-wheel / wheel into the wall: bent suspension, maybe a puncture
                    _pullSign = local.x > 0f ? 1f : -1f;
                    AddDamage(DamagePart.Suspension, impulse / 45000f);
                    int wheel = (nearFront ? 0 : 2) + (local.x > 0f ? 0 : 1);       // the model's Wheel_FL / RL sit on +X
                    float chance = (impulse * damageScale - 7000f) / 25000f;
                    if (chance > 0f && UnityEngine.Random.value < chance) Puncture(wheel);
                }
                else AddDamage(DamagePart.Floor, impulse / 60000f);
            }
            if (impulse > 20000f) AddDamage(DamagePart.Floor, impulse / 120000f);
        }

        void Update()
        {
            if (!_visuals) return;
            _visuals.UpdateVisuals(Vector3.Dot(_rb.linearVelocity, transform.forward), SteerInput, SteerAngle, Time.deltaTime);
            _visuals.SetAeroMode(XMode);
        }
    }
}
