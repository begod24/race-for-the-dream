using System.Collections.Generic;
using PitLaneDreams.Race;
using UnityEngine;

namespace PitLaneDreams.Car
{
    /// <summary>Chase, far chase, cockpit (wheel + halo), above-cockpit (no halo in view), top T-cam.</summary>
    public enum CameraView { Chase, ChaseFar, Cockpit, AboveCockpit, TCam }

    /// <summary>Who the camera is serving: the driver's views, the crew's TV feed, or the pit-box camera.</summary>
    public enum RigMode { Driver, TV, Pit }

    /// <summary>
    /// Player camera. Driver views move with the car like a real head/helmet cam: g-force lean, braking dip,
    /// kerb and speed buzz, a small look into the corner. Chase views lag on yaw and widen with speed.
    /// Crew screens use a broadcast-style TV camera or the fixed pit-box camera inside a viewport.
    /// </summary>
    public class CarCameraRig : MonoBehaviour
    {
        public Transform target;
        public CarVisuals visuals;
        public CameraView view = CameraView.Chase;
        public RigMode mode = RigMode.Driver;
        public bool showHaloInCockpit = true;
        public bool lookBack;

        [Header("Cockpit")]
        public Vector3 eyeOffset = new Vector3(0f, -0.02f, -0.02f);   // F1-game cockpit cam: just above the cockpit sides
        public float cockpitPitch = 4f;
        public float cockpitFov = 72f;

        Camera _cam;
        Transform _cockpit;
        CarController _car;
        RaceCar _rc;
        Vector3 _vel, _headPos, _headVel;
        float _yawLag, _fov, _look;
        float _shake, _shakeScale = 1f;
        readonly List<Vector3> _tvSpots = new List<Vector3>();
        int _tv = -1;

        public Camera Camera => _cam ? _cam : _cam = GetComponent<Camera>();

        public void Attach(Transform car, CarVisuals v)
        {
            target = car;
            visuals = v;
            _car = car.GetComponent<CarController>();
            _rc = car.GetComponent<RaceCar>();
            _cockpit = v ? v.GetSocket("CockpitCam") : null;
            showHaloInCockpit = PlayerPrefs.GetInt("pld.haloCockpit", 1) == 1;
            cockpitFov = PlayerPrefs.GetInt("pld.cockpitFov", 72);
            _shakeScale = PlayerPrefs.GetInt("pld.shake", 1) == 1 ? 1f : 0f;
            view = (CameraView)PlayerPrefs.GetInt("pld.cameraView", 0);
            Apply();
        }

        void Awake() => Setup();
        public void Setup() => _cam = GetComponent<Camera>();

        public void Cycle()
        {
            view = (CameraView)(((int)view + 1) % 5);
            PlayerPrefs.SetInt("pld.cameraView", (int)view);
            Apply();
        }

        public bool IsCockpit => mode == RigMode.Driver && view == CameraView.Cockpit;

        public void SetMode(RigMode m, Rect viewport)
        {
            if (mode != m) _tv = -1;
            mode = m;
            Camera.rect = viewport;
            Apply();
        }

        public void Apply()
        {
            if (!Camera) return;
            bool driverCam = mode == RigMode.Driver;
            bool cockpit = driverCam && view == CameraView.Cockpit, above = driverCam && view == CameraView.AboveCockpit;
            // cockpit: driver's eyes, wheel + halo + arms visible; above-cockpit: raised over the halo, halo hidden
            if (visuals) visuals.SetCockpitView(cockpit || above, cockpit && showHaloInCockpit);
            _fov = cockpit ? cockpitFov : above ? 68f : view == CameraView.TCam ? 64f : 58f;
            if (!driverCam) _fov = 30f;
            _cam.fieldOfView = _fov;
            _cam.nearClipPlane = cockpit || above ? 0.03f : 0.1f;
            _cam.farClipPlane = 3000f;
        }

        void LateUpdate() => Step();

        public void Step()
        {
            if (!target) return;
            float dt = Mathf.Max(1e-4f, Time.deltaTime);
            float speed = _car ? _car.SpeedMs : 0f;
            float latG = _car ? _car.LateralG : 0f, lonG = _car ? _car.LongitudinalG : 0f;
            // buzz: kerbs, grass and very high speed
            float buzzTarget = _car ? (_car.OnKerb ? 0.9f : 0f) + (_car.OffTrack ? 0.7f : 0f) + Mathf.InverseLerp(60f, 95f, speed) * 0.25f : 0f;
            _shake = Mathf.Lerp(_shake, buzzTarget * _shakeScale, 1f - Mathf.Exp(-dt * 10f));
            float t = Time.time;
            Vector3 buzz = new Vector3(Mathf.PerlinNoise(t * 31f, 0.3f) - 0.5f, Mathf.PerlinNoise(0.7f, t * 29f) - 0.5f, 0f) * _shake;

            if (mode == RigMode.Pit && _rc && _rc.Box) { PitCam(dt); return; }
            if (mode == RigMode.TV) { TvCam(dt); return; }
            if (lookBack)
            {
                var p = target.position + target.forward * 3.6f + Vector3.up * 1.35f;
                transform.SetPositionAndRotation(p, Quaternion.LookRotation(target.position - target.forward * 12f - p));
                return;
            }

            switch (view)
            {
                case CameraView.Cockpit when _cockpit:
                case CameraView.AboveCockpit when _cockpit:
                {
                    bool above = view == CameraView.AboveCockpit;
                    // head on a spring: pushed sideways in corners, forward under braking, up/down over bumps
                    var headTarget = new Vector3(-latG * 0.011f, 0f, -lonG * 0.008f);
                    _headPos = Vector3.SmoothDamp(_headPos, headTarget, ref _headVel, 0.09f);
                    var basePos = above ? _cockpit.localPosition + new Vector3(0f, 0.26f, 0.05f) : _cockpit.localPosition + eyeOffset;
                    var local = basePos + _headPos + buzz * 0.0035f;
                    var pos = _cockpit.parent ? _cockpit.parent.TransformPoint(local) : target.TransformPoint(local);
                    // look slightly into the corner, lean with the g-force
                    _look = Mathf.Lerp(_look, _car ? _car.SteerAngle * 0.45f : 0f, 1f - Mathf.Exp(-dt * 5f));
                    var rot = target.rotation * Quaternion.Euler((above ? 2f : cockpitPitch) + lonG * -0.9f + buzz.y * 0.5f,
                                                                  _look + buzz.x * 0.4f, latG * 1.4f);
                    transform.SetPositionAndRotation(pos, rot);
                    _cam.fieldOfView = Mathf.Lerp(_cam.fieldOfView, _fov + Mathf.InverseLerp(40f, 90f, speed) * 2.5f, dt * 3f);
                    break;
                }
                case CameraView.TCam:
                {
                    var pos = target.TransformPoint(new Vector3(0f, 1.12f, -0.30f)) + target.TransformVector(buzz * 0.006f);
                    var fwd = Vector3.ProjectOnPlane(target.forward, Vector3.up).normalized;
                    transform.SetPositionAndRotation(pos, Quaternion.LookRotation(fwd, Vector3.up) * Quaternion.Euler(4f, 0f, latG * 0.6f));
                    _cam.fieldOfView = Mathf.Lerp(_cam.fieldOfView, _fov + Mathf.InverseLerp(40f, 90f, speed) * 4f, dt * 3f);
                    break;
                }
                default:
                {
                    bool far = view == CameraView.ChaseFar;
                    float dist = far ? 8.5f : 5.4f;
                    float height = far ? 2.5f : 1.55f;
                    // yaw lags behind the car so it visibly rotates in corners
                    float carYaw = target.eulerAngles.y;
                    _yawLag = Mathf.LerpAngle(_yawLag, carYaw, 1f - Mathf.Exp(-dt * (far ? 5f : 7f)));
                    var rotYaw = Quaternion.Euler(0f, _yawLag, 0f);
                    var desired = target.position + rotYaw * new Vector3(0f, height, -dist - Mathf.InverseLerp(20f, 90f, speed) * 0.8f);
                    transform.position = Vector3.SmoothDamp(transform.position, desired, ref _vel, 0.05f) + buzz * 0.02f;
                    var look = target.position + rotYaw * new Vector3(0f, 0.65f, 6f);
                    transform.rotation = Quaternion.LookRotation(look - transform.position) * Quaternion.Euler(0f, 0f, -latG * 0.8f);
                    _cam.fieldOfView = Mathf.Lerp(_cam.fieldOfView, _fov + Mathf.InverseLerp(20f, 90f, speed) * 9f, dt * 2.5f);
                    break;
                }
            }
        }

        // ---------------------------------------------------------------- crew cameras
        void TvCam(float dt)
        {
            var timer = target.GetComponent<LapTimer>();
            if (timer == null || timer.Track == null) return;
            var track = timer.Track;
            if (_tvSpots.Count == 0)
            {
                // a camera tower every ~280 m, alternating sides, outside the run-off
                int step = Mathf.Max(1, Mathf.RoundToInt(280f / track.SampleSpacing));
                for (int i = 0, k = 0; i < track.Count; i += step, k++)
                {
                    bool right = k % 2 == 0;
                    float side = (track.HalfWidth(i, right) + 16f) * (right ? 1f : -1f);
                    _tvSpots.Add(track.Points[i] + track.Right(i) * side + Vector3.up * 7f);
                }
            }
            int idx = Mathf.Max(0, timer.Index);
            int step2 = Mathf.Max(1, Mathf.RoundToInt(280f / track.SampleSpacing));
            int want = (Mathf.FloorToInt((idx + step2 * 0.65f) / step2)) % _tvSpots.Count;
            if (want != _tv)
            {
                _tv = want;
                transform.position = _tvSpots[_tv];
                transform.LookAt(target.position + Vector3.up * 0.5f);
            }
            var aim = Quaternion.LookRotation(target.position + target.forward * 2f + Vector3.up * 0.5f - transform.position);
            transform.rotation = Quaternion.Slerp(transform.rotation, aim, 1f - Mathf.Exp(-dt * 8f));
            float d = Vector3.Distance(transform.position, target.position);
            float fov = Mathf.Clamp(2f * Mathf.Atan(5.5f / d) * Mathf.Rad2Deg, 6f, 55f);
            _cam.fieldOfView = Mathf.Lerp(_cam.fieldOfView, fov, 1f - Mathf.Exp(-dt * 4f));
        }

        void PitCam(float dt)
        {
            var box = _rc.BoxPose();
            var right = box.rotation * Vector3.right;
            var fwd = box.rotation * Vector3.forward;
            var pos = box.position - right * 6.5f - fwd * 4.5f + Vector3.up * 3.4f;
            var look = box.position + Vector3.up * 0.4f + fwd * 0.3f;
            transform.position = Vector3.Lerp(transform.position, pos, 1f - Mathf.Exp(-dt * 6f));
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(look - transform.position), 1f - Mathf.Exp(-dt * 6f));
            _cam.fieldOfView = Mathf.Lerp(_cam.fieldOfView, 52f, dt * 4f);
        }
    }
}
