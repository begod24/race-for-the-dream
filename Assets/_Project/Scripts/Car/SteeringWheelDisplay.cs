using PitLaneDreams.Livery;
using PitLaneDreams.Race;
using UnityEngine;

namespace PitLaneDreams.Car
{
    /// <summary>
    /// The live steering-wheel dash: LCD (gear, speed, lap delta, battery, ERS mode, X-mode) and the 15-LED
    /// shift-light strip (green -> red -> blue, flashing at the shift point), plus paddle animation on shifts.
    /// </summary>
    public class SteeringWheelDisplay : MonoBehaviour
    {
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        const int LedCount = 15;
        const int ScreenW = 180, ScreenH = 108;

        public Renderer screen;
        public Renderer leds;
        public Transform paddleUp, paddleDown;

        CarController _car;
        LapTimer _timer;
        Texture2D _screenTex, _ledTex;
        Color32[] _px, _ledPx;
        MaterialPropertyBlock _block;
        float _paddleUpT, _paddleDownT, _flash;
        Quaternion _upRest, _downRest;

        static readonly Color32 Bg = new Color32(8, 10, 12, 255);
        static readonly Color32 Fg = new Color32(230, 232, 236, 255);
        static readonly Color32 Dim = new Color32(110, 118, 130, 255);
        static readonly Color32 Amber = new Color32(240, 196, 52, 255);
        static readonly Color32 Green = new Color32(60, 230, 110, 255);
        static readonly Color32 Red = new Color32(255, 50, 40, 255);
        static readonly Color32 Blue = new Color32(60, 130, 255, 255);
        static readonly Color32 Off = new Color32(20, 22, 26, 255);

        public void Init(CarController car, LapTimer timer, CarVisuals visuals)
        {
            _car = car;
            _timer = timer;
            screen = visuals.Find("SteeringWheel_Screen")?.GetComponent<Renderer>();
            leds = visuals.Find("SteeringWheel_LEDs")?.GetComponent<Renderer>();
            paddleUp = visuals.Find("Paddle_Up");
            paddleDown = visuals.Find("Paddle_Down");
            if (paddleUp) _upRest = paddleUp.localRotation;
            if (paddleDown) _downRest = paddleDown.localRotation;
            _screenTex = new Texture2D(ScreenW, ScreenH, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            _ledTex = new Texture2D(LedCount * 2 - 1, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            _px = new Color32[ScreenW * ScreenH];
            _ledPx = new Color32[LedCount * 2 - 1];
            _block = new MaterialPropertyBlock();
            Bind(screen, _screenTex);
            Bind(leds, _ledTex);
            car.OnGearChanged += g =>
            {
                if (g > _lastGear) _paddleUpT = 0.14f; else _paddleDownT = 0.14f;
                _lastGear = g;
            };
        }

        int _lastGear = 1;

        void Bind(Renderer r, Texture tex)
        {
            if (!r) return;
            r.GetPropertyBlock(_block);
            _block.SetTexture(BaseMap, tex);
            r.SetPropertyBlock(_block);
        }

        void Update() => Refresh();

        /// <summary>Per-frame refresh (also callable from editor tools).</summary>
        public void Refresh()
        {
            if (_car == null) return;
            _flash += Time.deltaTime;
            DrawLeds();
            DrawScreen();
            AnimatePaddles();
        }

        void DrawLeds()
        {
            float f = _car.ShiftLightFraction;
            bool shiftNow = _car.Rpm >= _car.shiftRpm;
            int lit = Mathf.Clamp(Mathf.FloorToInt(f * LedCount + 0.001f), 0, LedCount);
            bool blink = Mathf.Repeat(_flash, 0.12f) < 0.06f;
            for (int i = 0; i < _ledPx.Length; i++) _ledPx[i] = new Color32(0, 0, 0, 255);
            for (int i = 0; i < LedCount; i++)
            {
                Color32 col = i < 5 ? Green : i < 10 ? Red : Blue;
                bool on = shiftNow ? blink : i < lit;
                _ledPx[i * 2] = on ? (shiftNow ? Blue : col) : Off;
            }
            _ledTex.SetPixels32(_ledPx);
            _ledTex.Apply(false);
        }

        void DrawScreen()
        {
            for (int i = 0; i < _px.Length; i++) _px[i] = Bg;
            // gear: big, centre
            string gear = _car.GearLabel;
            Text(gear, 90 - PixelFont.MeasureWidth(gear, 7, 9) / 2, 16, 9, 7, _car.Rpm >= _car.shiftRpm ? Blue : Amber);
            // speed (left) and auto/manual flag
            Text($"{Mathf.RoundToInt(_car.SpeedKmh)}", 6, 10, 3, 7, Fg);
            Text("KMH", 6, 36, 2, 5, Dim);
            Text(_car.automatic ? "AUTO" : "MAN", 6, 50, 2, 5, _car.automatic ? Dim : Amber);
            // lap + delta (right)
            if (_timer != null)
            {
                Text($"L{Mathf.Min(_timer.Lap, _timer.TotalLaps)}", 138, 10, 3, 7, Fg);
                bool hasBest = !float.IsInfinity(_timer.BestLapTime);
                float delta = hasBest ? _timer.Delta : 0f;
                string ds = (delta >= 0 ? "+" : "-") + Mathf.Abs(delta).ToString("0.0");
                Text(ds, 126, 36, 2, 7, delta <= 0 ? Green : Red);
            }
            // ERS store in % (big, like the real dashes), deploy bar, mode; fuel margin; X-mode
            int ers = Mathf.RoundToInt(_car.Battery01 * 100);
            bool boost = _car.Boosting && Mathf.Repeat(_flash, 0.25f) < 0.16f;
            Text("ERS", 6, 66, 2, 5, Dim);
            Text($"{ers}%", 30, 62, 2, 7, _car.Battery01 < 0.15f ? Red : boost ? Amber : Blue);
            Rect(6, 84, 120, 10, Off);
            Rect(6, 84, Mathf.RoundToInt(120 * _car.Battery01), 10, boost ? Amber : Blue);
            Text(boost ? "BOOST" : _car.Ers.ToString().ToUpper(), 6, 97, 2, 5, boost ? Amber : Fg);
            var s = RaceSession.Instance;
            if (s != null && s.Player)
            {
                float fm = s.FuelMarginKg(s.Player);
                Text((fm >= 0 ? "F+" : "F") + fm.ToString("0.0"), 84, 97, 2, 5, fm < 0 ? Red : Dim);
            }
            if (_car.PitLimiter) Text("PIT", 138, 62, 2, 7, Blue);
            Rect(132, 80, 42, 22, _car.XMode ? Amber : _car.XModeAllowed ? new Color32(70, 60, 20, 255) : Off);
            Text("X", 147, 83, 3, 7, _car.XMode ? Bg : Dim);
            _screenTex.SetPixels32(_px);
            _screenTex.Apply(false);
        }

        void AnimatePaddles()
        {
            _paddleUpT -= Time.deltaTime;
            _paddleDownT -= Time.deltaTime;
            if (paddleUp) paddleUp.localRotation = _upRest * Quaternion.Euler(0f, _paddleUpT > 0 ? -14f : 0f, 0f);
            if (paddleDown) paddleDown.localRotation = _downRest * Quaternion.Euler(0f, _paddleDownT > 0 ? 14f : 0f, 0f);
        }

        // --- tiny drawing helpers (top-left origin)
        void Rect(int x, int y, int w, int h, Color32 c)
        {
            for (int yy = y; yy < y + h; yy++)
                for (int xx = x; xx < x + w; xx++)
                    Put(xx, yy, c);
        }

        void Put(int x, int y, Color32 c)
        {
            if (x < 0 || y < 0 || x >= ScreenW || y >= ScreenH) return;
            _px[(ScreenH - 1 - y) * ScreenW + x] = c;
        }

        void Text(string s, int x, int y, int scale, int font, Color32 c) => PixelFont.Draw(s, font, scale, (px, py) => Put(x + px, y + py, c));

        void OnDestroy()
        {
            if (_screenTex) Destroy(_screenTex);
            if (_ledTex) Destroy(_ledTex);
        }
    }
}
