using UnityEngine;
using UnityEngine.InputSystem;

namespace PitLaneDreams.Car
{
    /// <summary>Driver controls (keyboard + gamepad), built in code so no input asset is required.</summary>
    public class CarInput : MonoBehaviour
    {
        InputActionMap _map;
        InputAction _throttle, _brake, _steer, _shiftUp, _shiftDown, _auto, _xMode, _boost, _camera, _reset, _pause, _ers, _help, _lookBack, _limiter;

        public float Throttle => _throttle.ReadValue<float>();
        public float Brake => _brake.ReadValue<float>();
        public float Steer => _steer.ReadValue<float>();
        /// <summary>True when the steering value comes from a stick (analog) rather than keys.</summary>
        public bool SteerIsAnalog => _steer.activeControl != null && _steer.activeControl.device is Gamepad;
        public bool ToggleHelp => _help.WasPressedThisFrame();
        public bool ToggleLimiter => _limiter.WasPressedThisFrame();
        public bool LookBack => _lookBack.IsPressed();
        public bool ShiftUp => _shiftUp.WasPressedThisFrame();
        public bool ShiftDown => _shiftDown.WasPressedThisFrame();
        public bool ToggleAuto => _auto.WasPressedThisFrame();
        public bool ToggleXMode => _xMode.WasPressedThisFrame();
        public bool Boost => _boost.IsPressed();
        public bool CycleErs => _ers.WasPressedThisFrame();
        public bool CycleCamera => _camera.WasPressedThisFrame();
        public bool Reset => _reset.WasPressedThisFrame();
        public bool Pause => _pause.WasPressedThisFrame();

        void Awake()
        {
            _map = new InputActionMap("Driving");
            _throttle = Axis("Throttle", "<Keyboard>/w", "<Keyboard>/upArrow", "<Gamepad>/rightTrigger");
            _brake = Axis("Brake", "<Keyboard>/s", "<Keyboard>/downArrow", "<Gamepad>/leftTrigger");
            _steer = _map.AddAction("Steer", InputActionType.Value);
            _steer.AddCompositeBinding("1DAxis").With("Negative", "<Keyboard>/a").With("Positive", "<Keyboard>/d");
            _steer.AddCompositeBinding("1DAxis").With("Negative", "<Keyboard>/leftArrow").With("Positive", "<Keyboard>/rightArrow");
            _steer.AddBinding("<Gamepad>/leftStick/x");
            _shiftUp = Button("ShiftUp", "<Keyboard>/e", "<Gamepad>/rightShoulder");
            _shiftDown = Button("ShiftDown", "<Keyboard>/q", "<Gamepad>/leftShoulder");
            _auto = Button("AutoGearbox", "<Keyboard>/m", "<Gamepad>/leftStickPress");
            _xMode = Button("XMode", "<Keyboard>/x", "<Gamepad>/buttonNorth");
            _boost = Button("Overtake", "<Keyboard>/leftShift", "<Gamepad>/buttonSouth");
            _ers = Button("ErsMode", "<Keyboard>/f", "<Gamepad>/dpad/right");
            _camera = Button("Camera", "<Keyboard>/c", "<Gamepad>/select");
            _reset = Button("Reset", "<Keyboard>/r", "<Gamepad>/buttonWest");
            _pause = Button("Pause", "<Keyboard>/escape", "<Gamepad>/start");
            _help = Button("Help", "<Keyboard>/h");
            _limiter = Button("PitLimiter", "<Keyboard>/l", "<Gamepad>/dpad/down");
            _lookBack = Button("LookBack", "<Keyboard>/b", "<Gamepad>/rightStickPress");
            _map.Enable();
        }

        InputAction Axis(string name, params string[] bindings)
        {
            var a = _map.AddAction(name, InputActionType.Value);
            foreach (var b in bindings) a.AddBinding(b);
            return a;
        }

        InputAction Button(string name, params string[] bindings)
        {
            var a = _map.AddAction(name, InputActionType.Button);
            foreach (var b in bindings) a.AddBinding(b);
            return a;
        }

        void OnDestroy() => _map?.Dispose();
    }
}
