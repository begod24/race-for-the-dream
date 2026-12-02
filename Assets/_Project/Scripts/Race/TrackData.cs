using System;
using UnityEngine;

namespace PitLaneDreams.Race
{
    /// <summary>Track description exported by ArtSource/tools/build_circuit.py (Data/Tracks/*.json, Unity space).</summary>
    [Serializable]
    public class TrackData
    {
        public string name;
        public float length_m;
        public int laps_default = 12;
        public float[] centerline_xyz;
        public float[] width_left;
        public float[] width_right;
        public float[] distance;
        public float[] sectors_m;
        public float[] xmode_zones_flat;
        public float[] pit_lane_xyz;
        public float pit_speed_limit_kmh = 80f;

        [NonSerialized] Vector3[] _points;

        public static TrackData Load(TextAsset json) => json ? JsonUtility.FromJson<TrackData>(json.text) : null;

        public int Count => Points.Length;

        public Vector3[] Points
        {
            get
            {
                if (_points != null) return _points;
                int n = centerline_xyz.Length / 3;
                _points = new Vector3[n];
                for (int i = 0; i < n; i++)
                    _points[i] = new Vector3(centerline_xyz[i * 3], centerline_xyz[i * 3 + 1], centerline_xyz[i * 3 + 2]);
                return _points;
            }
        }

        public Vector3 Tangent(int i)
        {
            int n = Count;
            return (Points[(i + 1) % n] - Points[(i - 1 + n) % n]).normalized;
        }

        /// <summary>Nearest centre-line sample, searching a window around a hint (or everything when hint &lt; 0).</summary>
        public int Nearest(Vector3 p, int hint = -1, int window = 40)
        {
            int n = Count, best = 0;
            float bestD = float.MaxValue;
            int from = hint < 0 ? 0 : hint - window, to = hint < 0 ? n : hint + window;
            for (int k = from; k < to; k++)
            {
                int i = ((k % n) + n) % n;
                float d = (Points[i] - p).sqrMagnitude;
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        public bool InXModeZone(float d)
        {
            if (xmode_zones_flat == null) return false;
            for (int i = 0; i + 1 < xmode_zones_flat.Length; i += 2)
                if (d >= xmode_zones_flat[i] && d <= xmode_zones_flat[i + 1]) return true;
            return false;
        }

        public int Wrap(int i) => ((i % Count) + Count) % Count;

        /// <summary>Unit vector to the driver's right at sample i (Unity is left-handed: up x forward = right).</summary>
        public Vector3 Right(int i) => Vector3.Cross(Vector3.up, Tangent(Wrap(i))).normalized;

        /// <summary>Signed lateral offset of p from the centre line at sample i (+ = right of the racing direction).</summary>
        public float LateralOffset(Vector3 p, int i) => Vector3.Dot(p - Points[Wrap(i)], Right(i));

        public float HalfWidth(int i, bool right)
        {
            i = Wrap(i);
            var a = right ? width_right : width_left;
            return a != null && i < a.Length ? a[i] : 6.5f;
        }

        public float SampleSpacing => length_m / Count;

        // ------------------------------------------------------------- pit lane
        [NonSerialized] float[] _pitOffset;
        [NonSerialized] int _pitStart = -1;

        /// <summary>Centre-line sample where the pit lane splits off, and how many samples it runs for.</summary>
        public int PitStart { get { BuildPit(); return _pitStart; } }
        public int PitLength { get { BuildPit(); return _pitOffset.Length; } }

        void BuildPit()
        {
            if (_pitOffset != null) return;
            int m = pit_lane_xyz != null ? pit_lane_xyz.Length / 3 : 0;
            _pitOffset = new float[m];
            if (m == 0) { _pitStart = 0; return; }
            var first = new Vector3(pit_lane_xyz[0], pit_lane_xyz[1], pit_lane_xyz[2]);
            _pitStart = Nearest(first);
            for (int j = 0; j < m; j++)
            {
                var p = new Vector3(pit_lane_xyz[j * 3], pit_lane_xyz[j * 3 + 1], pit_lane_xyz[j * 3 + 2]);
                _pitOffset[j] = LateralOffset(p, _pitStart + j);
            }
        }

        /// <summary>Samples since the pit lane split (-1 when sample i is not alongside the pit lane).</summary>
        public int PitIndex(int i)
        {
            BuildPit();
            int j = Wrap(i - _pitStart);
            return j < _pitOffset.Length ? j : -1;
        }

        /// <summary>Lateral offset of the pit lane's fast lane at centre-line sample i (0 when not in the pit zone).</summary>
        public float PitOffset(int i)
        {
            int j = PitIndex(i);
            return j < 0 ? 0f : _pitOffset[j];
        }

        public int SectorOf(float d)
        {
            if (sectors_m == null || sectors_m.Length < 3) return 0;
            return d >= sectors_m[2] ? 2 : d >= sectors_m[1] ? 1 : 0;
        }
    }
}
