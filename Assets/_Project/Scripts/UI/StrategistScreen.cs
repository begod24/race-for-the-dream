using System.Collections.Generic;
using PitLaneDreams.Car;
using PitLaneDreams.Race;
using UnityEngine;
using UnityEngine.UI;

namespace PitLaneDreams.UI
{
    /// <summary>
    /// Pit wall - strategy: full timing with tyres and stops, our stint plan with the pit window, rain radar and
    /// forecast, CALL BOX with the next compound and front / rear wing changes, team orders, box-now vs stay-out prediction,
    /// pit crew readiness, TV feed and the radio log.
    /// </summary>
    public class StrategistScreen : CrewScreen
    {
        protected override string Title => "PIT WALL - STRATEGY";
        protected override Color Accent => UIKit.Amber;

        const int Rows = 8;
        readonly List<(Image bg, Image bar, PText pos, PText tag, PText gap, RectTransform tyre, PText age, PText stops)> _rows =
            new List<(Image, Image, PText, PText, PText, RectTransform, PText, PText)>();
        RectTransform _stints;
        readonly List<Image> _stintBars = new List<Image>();
        Image _lapMarker, _window;
        PText _windowLbl, _forecast, _predBox, _predStay, _crew, _noseLbl;
        Button _callBox, _nose, _rearWing;
        readonly Image[] _fcChip = new Image[6];
        readonly PText[] _fcTxt = new PText[6];
        static readonly int[] FcMinutes = { 0, 2, 4, 6, 8, 10 };
        readonly Button[] _tyreButtons = new Button[5];
        readonly Button[] _orders = new Button[4];
        List<PText> _radio;
        const float StintW = 520f;

        protected override void BuildContent(RectTransform root)
        {
            // ------------------------------------------------ timing
            Panel("Timing", 20, -80, 680, 400, "TIMING");
            Text(root, "INT", 2, UIKit.Dim, 300, -94, 100, 20);
            Text(root, "TYRE", 2, UIKit.Dim, 420, -94, 100, 20);
            Text(root, "STOPS", 2, UIKit.Dim, 570, -94, 100, 20);
            for (int i = 0; i < Rows; i++)
            {
                float y = -124 - i * 43;
                var bg = UIKit.Fill(root, $"Row{i}", UIKit.TL, new Vector2(30, y), new Vector2(660, 39), i % 2 == 0 ? UIKit.Row : new Color(0, 0, 0, 0));
                var bar = UIKit.Fill(root, $"Bar{i}", UIKit.TL, new Vector2(80, y - 7), new Vector2(7, 25), Color.white);
                var pos = Text(root, "", 3, UIKit.Dim, 36, y, 36, 39, TextAnchor.MiddleRight);
                var tag = Text(root, "", 3, UIKit.TextCol, 98, y, 140, 39);
                var gap = Text(root, "", 3, UIKit.TextCol, 240, y, 150, 39, TextAnchor.MiddleRight);
                var tyre = UIKit.TyreIcon(root, $"Tyre{i}", UIKit.TL, new Vector2(424, y - 5), 30, TyreCompound.Soft);
                var age = Text(root, "", 2, UIKit.Dim, 462, y, 80, 39);
                var stops = Text(root, "", 2, UIKit.Dim, 570, y, 110, 39);
                _rows.Add((bg, bar, pos, tag, gap, tyre, age, stops));
            }

            // ------------------------------------------------ stint plan
            Panel("Strategy", 720, -80, 600, 400, "STRATEGY - OUR CAR");
            _stints = UIKit.Rect(root, "Stints", UIKit.TL, new Vector2(760, -150), new Vector2(StintW, 70));
            _window = UIKit.Fill(root, "Window", UIKit.TL, new Vector2(760, -232), new Vector2(10, 30), new Color(UIKit.Green.r, UIKit.Green.g, UIKit.Green.b, 0.55f));
            _windowLbl = Text(root, "PIT WINDOW", 2, UIKit.Ink, 760, -232, 300, 30);
            _windowLbl.shadow = false;
            _lapMarker = UIKit.Fill(root, "LapMarker", UIKit.TL, new Vector2(760, -136), new Vector2(5, 140), UIKit.Amber);
            _axis = new List<PText>();
            for (int k = 0; k <= 6; k++) _axis.Add(Text(root, "", 2, UIKit.Dim, 760 + k * StintW / 6f - 20, -282, 40, 20, TextAnchor.MiddleCenter));
            Text(root, "NEXT TYRE PLAN, WEAR AND WEATHER DECIDE THE WINDOW", 2, UIKit.Dim, 740, -320, 560, 20);
            _predBox = Text(root, "", 3, UIKit.Green, 740, -360, 570, 30);
            _predStay = Text(root, "", 3, UIKit.Red, 740, -400, 570, 30);

            // ------------------------------------------------ radar
            Panel("Radar", 1340, -80, 560, 400, "RADAR");
            var map = UIKit.Rect(root, "Map", UIKit.TL, new Vector2(1340, -100), new Vector2(560, 262)).gameObject.AddComponent<Minimap>();
            map.track = Car.Timer.Track;
            map.showRain = true;
            map.lineWidth = 4f;
            map.dotSize = 11f;
            for (int k = 0; k < 6; k++)
            {
                _fcChip[k] = UIKit.Fill(root, $"Fc{k}", UIKit.TL, new Vector2(1360 + k * 88, -366), new Vector2(80, 56), UIKit.Panel2);
                _fcTxt[k] = Text(root, "", 2, UIKit.TextCol, 1360 + k * 88, -366, 80, 56, TextAnchor.MiddleCenter);
            }
            _forecast = Text(root, "", 2, UIKit.Blue, 1360, -432, 520, 40);

            // ------------------------------------------------ actions
            Panel("Actions", 20, -500, 1300, 560, "ACTIONS");
            _callBox = UIKit.Button(root, "CALL BOX", UIKit.TL, new Vector2(40, -536), new Vector2(380, 110), ToggleBox, true, 5);
            Text(root, "NEXT TYRE", 2, UIKit.Dim, 40, -664, 300, 20);
            for (int i = 0; i < 5; i++)
            {
                var c = (TyreCompound)i;
                _tyreButtons[i] = UIKit.Button(root, "", UIKit.TL, new Vector2(40 + i * 76, -690), new Vector2(68, 68), () => TeamCommands.NextCompound(c), false, 2);
                UIKit.TyreIcon(_tyreButtons[i].transform, "Icon", UIKit.MC, Vector2.zero, 48, c);
            }
            _nose = UIKit.Button(root, "FRONT WING", UIKit.TL, new Vector2(40, -780), new Vector2(186, 56), () => TeamCommands.ChangeNose(!Car.ChangeNose), false, 2);
            _rearWing = UIKit.Button(root, "REAR WING", UIKit.TL, new Vector2(234, -780), new Vector2(186, 56), () => TeamCommands.ChangeRearWing(!Car.ChangeRearWing), false, 2);
            _noseLbl = Text(root, "", 2, UIKit.Dim, 40, -846, 400, 80);

            Text(root, "TEAM ORDERS", 2, UIKit.Dim, 460, -536, 300, 20);
            string[] orders = { "PUSH", "BALANCED", "SAVE TYRES", "HARVEST ERS" };
            for (int i = 0; i < 4; i++)
            {
                var o = (TeamOrder)i;
                _orders[i] = UIKit.Button(root, orders[i], UIKit.TL, new Vector2(460 + (i % 2) * 420, -562 - (i / 2) * 74), new Vector2(408, 62), () => TeamCommands.Order(o), false, 3);
            }
            Text(root, "PIT CREW", 2, UIKit.Dim, 460, -730, 300, 20);
            _crew = Text(root, "", 3, UIKit.TextCol, 460, -756, 840, 30);
            Text(root, "RADIO", 2, UIKit.Dim, 460, -810, 300, 20);
            _radio = RadioLog(root, 460, -836, 7);

            // ------------------------------------------------ TV feed
            Panel("FeedPanel", 1340, -500, 560, 560, null);
            SetFeed(new Vector2(1352, -512), new Vector2(536, 536));
        }

        List<PText> _axis;

        void ToggleBox() => TeamCommands.CallBox(!Car.BoxRequested);

        protected override void Tick()
        {
            // timing
            var order = S.Standings();
            for (int i = 0; i < Rows; i++)
            {
                var r = _rows[i];
                bool show = i < order.Count;
                r.bar.gameObject.SetActive(show);
                r.tyre.gameObject.SetActive(show);
                if (!show) { r.pos.text = r.tag.text = r.gap.text = r.age.text = r.stops.text = ""; continue; }
                var c = order[i];
                bool mine = c == Car;
                r.pos.text = (i + 1).ToString();
                r.tag.text = c.tag;
                r.gap.text = GapText(c);
                r.bar.color = c.teamColor;
                UIKit.SetTyreIcon(r.tyre, c.Car.Compound);
                r.age.text = $"{Mathf.FloorToInt(c.Car.TyreAgeLaps)}L";
                r.stops.text = c.Stops == 1 ? "1 STOP" : $"{c.Stops} STOPS";
                r.bg.color = mine ? new Color(UIKit.Amber.r, UIKit.Amber.g, UIKit.Amber.b, 0.3f) : i % 2 == 0 ? UIKit.Row : new Color(0, 0, 0, 0);
                r.tag.color = r.gap.color = mine ? UIKit.Amber : UIKit.TextCol;
            }

            // stints
            int laps = S.Laps;
            int lap = Mathf.Min(Car.Timer.Lap, laps);
            float perLap = StintW / laps;
            var stints = Car.Stints;
            int need = stints.Count + 1;
            while (_stintBars.Count < need)
            {
                var b = UIKit.Fill(_stints, "Stint", UIKit.TL, Vector2.zero, new Vector2(10, 56), Color.white);
                UIKit.Label(b.transform, "L", "", 3, UIKit.Ink, TextAnchor.MiddleCenter, UIKit.MC, Vector2.zero, new Vector2(60, 56)).shadow = false;
                _stintBars.Add(b);
            }
            float lifeLaps = CarController.CompoundLifeLaps(Car.Car.Compound);
            float wearPerLap = lap > 1 && Car.Car.TyreAgeLaps > 0.5f ? Car.Car.AvgWear / Car.Car.TyreAgeLaps : 1f / lifeLaps;
            int windowOpen = lap + Mathf.Max(0, Mathf.FloorToInt((0.55f - Car.Car.AvgWear) / Mathf.Max(0.01f, wearPerLap)));
            int windowClose = lap + Mathf.Max(1, Mathf.FloorToInt((0.85f - Car.Car.AvgWear) / Mathf.Max(0.01f, wearPerLap)));
            // segments: past/current stints, then the planned one (faded) after the next stop
            int plannedStop = Car.BoxRequested ? lap + 1 : windowOpen <= laps && lap < laps ? Mathf.Max(lap + 1, windowOpen) : -1;
            var segs = new List<(int start, int end, TyreCompound c, bool plan)>();
            for (int k = 0; k < stints.Count; k++)
            {
                int start = stints[k].y;
                int end = k + 1 < stints.Count ? stints[k + 1].y : plannedStop > 0 ? plannedStop : laps + 1;
                segs.Add((start, Mathf.Max(start + 1, end), (TyreCompound)stints[k].x, false));
            }
            if (plannedStop > 0 && plannedStop <= laps) segs.Add((plannedStop, laps + 1, Car.NextCompound, true));
            for (int k = 0; k < _stintBars.Count; k++)
            {
                var bar = _stintBars[k];
                bool active = k < segs.Count;
                bar.gameObject.SetActive(active);
                if (!active) continue;
                var seg = segs[k];
                var rt = bar.rectTransform;
                rt.anchoredPosition = new Vector2((seg.start - 1) * perLap, 0);
                rt.sizeDelta = new Vector2(Mathf.Max(6f, (seg.end - seg.start) * perLap - 4f), 56);
                var col = UIKit.CompoundColor(seg.c);
                bar.color = seg.plan ? new Color(col.r, col.g, col.b, 0.45f) : col;
                var t = bar.GetComponentInChildren<PText>();
                t.rectTransform.sizeDelta = rt.sizeDelta;
                t.text = UIKit.CompoundLetter(seg.c);
            }
            _lapMarker.rectTransform.anchoredPosition = new Vector2(760 + (lap - 1 + Car.Timer.Distance / Car.Timer.Track.length_m) * perLap, -136);
            int wo = Mathf.Clamp(windowOpen, 1, laps), wc = Mathf.Clamp(windowClose, wo, laps);
            _window.rectTransform.anchoredPosition = new Vector2(760 + (wo - 1) * perLap, -232);
            _window.rectTransform.sizeDelta = new Vector2(Mathf.Max(40f, (wc - wo + 1) * perLap), 30);
            _windowLbl.rectTransform.anchoredPosition = _window.rectTransform.anchoredPosition + new Vector2(8, 0);
            _window.gameObject.SetActive(Car.Stops == 0 || Car.Car.AvgWear > 0.4f);
            _windowLbl.gameObject.SetActive(_window.gameObject.activeSelf);
            for (int k = 0; k < _axis.Count; k++)
            {
                int l = Mathf.RoundToInt(k * laps / 6f);
                _axis[k].text = l.ToString();
                _axis[k].rectTransform.anchoredPosition = new Vector2(760 + l * perLap - 20, -282);
            }

            // prediction
            var (boxPos, stayPos, gain) = S.Predict(Car.NextCompound);
            _predBox.text = $"BOX NOW {UIKit.CompoundLetter(Car.NextCompound)}  ->  P{boxPos}";
            _predStay.text = $"STAY OUT  ->  P{stayPos}   {(gain >= 0 ? "BOX GAINS" : "BOX LOSES")} {Mathf.Abs(gain):0}S";
            _predBox.color = gain >= 0 ? UIKit.Green : UIKit.Dim;
            _predStay.color = gain >= 0 ? UIKit.Red : UIKit.Green;

            // weather: forecast strip (chance of rain now .. +10 min) + conditions
            for (int k = 0; k < 6; k++)
            {
                int chance = S.RainChance(FcMinutes[k] * 60f);
                if (k == 0) chance = S.Rain > 0.05f ? 100 : chance;
                _fcChip[k].color = Color.Lerp(UIKit.Panel2, UIKit.Blue, chance / 100f);
                _fcTxt[k].text = (k == 0 ? "NOW" : $"+{FcMinutes[k]}M") + $"\n{chance}%";
                _fcTxt[k].color = chance > 50 ? UIKit.Ink : UIKit.TextCol;
                _fcTxt[k].shadow = chance <= 50;
            }
            string cond;
            if (S.Rain > 0.05f) cond = $"RAINING {Mathf.RoundToInt(S.Rain * 100)}%  TRACK WET {Mathf.RoundToInt(S.Wetness * 100)}%";
            else if (S.RainEta > 0f) cond = $"RAIN IN {Mathf.CeilToInt(S.RainEta / 60f)} MIN  {Mathf.RoundToInt(S.RainForecastIntensity * 100)}%";
            else if (S.Wetness > 0.05f) cond = $"DRYING  TRACK WET {Mathf.RoundToInt(S.Wetness * 100)}%";
            else cond = "DRY";
            _forecast.text = $"{cond}\nTRACK {Mathf.RoundToInt(S.TrackTemp)}C  AIR {Mathf.RoundToInt(S.AirTemp)}C" + (S.TrackTemp > 42f ? "  HOT - TYRE WEAR UP" : S.TrackTemp < 24f ? "  COLD - WARM THE TYRES" : "");

            // actions
            var lbl = UIKit.ButtonLabel(_callBox);
            lbl.text = Car.Pit != PitPhase.None ? "IN THE PITS" : Car.BoxRequested ? "CANCEL BOX" : "CALL BOX";
            _callBox.GetComponent<Image>().color = Car.BoxRequested && Mathf.Repeat(Time.time, 0.8f) < 0.4f ? UIKit.Red : UIKit.Amber;
            for (int i = 0; i < 5; i++) UIKit.SetSelected(_tyreButtons[i], (int)Car.NextCompound == i, UIKit.Amber);
            UIKit.SetSelected(_nose, Car.ChangeNose, UIKit.Amber);
            UIKit.SetSelected(_rearWing, Car.ChangeRearWing, UIKit.Amber);
            var cc = Car.Car;
            _noseLbl.text = $"FRONT -{Mathf.RoundToInt(cc.FrontWingDamage * 100)}%  +3S  {Car.SpareFrontWings} SPARE\nREAR  -{Mathf.RoundToInt(cc.RearWingDamage * 100)}%  +6S  {Car.SpareRearWings} SPARE" +
                            (cc.AnyPuncture ? "\nPUNCTURE - BOX NOW!" : cc.FloorDamage > 0.1f || cc.SuspensionDamage > 0.1f ? $"\nFLOOR -{Mathf.RoundToInt(cc.FloorDamage * 100)}% SUSP -{Mathf.RoundToInt(cc.SuspensionDamage * 100)}%" : "");
            _noseLbl.color = cc.AnyPuncture || cc.FrontWingDamage > 0.3f || cc.RearWingDamage > 0.3f ? UIKit.Red : UIKit.Dim;
            for (int i = 0; i < 4; i++) UIKit.SetSelected(_orders[i], (int)Car.Order == i, UIKit.Amber);
            var crew = S.Crew;
            if (crew)
            {
                bool hot = crew.BlanketTemp >= PitCrew.BlanketLo && crew.BlanketTemp <= PitCrew.BlanketHi;
                float fm = S.FuelMarginKg(Car);
                _crew.text = $"BLANKETS {Mathf.RoundToInt(crew.BlanketTemp)}C {(hot ? "OK" : "!")}  WINGS F{Mathf.RoundToInt(crew.SpareNose * 100)}% R{Mathf.RoundToInt(crew.SpareRear * 100)}%  FUEL {(fm >= 0 ? "+" : "")}{fm:0.0}KG  PEN +{Car.PenaltySeconds:0}S";
                _crew.color = hot ? UIKit.TextCol : UIKit.Amber;
            }
            FillRadioLog(_radio);
        }
    }
}
