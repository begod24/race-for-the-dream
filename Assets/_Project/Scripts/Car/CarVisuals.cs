using UnityEngine;

namespace PitLaneDreams.Car
{
    public enum TyreCompound { Soft = 0, Medium = 1, Hard = 2, Inter = 3, Wet = 4 }

    /// <summary>
    /// Visual-only car rig: wheel spin/steer, active-aero flaps (Z-mode / X-mode), tyre compound swap,
    /// halo/driver visibility for the cockpit camera, and named sockets for pit-stop positions.
    /// Physics and race logic live elsewhere and drive this component.
    /// </summary>
    public class CarVisuals : MonoBehaviour
    {
        static readonly int BaseMapST = Shader.PropertyToID("_BaseMap_ST");
        // T_Tyres: 5 sidewall discs, 48 px apart on a 256 px sheet
        const float CompoundOffsetU = 48f / 256f;

        [Header("Wheels (FL, FR, RL, RR) — pivot at hub, spin on local X")]
        public Transform[] wheels = new Transform[4];
        public float wheelRadiusFront = 0.355f;
        public float wheelRadiusRear = 0.36f;
        public float maxSteerAngle = 22f;
        [Tooltip("Steering-wheel rotation (deg) at full input")]
        public float steeringWheelLock = 80f;
        [Tooltip("Steering column lean (deg) - must match STEER_TILT in ArtSource/tools/build_car.py")]
        public float steeringTilt = 24f;
        public float SteeringWheelTurn => _wheelTurn;

        [Header("Active aero (2026): Z-mode = flaps down, X-mode = flaps open")]
        public Transform frontFlaps;
        public Transform rearFlaps;
        public float frontXModeAngle = -12f;
        public float rearXModeAngle = -28f;
        public float aeroBlendSpeed = 6f;

        [Header("Cockpit")]
        public Transform halo;
        public Transform driver;
        public Transform steeringWheel;
        public Transform cockpitCamera;

        public TyreCompound Compound { get; private set; } = TyreCompound.Soft;
        public bool XMode { get; private set; }

        float _aeroBlend;
        float _spinAngle, _wheelTurn;
        Vector3 _steerAxis = Vector3.back;
        Quaternion _frontFlapsRest, _rearFlapsRest, _steerRest;
        Quaternion[] _wheelRest;
        Vector3[] _wheelRestPos;
        Transform _frontWing, _rearWing;
        Vector3 _frontWingPos, _rearWingPos;
        Quaternion _frontWingRot, _rearWingRot;
        float _dmgFront, _dmgRear;
        readonly bool[] _flat = new bool[4];
        MaterialPropertyBlock _block;

        void Reset() => AutoAssign();

        void Awake() => Setup();

        public void Setup()
        {
            if (wheels == null || wheels.Length < 4 || wheels[0] == null) AutoAssign();
            _wheelRest = new Quaternion[wheels.Length];
            _wheelRestPos = new Vector3[wheels.Length];
            for (int i = 0; i < wheels.Length; i++)
                if (wheels[i]) { _wheelRest[i] = wheels[i].localRotation; _wheelRestPos[i] = wheels[i].localPosition; }
            _frontWing = Find("Car_FrontWing");
            _rearWing = Find("Car_RearWing");
            if (_frontWing) { _frontWingPos = _frontWing.localPosition; _frontWingRot = _frontWing.localRotation; }
            if (_rearWing) { _rearWingPos = _rearWing.localPosition; _rearWingRot = _rearWing.localRotation; }
            if (frontFlaps) _frontFlapsRest = frontFlaps.localRotation;
            if (rearFlaps) _rearFlapsRest = rearFlaps.localRotation;
            if (steeringWheel)
            {
                _steerRest = steeringWheel.localRotation;
                // the column axis = the wheel face normal: the column leans back by steeringTilt (the mesh isn't
                // CPU-readable in a player / Play mode, so this is derived from the tilt instead of the LCD quad)
                float t = steeringTilt * Mathf.Deg2Rad;
                _steerAxis = new Vector3(0f, Mathf.Sin(t), -Mathf.Cos(t));
            }
        }

        [ContextMenu("Auto Assign Children")]
        public void AutoAssign()
        {
            wheels = new[] { Find("Wheel_FL"), Find("Wheel_FR"), Find("Wheel_RL"), Find("Wheel_RR") };
            frontFlaps = Find("FrontWing_Flaps");
            rearFlaps = Find("RearWing_Flaps");
            halo = Find("Car_Halo");
            driver = Find("Car_Driver");
            steeringWheel = Find("Car_SteeringWheel");
            cockpitCamera = Find("Socket_CockpitCam");
        }

        public Transform Find(string childName)
        {
            foreach (var t in GetComponentsInChildren<Transform>(true))
                if (t.name == childName) return t;
            return null;
        }

        /// <summary>Pit-stop / camera sockets exported from Blender (Socket_FrontJack, Socket_Crew_FL, ...).</summary>
        public Transform GetSocket(string socketName) => Find(socketName.StartsWith("Socket_") ? socketName : "Socket_" + socketName);

        /// <summary>Call every frame from the car controller.</summary>
        public void UpdateVisuals(float speedMs, float steer01, float dt) =>
            UpdateVisuals(speedMs, steer01, Mathf.Clamp(steer01, -1f, 1f) * maxSteerAngle, dt);

        /// <summary>Steering-wheel rotation follows the driver's input (so turning feels direct), road wheels the real angle.</summary>
        public void UpdateVisuals(float speedMs, float steer01, float wheelAngleDeg, float dt)
        {
            _spinAngle += speedMs / Mathf.Max(0.01f, wheelRadiusRear) * Mathf.Rad2Deg * dt;
            _spinAngle %= 360f;
            float steer = wheelAngleDeg;
            _wheelTurn = Mathf.Lerp(_wheelTurn, Mathf.Clamp(steer01, -1f, 1f) * steeringWheelLock + wheelAngleDeg * 0.4f, 1f - Mathf.Exp(-dt * 18f));
            for (int i = 0; i < wheels.Length; i++)
            {
                if (!wheels[i]) continue;
                var spin = Quaternion.Euler(_spinAngle, 0f, 0f);
                var yaw = i < 2 ? Quaternion.Euler(0f, steer, 0f) : Quaternion.identity;
                wheels[i].localRotation = yaw * _wheelRest[i] * spin;
                wheels[i].localPosition = _wheelRestPos[i] + (_flat[i] ? Vector3.down * 0.075f : Vector3.zero);   // flat tyre: on the rim
            }
            if (steeringWheel)
            {
                // turn about the leaned column (the wheel's face normal toward the driver, in car space)
                steeringWheel.localRotation = Quaternion.AngleAxis(Mathf.Clamp(_wheelTurn, -150f, 150f), _steerAxis) * _steerRest;
            }

            _aeroBlend = Mathf.MoveTowards(_aeroBlend, XMode ? 1f : 0f, aeroBlendSpeed * dt);
            // damaged flaps sag and twist (and are gone when the wing is wrecked)
            float df = Mathf.Max(0f, _dmgFront - 0.2f), dr = Mathf.Max(0f, _dmgRear - 0.2f);
            if (frontFlaps)
            {
                frontFlaps.localRotation = _frontFlapsRest * Quaternion.Euler(frontXModeAngle * _aeroBlend + df * 34f, df * 12f, df * 20f);
                frontFlaps.gameObject.SetActive(_dmgFront < 0.85f);
            }
            if (rearFlaps)
            {
                rearFlaps.localRotation = _rearFlapsRest * Quaternion.Euler(rearXModeAngle * _aeroBlend + dr * 45f, 0f, -dr * 24f);
                rearFlaps.gameObject.SetActive(_dmgRear < 0.85f);
            }
        }

        /// <summary>Show the car's damage: bent / missing wing elements, flat tyres sitting on the rim.</summary>
        public void SetDamage(CarController car)
        {
            _dmgFront = car.FrontWingDamage;
            _dmgRear = car.RearWingDamage;
            for (int i = 0; i < 4; i++) _flat[i] = car.Punctured[i];
            // the main planes tilt about their mounts (nose tip / crash structure)
            Bend(_frontWing, _frontWingPos, _frontWingRot, new Vector3(0f, 0.3f, 2.2f), Mathf.Max(0f, _dmgFront - 0.35f) * new Vector3(16f, 0f, 12f));
            Bend(_rearWing, _rearWingPos, _rearWingRot, new Vector3(0f, 0.35f, -2.0f), Mathf.Max(0f, _dmgRear - 0.35f) * new Vector3(-16f, 0f, -14f));
            if (!Application.isPlaying) UpdateVisuals(0f, 0f, 0f, 0f);
        }

        static void Bend(Transform t, Vector3 restPos, Quaternion restRot, Vector3 pivot, Vector3 euler)
        {
            if (!t) return;
            var r = Quaternion.Euler(euler);
            t.localRotation = r * restRot;
            t.localPosition = pivot + r * (restPos - pivot);
        }

        public void SetAeroMode(bool xMode) => XMode = xMode;

        public void SetCompound(TyreCompound compound)
        {
            Compound = compound;
            _block ??= new MaterialPropertyBlock();
            foreach (var w in wheels)
            {
                if (!w) continue;
                var r = w.GetComponent<Renderer>();
                if (!r) continue;
                r.GetPropertyBlock(_block);
                _block.SetVector(BaseMapST, new Vector4(1f, 1f, CompoundOffsetU * (int)compound, 0f));
                r.SetPropertyBlock(_block);
            }
        }

        /// <summary>Hide halo/driver for the cockpit camera (player option, like the halo toggle in F1 games).</summary>
        public void SetCockpitView(bool cockpit, bool showHalo)
        {
            if (driver) driver.gameObject.SetActive(!cockpit);
            if (halo) halo.gameObject.SetActive(!cockpit || showHalo);
        }
    }
}
