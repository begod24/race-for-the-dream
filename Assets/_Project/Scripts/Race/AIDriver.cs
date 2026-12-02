using PitLaneDreams.Car;
using UnityEngine;

namespace PitLaneDreams.Race
{
    /// <summary>
    /// Bot driver: pure-pursuit steering along the racing line, speed from the line's profile, simple racecraft
    /// (follow / pick a side to pass), ERS + X-mode use, and the pit-lane autopilot (also used for the player's car,
    /// like the automatic pit lane in the F1 games). Runs before <see cref="CarController"/> each physics step.
    /// </summary>
    [DefaultExecutionOrder(-20)]
    public class AIDriver : MonoBehaviour
    {
        [Range(0.85f, 1.02f)] public float pace = 0.95f;
        public float reaction = 0.25f;
        public bool driving = true;            // false: the player drives and only the pit autopilot may take over
        public bool manageEnergy = true;

        public bool Autopilot { get; private set; }
        public RacingLine Line { get; set; }

        CarController _car;
        LapTimer _timer;
        RaceCar _rc;
        float _passOffset, _passTarget, _startDelay;
        float _stuckTime;

        void Awake() => Setup();

        public void Setup()
        {
            _car = GetComponent<CarController>();
            _timer = GetComponent<LapTimer>();
            _rc = GetComponent<RaceCar>();
        }

        public void OnLightsOut() => _startDelay = reaction;

        void FixedUpdate() => Tick(Time.fixedDeltaTime);

        public void Tick(float dt)
        {
            if (_timer == null || _timer.Track == null || Line == null) return;
            var track = _timer.Track;
            int i = _timer.Index < 0 ? track.Nearest(transform.position) : _timer.Index;

            // pit lane autopilot engages for any car that is in the pit sequence
            bool pitting = _rc && _rc.Pit != PitPhase.None && !_rc.ManualPit;
            Autopilot = pitting;
            if (!driving && !pitting)
            {
                _car.AiSteerAngle = float.NaN;
                return;
            }
            if (_car.Gear < 1 && !_car.HoldBrake) _car.ForceGear(1);              // bots / autopilot select first themselves
            if (_startDelay > 0f) { _startDelay -= dt; _car.SetInputs(0.6f, 0f, 0f); return; }

            float v = _car.SpeedMs;
            float wheelbase = _car.frontAxleZ - _car.rearAxleZ;
            float look = Mathf.Clamp(6f + v * 0.42f, 8f, 42f) / track.SampleSpacing;

            // ------------------------------------------------ lateral target
            float targetSpeed;
            float? fixedOffset = null;
            float pace01 = pace * PaceForOrder();
            float wet = _car.TrackWetness;
            float gripScale = Mathf.Sqrt(_car.WetGrip(wet) * Mathf.Lerp(1f, _car.TyreGrip(0), 0.8f));
            int ahead = track.Wrap(i + Mathf.RoundToInt(Mathf.Clamp(v * 0.35f, 2f, 30f) / track.SampleSpacing));
            targetSpeed = Line.Speed[ahead] * pace01 * gripScale;

            if (pitting) targetSpeed = PitLogic(track, i, look, ref fixedOffset, targetSpeed);
            else Racecraft(track, i, v, ref targetSpeed, dt);

            Vector3 target = fixedOffset.HasValue
                ? PitPoint(track, i, look, fixedOffset.Value)
                : Line.PointAhead(i, look, _passOffset);

            // ------------------------------------------------ pure pursuit
            var local = transform.InverseTransformPoint(target);
            float ld2 = Mathf.Max(4f, local.sqrMagnitude);
            float steer = Mathf.Atan(2f * wheelbase * local.x / ld2) * Mathf.Rad2Deg;
            steer += Mathf.Clamp(_car.BodySlipDeg, -8f, 8f) * 0.6f;                 // catch slides
            float cap = _car.SteerLimit(v) * 1.2f + (v < 15f ? 10f : 0f);            // don't scrub the fronts past their peak
            steer = Mathf.Clamp(steer, -cap, cap);
            _car.AiSteerAngle = steer;
            _car.SetInputs(0f, 0f, Mathf.Clamp(steer / Mathf.Max(4f, _car.SteerLimit(v)), -1f, 1f));

            // ------------------------------------------------ pedals
            float err = targetSpeed - v;
            float throttle = 0f, brake = 0f;
            if (err > 0.5f) throttle = Mathf.Clamp01(0.45f + err * 0.35f);
            else if (err > -1.5f) throttle = Mathf.Clamp01(0.3f + err * 0.2f);
            else brake = Mathf.Clamp01(-err * 0.22f);
            if (Mathf.Abs(_car.BodySlipDeg) > 6f) throttle *= 0.5f;
            if (_car.WheelSlip[0] > 1.25f && v > 15f) { throttle *= 0.6f; brake = Mathf.Max(brake, 0.15f); }   // understeer: scrub speed
            if (_car.HoldBrake) { throttle = 0.4f; brake = 1f; }
            _car.SetInputs(throttle, brake, _car.SteerInput);

            // ------------------------------------------------ energy
            if (manageEnergy && !pitting)
            {
                bool straight = Mathf.Abs(Line.Curvature[ahead]) < 0.002f;
                if (_rc && _rc.Order == TeamOrder.Harvest) _car.Ers = ErsMode.Harvest;
                else if (_car.Battery01 < 0.15f) _car.Ers = ErsMode.Harvest;
                else if (straight && _car.Battery01 > 0.45f) _car.Ers = ErsMode.Deploy;
                else _car.Ers = ErsMode.Balanced;
                _car.SetXMode(_car.XModeAllowed && Mathf.Abs(Line.Curvature[track.Wrap(i + 10)]) < 0.003f && Mathf.Abs(steer) < 2f);
            }

            // unstick: if stopped off the line for a while, reset onto the track
            bool stoppedOnPurpose = _car.HoldBrake || (_rc && _rc.Pit == PitPhase.Stopped);
            _stuckTime = v < 2f && !stoppedOnPurpose ? _stuckTime + dt : 0f;
            if (_stuckTime > 3.5f)
            {
                _stuckTime = 0f;
                if (pitting && track.PitIndex(i) >= 0)
                {
                    int k = track.Wrap(i + 3);
                    _car.Teleport(new Pose(track.Points[k] + track.Right(k) * track.PitOffset(k) + Vector3.up * 0.3f,
                                           Quaternion.LookRotation(track.Tangent(k), Vector3.up)));
                }
                else _car.Teleport(_timer.ResetPose());
            }
        }

        float PaceForOrder()
        {
            if (!_rc) return 1f;
            if (manageEnergy) _car.Engine = _rc.Order == TeamOrder.Push ? EngineMode.Push : _rc.Order == TeamOrder.Harvest ? EngineMode.Lean : EngineMode.Standard;
            return _rc.Order switch
            {
                TeamOrder.Push => 1.025f,
                TeamOrder.SaveTyres => 0.965f,
                _ => 1f,
            };
        }

        // ---------------------------------------------------------------- racecraft
        void Racecraft(TrackData track, int i, float v, ref float targetSpeed, float dt)
        {
            var session = RaceSession.Instance;
            float myOffset = _timer.LateralOffset;
            _passTarget = 0f;
            if (session != null)
            {
                float L = track.length_m;
                foreach (var other in session.Cars)
                {
                    if (!other || other.gameObject == gameObject || other.Pit != PitPhase.None) continue;
                    float dd = Mathf.Repeat(other.Timer.Distance - _timer.Distance + L * 0.5f, L) - L * 0.5f;
                    if (dd < -6f || dd > 40f) continue;
                    float otherOff = other.Timer.LateralOffset;
                    float lineOff = Line.Offset[track.Wrap(i + 4)];
                    float sep = otherOff - (lineOff + _passOffset);
                    if (Mathf.Abs(sep) > 2.4f && dd > 4f) continue;
                    float closing = v - other.Car.SpeedMs;
                    if (dd > 3f)
                    {
                        if (closing > 1.5f || dd < 14f)
                        {
                            // pass on the side with more room
                            float roomR = track.HalfWidth(i, true) - otherOff, roomL = track.HalfWidth(i, false) + otherOff;
                            float side = roomR > roomL ? 1f : -1f;
                            _passTarget = Mathf.Clamp(otherOff + side * 3.2f - lineOff, -5f, 5f);
                        }
                        if (dd < 18f && closing > 0f) targetSpeed = Mathf.Min(targetSpeed, other.Car.SpeedMs + (dd - 8f) * 0.6f);
                    }
                    else
                    {
                        // alongside: keep a car's width apart
                        _passTarget = Mathf.Clamp(myOffset - otherOff, -1f, 1f) > 0 ? 2.8f : -2.8f;
                    }
                }
            }
            float half = Mathf.Min(track.HalfWidth(i, true), track.HalfWidth(i, false));
            _passTarget = Mathf.Clamp(_passTarget, -half, half);
            _passOffset = Mathf.MoveTowards(_passOffset, _passTarget, dt * 2.2f);
        }

        // ---------------------------------------------------------------- pit lane
        Vector3 PitPoint(TrackData track, int i, float lookSamples, float offset)
        {
            int a = Mathf.FloorToInt(lookSamples);
            int j = track.Wrap(i + a);
            return track.Points[j] + track.Right(j) * offset;
        }

        float PitLogic(TrackData track, int i, float look, ref float? offset, float targetSpeed)
        {
            int j = track.PitIndex(i);
            int lookIdx = track.Wrap(i + Mathf.FloorToInt(look));
            int jl = track.PitIndex(lookIdx);
            float limit = (RaceSession.Instance ? RaceSession.Instance.PitLimitKmh : 50f) / 3.6f - 0.4f;
            int len = track.PitLength;
            const int ramp = 22;

            switch (_rc.Pit)
            {
                case PitPhase.Entering:
                {
                    // before the split: drift to the right edge, then follow the lane
                    if (j < 0)
                    {
                        float edge = track.HalfWidth(i, true) - 1.2f;
                        float blend = Mathf.Clamp01(1f - track.Wrap(track.PitStart - i) / 40f);
                        offset = Mathf.Lerp(Line.Offset[lookIdx], edge, blend);
                        // brake down to ~100 km/h by the split
                        float toSplit = track.Wrap(track.PitStart - i) * track.SampleSpacing;
                        return Mathf.Min(targetSpeed, Mathf.Sqrt(28f * 28f + 2f * 12f * toSplit));
                    }
                    _rc.Pit = PitPhase.InLane;
                    goto case PitPhase.InLane;
                }
                case PitPhase.InLane:
                {
                    if (j < 0) { _rc.Pit = PitPhase.None; return targetSpeed; }
                    float lane = (jl >= 0 ? track.PitOffset(lookIdx) : track.PitOffset(i)) + (j < ramp + 4 ? 1.0f : 0f);
                    bool limiterZone = j > ramp - 6 && j < len - ramp + 4;
                    _car.PitLimiter = limiterZone;
                    float speed = Mathf.Min(targetSpeed, j < ramp ? Mathf.Lerp(27f, limit, j / (float)ramp) : limit);
                    if (_rc.DriveThrough || !_rc.Box) { offset = lane; return limiterZone ? Mathf.Min(speed, limit) : speed; }
                    // turn into the box: blend the lateral target over the last ~35 m
                    int toBox = track.Wrap(_rc.BoxIndex - i);
                    if (toBox > track.Count / 2) toBox -= track.Count;
                    float dist = toBox * track.SampleSpacing - 0.6f;
                    float blendBox = Mathf.Clamp01(1f - (dist - 4f) / 32f);
                    offset = Mathf.Lerp(lane, _rc.BoxOffset, blendBox);
                    if (dist < 45f) speed = Mathf.Min(speed, Mathf.Sqrt(Mathf.Max(0f, 2f * 5f * Mathf.Max(0f, dist))));
                    if (dist < 0.8f && _car.SpeedMs < 2.2f)
                    {
                        _rc.Pit = PitPhase.Stopped;
                        _car.HoldBrake = true;
                        _car.Teleport(_rc.BoxPose());
                        _rc.StoppedAt = RaceSession.Now;
                    }
                    return speed;
                }
                case PitPhase.Stopped:
                {
                    _car.HoldBrake = true;
                    offset = _rc.BoxOffset;
                    if (_rc.ReleaseRequested)
                    {
                        _rc.ReleaseRequested = false;
                        _car.HoldBrake = false;
                        _rc.Pit = PitPhase.Leaving;
                    }
                    return 0f;
                }
                case PitPhase.Leaving:
                {
                    if (j < 0) { _rc.Pit = PitPhase.None; _car.PitLimiter = false; return targetSpeed; }
                    float lane = jl >= 0 ? track.PitOffset(lookIdx) : track.PitOffset(i);
                    int fromBox = track.Wrap(i - _rc.BoxIndex);
                    if (fromBox > track.Count / 2) fromBox = 0;
                    float blend = Mathf.Clamp01(fromBox * track.SampleSpacing / 30f);
                    offset = Mathf.Lerp(_rc.BoxOffset, lane, blend);
                    bool limiterZone = j < len - ramp + 4;
                    _car.PitLimiter = limiterZone;
                    if (j >= len - 3) { _rc.Pit = PitPhase.None; _car.PitLimiter = false; }
                    return limiterZone ? Mathf.Min(limit, 6f + fromBox * 1.5f) : targetSpeed;
                }
            }
            return targetSpeed;
        }
    }
}
