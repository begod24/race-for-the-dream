using System.Collections.Generic;
using PitLaneDreams.Car;
using PitLaneDreams.Race;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PitLaneDreams.UI
{
    /// <summary>
    /// Race engineer: the 50/50 power unit (live ICE/ERS output, battery, fuel margin), ERS and engine modes,
    /// brake bias, car status (tyre temps and wear, brake temps, wing / floor / suspension damage, punctures), the fault mini-game
    /// ("match the signal": tune frequency and phase, then lock) and quick radio calls to the driver.
    /// </summary>
    public class EngineerScreen : CrewScreen
    {
        protected override string Title => "ENGINEER - CAR STATUS";
        protected override Color Accent => UIKit.Blue;

        Image _ice, _ers;
        Image[] _batt;
        PText _iceKw, _ersKw, _battPct, _fuel, _fuelMargin, _bias, _speed;
        readonly Button[] _ersButtons = new Button[3];
        readonly Button[] _engineButtons = new Button[3];
        Image[] _tyres = new Image[4];
        PText[] _tyreTxt = new PText[4], _brakeTxt = new PText[4];
        Image _wing, _rearWing, _body, _spine;
        PText _wingTxt, _rearTxt, _bodyTxt;
        RectTransform _faultPanel, _okPanel;
        PText _faultTitle, _faultHint, _freqTxt;
        WaveGraph _wave;
        Image _match;
        float _freq = 0.5f, _phase, _lockout;
        List<PText> _radio;

        protected override void BuildContent(RectTransform root)
        {
            // ------------------------------------------------ power unit
            Panel("Power", 20, -80, 620, 600, "POWER UNIT  50/50", UIKit.Blue);
            Text(root, "ICE", 3, UIKit.Dim, 40, -124, 80, 30);
            _ice = UIKit.Bar(root, "Ice", UIKit.TL, new Vector2(120, -128), new Vector2(360, 22), UIKit.Amber);
            _iceKw = Text(root, "", 2, UIKit.TextCol, 490, -124, 140, 30);
            Text(root, "ERS", 3, UIKit.Dim, 40, -168, 80, 30);
            _ers = UIKit.Bar(root, "Ers", UIKit.TL, new Vector2(120, -172), new Vector2(360, 22), UIKit.Blue);
            _ersKw = Text(root, "", 2, UIKit.TextCol, 490, -168, 140, 30);
            Text(root, "ERS STORE", 2, UIKit.Dim, 40, -220, 200, 20);
            _batt = UIKit.Segments(root, "Batt", UIKit.TL, new Vector2(40, -246), new Vector2(440, 34), 8, 6);
            _battPct = Text(root, "", 4, UIKit.TextCol, 494, -246, 120, 34);
            Text(root, "FUEL", 2, UIKit.Dim, 40, -300, 200, 20);
            _fuel = Text(root, "", 8, UIKit.TextCol, 40, -326, 400, 60);
            _fuelMargin = Text(root, "", 2, UIKit.Green, 400, -336, 220, 50);
            Text(root, "ERS MODE", 2, UIKit.Dim, 40, -404, 200, 20);
            string[] ers = { "HARVEST", "BALANCED", "DEPLOY" };
            for (int i = 0; i < 3; i++)
            {
                var m = (ErsMode)i;
                _ersButtons[i] = UIKit.Button(root, ers[i], UIKit.TL, new Vector2(40 + i * 192, -428), new Vector2(184, 56), () => SetErs(m), false, 3);
            }
            Text(root, "ENGINE MODE", 2, UIKit.Dim, 40, -500, 200, 20);
            string[] eng = { "SAVE", "STANDARD", "ATTACK" };
            for (int i = 0; i < 3; i++)
            {
                var m = (EngineMode)i;
                _engineButtons[i] = UIKit.Button(root, eng[i], UIKit.TL, new Vector2(40 + i * 192, -524), new Vector2(184, 56), () => SetEngine(m), false, 3);
            }
            Text(root, "BRAKE BIAS", 2, UIKit.Dim, 40, -600, 200, 20);
            UIKit.Button(root, "<", UIKit.TL, new Vector2(250, -590), new Vector2(64, 44), () => Bias(-0.01f), false, 3);
            _bias = Text(root, "", 4, UIKit.TextCol, 320, -590, 150, 44, TextAnchor.MiddleCenter);
            UIKit.Button(root, ">", UIKit.TL, new Vector2(476, -590), new Vector2(64, 44), () => Bias(0.01f), false, 3);

            // ------------------------------------------------ car status
            Panel("Status", 660, -80, 620, 600, "CAR STATUS");
            _wing = UIKit.Fill(root, "Wing", UIKit.TL, new Vector2(820, -140), new Vector2(300, 30), UIKit.Green);
            _wingTxt = Text(root, "", 2, UIKit.TextCol, 820, -176, 300, 24, TextAnchor.MiddleCenter);
            _spine = UIKit.Fill(root, "Spine", UIKit.TL, new Vector2(940, -210), new Vector2(60, 380), UIKit.Panel2);
            _body = UIKit.Fill(root, "Body", UIKit.TL, new Vector2(890, -330), new Vector2(160, 150), UIKit.Panel2);
            _bodyTxt = Text(root, "", 2, UIKit.TextCol, 890, -330, 160, 150, TextAnchor.MiddleCenter);
            _rearWing = UIKit.Fill(root, "Rear", UIKit.TL, new Vector2(860, -600), new Vector2(220, 30), UIKit.Green);
            _rearTxt = Text(root, "", 2, UIKit.TextCol, 760, -570, 420, 24, TextAnchor.MiddleCenter);
            var pos = new[] { new Vector2(820, -220), new Vector2(1060, -220), new Vector2(820, -420), new Vector2(1060, -420) };
            for (int i = 0; i < 4; i++)
            {
                _tyres[i] = UIKit.Fill(root, $"Tyre{i}", UIKit.TL, pos[i], new Vector2(60, 110), UIKit.Green);
                bool left = i % 2 == 0;
                float tx = left ? pos[i].x - 140 : pos[i].x + 72;
                _tyreTxt[i] = Text(root, "", 3, UIKit.TextCol, tx, pos[i].y - 10, 130, 30, left ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft);
                _brakeTxt[i] = Text(root, "", 2, UIKit.Dim, tx, pos[i].y - 50, 130, 24, left ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft);
            }
            _speed = Text(root, "", 2, UIKit.Dim, 680, -640, 580, 30, TextAnchor.MiddleCenter);

            // ------------------------------------------------ fault mini-game
            Panel("Fix", 1300, -80, 600, 600, "SYSTEMS", UIKit.Amber);
            _okPanel = UIKit.Rect(root, "Ok", UIKit.TL, new Vector2(1300, -80), new Vector2(600, 600));
            UIKit.Label(_okPanel, "Ok", "ALL SYSTEMS OK", 4, UIKit.Green, TextAnchor.MiddleCenter, UIKit.MC, new Vector2(0, 30), new Vector2(560, 40));
            UIKit.Label(_okPanel, "Ok2", "WATCH THE TYRES AND THE BATTERY\nFAULTS SHOW UP HERE - FIX THEM FAST", 2, UIKit.Dim, TextAnchor.MiddleCenter, UIKit.MC, new Vector2(0, -40), new Vector2(560, 60));
            _faultPanel = UIKit.Rect(root, "Fault", UIKit.TL, new Vector2(1300, -80), new Vector2(600, 600));
            _faultTitle = UIKit.Label(_faultPanel, "Title", "", 3, UIKit.Red, TextAnchor.UpperLeft, UIKit.TL, new Vector2(20, -44), new Vector2(560, 30));
            _wave = UIKit.Rect(_faultPanel, "Wave", UIKit.TL, new Vector2(20, -90), new Vector2(560, 220)).gameObject.AddComponent<WaveGraph>();
            UIKit.Label(_faultPanel, "Match", "MATCH THE SIGNAL", 3, UIKit.TextCol, TextAnchor.UpperLeft, UIKit.TL, new Vector2(20, -330), new Vector2(560, 30));
            _match = UIKit.Bar(_faultPanel, "MatchBar", UIKit.TL, new Vector2(20, -370), new Vector2(560, 22), UIKit.Amber);
            _freqTxt = UIKit.Label(_faultPanel, "Freq", "", 2, UIKit.Dim, TextAnchor.UpperLeft, UIKit.TL, new Vector2(20, -406), new Vector2(560, 20));
            UIKit.Button(_faultPanel, "FREQ -", UIKit.TL, new Vector2(20, -440), new Vector2(130, 50), () => _freq -= 0.02f, false, 2);
            UIKit.Button(_faultPanel, "FREQ +", UIKit.TL, new Vector2(156, -440), new Vector2(130, 50), () => _freq += 0.02f, false, 2);
            UIKit.Button(_faultPanel, "PHASE -", UIKit.TL, new Vector2(314, -440), new Vector2(130, 50), () => _phase -= 0.03f, false, 2);
            UIKit.Button(_faultPanel, "PHASE +", UIKit.TL, new Vector2(450, -440), new Vector2(130, 50), () => _phase += 0.03f, false, 2);
            UIKit.Button(_faultPanel, "LOCK SIGNAL", UIKit.TL, new Vector2(20, -504), new Vector2(560, 64), Lock, true, 4);
            _faultHint = UIKit.Label(_faultPanel, "Hint", "A/D FREQUENCY   W/S PHASE   SPACE LOCK", 2, UIKit.Dim, TextAnchor.UpperCenter, UIKit.TL, new Vector2(20, -574), new Vector2(560, 20));

            // ------------------------------------------------ radio
            Panel("Radio", 20, -700, 1260, 360, "RADIO TO DRIVER");
            string[] calls = { "PUSH NOW", "LIFT AND COAST", "TYRES OK", "BOX BOX", "PIT LIMITER!", "BOOST NOW" };
            for (int i = 0; i < calls.Length; i++)
            {
                string msg = calls[i];
                UIKit.Button(root, msg, UIKit.TL, new Vector2(40 + (i % 3) * 408, -736 - (i / 3) * 76), new Vector2(396, 64), () => Call(msg), i == 3, 3);
            }
            _radio = RadioLog(root, 40, -900, 5);

            Panel("FeedPanel", 1300, -700, 600, 360, null);
            SetFeed(new Vector2(1312, -712), new Vector2(576, 336));
        }

        void SetErs(ErsMode m) => TeamCommands.Ers(m);
        void SetEngine(EngineMode m) => TeamCommands.Engine(m);
        void Bias(float d) => TeamCommands.BrakeBias(d);

        void Call(string msg)
        {
            switch (msg)
            {
                case "PUSH NOW": TeamCommands.Order(TeamOrder.Push); return;
                case "LIFT AND COAST": TeamCommands.Order(TeamOrder.Harvest); return;
                case "BOX BOX": TeamCommands.CallBox(true); return;
            }
            TeamCommands.Radio(msg, msg == "PIT LIMITER!");
        }

        void Lock()
        {
            if (Car.Car.Fault == CarFault.None || _lockout > 0f) return;
            if (Match() > 0.86f) TeamCommands.FixFault();
            else
            {
                _lockout = 1.5f;
                TeamCommands.FaultMiss();
            }
        }

        float Match()
        {
            var t = S.FaultSignal;
            float df = Mathf.Abs(_freq - t.x);
            float dp = Mathf.Abs(Mathf.Repeat(_phase - t.y + 0.5f, 1f) - 0.5f);
            return Mathf.Clamp01(1f - df * 6f - dp * 3.5f);
        }

        protected override void Tick()
        {
            var car = Car.Car;
            float dt = Time.deltaTime;
            // power unit
            _ice.fillAmount = car.IceKw / car.icePowerKw;
            _ers.fillAmount = car.ErsKw / car.ersPowerKw;
            _iceKw.text = $"{Mathf.RoundToInt(car.IceKw)} KW";
            _ersKw.text = $"{Mathf.RoundToInt(car.ErsKw)} KW";
            UIKit.SetSegments(_batt, car.Battery01, UIKit.Blue, UIKit.Panel2);
            _battPct.text = $"{Mathf.RoundToInt(car.Battery01 * 100)}%";
            _fuel.text = $"{car.FuelKg:0.0} KG";
            float margin = S.FuelMarginKg(Car);
            _fuelMargin.text = (margin >= 0 ? "+" : "") + $"{margin:0.0} KG\nAT THE FLAG";
            _fuelMargin.color = margin >= 0 ? UIKit.Green : UIKit.Red;
            for (int i = 0; i < 3; i++)
            {
                UIKit.SetSelected(_ersButtons[i], (int)car.Ers == i, UIKit.Blue);
                UIKit.SetSelected(_engineButtons[i], (int)car.Engine == i, UIKit.Blue);
            }
            _bias.text = $"{Mathf.RoundToInt(car.brakeBias * 100)}%";

            // status
            for (int i = 0; i < 4; i++)
            {
                bool flat = car.Punctured[i];
                _tyres[i].color = flat ? UIKit.Red : UIKit.TempColor(car.TyreTemp[i], car.Compound);
                _tyreTxt[i].text = flat ? "PUNCTURE" : $"{Mathf.RoundToInt(car.TyreTemp[i])}C {Mathf.RoundToInt((1 - car.TyreWear[i]) * 100)}%";
                _tyreTxt[i].color = flat ? UIKit.Red : UIKit.TextCol;
                _brakeTxt[i].text = $"BRAKE {Mathf.RoundToInt(car.BrakeTemp[i])}C";
                _brakeTxt[i].color = car.BrakeTemp[i] > 900 ? UIKit.Red : UIKit.Dim;
            }
            _wing.color = RaceHUD.DamageColor(car.FrontWingDamage);
            _wingTxt.text = car.FrontWingDamage > 0.01f ? $"FRONT WING -{Mathf.RoundToInt(car.FrontWingDamage * 100)}%  SPARES {Car.SpareFrontWings}" : $"FRONT WING OK  SPARES {Car.SpareFrontWings}";
            _rearWing.color = RaceHUD.DamageColor(car.RearWingDamage);
            _rearTxt.text = (car.RearWingDamage > 0.01f ? $"REAR WING -{Mathf.RoundToInt(car.RearWingDamage * 100)}%" : "REAR WING OK") + $"  SPARES {Car.SpareRearWings}";
            _body.color = car.FloorDamage > 0.05f ? Color.Lerp(UIKit.Panel2, RaceHUD.DamageColor(car.FloorDamage), 0.6f) : UIKit.Panel2;
            _spine.color = car.SuspensionDamage > 0.05f ? Color.Lerp(UIKit.Panel2, RaceHUD.DamageColor(car.SuspensionDamage), 0.6f) : UIKit.Panel2;
            _bodyTxt.text = $"FLOOR\n{(car.FloorDamage > 0.01f ? $"-{Mathf.RoundToInt(car.FloorDamage * 100)}%" : "OK")}\n\nSUSP\n{(car.SuspensionDamage > 0.01f ? $"-{Mathf.RoundToInt(car.SuspensionDamage * 100)}%" : "OK")}";
            _speed.text = $"{Mathf.RoundToInt(car.SpeedKmh)} KMH   GEAR {car.GearLabel}   {Mathf.RoundToInt(car.Rpm)} RPM   {UIKit.CompoundLetter(car.Compound)} {Mathf.FloorToInt(car.TyreAgeLaps)}L   TRACK {Mathf.RoundToInt(S.TrackTemp)}C  AIR {Mathf.RoundToInt(S.AirTemp)}C";

            // fault
            bool fault = car.Fault != CarFault.None;
            _faultPanel.gameObject.SetActive(fault);
            _okPanel.gameObject.SetActive(!fault);
            if (fault)
            {
                var kb = Keyboard.current;
                if (kb != null)
                {
                    if (kb.aKey.isPressed) _freq -= dt * 0.35f;
                    if (kb.dKey.isPressed) _freq += dt * 0.35f;
                    if (kb.sKey.isPressed) _phase -= dt * 0.5f;
                    if (kb.wKey.isPressed) _phase += dt * 0.5f;
                    if (kb.spaceKey.wasPressedThisFrame) Lock();
                }
                _freq = Mathf.Clamp01(_freq);
                _phase = Mathf.Repeat(_phase, 1f);
                _lockout -= dt;
                _faultTitle.text = $"FIX: {RaceSession.FaultText(car.Fault)}   {S.FaultAge:0}S";
                _wave.target = S.FaultSignal;
                _wave.mine = new Vector2(_freq, _phase);
                float m = Match();
                _match.fillAmount = m;
                _match.color = m > 0.86f ? UIKit.Green : UIKit.Amber;
                _freqTxt.text = $"FREQ {_freq:0.00} / {S.FaultSignal.x:0.00}    PHASE {_phase:0.00} / {S.FaultSignal.y:0.00}";
                _faultHint.color = _lockout > 0 ? UIKit.Red : UIKit.Dim;
            }
            FillRadioLog(_radio);
        }
    }

    /// <summary>Two pixel sine waves: the target signal (amber) and the engineer's tuning (green).</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class WaveGraph : MaskableGraphic
    {
        public Vector2 target, mine;

        void Update() => SetVerticesDirty();

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = rectTransform.rect;
            Wave(vh, r, target, UIKit.Amber);
            Wave(vh, r, mine, UIKit.Green);
        }

        static void Wave(VertexHelper vh, Rect r, Vector2 sig, Color c)
        {
            const float px = 5f;
            float cycles = 1f + sig.x * 4f;
            for (float x = 0; x < r.width; x += px)
            {
                float u = x / r.width;
                float y = Mathf.Sin((u * cycles + sig.y) * Mathf.PI * 2f) * (r.height * 0.4f);
                float yy = Mathf.Round(y / px) * px;
                int i = vh.currentVertCount;
                Color32 col = c;
                float x0 = r.xMin + x, y0 = r.center.y + yy;
                vh.AddVert(new Vector3(x0, y0), col, Vector4.zero);
                vh.AddVert(new Vector3(x0, y0 + px), col, Vector4.zero);
                vh.AddVert(new Vector3(x0 + px, y0 + px), col, Vector4.zero);
                vh.AddVert(new Vector3(x0 + px, y0), col, Vector4.zero);
                vh.AddTriangle(i, i + 1, i + 2);
                vh.AddTriangle(i + 2, i + 3, i);
            }
        }
    }
}
