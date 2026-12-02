using PitLaneDreams.Race;
using UnityEngine;

namespace PitLaneDreams.Car
{
    /// <summary>
    /// Connects player input to the car: speed-sensitive steering smoothing (keyboard) or a response curve
    /// (gamepad), pedals, paddles, auto/manual gearbox, X-mode, ERS, reset, assists from the settings.
    /// Steps aside while the pit-lane autopilot drives.
    /// </summary>
    [RequireComponent(typeof(CarController), typeof(CarInput))]
    public class PlayerDriver : MonoBehaviour
    {
        CarController _car;
        CarInput _input;
        LapTimer _timer;
        RaceCar _rc;
        float _steer, _throttle, _brake;

        public bool InputEnabled { get; set; } = true;

        void Awake()
        {
            _car = GetComponent<CarController>();
            _input = GetComponent<CarInput>();
            _timer = GetComponent<LapTimer>();
            _rc = GetComponent<RaceCar>();
            ApplySettings();
        }

        public void ApplySettings()
        {
            _car.automatic = PlayerPrefs.GetInt("pld.autoGearbox", 1) == 1;
            int assist = PlayerPrefs.GetInt("pld.assists", 1);          // 0 off, 1 medium, 2 full
            _car.steeringAssist = assist == 0 ? 0.35f : assist == 1 ? 0.85f : 1f;
            _car.stabilityAssist = assist == 0 ? 0f : assist == 1 ? 0.55f : 1f;
            _car.tractionControl = assist;
            _car.abs = assist > 0;
        }

        void Update()
        {
            if (!InputEnabled) return;              // AI / scripted control drives the car instead
            if (_rc && _rc.Pit != PitPhase.None && !_rc.ManualPit) return;   // pit-lane autopilot (bot-driven stops)
            if (Time.timeScale == 0f)
            {
                _car.SetInputs(0f, 0f, 0f);
                return;
            }
            float dt = Time.deltaTime;
            float target = _input.Steer;
            if (_input.SteerIsAnalog)
            {
                // gamepad: response curve, light smoothing
                target = Mathf.Sign(target) * Mathf.Pow(Mathf.Abs(target), 1.35f);
                _steer = Mathf.MoveTowards(_steer, target, dt * 9f);
            }
            else
            {
                // keyboard: ramp in slower at speed, return to centre quickly (F1-game style)
                float speed01 = Mathf.InverseLerp(30f, 280f, _car.SpeedKmh);
                float rateIn = Mathf.Lerp(4.5f, 2.3f, speed01);
                float rateOut = 6f;
                bool returning = Mathf.Abs(target) < Mathf.Abs(_steer) || Mathf.Sign(target) != Mathf.Sign(_steer);
                _steer = Mathf.MoveTowards(_steer, target, dt * (returning ? rateOut : rateIn));
            }
            float gas = _input.Throttle, stop = _input.Brake;
            // pedals: keyboard is digital, so ramp them a little to avoid snapping the rear
            _throttle = Mathf.MoveTowards(_throttle, gas, dt * (gas > _throttle ? 5f : 10f));
            _brake = Mathf.MoveTowards(_brake, stop, dt * 9f);
            _car.SetInputs(_throttle, _brake, _steer);
            _car.AiSteerAngle = float.NaN;

            // sequential box R - N - 1 ... 8: N, R and first are always the driver's; a paddle while driving
            // in 1..8 hands the gears to the driver (manual)
            if (_input.ShiftUp) { if (_car.Gear >= 1) _car.automatic = false; _car.ShiftUp(); }
            if (_input.ShiftDown) { if (_car.Gear > 1) _car.automatic = false; _car.ShiftDown(); }
            if (_input.ToggleAuto)
            {
                _car.automatic = !_car.automatic;
                PlayerPrefs.SetInt("pld.autoGearbox", _car.automatic ? 1 : 0);
            }
            if (_timer) _car.XModeAllowed = _timer.InXModeZone;
            if (_input.ToggleXMode) _car.SetXMode(!_car.XMode);
            if (_input.CycleErs) _car.Ers = (ErsMode)(((int)_car.Ers + 1) % 3);      // overtake is held separately
            if (_input.Boost) _car.Ers = ErsMode.Overtake;
            else if (_car.Ers == ErsMode.Overtake) _car.Ers = ErsMode.Deploy;
            if (_input.Reset && _timer && !(_rc && _rc.Pit != PitPhase.None)) _car.Teleport(_timer.ResetPose());

            // pit limiter: the driver's job (L); full assists switch it automatically
            if (_input.ToggleLimiter) _car.PitLimiter = !_car.PitLimiter;
            if (_timer && _timer.Track != null)
            {
                int j = _timer.Track.PitIndex(_timer.Index);
                bool inZone = j >= RaceSession.PitLineIn - 4 && j <= _timer.Track.PitLength - RaceSession.PitLineIn && _rc && _rc.Pit != PitPhase.None;
                if (PlayerPrefs.GetInt("pld.assists", 1) == 2) _car.PitLimiter = inZone;
                else if (_rc && _rc.Pit == PitPhase.None && j < 0) _car.PitLimiter = false;      // auto-off back on track
            }
        }
    }
}
