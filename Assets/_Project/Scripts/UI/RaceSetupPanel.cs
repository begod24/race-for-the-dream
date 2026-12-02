using PitLaneDreams.Car;
using PitLaneDreams.Race;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PitLaneDreams.UI
{
    /// <summary>
    /// Pre-race briefing: the fuel load (no refuelling - minimum for the distance plus the FIA sample, or a safety
    /// margin that costs lap time) and the start tyre, plus the race rules. Decided by the strategist in co-op,
    /// by the player in solo; everyone else sees a waiting banner.
    /// </summary>
    public class RaceSetupPanel : MonoBehaviour
    {
        RaceSession _s;
        RectTransform _panel, _waiting;
        PText _fuel, _fuelInfo, _laps, _weather, _tyreInfo;
        Image _fuelFill, _minMark, _recMark;
        readonly Button[] _tyres = new Button[5];
        const float BarW = 520f;

        public void Init(RaceSession session)
        {
            _s = session;
            var canvas = UIKit.CreateCanvas("RaceSetup", 40).transform;
            var root = UIKit.Stretch(canvas, "Root");
            var dim = root.gameObject.AddComponent<Image>();
            dim.color = new Color(0, 0, 0, 0.55f);
            dim.raycastTarget = false;

            _panel = UIKit.Rect(root, "Panel", UIKit.MC, Vector2.zero, new Vector2(1240, 760));
            UIKit.Box(_panel, "Bg", UIKit.TL, Vector2.zero, new Vector2(1240, 760), UIKit.Panel, UIKit.Amber);
            UIKit.Label(_panel, "Title", "RACE BRIEFING", 6, UIKit.TextCol, TextAnchor.UpperLeft, UIKit.TL, new Vector2(40, -34), new Vector2(800, 50));
            UIKit.Label(_panel, "Track", (_s.Track.name ?? "CIRCUIT").ToUpper(), 3, UIKit.Amber, TextAnchor.UpperLeft, UIKit.TL, new Vector2(42, -96), new Vector2(700, 30));
            _laps = UIKit.Label(_panel, "Laps", "", 3, UIKit.Dim, TextAnchor.UpperLeft, UIKit.TL, new Vector2(42, -136), new Vector2(560, 30));
            _weather = UIKit.Label(_panel, "Weather", "", 2, UIKit.Blue, TextAnchor.UpperLeft, UIKit.TL, new Vector2(42, -170), new Vector2(580, 50));
            UIKit.Fill(_panel, "Sep", UIKit.TL, new Vector2(42, -226), new Vector2(560, 3), UIKit.Line);
            UIKit.Label(_panel, "RulesTitle", "RACE RULES", 3, UIKit.TextCol, TextAnchor.UpperLeft, UIKit.TL, new Vector2(42, -250), new Vector2(560, 30));
            UIKit.Label(_panel, "Rules",
                "PIT LANE 50 KMH - LIMITER ON [L]\n" +
                "NO REFUELLING - KEEP 1 KG FOR THE SAMPLE\n" +
                "DRY RACE - USE TWO DRY COMPOUNDS\n" +
                "TRACK LIMITS - 3 STRIKES = +5S\n" +
                "JUMP START / UNSAFE RELEASE = +5S\n" +
                "PIT SPEEDING = +5S\n" +
                "GRID IN NEUTRAL - SELECT FIRST GEAR [E]",
                2, UIKit.Dim, TextAnchor.UpperLeft, UIKit.TL, new Vector2(42, -294), new Vector2(560, 220));

            // fuel
            float x = 660;
            UIKit.Label(_panel, "FuelTitle", "FUEL LOAD", 3, UIKit.TextCol, TextAnchor.UpperLeft, UIKit.TL, new Vector2(x, -96), new Vector2(400, 30));
            UIKit.Button(_panel, "-", UIKit.TL, new Vector2(x, -140), new Vector2(84, 84), () => TeamCommands.SetupFuel(_s.SetupFuelKg - 0.5f), false, 6);
            _fuel = UIKit.Label(_panel, "Fuel", "", 9, UIKit.TextCol, TextAnchor.MiddleCenter, UIKit.TL, new Vector2(x + 90, -140), new Vector2(340, 84));
            UIKit.Button(_panel, "+", UIKit.TL, new Vector2(x + 436, -140), new Vector2(84, 84), () => TeamCommands.SetupFuel(_s.SetupFuelKg + 0.5f), false, 6);
            UIKit.Fill(_panel, "FuelBg", UIKit.TL, new Vector2(x, -250), new Vector2(BarW, 26), new Color(0, 0, 0, 0.6f));
            _fuelFill = UIKit.Fill(_panel, "FuelFill", UIKit.TL, new Vector2(x, -250), new Vector2(10, 26), UIKit.Amber);
            _minMark = UIKit.Fill(_panel, "Min", UIKit.TL, new Vector2(x, -242), new Vector2(5, 42), UIKit.Red);
            _recMark = UIKit.Fill(_panel, "Rec", UIKit.TL, new Vector2(x, -242), new Vector2(5, 42), UIKit.Green);
            _fuelInfo = UIKit.Label(_panel, "FuelInfo", "", 2, UIKit.Dim, TextAnchor.UpperLeft, UIKit.TL, new Vector2(x, -298), new Vector2(560, 90));

            // start tyre
            UIKit.Label(_panel, "TyreTitle", "START TYRE", 3, UIKit.TextCol, TextAnchor.UpperLeft, UIKit.TL, new Vector2(x, -404), new Vector2(400, 30));
            for (int i = 0; i < 5; i++)
            {
                var c = (TyreCompound)i;
                _tyres[i] = UIKit.Button(_panel, "", UIKit.TL, new Vector2(x + i * 106, -446), new Vector2(100, 96), () => TeamCommands.SetupTyre(c), false, 2);
                UIKit.TyreIcon(_tyres[i].transform, "Icon", UIKit.MC, new Vector2(0, 0), 60, c);
            }
            _tyreInfo = UIKit.Label(_panel, "TyreInfo", "", 2, UIKit.Dim, TextAnchor.UpperLeft, UIKit.TL, new Vector2(x, -556), new Vector2(560, 50));

            UIKit.Button(_panel, "CONFIRM - TO THE GRID", UIKit.TL, new Vector2(660, -646), new Vector2(540, 84), () => TeamCommands.ConfirmSetup(), true, 4);
            UIKit.Label(_panel, "Hint", "ENTER = CONFIRM", 2, UIKit.Dim, TextAnchor.UpperLeft, UIKit.TL, new Vector2(42, -700), new Vector2(500, 20));

            _waiting = UIKit.Rect(root, "Waiting", UIKit.TC, new Vector2(0, -60), new Vector2(900, 80));
            UIKit.Box(_waiting, "Bg", UIKit.TL, Vector2.zero, new Vector2(900, 80), UIKit.Panel, UIKit.Amber);
            UIKit.Label(_waiting, "T", "STRATEGIST IS PLANNING THE RACE...", 4, UIKit.TextCol, TextAnchor.MiddleCenter, UIKit.MC, Vector2.zero, new Vector2(900, 80));
        }

        void Update() => Refresh();

        /// <summary>Per-frame refresh (also callable from editor tools).</summary>
        public void Refresh()
        {
            if (_s == null) return;
            bool setup = _s.State == SessionState.Setup;
            var root = _panel.parent.gameObject;
            root.SetActive(setup);
            if (!setup) return;
            bool decider = TeamRoster.LocalDecidesSetup;
            _panel.gameObject.SetActive(decider);
            _waiting.gameObject.SetActive(!decider);
            Cursor.visible = true;
            if (!decider) return;
            var kb = Keyboard.current;
            if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)) TeamCommands.ConfirmSetup();

            var car = _s.Player ? _s.Player.Car : null;
            float wearRate = car ? car.WearRate : 1f;
            _laps.text = $"{_s.Laps} LAPS   {_s.Track.length_m / 1000f:0.0} KM   {_s.Cars.Count} CARS";
            string plan = _s.Plan switch
            {
                RaceSession.WeatherPlan.Shower => "SHOWERS LIKELY MID-RACE",
                RaceSession.WeatherPlan.LateStorm => "HEAVY RAIN LATE IN THE RACE",
                RaceSession.WeatherPlan.WetStart => $"WET START ({Mathf.RoundToInt(_s.Wetness * 100)}% WET) - DRYING LATER",
                _ => "DRY ALL RACE",
            };
            _weather.text = $"FORECAST: {plan}\nTRACK {Mathf.RoundToInt(_s.TrackTemp)}C  AIR {Mathf.RoundToInt(_s.AirTemp)}C" +
                            (_s.TrackTemp > 42f ? "  HOT: SOFTS WEAR FAST" : _s.TrackTemp < 24f ? "  COLD: HARD TYRES STRUGGLE" : "");
            float fuel = _s.SetupFuelKg, min = _s.MinimumFuelKg, rec = _s.RecommendedFuelKg;
            _fuel.text = $"{fuel:0.0} KG";
            _fuel.color = fuel < min ? UIKit.Red : fuel < rec ? UIKit.Amber : UIKit.TextCol;
            float k = BarW / RaceSession.MaxFuelKg;
            _fuelFill.rectTransform.sizeDelta = new Vector2(Mathf.Max(4f, fuel * k), 26);
            _fuelFill.color = _fuel.color == UIKit.TextCol ? UIKit.Amber : _fuel.color;
            _minMark.rectTransform.anchoredPosition = new Vector2(660 + min * k - 2, -242);
            _recMark.rectTransform.anchoredPosition = new Vector2(660 + rec * k - 2, -242);
            float lapsOfFuel = (fuel - CarController.FuelSampleKg) / CarController.FuelPerLap;
            float extra = fuel - min;
            _fuelInfo.text = $"MINIMUM {min:0.0} KG (RED)   SAFE {rec:0.0} KG (GREEN)\n" +
                             $"ENOUGH FOR {lapsOfFuel:0.0} LAPS   " + (extra >= 0 ? $"+{extra:0.0} KG = +{extra * 0.03f:0.00}S/LAP" : "SHORT! SAVE FUEL OR STOP ON TRACK");
            for (int i = 0; i < 5; i++) UIKit.SetSelected(_tyres[i], (int)_s.SetupTyre == i, UIKit.Amber);
            var tc = _s.SetupTyre;
            float grip = CarController.CompoundGrip(tc) * CarController.WetGripFor(tc, _s.Wetness);
            _tyreInfo.text = $"{tc.ToString().ToUpper()}: ~{CarController.CompoundLifeLaps(tc) / wearRate:0} LAPS   GRIP NOW {grip * 100:0}%\n" +
                             (tc > TyreCompound.Hard ? "WET TYRES - THEY COOK ON A DRY TRACK" : _s.Wetness > 0.25f ? "SLICKS ON A WET TRACK - VERY LITTLE GRIP!" : "THE OTHER DRY COMPOUND MUST BE USED LATER");
        }
    }
}
