using System.Collections.Generic;
using System.Linq;
using PitLaneDreams.Car;
using PitLaneDreams.Race;
using UnityEngine;
using UnityEngine.UI;

namespace PitLaneDreams.UI
{
    /// <summary>
    /// Pit crew: stop clock with the release lights, crew stations (pick yours), the car diagram with each
    /// corner's progress, best stops, and the task panel - the wheel-gun / jack timing game during a stop, or the
    /// garage jobs between stops (keep the tyre blankets in the window, prepare the spare front and rear wings).
    /// </summary>
    public class MechanicScreen : CrewScreen
    {
        protected override string Title => "PIT CREW - BOX";
        protected override Color Accent => UIKit.Green;

        PText _clock, _boxLbl, _phase, _best, _taskTitle, _taskHint, _next, _status;
        Ring[] _lights = new Ring[3];
        readonly List<(Button b, Image dot, PText you)> _stations = new List<(Button, Image, PText)>();
        Image[] _corners = new Image[4];
        Image _jackF, _jackR, _nose, _rearWing;
        RectTransform _qte, _garage;
        Image _qteWindow, _qteNeedle, _qteBg, _blanketWindow, _blanketNeedle;
        Image _noseBar, _rearBar;
        PText _blanketTxt, _noseTxt, _rearTxt;
        readonly List<PText> _bestRows = new List<PText>();

        protected override void BuildContent(RectTransform root)
        {
            // ------------------------------------------------ stop clock
            Panel("Clock", 520, -80, 880, 140, null, UIKit.Amber);
            for (int i = 0; i < 3; i++)
            {
                var r = UIKit.Rect(root, $"Light{i}", UIKit.TL, new Vector2(548 + i * 70, -110), new Vector2(56, 56));
                _lights[i] = r.gameObject.AddComponent<Ring>();
                _lights[i].SetFilled(true);
            }
            _clock = Text(root, "0.00", 10, UIKit.TextCol, 780, -96, 420, 90, TextAnchor.MiddleLeft);
            _boxLbl = Text(root, "", 2, UIKit.Dim, 548, -184, 600, 24);
            _phase = Text(root, "", 4, UIKit.Green, 1080, -110, 300, 50, TextAnchor.MiddleRight);

            // ------------------------------------------------ crew stations
            Panel("Crew", 20, -80, 480, 620, "CREW - CLICK TO PICK YOUR STATION");
            for (int i = 0; i < 6; i++)
            {
                var st = (CrewStation)i;
                var b = UIKit.Button(root, PitCrew.StationNames[i], UIKit.TL, new Vector2(40, -120 - i * 86), new Vector2(300, 70), () => TeamCommands.Station(st), false, 3);
                var dot = UIKit.Fill(root, $"Dot{i}", UIKit.TL, new Vector2(360, -142 - i * 86), new Vector2(26, 26), UIKit.Green);
                var you = Text(root, "", 3, UIKit.Amber, 400, -120 - i * 86, 90, 70);
                _stations.Add((b, dot, you));
            }

            // ------------------------------------------------ feed (pit box camera / TV)
            Panel("FeedPanel", 520, -236, 880, 464, null);
            SetFeed(new Vector2(532, -248), new Vector2(856, 440), "PIT CAM");

            // ------------------------------------------------ car diagram
            Panel("Diagram", 1420, -80, 480, 460, "CAR");
            _nose = UIKit.Fill(root, "Nose", UIKit.TL, new Vector2(1540, -130), new Vector2(240, 26), UIKit.Panel2);
            _jackF = UIKit.Fill(root, "JackF", UIKit.TL, new Vector2(1630, -100), new Vector2(60, 18), UIKit.Panel2);
            UIKit.Fill(root, "Spine", UIKit.TL, new Vector2(1640, -160), new Vector2(40, 250), UIKit.Panel2);
            UIKit.Fill(root, "Body", UIKit.TL, new Vector2(1605, -250), new Vector2(110, 100), UIKit.Panel2);
            _jackR = UIKit.Fill(root, "JackR", UIKit.TL, new Vector2(1600, -420), new Vector2(120, 20), UIKit.Panel2);
            _rearWing = UIKit.Fill(root, "RearWing", UIKit.TL, new Vector2(1582, -390), new Vector2(156, 22), UIKit.Panel2);
            var pos = new[] { new Vector2(1530, -170), new Vector2(1740, -170), new Vector2(1530, -320), new Vector2(1740, -320) };
            for (int i = 0; i < 4; i++) _corners[i] = UIKit.Fill(root, $"Corner{i}", UIKit.TL, pos[i], new Vector2(50, 90), UIKit.Panel2);

            // ------------------------------------------------ best stops
            Panel("Best", 1420, -556, 480, 324, "BEST STOPS");
            for (int i = 0; i < 6; i++) _bestRows.Add(Text(root, "", 3, UIKit.TextCol, 1440, -594 - i * 40, 440, 34));
            _status = Text(root, "", 2, UIKit.Dim, 1440, -846, 440, 24);

            // ------------------------------------------------ task panel
            Panel("Task", 20, -716, 1880, 344, null, UIKit.Amber);
            _taskTitle = Text(root, "", 4, UIKit.TextCol, 44, -740, 1200, 44);
            _taskHint = Text(root, "", 2, UIKit.Dim, 44, -1020, 1200, 24);
            _next = Text(root, "", 3, UIKit.TextCol, 1300, -746, 580, 30, TextAnchor.MiddleRight);

            _qte = UIKit.Rect(root, "Qte", UIKit.TL, new Vector2(44, -810), new Vector2(1400, 120));
            _qteBg = UIKit.Fill(_qte, "Bg", UIKit.TL, new Vector2(0, -20), new Vector2(1400, 70), new Color(0, 0, 0, 0.6f));
            _qteWindow = UIKit.Fill(_qte, "Window", UIKit.TL, new Vector2(700, -20), new Vector2(200, 70), new Color(UIKit.Green.r, UIKit.Green.g, UIKit.Green.b, 0.6f));
            _qteNeedle = UIKit.Fill(_qte, "Needle", UIKit.TL, new Vector2(0, -10), new Vector2(12, 90), UIKit.White);

            _garage = UIKit.Rect(root, "Garage", UIKit.TL, new Vector2(44, -800), new Vector2(1840, 200));
            UIKit.Label(_garage, "BL", "TYRE BLANKETS - HOLD [SPACE] TO HEAT, KEEP IN THE GREEN", 2, UIKit.Dim, TextAnchor.UpperLeft, UIKit.TL, new Vector2(0, 0), new Vector2(900, 20));
            UIKit.Fill(_garage, "BBg", UIKit.TL, new Vector2(0, -30), new Vector2(860, 50), new Color(0, 0, 0, 0.6f));
            _blanketWindow = UIKit.Fill(_garage, "BWin", UIKit.TL, new Vector2(0, -30), new Vector2(10, 50), new Color(UIKit.Green.r, UIKit.Green.g, UIKit.Green.b, 0.55f));
            _blanketNeedle = UIKit.Fill(_garage, "BNeedle", UIKit.TL, new Vector2(0, -24), new Vector2(10, 62), UIKit.Amber);
            _blanketTxt = UIKit.Label(_garage, "BT", "", 4, UIKit.TextCol, TextAnchor.MiddleLeft, UIKit.TL, new Vector2(0, -96), new Vector2(860, 40));
            UIKit.Label(_garage, "NL", "SPARE FRONT WING - TAP [R] TO PREPARE", 2, UIKit.Dim, TextAnchor.UpperLeft, UIKit.TL, new Vector2(960, 0), new Vector2(880, 20));
            _noseBar = UIKit.Bar(_garage, "Nose", UIKit.TL, new Vector2(960, -26), new Vector2(560, 40), UIKit.Blue);
            _noseTxt = UIKit.Label(_garage, "NT", "", 3, UIKit.TextCol, TextAnchor.MiddleLeft, UIKit.TL, new Vector2(1540, -26), new Vector2(300, 40));
            UIKit.Label(_garage, "RL", "SPARE REAR WING - TAP [T] TO PREPARE", 2, UIKit.Dim, TextAnchor.UpperLeft, UIKit.TL, new Vector2(960, -86), new Vector2(880, 20));
            _rearBar = UIKit.Bar(_garage, "Rear", UIKit.TL, new Vector2(960, -112), new Vector2(560, 40), UIKit.Purple);
            _rearTxt = UIKit.Label(_garage, "RT", "", 3, UIKit.TextCol, TextAnchor.MiddleLeft, UIKit.TL, new Vector2(1540, -112), new Vector2(300, 40));
        }

        protected override void Tick()
        {
            var crew = S.Crew;
            if (!crew) return;
            bool stopping = Car.Pit == PitPhase.Stopped && crew.Phase != StopPhase.Idle && crew.Phase != StopPhase.Released;
            bool coming = Car.Pit == PitPhase.Entering || Car.Pit == PitPhase.InLane;

            // clock + lights
            _clock.text = stopping || crew.Phase == StopPhase.Released ? $"{crew.StopClock:0.00}S" : coming ? "INCOMING" : "--.--";
            _clock.color = crew.Phase == StopPhase.Released && crew.StopClock < 2.6f ? UIKit.Purple : UIKit.TextCol;
            _lights[0].color = stopping ? UIKit.Red : new Color(0.25f, 0.08f, 0.08f);
            _lights[1].color = coming ? UIKit.Amber : new Color(0.25f, 0.2f, 0.06f);
            _lights[2].color = crew.Phase == StopPhase.Released && Car.Pit != PitPhase.None ? UIKit.Green : new Color(0.06f, 0.2f, 0.1f);
            _boxLbl.text = $"BOX - CAR {Car.number} {Car.tag}   NEXT: {Car.NextCompound.ToString().ToUpper()}{(Car.ChangeNose ? " + FRONT WING" : "")}{(Car.ChangeRearWing ? " + REAR WING" : "")}";
            _phase.text = stopping ? crew.Callout : Car.BoxRequested ? "BOX CALLED" : "";
            _phase.color = Car.BoxRequested && !stopping && Mathf.Repeat(Time.time, 0.8f) < 0.4f ? UIKit.Amber : UIKit.Green;

            // stations
            for (int i = 0; i < 6; i++)
            {
                var (b, dot, you) = _stations[i];
                bool mine = (int)crew.Station == i;
                UIKit.SetSelected(b, mine, UIKit.Green);
                you.text = mine ? "YOU" : "BOT";
                you.color = mine ? UIKit.Amber : UIKit.Dim;
                dot.color = StationColor(crew, i, stopping);
            }

            // diagram
            for (int i = 0; i < 4; i++) _corners[i].color = CornerColor(crew.Corners[i].stage, stopping);
            _jackF.color = crew.FrontUp ? UIKit.Green : UIKit.Panel2;
            _jackR.color = crew.RearUp ? UIKit.Green : UIKit.Panel2;
            _nose.color = Car.ChangeNose ? (stopping ? Color.Lerp(UIKit.Red, UIKit.Green, crew.NoseProgress) : UIKit.Red) : UIKit.Panel2;
            _rearWing.color = Car.ChangeRearWing ? (stopping ? Color.Lerp(UIKit.Red, UIKit.Green, crew.RearWingProgress) : UIKit.Red) : UIKit.Panel2;

            // best stops by team
            var best = S.Cars.Where(c => !float.IsInfinity(c.BestStopTime)).GroupBy(c => c.tag)
                .Select(g => g.OrderBy(c => c.BestStopTime).First()).OrderBy(c => c.BestStopTime).ToList();
            for (int i = 0; i < _bestRows.Count; i++)
            {
                if (i >= best.Count) { _bestRows[i].text = i == 0 ? "NO STOPS YET" : ""; _bestRows[i].color = UIKit.Dim; continue; }
                _bestRows[i].text = $"{best[i].tag,-5} {best[i].BestStopTime:0.00}";
                _bestRows[i].color = best[i] == Car ? UIKit.Amber : UIKit.TextCol;
            }
            _status.text = Car.Pit == PitPhase.None ? $"CAR ON TRACK - LAP {Mathf.Min(Car.Timer.Lap, Car.Timer.TotalLaps)}" : "CAR IN THE PIT LANE";

            // task panel
            bool human = RaceSession.LocalRole == CrewRole.Mechanic;
            _qte.gameObject.SetActive(stopping && crew.QteActive);
            _garage.gameObject.SetActive(!stopping);
            if (stopping)
            {
                _taskTitle.text = crew.QteActive ? crew.QteLabel : $"{crew.Callout} - CREW AT WORK";
                _taskHint.text = crew.QteActive ? crew.QteHint : "WAIT FOR YOUR CALL";
                float w = 1400f;
                _qteWindow.rectTransform.anchoredPosition = new Vector2(crew.QteWindow.x * w, -20);
                _qteWindow.rectTransform.sizeDelta = new Vector2((crew.QteWindow.y - crew.QteWindow.x) * w, 70);
                _qteNeedle.rectTransform.anchoredPosition = new Vector2(crew.QteNeedle * w - 6, -10);
                _qteBg.color = crew.QteFlash > 0 ? (crew.QteLastOk ? new Color(0.1f, 0.35f, 0.15f, 0.8f) : new Color(0.45f, 0.08f, 0.06f, 0.8f)) : new Color(0, 0, 0, 0.6f);
            }
            else
            {
                _taskTitle.text = coming ? "CAR INCOMING - GET READY" : "GARAGE - PREPARE THE NEXT STOP";
                _taskHint.text = human ? "YOUR STATION IS PICKED ON THE LEFT. DURING THE STOP: HOLD [SPACE], RELEASE IN THE GREEN" : "BOTS ARE DOING THE GARAGE WORK";
                const float lo = 30f, hi = 120f, w = 860f;
                _blanketWindow.rectTransform.anchoredPosition = new Vector2((PitCrew.BlanketLo - lo) / (hi - lo) * w, -30);
                _blanketWindow.rectTransform.sizeDelta = new Vector2((PitCrew.BlanketHi - PitCrew.BlanketLo) / (hi - lo) * w, 50);
                _blanketNeedle.rectTransform.anchoredPosition = new Vector2((crew.BlanketTemp - lo) / (hi - lo) * w - 5, -24);
                bool ok = crew.BlanketTemp >= PitCrew.BlanketLo && crew.BlanketTemp <= PitCrew.BlanketHi;
                _blanketTxt.text = $"{Mathf.RoundToInt(crew.BlanketTemp)}C  {(ok ? "READY" : crew.BlanketTemp < PitCrew.BlanketLo ? "TOO COLD" : "TOO HOT")}";
                _blanketTxt.color = ok ? UIKit.Green : UIKit.Amber;
                _noseBar.fillAmount = crew.SpareNose;
                _noseTxt.text = Car.SpareFrontWings <= 0 ? "NO SPARES" : crew.SpareNose >= 0.99f ? $"READY x{Car.SpareFrontWings}" : $"{Mathf.RoundToInt(crew.SpareNose * 100)}%  x{Car.SpareFrontWings}";
                _noseTxt.color = Car.SpareFrontWings <= 0 ? UIKit.Red : crew.SpareNose >= 0.99f ? UIKit.Green : UIKit.TextCol;
                _rearBar.fillAmount = crew.SpareRear;
                _rearTxt.text = Car.SpareRearWings <= 0 ? "NO SPARES" : crew.SpareRear >= 0.99f ? $"READY x{Car.SpareRearWings}" : $"{Mathf.RoundToInt(crew.SpareRear * 100)}%  x{Car.SpareRearWings}";
                _rearTxt.color = Car.SpareRearWings <= 0 ? UIKit.Red : crew.SpareRear >= 0.99f ? UIKit.Green : UIKit.TextCol;
            }
            _next.text = $"NEXT SET {Car.NextCompound.ToString().ToUpper()}";
            _next.color = UIKit.CompoundColor(Car.NextCompound);
        }

        static Color CornerColor(int stage, bool stopping) =>
            !stopping ? UIKit.Panel2 : stage >= 3 ? UIKit.Green : stage == 0 ? UIKit.Amber : new Color(0.55f, 0.6f, 0.25f);

        static Color StationColor(PitCrew crew, int i, bool stopping)
        {
            if (!stopping) return UIKit.Green;
            if (i < 4) return CornerColor(crew.Corners[i].stage, true);
            return (i == 4 ? crew.FrontUp : crew.RearUp) ? UIKit.Green : UIKit.Amber;
        }
    }
}
