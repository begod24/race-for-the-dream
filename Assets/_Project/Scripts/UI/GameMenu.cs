using System;
using System.Collections.Generic;
using PitLaneDreams.Audio;
using PitLaneDreams.Race;
using PitLaneDreams.Render;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PitLaneDreams.UI
{
    /// <summary>
    /// Main menu (pixel logo with start lights, menu list, role cards, news ticker over the live garage scene),
    /// in-race pause menu, and the tabbed settings page shared by both.
    /// </summary>
    public class GameMenu : MonoBehaviour
    {
        public enum Mode { Main, Pause }

        public Mode mode = Mode.Main;
        public string raceScene = "Kingsfield";
        public string menuScene = "MainMenu";

        public event Action<bool> OnPauseChanged;
        public event Action OnSettingsChanged;

        GameObject _root, _main, _settings;
        PText _status, _ticker, _roleInfo;
        readonly List<(Image frame, PText name)> _roleCards = new List<(Image, PText)>();
        readonly Ring[] _lights = new Ring[5];
        readonly List<GameObject> _tabPages = new List<GameObject>();
        readonly List<Button> _tabButtons = new List<Button>();
        bool _paused;
        float _t;

        public bool Paused => _paused;

        static readonly string[] RoleNames = { "DRIVER", "STRATEGIST", "ENGINEER", "MECHANIC" };
        static readonly string[] RoleIcons = { "helmet", "headset", "laptop", "wrench" };
        static readonly string[] RoleInfo =
        {
            "DRIVE IT. THE CREW TALKS TO YOU.",
            "TIMING, RADAR, STOPS, ORDERS.",
            "ERS, ENGINE, FAULTS, RADIO.",
            "WHEEL GUNS, JACKS, BLANKETS.",
        };
        const string News = "KINGSFIELD GRAND PRIX THIS WEEKEND   *   SHOWERS POSSIBLE MID-RACE   *   PIT LANE LIMIT 50 KMH   *   " +
                            "NO REFUELLING - THE STRATEGIST PICKS THE FUEL LOAD   *   2026 RULES: 50/50 POWER, ACTIVE AERO X-MODE   *   " +
                            "DREAM RACING LOOKING FOR A FULL CREW   *   ";

        void Start() => Build();

        public void Build()
        {
            if (mode == Mode.Main) RenderStyle.Apply(Camera.main);
            var canvas = UIKit.CreateCanvas(mode == Mode.Main ? "MainMenu" : "PauseMenu", 50).transform;
            _root = UIKit.Stretch(canvas, "Root").gameObject;
            if (mode == Mode.Pause)
            {
                var dim = _root.AddComponent<Image>();
                dim.color = new Color(0, 0, 0, 0.62f);
            }
            if (mode == Mode.Main) BuildMain(_root.transform);
            else BuildPause(_root.transform);
            BuildSettings(_root.transform);
            ShowSettings(false);
            _root.SetActive(mode == Mode.Main);
            Cursor.visible = true;
        }

        // ------------------------------------------------------------------ main menu
        void BuildMain(Transform parent)
        {
            _main = UIKit.Stretch(parent, "Main").gameObject;
            var t = _main.transform;
            var tl = UIKit.TL;
            // left column: dark slab with an amber edge and a chequered strip
            var side = UIKit.Fill(t, "Side", tl, Vector2.zero, new Vector2(760, 0), new Color(0.04f, 0.045f, 0.06f, 0.93f));
            side.rectTransform.anchorMin = new Vector2(0, 0);
            side.rectTransform.anchorMax = new Vector2(0, 1);
            side.rectTransform.pivot = new Vector2(0, 0.5f);
            side.rectTransform.sizeDelta = new Vector2(760, 0);
            var edge = UIKit.Fill(t, "Edge", tl, new Vector2(760, 0), new Vector2(8, 0), UIKit.Amber);
            edge.rectTransform.anchorMin = new Vector2(0, 0);
            edge.rectTransform.anchorMax = new Vector2(0, 1);
            edge.rectTransform.pivot = new Vector2(0, 0.5f);
            edge.rectTransform.sizeDelta = new Vector2(8, 0);
            for (int i = 0; i < 38; i++)
                for (int r = 0; r < 2; r++)
                    UIKit.Fill(t, "Chk", tl, new Vector2(i * 20, -r * 20), new Vector2(20, 20), (i + r) % 2 == 0 ? UIKit.White : UIKit.Ink);

            // logo: start lights + wordmark
            for (int i = 0; i < 5; i++)
            {
                var rr = UIKit.Rect(t, $"Light{i}", tl, new Vector2(92 + i * 64, -74), new Vector2(52, 52));
                _lights[i] = rr.gameObject.AddComponent<Ring>();
                _lights[i].SetFilled(true);
                _lights[i].raycastTarget = false;
            }
            UIKit.Label(t, "Logo1", "PIT LANE", 14, UIKit.TextCol, TextAnchor.UpperLeft, tl, new Vector2(88, -148), new Vector2(660, 120));
            var dreams = UIKit.Label(t, "Logo2", "DREAMS", 18, UIKit.Amber, TextAnchor.UpperLeft, tl, new Vector2(84, -262), new Vector2(680, 150));
            dreams.shadowColor = new Color(0.55f, 0.12f, 0.1f, 1f);
            for (int i = 0; i < 4; i++)
                UIKit.Fill(t, $"Speed{i}", tl, new Vector2(30 - i * 6, -282 - i * 26), new Vector2(46 - i * 8, 8), new Color(UIKit.Red.r, UIKit.Red.g, UIKit.Red.b, 1f - i * 0.2f));
            UIKit.Label(t, "Tag", "CO-OP FORMULA TEAM RACING", 3, UIKit.Dim, TextAnchor.UpperLeft, tl, new Vector2(92, -418), new Vector2(660, 30));

            // menu entries
            MenuItem(t, "SOLO RACE", "KINGSFIELD - " + RaceBootstrap.RaceLaps + " LAPS", "flag", -480, () =>
            {
                TeamRoster.Mode = GameMode.Solo;
                SceneManager.LoadScene(raceScene);
            }, true);
            MenuItem(t, "CO-OP LOBBY", "ONLINE CREW - COMING SOON", "team", -576, () => Status("ONLINE CO-OP LOBBY: COMING SOON"));
            MenuItem(t, "GARAGE / LIVERY", "COLOURS, NAME, STICKERS", "car", -672, () => Status("LIVERY EDITOR: COMING NEXT"));
            MenuItem(t, "SETTINGS", "ASSISTS, CONTROLS, VIDEO, AUDIO", "gear", -768, () => ShowSettings(true));
            MenuItem(t, "QUIT", "", "exit", -864, Quit);

            // role cards (bottom right)
            var br = UIKit.BR;
            UIKit.Label(t, "PlayAs", "PLAY AS", 3, UIKit.TextCol, TextAnchor.LowerLeft, br, new Vector2(-24 - 3 * 244, 270), new Vector2(232, 30));
            _roleInfo = UIKit.Label(t, "RoleInfo", "", 2, UIKit.Dim, TextAnchor.LowerRight, br, new Vector2(-34, 272), new Vector2(700, 24));
            for (int i = 0; i < 4; i++)
            {
                var role = (CrewRole)i;
                var card = UIKit.Box(t, $"Role{i}", br, new Vector2(-24 - (3 - i) * 244, 80), new Vector2(232, 180), UIKit.Panel);
                card.raycastTarget = true;
                var btn = card.gameObject.AddComponent<Button>();
                btn.onClick.AddListener(() => SetRole(role));
                var frame = UIKit.Fill(card.transform, "Sel", UIKit.TL, Vector2.zero, new Vector2(232, 6), UIKit.Amber);
                var ic = UIKit.Rect(card.transform, "Icon", UIKit.TC, new Vector2(0, -22), new Vector2(84, 84)).gameObject.AddComponent<PixelIcon>();
                ic.icon = RoleIcons[i];
                ic.color = UIKit.TextCol;
                ic.raycastTarget = false;
                var name = UIKit.Label(card.transform, "Name", RoleNames[i], 3, UIKit.TextCol, TextAnchor.UpperCenter, UIKit.TC, new Vector2(0, -122), new Vector2(232, 30));
                _roleCards.Add((frame, name));
            }

            // team badge (top right) and the news ticker (bottom)
            UIKit.Box(t, "Badge", UIKit.TR, new Vector2(-24, -28), new Vector2(380, 70), UIKit.Panel, UIKit.Red);
            UIKit.Label(t, "BadgeTxt", "DREAM RACING  #1", 3, UIKit.TextCol, TextAnchor.MiddleCenter, UIKit.TR, new Vector2(-24, -32), new Vector2(380, 66));
            var bar = UIKit.Fill(t, "Ticker", UIKit.BL, Vector2.zero, new Vector2(0, 44), new Color(0.02f, 0.02f, 0.03f, 0.95f));
            bar.rectTransform.anchorMax = new Vector2(1, 0);
            bar.rectTransform.sizeDelta = new Vector2(0, 44);
            UIKit.Fill(bar.transform, "Live", UIKit.ML, new Vector2(0, 0), new Vector2(110, 44), UIKit.Red);
            UIKit.Label(bar.transform, "LiveTxt", "NEWS", 3, UIKit.TextCol, TextAnchor.MiddleCenter, UIKit.ML, Vector2.zero, new Vector2(110, 44));
            var mask = UIKit.Rect(bar.transform, "Mask", UIKit.ML, new Vector2(120, 0), new Vector2(0, 44));
            mask.anchorMax = new Vector2(1, 0.5f);
            mask.sizeDelta = new Vector2(-130, 44);
            mask.gameObject.AddComponent<RectMask2D>();
            _ticker = UIKit.Label(mask, "Text", News + News, 3, UIKit.Amber, TextAnchor.MiddleLeft, UIKit.ML, Vector2.zero, new Vector2(6000, 44));
            _status = UIKit.Label(t, "Status", "", 3, UIKit.Amber, TextAnchor.MiddleLeft, UIKit.BL, new Vector2(94, 64), new Vector2(900, 40));
            UIKit.Label(t, "Version", "PROTOTYPE 0.3", 2, UIKit.Dim, TextAnchor.LowerRight, UIKit.BR, new Vector2(-24, 52), new Vector2(300, 20));
            SetRole(RaceSession.LocalRole);
        }

        void MenuItem(Transform t, string label, string sub, string icon, float y, Action onClick, bool primary = false)
        {
            var b = UIKit.Button(t, "", UIKit.TL, new Vector2(84, y), new Vector2(620, 84), onClick, primary, 4);
            var ic = UIKit.Rect(b.transform, "Icon", UIKit.ML, new Vector2(18, 0), new Vector2(52, 52)).gameObject.AddComponent<PixelIcon>();
            ic.icon = icon;
            ic.color = primary ? UIKit.Ink : UIKit.Amber;
            ic.raycastTarget = false;
            UIKit.Label(b.transform, "Title", label, 5, primary ? UIKit.Ink : UIKit.TextCol, TextAnchor.UpperLeft, UIKit.TL, new Vector2(92, -14), new Vector2(520, 40)).shadow = !primary;
            if (!string.IsNullOrEmpty(sub))
                UIKit.Label(b.transform, "Sub", sub, 2, primary ? new Color(0.2f, 0.16f, 0.05f) : UIKit.Dim, TextAnchor.UpperLeft, UIKit.TL, new Vector2(94, -56), new Vector2(520, 20)).shadow = false;
        }

        void SetRole(CrewRole role)
        {
            RaceSession.LocalRole = role;
            for (int i = 0; i < _roleCards.Count; i++)
            {
                bool on = i == (int)role;
                _roleCards[i].frame.color = on ? UIKit.Amber : UIKit.Line;
                _roleCards[i].name.color = on ? UIKit.Amber : UIKit.TextCol;
            }
            if (_roleInfo) _roleInfo.text = RoleInfo[(int)role] + (role != CrewRole.Driver ? "  BOTS DRIVE" : "");
        }

        void Update() => Tick();

        public void Tick()
        {
            if (mode != Mode.Main || _ticker == null) return;
            _t += Time.unscaledDeltaTime;
            // start-light loop: lights on one by one, hold, lights out
            float cycle = Mathf.Repeat(_t, 7f);
            int on = cycle < 5f ? Mathf.FloorToInt(cycle) + 1 : cycle < 6f ? 5 : 0;
            for (int i = 0; i < 5; i++) _lights[i].color = i < on ? UIKit.Red : new Color(0.22f, 0.06f, 0.06f, 1f);
            float w = PText.Measure(News, 7, 3);
            _ticker.rectTransform.anchoredPosition = new Vector2(-Mathf.Repeat(_t * 90f, w), 0);
        }

        // ------------------------------------------------------------------ pause
        void BuildPause(Transform parent)
        {
            _main = UIKit.Stretch(parent, "Main").gameObject;
            var t = _main.transform;
            var c = UIKit.MC;
            UIKit.Box(t, "Panel", c, Vector2.zero, new Vector2(660, 620), UIKit.Panel, UIKit.Amber);
            UIKit.Label(t, "Title", "PAUSED", 9, UIKit.TextCol, TextAnchor.MiddleCenter, c, new Vector2(0, 216), new Vector2(620, 90));
            UIKit.Button(t, "RESUME", c, new Vector2(0, 100), new Vector2(500, 76), () => SetPaused(false), true);
            UIKit.Button(t, "RESTART", c, new Vector2(0, 12), new Vector2(500, 76), () => { SetPaused(false); SceneManager.LoadScene(SceneManager.GetActiveScene().name); });
            UIKit.Button(t, "SETTINGS", c, new Vector2(0, -76), new Vector2(500, 76), () => ShowSettings(true));
            UIKit.Button(t, "MAIN MENU", c, new Vector2(0, -164), new Vector2(500, 76), () => { SetPaused(false); SceneManager.LoadScene(menuScene); });
            _status = UIKit.Label(t, "Status", "", 2, UIKit.Dim, TextAnchor.MiddleCenter, c, new Vector2(0, -250), new Vector2(600, 24));
        }

        // ------------------------------------------------------------------ settings (tabbed)
        void BuildSettings(Transform parent)
        {
            _settings = UIKit.Stretch(parent, "Settings").gameObject;
            var t = _settings.transform;
            var c = UIKit.MC;
            var dim = UIKit.Stretch(t, "Dim").gameObject.AddComponent<Image>();
            dim.color = new Color(0, 0, 0, mode == Mode.Main ? 0.55f : 0f);
            var panel = UIKit.Box(t, "Panel", c, Vector2.zero, new Vector2(1240, 820), UIKit.Panel, UIKit.Blue).transform;
            var gear = UIKit.Rect(panel, "Icon", UIKit.TL, new Vector2(36, -30), new Vector2(56, 56)).gameObject.AddComponent<PixelIcon>();
            gear.icon = "gear";
            gear.color = UIKit.Blue;
            UIKit.Label(panel, "Title", "SETTINGS", 7, UIKit.TextCol, TextAnchor.UpperLeft, UIKit.TL, new Vector2(110, -32), new Vector2(600, 60));
            string[] tabs = { "GAMEPLAY", "CONTROLS", "VIDEO", "AUDIO" };
            for (int i = 0; i < tabs.Length; i++)
            {
                int k = i;
                _tabButtons.Add(UIKit.Button(panel, tabs[i], UIKit.TL, new Vector2(36 + i * 292, -120), new Vector2(280, 60), () => ShowTab(k), false, 3));
                var page = UIKit.Rect(panel, tabs[i], UIKit.TL, new Vector2(36, -204), new Vector2(1168, 500)).gameObject;
                _tabPages.Add(page);
            }
            var g = _tabPages[0].transform;
            Row(g, 0, "DRIVING ASSISTS", "pld.assists", 1, new[] { "OFF", "MEDIUM", "FULL" }, "FULL = STEERING, TC, ABS AND STABILITY HELP");
            Row(g, 1, "GEARBOX", "pld.autoGearbox", 1, new[] { "MANUAL", "AUTO" }, "PADDLES: E / Q");
            RowValues(g, 2, "RACE LAPS", "pld.laps", 8, new[] { 3, 5, 8, 12 }, null, v => v.ToString(), "TYRE WEAR SCALES WITH RACE LENGTH");
            Row(g, 3, "START CAMERA", "pld.cockpitStart", 0, new[] { "CHASE", "COCKPIT" }, "C CYCLES CAMERAS IN THE RACE");
            Row(g, 4, "HALO IN COCKPIT", "pld.haloCockpit", 1, new[] { "HIDDEN", "VISIBLE" }, null);
            Row(g, 5, "CAR DAMAGE", "pld.damage", 1, new[] { "OFF", "REDUCED", "FULL" }, "WINGS, FLOOR, SUSPENSION, PUNCTURES");

            var k2 = _tabPages[1].transform;
            UIKit.Label(k2, "Keys",
                "W / S            THROTTLE / BRAKE\n" +
                "A / D            STEER\n" +
                "E / Q            SHIFT UP / DOWN       M  AUTO-MANUAL\n" +
                "SHIFT (HOLD)     ERS BOOST             F  ERS MODE\n" +
                "X                X-MODE (ACTIVE AERO)  L  PIT LIMITER\n" +
                "C                CAMERA                B  LOOK BACK\n" +
                "R                RESET TO TRACK        H  HELP\n" +
                "S (HOLD, STOPPED) REVERSE GEAR - W TO GO FORWARD AGAIN\n" +
                "TAB              SWITCH ROLE (SOLO)    ESC PAUSE\n\n" +
                "GAMEPAD: TRIGGERS, LEFT STICK, BUMPERS = PADDLES, A = BOOST, Y = X-MODE",
                3, UIKit.TextCol, TextAnchor.UpperLeft, UIKit.TL, new Vector2(10, -6), new Vector2(1150, 480));

            var v = _tabPages[2].transform;
            Row(v, 0, "PIXEL LOOK", "pld.pixel", 1, RenderStyle.PixelNames, "LIGHT = HALF-RES 3D WITH CRISP UI", () => RenderStyle.Apply(Camera.main));
            Row(v, 1, "CAMERA SHAKE", "pld.shake", 1, new[] { "OFF", "ON" }, "KERBS, GRASS AND HIGH SPEED");
            RowValues(v, 2, "COCKPIT FOV", "pld.cockpitFov", 72, new[] { 64, 68, 72, 76, 80 }, null, x => x.ToString(), null);

            var a = _tabPages[3].transform;
            RowValues(a, 0, "MASTER VOLUME", "pld.volumeStep", 4, new[] { 0, 1, 2, 3, 4, 5 }, x => EngineAudio.MasterVolume = x / 5f, x => $"{x * 20}%", "ENGINE, TYRES, WIND, ERS WHINE");

            UIKit.Button(panel, "BACK", UIKit.BC, new Vector2(0, 30), new Vector2(380, 70), () => ShowSettings(false), true);
            ShowTab(0);
        }

        void ShowTab(int k)
        {
            for (int i = 0; i < _tabPages.Count; i++)
            {
                _tabPages[i].SetActive(i == k);
                UIKit.SetSelected(_tabButtons[i], i == k, UIKit.Blue);
            }
        }

        // one settings row: label, < value >, hint
        void Row(Transform page, int row, string label, string key, int def, string[] names, string hint, Action changed = null)
        {
            Func<int> get = () => Mathf.Clamp(PlayerPrefs.GetInt(key, def), 0, names.Length - 1);
            PText val = null;
            Action<int> step = d =>
            {
                PlayerPrefs.SetInt(key, (get() + d + names.Length) % names.Length);
                val.text = names[get()];
                changed?.Invoke();
                OnSettingsChanged?.Invoke();
            };
            val = RowFrame(page, row, label, names[get()], hint, step);
        }

        void RowValues(Transform page, int row, string label, string key, int def, int[] values, Action<int> changed, Func<int, string> fmt, string hint)
        {
            PText val = null;
            Action<int> step = d =>
            {
                int idx = Mathf.Max(0, Array.IndexOf(values, PlayerPrefs.GetInt(key, def)));
                int next = values[(idx + d + values.Length) % values.Length];
                PlayerPrefs.SetInt(key, next);
                val.text = fmt(next);
                changed?.Invoke(next);
                OnSettingsChanged?.Invoke();
            };
            val = RowFrame(page, row, label, fmt(PlayerPrefs.GetInt(key, def)), hint, step);
        }

        PText RowFrame(Transform page, int row, string label, string value, string hint, Action<int> step)
        {
            float y = -row * 86;
            UIKit.Fill(page, "Row", UIKit.TL, new Vector2(0, y), new Vector2(1168, 84), row % 2 == 0 ? UIKit.Row : new Color(0, 0, 0, 0.25f));
            UIKit.Label(page, "Label", label, 4, UIKit.TextCol, TextAnchor.MiddleLeft, UIKit.TL, new Vector2(24, y - (hint != null ? -2 : 0)), new Vector2(560, hint != null ? 56 : 84));
            if (hint != null) UIKit.Label(page, "Hint", hint, 2, UIKit.Dim, TextAnchor.UpperLeft, UIKit.TL, new Vector2(26, y - 54), new Vector2(560, 20));
            UIKit.Button(page, "<", UIKit.TL, new Vector2(640, y - 12), new Vector2(64, 60), () => step(-1), false, 4);
            var val = UIKit.Label(page, "Value", value, 4, UIKit.Amber, TextAnchor.MiddleCenter, UIKit.TL, new Vector2(712, y), new Vector2(360, 84));
            UIKit.Button(page, ">", UIKit.TL, new Vector2(1080, y - 12), new Vector2(64, 60), () => step(1), false, 4);
            return val;
        }

        public void ShowSettings(bool on)
        {
            _settings.SetActive(on);
            _main.SetActive(!on);
        }

        void Status(string s) => _status.text = s;

        public void TogglePause() => SetPaused(!_paused);

        public void SetPaused(bool paused)
        {
            if (mode != Mode.Pause) return;
            _paused = paused;
            Time.timeScale = paused ? 0f : 1f;
            AudioListener.pause = paused;
            if (_root) _root.SetActive(paused);
            if (paused) ShowSettings(false);
            Cursor.visible = paused || RaceSession.LocalRole != CrewRole.Driver;
            OnPauseChanged?.Invoke(paused);
        }

        void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void OnDestroy()
        {
            if (mode == Mode.Pause) { Time.timeScale = 1f; AudioListener.pause = false; }
        }
    }
}
