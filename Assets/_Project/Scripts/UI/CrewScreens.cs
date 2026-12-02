using System.Collections.Generic;
using PitLaneDreams.Car;
using PitLaneDreams.Race;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PitLaneDreams.UI
{
    /// <summary>
    /// Switches the local player between the driver and the crew roles (TAB or the role tabs) and owns the three
    /// crew screens. Crew screens are opaque except for a "TV feed" window where the race camera renders.
    /// When nobody drives locally, the bot driver takes the car.
    /// </summary>
    public class CrewScreens : MonoBehaviour
    {
        RaceSession _session;
        RaceCar _car;
        CarCameraRig _rig;
        RaceHUD _hud;
        PlayerDriver _driver;
        Canvas _canvas;
        readonly Dictionary<CrewRole, CrewScreen> _screens = new Dictionary<CrewRole, CrewScreen>();

        public void Init(RaceSession session, RaceCar car, CarCameraRig rig, RaceHUD hud)
        {
            _session = session;
            _car = car;
            _rig = rig;
            _hud = hud;
            _driver = car.GetComponent<PlayerDriver>();
            _canvas = UIKit.CreateCanvas("CrewScreens", 20);
            // crew screens are laid out on a 1920x1080 board centred on screen: keep its height on wide screens
            _canvas.GetComponent<CanvasScaler>().matchWidthOrHeight = (float)Screen.width / Mathf.Max(1, Screen.height) >= 16f / 9f ? 1f : 0f;
            _screens[CrewRole.Strategist] = Make<StrategistScreen>("Strategist");
            _screens[CrewRole.Engineer] = Make<EngineerScreen>("Engineer");
            _screens[CrewRole.Mechanic] = Make<MechanicScreen>("Mechanic");
            SetRole(RaceSession.LocalRole);
        }

        T Make<T>(string name) where T : CrewScreen
        {
            var rt = UIKit.Stretch(_canvas.transform, name);
            var s = rt.gameObject.AddComponent<T>();
            s.Build(this, _session, _car, rt);
            rt.gameObject.SetActive(false);
            return s;
        }

        public void SetRole(CrewRole role)
        {
            RaceSession.LocalRole = role;
            bool driver = role == CrewRole.Driver;
            foreach (var kv in _screens) kv.Value.gameObject.SetActive(kv.Key == role);
            if (_hud) _hud.SetVisible(driver);
            if (_driver) _driver.InputEnabled = driver;
            if (_car.AI)
            {
                _car.AI.driving = !driver;
                _car.AI.manageEnergy = role != CrewRole.Engineer;
            }
            Cursor.visible = !driver;
            Cursor.lockState = CursorLockMode.None;
            if (driver) _rig.SetMode(RigMode.Driver, new Rect(0, 0, 1, 1));
            _session.Say(CrewRole.Driver, $"{role.ToString().ToUpper()} ON THE RADIO");
        }

        void Update() => Refresh();

        public void Refresh()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.tabKey.wasPressedThisFrame && Time.timeScale > 0f && TeamRoster.CanSwitchRoles)
                SetRole((CrewRole)(((int)RaceSession.LocalRole + 1) % 4));
            var role = RaceSession.LocalRole;
            if (role == CrewRole.Driver || !_screens.TryGetValue(role, out var screen)) return;
            // feed window: pit camera while our car is in the pit lane, TV camera otherwise
            bool pit = _car.Pit == PitPhase.Stopped || (_car.Pit != PitPhase.None && role == CrewRole.Mechanic);
            _rig.SetMode(pit ? RigMode.Pit : RigMode.TV, screen.FeedViewport());
        }
    }

    /// <summary>Base for a crew screen: header with role tabs, the opaque background with a feed window.</summary>
    public abstract class CrewScreen : MonoBehaviour
    {
        protected RaceSession S;
        protected RaceCar Car;
        protected CrewScreens Owner;
        protected RectTransform Root, Feed;
        PText _lap, _pos, _clock;
        readonly Button[] _tabs = new Button[4];
        protected abstract string Title { get; }
        protected abstract Color Accent { get; }

        public void Build(CrewScreens owner, RaceSession session, RaceCar car, RectTransform root)
        {
            Owner = owner;
            S = session;
            Car = car;
            Root = UIKit.Rect(root, "Board", UIKit.MC, Vector2.zero, new Vector2(1920, 1080));
            Feed = UIKit.Rect(Root, "Feed", UIKit.TL, Vector2.zero, Vector2.one);
            var bg = UIKit.Stretch(root, "Background").gameObject.AddComponent<HoleBackground>();
            bg.hole = Feed;
            bg.color = UIKit.Bg;
            bg.raycastTarget = false;
            bg.transform.SetAsFirstSibling();
            Root.SetAsLastSibling();
            // header
            UIKit.Box(root, "Header", UIKit.TL, new Vector2(0, 0), new Vector2(1920, 64), UIKit.Panel, Accent).rectTransform.anchorMax = UIKit.TR;
            var hdr = root.Find("Header") as RectTransform;
            hdr.sizeDelta = new Vector2(0, 64);
            UIKit.Label(root, "Title", Title, 4, UIKit.TextCol, TextAnchor.MiddleLeft, UIKit.TL, new Vector2(24, -6), new Vector2(700, 56));
            _lap = UIKit.Label(root, "Lap", "", 4, UIKit.Amber, TextAnchor.MiddleLeft, UIKit.TC, new Vector2(-260, -6), new Vector2(300, 56));
            _pos = UIKit.Label(root, "Pos", "", 4, UIKit.TextCol, TextAnchor.MiddleLeft, UIKit.TC, new Vector2(40, -6), new Vector2(180, 56));
            _clock = UIKit.Label(root, "Clock", "", 2, UIKit.Dim, TextAnchor.MiddleLeft, UIKit.TC, new Vector2(170, -6), new Vector2(200, 56));
            string[] names = { "DRIVER", "STRATEGY", "ENGINEER", "MECHANIC" };
            for (int i = 0; i < 4; i++)
            {
                var role = (CrewRole)i;
                _tabs[i] = UIKit.Button(root, names[i], UIKit.TR, new Vector2(-24 - (3 - i) * 162, -10), new Vector2(156, 44), () => owner.SetRole(role), false, 2);
            }
            UIKit.Label(root, "TabHint", "TAB", 2, UIKit.Dim, TextAnchor.MiddleRight, UIKit.TR, new Vector2(-24 - 4 * 162, -10), new Vector2(60, 44));
            BuildContent(Root);
        }

        protected abstract void BuildContent(RectTransform root);
        protected abstract void Tick();

        /// <summary>The TV feed window in normalised viewport coordinates.</summary>
        public Rect FeedViewport()
        {
            var corners = new Vector3[4];
            Feed.GetWorldCorners(corners);
            var canvas = Feed.GetComponentInParent<Canvas>();
            if (canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay && canvas.worldCamera)
            {
                var a = canvas.worldCamera.WorldToViewportPoint(corners[0]);
                var b = canvas.worldCamera.WorldToViewportPoint(corners[2]);
                return Rect.MinMaxRect(a.x, a.y, b.x, b.y);
            }
            float w = Mathf.Max(1, Screen.width), h = Mathf.Max(1, Screen.height);
            return Rect.MinMaxRect(corners[0].x / w, corners[0].y / h, corners[2].x / w, corners[2].y / h);
        }

        protected void SetFeed(Vector2 topLeft, Vector2 size, string label = "TV FEED")
        {
            Feed.anchoredPosition = topLeft;
            Feed.sizeDelta = size;
            var frame = UIKit.Box(Root, "FeedFrame", UIKit.TL, topLeft + new Vector2(-4, 4), size + new Vector2(8, 8), new Color(0, 0, 0, 0));
            frame.transform.SetAsLastSibling();
            UIKit.Fill(Root, "FeedTag", UIKit.TL, topLeft + new Vector2(10, -10), new Vector2(PText.Measure(label, 7, 2) + 20, 30), new Color(0, 0, 0, 0.6f));
            UIKit.Label(Root, "FeedLbl", label, 2, UIKit.Red, TextAnchor.MiddleLeft, UIKit.TL, topLeft + new Vector2(20, -10), new Vector2(300, 30));
        }

        void Update() => Refresh();

        public void Refresh()
        {
            if (S == null || Car == null) return;
            var t = Car.Timer;
            _lap.text = $"LAP {Mathf.Min(t.Lap, t.TotalLaps)}/{t.TotalLaps}";
            _pos.text = $"P{Car.Position}";
            int m = Mathf.FloorToInt(S.RaceClock / 60f);
            _clock.text = $"{m:00}:{S.RaceClock - m * 60f:00}";
            for (int i = 0; i < 4; i++) UIKit.SetSelected(_tabs[i], (int)RaceSession.LocalRole == i, Accent);
            Tick();
        }

        // ------------------------------------------------------------------ shared widgets
        protected static string GapText(RaceCar c) => c.Position == 1 ? "LEAD" : c.Pit != PitPhase.None ? "PIT" : $"+{c.GapToLeader:0.0}";

        protected Image Panel(string name, float x, float y, float w, float h, string label, Color? accent = null)
        {
            var img = UIKit.Box(Root, name, UIKit.TL, new Vector2(x, y), new Vector2(w, h), UIKit.Panel, accent);
            if (!string.IsNullOrEmpty(label))
                UIKit.Label(img.transform, "Lbl", label, 2, UIKit.Dim, TextAnchor.UpperLeft, UIKit.TL, new Vector2(16, -14), new Vector2(w - 32, 20));
            return img;
        }

        protected PText Text(Transform parent, string text, int scale, Color c, float x, float y, float w = 400, float h = 30, TextAnchor a = TextAnchor.MiddleLeft) =>
            UIKit.Label(parent, "T", text, scale, c, a, UIKit.TL, new Vector2(x, y), new Vector2(w, h));

        /// <summary>The radio log (last few calls), shared by strategist and engineer.</summary>
        protected List<PText> RadioLog(Transform parent, float x, float y, int rows)
        {
            var list = new List<PText>();
            for (int i = 0; i < rows; i++) list.Add(Text(parent, "", 2, UIKit.Dim, x, y - i * 28, 560, 24));
            return list;
        }

        protected void FillRadioLog(List<PText> rows)
        {
            for (int i = 0; i < rows.Count; i++)
            {
                int k = S.Radio.Count - 1 - i;
                if (k < 0) { rows[i].text = ""; continue; }
                var call = S.Radio[k];
                rows[i].text = $"{call.from.ToString().ToUpper().Substring(0, 3)}  {call.text}";
                rows[i].color = i == 0 ? UIKit.TextCol : UIKit.Dim;
            }
        }
    }

    /// <summary>Full-screen fill with a rectangular hole (the TV feed window).</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class HoleBackground : MaskableGraphic
    {
        public RectTransform hole;

        void LateUpdate() => SetVerticesDirty();

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = rectTransform.rect;
            if (!hole) { Quad(vh, r.xMin, r.yMin, r.xMax, r.yMax); return; }
            var corners = new Vector3[4];
            hole.GetWorldCorners(corners);
            var a = rectTransform.InverseTransformPoint(corners[0]);
            var b = rectTransform.InverseTransformPoint(corners[2]);
            Quad(vh, r.xMin, r.yMin, r.xMax, a.y);         // below
            Quad(vh, r.xMin, b.y, r.xMax, r.yMax);         // above
            Quad(vh, r.xMin, a.y, a.x, b.y);               // left
            Quad(vh, b.x, a.y, r.xMax, b.y);               // right
        }

        void Quad(VertexHelper vh, float x0, float y0, float x1, float y1)
        {
            if (x1 <= x0 || y1 <= y0) return;
            int i = vh.currentVertCount;
            Color32 c = color;
            vh.AddVert(new Vector3(x0, y0), c, Vector4.zero);
            vh.AddVert(new Vector3(x0, y1), c, Vector4.zero);
            vh.AddVert(new Vector3(x1, y1), c, Vector4.zero);
            vh.AddVert(new Vector3(x1, y0), c, Vector4.zero);
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i + 2, i + 3, i);
        }
    }
}
