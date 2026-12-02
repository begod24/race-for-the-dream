using System.Collections.Generic;
using PitLaneDreams.Race;
using UnityEngine;
using UnityEngine.UI;

namespace PitLaneDreams.UI
{
    /// <summary>
    /// Pixel track map: the circuit outline, the pit lane, coloured car dots (ours outlined) and, for the
    /// strategist's radar, a drifting rain cloud. Redrawn every frame (a few hundred quads).
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class Minimap : MaskableGraphic
    {
        public TrackData track;
        public float lineWidth = 5f;
        public float dotSize = 14f;
        public bool showRain;
        public Color lineColor = new Color(0.78f, 0.8f, 0.84f, 1f);

        readonly List<Vector2> _pts = new List<Vector2>();
        Vector2 _min, _max;
        float _scale;
        Vector2 _offset;

        protected override void Start()
        {
            base.Start();
            raycastTarget = false;
        }

        void Update() => SetVerticesDirty();

        void Prepare(Rect r)
        {
            if (track == null) return;
            if (_pts.Count == 0)
            {
                _min = new Vector2(float.MaxValue, float.MaxValue);
                _max = -_min;
                foreach (var p in track.Points)
                {
                    var v = new Vector2(p.x, p.z);
                    _min = Vector2.Min(_min, v);
                    _max = Vector2.Max(_max, v);
                }
                for (int i = 0; i < track.Count; i += 4) _pts.Add(new Vector2(track.Points[i].x, track.Points[i].z));
            }
            var size = _max - _min;
            _scale = Mathf.Min((r.width - 40f) / size.x, (r.height - 40f) / size.y);
            _offset = r.center - (_min + size * 0.5f) * _scale;
        }

        public Vector2 ToMap(Vector3 world) => new Vector2(world.x, world.z) * _scale + _offset;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (track == null) return;
            var r = rectTransform.rect;
            Prepare(r);

            if (showRain && RaceSession.Instance != null && RaceSession.Instance.RainForecastIntensity > 0f)
            {
                var s = RaceSession.Instance;
                var c = new Vector2(r.xMin + r.width * s.RainCloudUv.x, r.yMin + r.height * s.RainCloudUv.y);
                float rad = r.width * 0.28f;
                float a = Mathf.Clamp01(1.4f - Mathf.Abs(s.RainCloudUv.x - 0.5f));
                for (int ring = 3; ring >= 1; ring--)
                    Blob(vh, c, rad * ring / 3f, new Color(0.25f, 0.42f, 0.75f, (0.18f + 0.16f * (3 - ring)) * a * s.RainForecastIntensity), r);
            }

            // outline: thick pixel segments
            for (int i = 0; i < _pts.Count; i++)
            {
                var a = _pts[i] * _scale + _offset;
                var b = _pts[(i + 1) % _pts.Count] * _scale + _offset;
                Segment(vh, a, b, lineWidth, lineColor);
            }
            // pit lane
            if (track.pit_lane_xyz != null)
                for (int j = 0; j + 5 < track.pit_lane_xyz.Length; j += 3 * 4)
                {
                    var a = ToMap(new Vector3(track.pit_lane_xyz[j], 0, track.pit_lane_xyz[j + 2]));
                    int k = Mathf.Min(j + 12, track.pit_lane_xyz.Length - 3);
                    var b = ToMap(new Vector3(track.pit_lane_xyz[k], 0, track.pit_lane_xyz[k + 2]));
                    Segment(vh, a, b, lineWidth * 0.5f, new Color(lineColor.r, lineColor.g, lineColor.b, 0.45f));
                }
            // start line
            var s0 = ToMap(track.Points[0]);
            Square(vh, s0, lineWidth * 2.2f, UIKit.White);

            var session = RaceSession.Instance;
            if (session == null) return;
            RaceCar player = null;
            foreach (var car in session.Cars)
            {
                if (!car) continue;
                if (car.isPlayerTeam) { player = car; continue; }
                Square(vh, ToMap(car.transform.position), dotSize, car.teamColor);
            }
            if (player)
            {
                var p = ToMap(player.transform.position);
                Square(vh, p, dotSize + 8f, UIKit.Ink);
                Square(vh, p, dotSize + 4f, UIKit.Amber);
                Square(vh, p, dotSize - 2f, player.teamColor);
            }
        }

        static void Segment(VertexHelper vh, Vector2 a, Vector2 b, float w, Color c)
        {
            var d = b - a;
            if (d.sqrMagnitude < 1e-4f) return;
            var n = new Vector2(-d.y, d.x).normalized * (w * 0.5f);
            var e = d.normalized * (w * 0.5f);      // overlap the joints
            AddQuad(vh, a - e - n, a - e + n, b + e + n, b + e - n, c);
        }

        static void Square(VertexHelper vh, Vector2 p, float s, Color c)
        {
            float h = s * 0.5f;
            AddQuad(vh, p + new Vector2(-h, -h), p + new Vector2(-h, h), p + new Vector2(h, h), p + new Vector2(h, -h), c);
        }

        static void Blob(VertexHelper vh, Vector2 c, float rad, Color col, Rect clip)
        {
            float px = Mathf.Max(6f, rad / 6f);
            for (float y = -rad; y <= rad; y += px)
                for (float x = -rad; x <= rad; x += px)
                {
                    if (x * x / 1.4f + y * y > rad * rad) continue;
                    var p = c + new Vector2(x, y);
                    if (!clip.Contains(p)) continue;
                    AddQuad(vh, p, p + new Vector2(0, px), p + new Vector2(px, px), p + new Vector2(px, 0), col);
                }
        }

        static void AddQuad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color col)
        {
            int i = vh.currentVertCount;
            Color32 c32 = col;
            vh.AddVert(a, c32, Vector4.zero);
            vh.AddVert(b, c32, Vector4.zero);
            vh.AddVert(c, c32, Vector4.zero);
            vh.AddVert(d, c32, Vector4.zero);
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i + 2, i + 3, i);
        }
    }
}
