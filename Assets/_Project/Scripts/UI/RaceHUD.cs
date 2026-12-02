using System.Collections.Generic;
using PitLaneDreams.Car;
using PitLaneDreams.Race;
using UnityEngine;
using UnityEngine.UI;

namespace PitLaneDreams.UI
{
    /// <summary>
    /// Driver HUD in the pit-wall pixel style: position + timing tower, lap timing with live delta and sector
    /// chips, crew radio banner, start lights, X-mode + minimap + weather, power unit (battery, ERS, ICE/ERS
    /// output, fuel), the dash (shift LEDs, speed, gear; hidden in the cockpit where the wheel shows it) and tyres.
    /// </summary>
    public class RaceHUD : MonoBehaviour
    {
        const int Leds = 15, TowerRows = 5;

        CarController _car;
        LapTimer _timer;
        RaceCar _rc;
        RaceSession _session;
        CarCameraRig _rig;
        RectTransform _root, _dash, _radio, _lights, _results;

        PText _pos, _lap, _of, _time, _delta, _last, _best, _speed, _gear, _gearbox, _ers, _xState, _battPct, _penalty;
        PText _message, _radioFrom, _radioText, _weather, _tyreTitle, _tyreAge, _wear, _help, _pitTimer;
        PText[] _sectorText = new PText[3];
        Image[] _sectorChip = new Image[3];
        Image[] _leds = new Image[Leds];
        Image[] _batt;
        Image _ersChip, _xBox, _iceBar, _ersBar, _wing, _rearWing, _spine, _radioIcon, _limiter, _boost, _pitBanner;
        PText _damageTxt;
        PText _pitBannerTxt, _fuelTxt;
        Image[] _tyres = new Image[4];
        PText[] _tyreText = new PText[4];
        RectTransform _compound;
        Ring[] _lightRings = new Ring[5];
        readonly List<(Image bg, Image bar, PText pos, PText tag, PText gap)> _tower = new List<(Image, Image, PText, PText, PText)>();
        readonly List<PText> _resultRows = new List<PText>();
        float _messageUntil, _radioUntil, _radioSlide, _helpUntil;
        string _lastRadio;

        public void Init(CarController car, LapTimer timer, CarCameraRig rig)
        {
            _car = car;
            _timer = timer;
            _rig = rig;
            _rc = car.GetComponent<RaceCar>();
            _session = RaceSession.Instance;
            var canvas = UIKit.CreateCanvas("RaceHUD", 10).transform;
            _root = UIKit.Stretch(canvas, "HUD");
            Build(_root);
            timer.OnLapCompleted += t => Flash(t <= timer.BestLapTime + 0.0001f ? $"PERSONAL BEST  {LapTimer.FormatTime(t)}" : $"LAP  {LapTimer.FormatTime(t)}", 3f, t <= timer.BestLapTime + 0.0001f ? UIKit.Purple : UIKit.TextCol);
            timer.OnTrackLimits += () => Flash($"TRACK LIMITS  {timer.TrackLimitWarnings}/3", 2.5f, UIKit.Amber);
            if (_session != null) _session.OnLightsOut += () => Flash("GO GO GO!", 1.6f, UIKit.Green);
            _helpUntil = Time.unscaledTime + 14f;
        }

        public void SetVisible(bool on) => _root.gameObject.SetActive(on);

        void Build(Transform c)
        {
            var tl = UIKit.TL;
            // ------------------------------------------------ position
            UIKit.Box(c, "PosPanel", tl, new Vector2(24, -24), new Vector2(340, 112), UIKit.Panel, UIKit.Amber);
            _pos = UIKit.Label(c, "Pos", "P1", 12, UIKit.TextCol, TextAnchor.UpperLeft, tl, new Vector2(42, -40), new Vector2(160, 90));
            UIKit.Label(c, "LapLbl", "LAP", 2, UIKit.Dim, TextAnchor.UpperLeft, tl, new Vector2(196, -42), new Vector2(80, 20));
            _lap = UIKit.Label(c, "Lap", "1/12", 5, UIKit.TextCol, TextAnchor.UpperLeft, tl, new Vector2(196, -62), new Vector2(160, 40));
            _of = UIKit.Label(c, "Of", "OF 8", 2, UIKit.Dim, TextAnchor.UpperLeft, tl, new Vector2(198, -106), new Vector2(80, 20));

            // ------------------------------------------------ tower
            UIKit.Box(c, "Tower", tl, new Vector2(24, -144), new Vector2(340, TowerRows * 40 + 16), UIKit.Panel);
            for (int i = 0; i < TowerRows; i++)
            {
                float y = -152 - i * 40;
                var bg = UIKit.Fill(c, $"Row{i}", tl, new Vector2(32, y), new Vector2(324, 36), new Color(0, 0, 0, 0));
                var bar = UIKit.Fill(c, $"RowBar{i}", tl, new Vector2(76, y - 6), new Vector2(7, 24), Color.white);
                var pos = UIKit.Label(c, $"RowPos{i}", "1", 3, UIKit.Dim, TextAnchor.MiddleRight, tl, new Vector2(36, y), new Vector2(32, 36));
                var tag = UIKit.Label(c, $"RowTag{i}", "DRM", 3, UIKit.TextCol, TextAnchor.MiddleLeft, tl, new Vector2(94, y), new Vector2(120, 36));
                var gap = UIKit.Label(c, $"RowGap{i}", "LEAD", 3, UIKit.TextCol, TextAnchor.MiddleRight, tl, new Vector2(196, y), new Vector2(150, 36));
                _tower.Add((bg, bar, pos, tag, gap));
            }

            // ------------------------------------------------ lap timing
            float ty = -144 - (TowerRows * 40 + 16) - 8;
            UIKit.Box(c, "TimePanel", tl, new Vector2(24, ty), new Vector2(340, 176), UIKit.Panel);
            _time = UIKit.Label(c, "Time", "0:00.000", 5, UIKit.TextCol, TextAnchor.UpperLeft, tl, new Vector2(42, ty - 16), new Vector2(240, 40));
            _delta = UIKit.Label(c, "Delta", "", 3, UIKit.Green, TextAnchor.UpperRight, tl, new Vector2(222, ty - 22), new Vector2(124, 30));
            _last = UIKit.Label(c, "Last", "LAST -:--.---", 2, UIKit.Dim, TextAnchor.UpperLeft, tl, new Vector2(42, ty - 66), new Vector2(300, 20));
            _best = UIKit.Label(c, "Best", "BEST -:--.---", 2, UIKit.Purple, TextAnchor.UpperLeft, tl, new Vector2(42, ty - 92), new Vector2(300, 20));
            for (int i = 0; i < 3; i++)
            {
                _sectorChip[i] = UIKit.Fill(c, $"S{i}", tl, new Vector2(42 + i * 102, ty - 124), new Vector2(96, 34), UIKit.Panel2);
                _sectorText[i] = UIKit.Label(c, $"ST{i}", $"S{i + 1}", 2, UIKit.TextCol, TextAnchor.MiddleCenter, tl, new Vector2(42 + i * 102, ty - 124), new Vector2(96, 34));
            }

            // ------------------------------------------------ radio banner + start lights
            _radio = UIKit.Rect(c, "Radio", UIKit.TC, new Vector2(0, -24), new Vector2(820, 88));
            UIKit.Box(_radio, "Bg", UIKit.TL, Vector2.zero, new Vector2(820, 88), UIKit.Panel, UIKit.Amber);
            _radioIcon = UIKit.Fill(_radio, "Icon", UIKit.TL, new Vector2(18, -26), new Vector2(40, 40), UIKit.Amber);
            UIKit.Label(_radio, "IconGlyph", "R", 3, UIKit.Ink, TextAnchor.MiddleCenter, UIKit.TL, new Vector2(18, -26), new Vector2(40, 40)).shadow = false;
            _radioFrom = UIKit.Label(_radio, "From", "STRATEGIST", 2, UIKit.Amber, TextAnchor.UpperLeft, UIKit.TL, new Vector2(76, -16), new Vector2(400, 20));
            _radioText = UIKit.Label(_radio, "Text", "", 4, UIKit.TextCol, TextAnchor.UpperLeft, UIKit.TL, new Vector2(76, -40), new Vector2(730, 36));

            _lights = UIKit.Rect(c, "Lights", UIKit.TC, new Vector2(0, -130), new Vector2(460, 110));
            UIKit.Box(_lights, "Bg", UIKit.TL, Vector2.zero, new Vector2(460, 110), UIKit.Panel, UIKit.Red);
            for (int i = 0; i < 5; i++)
            {
                var r = UIKit.Rect(_lights, $"L{i}", UIKit.TL, new Vector2(30 + i * 82, -24), new Vector2(68, 68));
                _lightRings[i] = r.gameObject.AddComponent<Ring>();
                _lightRings[i].raycastTarget = false;
            }

            // ------------------------------------------------ X-mode, map, weather (top right)
            var tr = UIKit.TR;
            UIKit.Box(c, "XPanel", tr, new Vector2(-24, -24), new Vector2(320, 84), UIKit.Panel);
            _xBox = UIKit.Fill(c, "XBox", tr, new Vector2(-260, -34), new Vector2(64, 64), UIKit.Panel2);
            UIKit.Label(c, "XGlyph", "X", 6, UIKit.Ink, TextAnchor.MiddleCenter, tr, new Vector2(-260, -34), new Vector2(64, 64)).shadow = false;
            UIKit.Label(c, "XLbl", "MODE", 3, UIKit.Dim, TextAnchor.UpperLeft, tr, new Vector2(-48, -36), new Vector2(190, 26));
            _xState = UIKit.Label(c, "XState", "--", 3, UIKit.Dim, TextAnchor.UpperLeft, tr, new Vector2(-48, -66), new Vector2(190, 26));
            UIKit.Box(c, "MapPanel", tr, new Vector2(-24, -116), new Vector2(320, 300), UIKit.Panel);
            var map = UIKit.Rect(c, "Map", tr, new Vector2(-24, -116), new Vector2(320, 300)).gameObject.AddComponent<Minimap>();
            map.track = _timer.Track;
            map.lineWidth = 4f;
            map.dotSize = 11f;
            UIKit.Box(c, "WeatherPanel", tr, new Vector2(-24, -424), new Vector2(320, 52), UIKit.Panel);
            _weather = UIKit.Label(c, "Weather", "DRY", 3, UIKit.TextCol, TextAnchor.MiddleLeft, tr, new Vector2(-52, -424), new Vector2(276, 52));

            // ------------------------------------------------ ERS (bottom left): the boost energy, in %
            var bl = UIKit.BL;
            UIKit.Box(c, "PowerPanel", bl, new Vector2(24, 24), new Vector2(460, 196), UIKit.Panel, UIKit.Blue);
            UIKit.Label(c, "ErsLbl", "ERS", 3, UIKit.Dim, TextAnchor.UpperLeft, bl, new Vector2(42, 176), new Vector2(90, 26));
            _fuelTxt = UIKit.Label(c, "Fuel", "", 2, UIKit.Dim, TextAnchor.UpperRight, bl, new Vector2(200, 178), new Vector2(266, 22));
            _battPct = UIKit.Label(c, "ErsPct", "60%", 8, UIKit.TextCol, TextAnchor.UpperLeft, bl, new Vector2(42, 114), new Vector2(240, 60));
            _boost = UIKit.Fill(c, "Boost", bl, new Vector2(300, 140), new Vector2(166, 40), UIKit.Amber);
            UIKit.Label(_boost.transform, "BoostTxt", "BOOST", 3, UIKit.Ink, TextAnchor.MiddleCenter, UIKit.MC, Vector2.zero, new Vector2(166, 40)).shadow = false;
            _batt = UIKit.Segments(c, "Batt", bl, new Vector2(42, 88), new Vector2(424, 20), 10, 4);
            _ersChip = UIKit.Fill(c, "ErsChip", bl, new Vector2(42, 40), new Vector2(200, 36), UIKit.Blue);
            _ers = UIKit.Label(c, "Ers", "BALANCED", 3, UIKit.Ink, TextAnchor.MiddleCenter, bl, new Vector2(42, 40), new Vector2(200, 36));
            _ers.shadow = false;
            UIKit.Label(c, "DeployLbl", "DEPLOY", 2, UIKit.Dim, TextAnchor.MiddleLeft, bl, new Vector2(256, 58), new Vector2(100, 18));
            _ersBar = UIKit.Bar(c, "ErsKw", bl, new Vector2(256, 40), new Vector2(210, 12), UIKit.Blue);
            UIKit.Label(c, "IceLbl", "ICE", 2, UIKit.Dim, TextAnchor.MiddleLeft, bl, new Vector2(256, 22), new Vector2(60, 16));
            _iceBar = UIKit.Bar(c, "Ice", bl, new Vector2(300, 26), new Vector2(166, 8), UIKit.Amber);
            _help = UIKit.Label(c, "Help", "E FIRST GEAR!  E/Q SHIFT R-N-1..8  M AUTO\nW/S DRIVE  A/D STEER  SHIFT ERS BOOST  F ERS MODE\nX X-MODE  L PIT LIMITER  C CAMERA  B LOOK BACK\nR RESET  H HELP  TAB CREW  ESC PAUSE",
                                2, UIKit.Dim, TextAnchor.LowerLeft, bl, new Vector2(26, 232), new Vector2(700, 104));

            // ------------------------------------------------ dash (bottom centre)
            var bc = UIKit.BC;
            _dash = UIKit.Rect(c, "Dash", bc, new Vector2(0, 24), new Vector2(500, 210));
            for (int i = 0; i < Leds; i++)
                _leds[i] = UIKit.Fill(_dash, $"Led{i}", UIKit.BL, new Vector2(16 + i * 31.5f, 178), new Vector2(26, 16), UIKit.Panel2);
            UIKit.Box(_dash, "SpeedPanel", UIKit.BL, Vector2.zero, new Vector2(500, 170), UIKit.Panel);
            _speed = UIKit.Label(_dash, "Speed", "0", 12, UIKit.TextCol, TextAnchor.MiddleRight, UIKit.BL, new Vector2(20, 36), new Vector2(320, 100));
            UIKit.Label(_dash, "Kmh", "KMH", 2, UIKit.Dim, TextAnchor.LowerLeft, UIKit.BL, new Vector2(24, 16), new Vector2(100, 20));
            _limiter = UIKit.Fill(_dash, "Limiter", UIKit.BL, new Vector2(120, 12), new Vector2(180, 26), UIKit.Blue);
            UIKit.Label(_limiter.transform, "LimTxt", "LIMITER", 2, UIKit.Ink, TextAnchor.MiddleCenter, UIKit.MC, Vector2.zero, new Vector2(180, 26)).shadow = false;
            UIKit.Fill(_dash, "GearBox", UIKit.BL, new Vector2(356, 14), new Vector2(128, 142), UIKit.Panel2);
            _gear = UIKit.Label(_dash, "Gear", "1", 14, UIKit.Amber, TextAnchor.MiddleCenter, UIKit.BL, new Vector2(356, 34), new Vector2(128, 120));
            _gearbox = UIKit.Label(_dash, "Gearbox", "AUTO", 2, UIKit.Dim, TextAnchor.LowerCenter, UIKit.BL, new Vector2(356, 18), new Vector2(128, 20));

            // ------------------------------------------------ tyres + car damage (bottom right)
            var br = UIKit.BR;
            UIKit.Box(c, "TyrePanel", br, new Vector2(-24, 24), new Vector2(340, 290), UIKit.Panel);
            _tyreTitle = UIKit.Label(c, "TyreLbl", "TYRES", 3, UIKit.Dim, TextAnchor.UpperLeft, br, new Vector2(-226, 272), new Vector2(120, 26));
            _compound = UIKit.TyreIcon(c, "Compound", br, new Vector2(-40, 266), 40, TyreCompound.Soft);
            _tyreAge = UIKit.Label(c, "TyreAge", "L0", 2, UIKit.Dim, TextAnchor.MiddleRight, br, new Vector2(-90, 272), new Vector2(80, 26));
            _wing = UIKit.Fill(c, "Wing", br, new Vector2(-114, 226), new Vector2(150, 12), UIKit.Green);
            _spine = UIKit.Fill(c, "Spine", br, new Vector2(-172, 92), new Vector2(34, 124), UIKit.Panel2);
            _rearWing = UIKit.Fill(c, "RearWing", br, new Vector2(-134, 72), new Vector2(110, 12), UIKit.Green);
            _damageTxt = UIKit.Label(c, "Damage", "", 2, UIKit.Red, TextAnchor.LowerRight, br, new Vector2(-40, 30), new Vector2(300, 20));
            var corners = new[] { new Vector2(-226, 156), new Vector2(-110, 156), new Vector2(-226, 90), new Vector2(-110, 90) };
            for (int i = 0; i < 4; i++)
            {
                _tyres[i] = UIKit.Fill(c, $"Tyre{i}", br, corners[i], new Vector2(42, 60), UIKit.Green);
                bool left = i % 2 == 0;
                _tyreText[i] = UIKit.Label(c, $"TyreT{i}", "100", 2, UIKit.TextCol, left ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft, br,
                                           corners[i] + new Vector2(left ? -48 : 76, 0), new Vector2(70, 60));
            }
            _wear = UIKit.Label(c, "Wear", "WEAR 0%", 2, UIKit.Dim, TextAnchor.LowerLeft, br, new Vector2(-150, 50), new Vector2(200, 20));

            // ------------------------------------------------ pit limiter banner (above the dash)
            _pitBanner = UIKit.Fill(c, "PitBanner", UIKit.BC, new Vector2(0, 250), new Vector2(500, 52), UIKit.Blue);
            _pitBannerTxt = UIKit.Label(_pitBanner.transform, "Txt", "PIT LIMITER 50", 4, UIKit.Ink, TextAnchor.MiddleCenter, UIKit.MC, Vector2.zero, new Vector2(500, 52));
            _pitBannerTxt.shadow = false;
            _penalty = UIKit.Label(c, "Penalty", "", 3, UIKit.Red, TextAnchor.UpperLeft, UIKit.TL, new Vector2(270, -104), new Vector2(90, 24));

            // ------------------------------------------------ centre messages, pit timer, results
            _message = UIKit.Label(c, "Message", "", 5, UIKit.Amber, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.70f), Vector2.zero, new Vector2(1400, 60));
            _pitTimer = UIKit.Label(c, "PitTimer", "", 7, UIKit.TextCol, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.58f), Vector2.zero, new Vector2(800, 80));

            _results = UIKit.Rect(c, "Results", UIKit.MC, Vector2.zero, new Vector2(700, 520));
            UIKit.Box(_results, "Bg", UIKit.TL, Vector2.zero, new Vector2(700, 520), UIKit.Panel, UIKit.Amber);
            UIKit.Label(_results, "Title", "CLASSIFICATION", 4, UIKit.TextCol, TextAnchor.UpperCenter, UIKit.TC, new Vector2(0, -24), new Vector2(680, 40));
            for (int i = 0; i < 10; i++)
                _resultRows.Add(UIKit.Label(_results, $"R{i}", "", 3, UIKit.TextCol, TextAnchor.UpperLeft, UIKit.TL, new Vector2(48, -86 - i * 40), new Vector2(620, 30)));
            _results.gameObject.SetActive(false);
        }

        public static Color DamageColor(float d) => d > 0.4f ? UIKit.Red : d > 0.1f ? UIKit.Amber : UIKit.Green;

        public void Flash(string msg, float seconds = 3f, Color? color = null)
        {
            _message.text = msg;
            _message.color = color ?? UIKit.Amber;
            _messageUntil = Time.unscaledTime + seconds;
        }

        void Update() => Refresh();

        /// <summary>Per-frame refresh (also callable from editor tools).</summary>
        public void Refresh()
        {
            if (_car == null) return;
            var input = _car.GetComponent<CarInput>();
            if (input && input.ToggleHelp) _helpUntil = Time.unscaledTime < _helpUntil ? 0f : Time.unscaledTime + 30f;
            _help.color = new Color(UIKit.Dim.r, UIKit.Dim.g, UIKit.Dim.b, Mathf.Clamp01(_helpUntil - Time.unscaledTime));

            // ------------------------------------------------ dash
            _dash.gameObject.SetActive(!(_rig && _rig.IsCockpit));
            _speed.text = Mathf.RoundToInt(_car.SpeedKmh).ToString();
            _speed.color = _car.PitLimiter ? UIKit.Blue : UIKit.TextCol;
            _limiter.gameObject.SetActive(false);
            bool shift = _car.Rpm >= _car.shiftRpm, blink = Mathf.Repeat(Time.time, 0.12f) < 0.06f;
            _gear.text = _car.GearLabel;
            _gear.color = _car.Gear < 1 ? (_car.Neutral && Mathf.Repeat(Time.time, 0.8f) < 0.4f ? UIKit.Red : UIKit.TextCol) : shift ? UIKit.Blue : UIKit.Amber;
            _gearbox.text = _car.automatic ? "AUTO" : "MANUAL";
            int lit = Mathf.FloorToInt(_car.ShiftLightFraction * Leds + 0.001f);
            for (int i = 0; i < Leds; i++)
            {
                var col = i < 5 ? UIKit.Green : i < 10 ? UIKit.Red : UIKit.Purple;
                bool on = shift ? blink : i < lit;
                _leds[i].color = on ? (shift ? UIKit.Blue : col) : UIKit.Panel2;
            }

            // ------------------------------------------------ ERS
            UIKit.SetSegments(_batt, _car.Battery01, _car.Battery01 < 0.15f ? UIKit.Red : UIKit.Blue, UIKit.Panel2);
            _battPct.text = Mathf.RoundToInt(_car.Battery01 * 100) + "%";
            _battPct.color = _car.Battery01 < 0.15f ? UIKit.Red : UIKit.TextCol;
            _boost.gameObject.SetActive(_car.Boosting && Mathf.Repeat(Time.time, 0.3f) < 0.22f);
            _ers.text = _car.Ers.ToString().ToUpper();
            _ersChip.color = _car.Ers switch
            {
                ErsMode.Harvest => UIKit.Green,
                ErsMode.Deploy => UIKit.Blue,
                ErsMode.Overtake => UIKit.Amber,
                _ => UIKit.Dim,
            };
            _iceBar.fillAmount = _car.IceKw / _car.icePowerKw;
            _ersBar.fillAmount = _car.ErsKw / _car.ersPowerKw;
            if (_session != null && _rc)
            {
                float fm = _session.FuelMarginKg(_rc);
                _fuelTxt.text = $"FUEL {_car.FuelKg:0.0}KG {(fm >= 0 ? "+" : "")}{fm:0.0}";
                _fuelTxt.color = _car.OutOfFuel ? UIKit.Red : fm < 0 ? UIKit.Amber : UIKit.Dim;
            }

            // ------------------------------------------------ pit limiter
            bool inPit = _rc && _rc.Pit != PitPhase.None && _rc.Pit != PitPhase.Stopped;
            bool warn = inPit && !_car.PitLimiter;
            _pitBanner.gameObject.SetActive(_car.PitLimiter || warn);
            if (_car.PitLimiter)
            {
                _pitBanner.color = UIKit.Blue;
                _pitBannerTxt.text = $"PIT LIMITER {Mathf.RoundToInt(_car.PitLimitKmh)}";
            }
            else if (warn)
            {
                _pitBanner.color = Mathf.Repeat(Time.time, 0.4f) < 0.25f ? UIKit.Red : UIKit.Panel2;
                _pitBannerTxt.text = "LIMITER OFF!  PRESS L";
            }
            _penalty.text = _rc && _rc.PenaltySeconds > 0 ? $"+{_rc.PenaltySeconds:0}S" : "";

            bool allowed = _car.XModeAllowed;
            _xBox.color = _car.XMode ? UIKit.Amber : allowed ? new Color(0.45f, 0.38f, 0.12f, 1f) : UIKit.Panel2;
            _xState.text = _car.XMode ? "ACTIVE" : allowed ? "READY" : "--";
            _xState.color = _car.XMode ? UIKit.Amber : allowed ? UIKit.Green : UIKit.Dim;

            // ------------------------------------------------ tyres
            UIKit.SetTyreIcon(_compound, _car.Compound);
            _tyreAge.text = $"L{Mathf.Max(0, Mathf.FloorToInt(_car.TyreAgeLaps))}";
            for (int i = 0; i < 4; i++)
            {
                bool flat = _car.Punctured[i];
                _tyres[i].color = flat ? (Mathf.Repeat(Time.time, 0.5f) < 0.3f ? UIKit.Red : UIKit.Panel2) : UIKit.TempColor(_car.TyreTemp[i], _car.Compound);
                _tyreText[i].text = flat ? "FLAT" : $"{Mathf.RoundToInt(_car.TyreTemp[i])}C\n{Mathf.RoundToInt((1f - _car.TyreWear[i]) * 100)}%";
                _tyreText[i].color = flat ? UIKit.Red : UIKit.TextCol;
            }
            _wear.text = $"TYRE LIFE {Mathf.RoundToInt((1f - _car.AvgWear) * 100)}%";
            _wear.color = _car.AvgWear > 0.7f ? UIKit.Red : _car.AvgWear > 0.5f ? UIKit.Amber : UIKit.Dim;
            _wing.color = DamageColor(_car.FrontWingDamage);
            _rearWing.color = DamageColor(_car.RearWingDamage);
            float body = Mathf.Max(_car.FloorDamage, _car.SuspensionDamage);
            _spine.color = body > 0.1f ? DamageColor(body) : UIKit.Panel2;
            var dmg = new List<string>();
            if (_car.FloorDamage > 0.1f) dmg.Add($"FLOOR -{Mathf.RoundToInt(_car.FloorDamage * 100)}%");
            if (_car.SuspensionDamage > 0.1f) dmg.Add($"SUSP -{Mathf.RoundToInt(_car.SuspensionDamage * 100)}%");
            _damageTxt.text = string.Join("  ", dmg);

            // ------------------------------------------------ timing
            _time.text = LapTimer.FormatTime(_timer.CurrentLapTime);
            bool hasBest = !float.IsInfinity(_timer.BestLapTime);
            _delta.text = hasBest ? (_timer.Delta >= 0 ? "+" : "-") + Mathf.Abs(_timer.Delta).ToString("0.00") : "";
            _delta.color = _timer.Delta <= 0 ? UIKit.Green : UIKit.Red;
            _last.text = "LAST " + LapTimer.FormatTime(_timer.LastLapTime);
            _best.text = "BEST " + LapTimer.FormatTime(_timer.BestLapTime);
            for (int i = 0; i < 3; i++)
            {
                bool done = i < _timer.Sector || (_timer.Sector == 0 && _timer.LastLapTime > 0);
                float t = i < _timer.Sector ? _timer.SectorTimes[i] : _timer.LastSectorTimes[i];
                if (!done || t <= 0) { _sectorChip[i].color = UIKit.Panel2; _sectorText[i].text = $"S{i + 1}"; _sectorText[i].color = UIKit.Dim; continue; }
                bool best = Mathf.Abs(t - _timer.BestSectors[i]) < 0.0005f;
                _sectorChip[i].color = best ? UIKit.Purple : UIKit.Amber;
                _sectorText[i].text = t.ToString("0.00");
                _sectorText[i].color = UIKit.Ink;
            }

            if (_session != null) UpdateSession();
            else _pos.text = "P1";

            // ------------------------------------------------ messages
            if (Time.unscaledTime > _messageUntil)
            {
                if (_car.Neutral && !(_rc && _rc.Pit == PitPhase.Stopped)) { _message.text = "NEUTRAL - PRESS E FOR FIRST GEAR"; _message.color = UIKit.Amber; }
                else if (_car.Reverse) { _message.text = "REVERSE"; _message.color = UIKit.TextCol; }
                else if (_timer.InXModeZone && !_car.XMode && !_car.PitLimiter) { _message.text = "X-MODE AVAILABLE"; _message.color = UIKit.Amber; }
                else _message.text = "";
            }
        }

        void UpdateSession()
        {
            var s = _session;
            var me = _rc;
            int n = s.Cars.Count;
            _pos.text = me ? $"P{me.Position}" : "P1";
            _of.text = $"OF {n}";
            _lap.text = $"{Mathf.Min(_timer.Lap, _timer.TotalLaps)}/{_timer.TotalLaps}";

            // tower: leader + the cars around us
            var order = s.Standings();
            int myIdx = me ? order.IndexOf(me) : 0;
            int first = Mathf.Clamp(myIdx - 2, 0, Mathf.Max(0, n - TowerRows));
            for (int r = 0; r < TowerRows; r++)
            {
                int k = first + r;
                var row = _tower[r];
                bool show = k < n;
                row.bg.gameObject.SetActive(show);
                row.bar.gameObject.SetActive(show);
                row.pos.text = show ? (k + 1).ToString() : "";
                row.tag.text = show ? order[k].tag : "";
                row.gap.text = !show ? "" : k == 0 ? "LEAD" : order[k].Pit != PitPhase.None ? "PIT" : $"+{order[k].GapToLeader:0.0}";
                if (!show) continue;
                bool mine = order[k] == me;
                row.bar.color = order[k].teamColor;
                row.bg.color = mine ? new Color(UIKit.Amber.r, UIKit.Amber.g, UIKit.Amber.b, 0.28f) : new Color(0, 0, 0, 0);
                row.tag.color = mine ? UIKit.Amber : UIKit.TextCol;
                row.gap.color = mine ? UIKit.Amber : UIKit.TextCol;
            }

            // start lights
            _lights.gameObject.SetActive(s.State == SessionState.Grid);
            for (int i = 0; i < 5; i++)
            {
                bool on = i < s.LightsOn;
                _lightRings[i].SetFilled(true);
                _lightRings[i].color = on ? UIKit.Red : new Color(0.2f, 0.06f, 0.06f, 1f);
            }

            // weather
            if (s.Rain > 0.05f) { _weather.text = $"RAIN {Mathf.RoundToInt(s.Rain * 100)}%  WET {Mathf.RoundToInt(s.Wetness * 100)}%"; _weather.color = UIKit.Blue; }
            else if (s.Wetness > 0.05f) { _weather.text = $"DRYING  WET {Mathf.RoundToInt(s.Wetness * 100)}%"; _weather.color = UIKit.Blue; }
            else if (s.RainEta > 0f && s.RainEta < 420f) { _weather.text = $"RAIN IN {Mathf.CeilToInt(s.RainEta / 60f)} MIN"; _weather.color = UIKit.Blue; }
            else { _weather.text = $"DRY  TRACK {Mathf.RoundToInt(s.TrackTemp)}C"; _weather.color = UIKit.TextCol; }

            // radio banner (slides down)
            if (s.Radio.Count > 0)
            {
                var call = s.Radio[s.Radio.Count - 1];
                string key = call.text + call.time;
                if (key != _lastRadio && call.from != CrewRole.Driver)
                {
                    _lastRadio = key;
                    _radioUntil = Time.unscaledTime + (call.urgent ? 6f : 4.5f);
                    _radioFrom.text = call.from.ToString().ToUpper();
                    _radioText.text = call.text;
                    _radioText.scale = PText.Measure(call.text, 7, 4) <= 730 ? 4 : PText.Measure(call.text, 7, 3) <= 730 ? 3 : 2;
                    var col = call.from == CrewRole.Strategist ? UIKit.Amber : call.from == CrewRole.Engineer ? UIKit.Blue : UIKit.Green;
                    _radioFrom.color = col;
                    _radioIcon.color = col;
                }
            }
            _radioSlide = Mathf.MoveTowards(_radioSlide, Time.unscaledTime < _radioUntil ? 1f : 0f, Time.unscaledDeltaTime * 6f);
            _radio.anchoredPosition = new Vector2(0, Mathf.Lerp(130f, -24f, 1f - (1f - _radioSlide) * (1f - _radioSlide)));
            _radio.gameObject.SetActive(_radioSlide > 0.001f);

            // pit stop timer
            if (me && me.Pit == PitPhase.Stopped && s.Crew) { _pitTimer.text = $"PIT STOP  {s.Crew.StopClock:0.0}"; _pitTimer.color = UIKit.TextCol; }
            else if (me && me.Pit != PitPhase.None) { _pitTimer.text = me.Pit == PitPhase.Leaving ? "RELEASED" : "PIT LANE"; _pitTimer.color = UIKit.Blue; }
            else if (me && me.BoxRequested) { _pitTimer.text = "BOX THIS LAP"; _pitTimer.color = Mathf.Repeat(Time.time, 0.8f) < 0.5f ? UIKit.Amber : UIKit.TextCol; }
            else _pitTimer.text = "";

            // classification
            bool done = s.State == SessionState.Finished && me && me.Finished;
            _results.gameObject.SetActive(done);
            if (done)
                for (int i = 0; i < _resultRows.Count; i++)
                {
                    if (i >= order.Count) { _resultRows[i].text = ""; continue; }
                    var car = order[i];
                    string time = i == 0 ? LapTimer.FormatTime(car.FinishTime) : car.Finished ? $"+{car.FinishTime - order[0].FinishTime:0.000}" : "RUNNING";
                    _resultRows[i].text = $"{i + 1,2}  {car.tag,-4} {car.teamName,-12} {time}";
                    _resultRows[i].color = car == me ? UIKit.Amber : UIKit.TextCol;
                }
        }
    }
}
