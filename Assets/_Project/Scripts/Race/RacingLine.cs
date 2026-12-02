using UnityEngine;

namespace PitLaneDreams.Race
{
    /// <summary>
    /// A smoothed racing line (lateral offsets from the centre line, kept inside the track) and the speed profile a
    /// car can carry along it: cornering limit from grip + downforce, then a backward pass for braking zones.
    /// Used by the AI drivers and the strategist's lap-time predictions.
    /// </summary>
    public class RacingLine
    {
        public readonly TrackData Track;
        public readonly float[] Offset;        // + = right of the centre line
        public readonly float[] Speed;         // m/s, before any pace factor
        public readonly float[] Curvature;     // 1/m, signed (+ = turning right)

        public RacingLine(TrackData track, float mu = 1.62f, float mass = 820f, float clA = 3.6f, float margin = 1.6f)
        {
            Track = track;
            int n = track.Count;
            Offset = new float[n];
            Speed = new float[n];
            Curvature = new float[n];
            var pts = track.Points;
            var right = new Vector3[n];
            for (int i = 0; i < n; i++) right[i] = track.Right(i);

            // relax towards the neighbours' midpoint (wide stencil ~ minimum curvature), clamped to the track
            for (int pass = 0; pass < 3; pass++)
            {
                int k = pass == 0 ? 6 : pass == 1 ? 3 : 1;
                for (int it = 0; it < 220; it++)
                {
                    for (int i = 0; i < n; i++)
                    {
                        int a = track.Wrap(i - k), b = track.Wrap(i + k);
                        var pa = pts[a] + right[a] * Offset[a];
                        var pb = pts[b] + right[b] * Offset[b];
                        var p = pts[i] + right[i] * Offset[i];
                        float o = Offset[i] + Vector3.Dot((pa + pb) * 0.5f - p, right[i]) * 0.6f;
                        float lo = -track.HalfWidth(i, false) + margin, hi = track.HalfWidth(i, true) - margin;
                        Offset[i] = Mathf.Clamp(o, Mathf.Min(lo, 0f), Mathf.Max(hi, 0f));
                    }
                }
            }

            // curvature of the line from 3-point circles
            for (int i = 0; i < n; i++)
            {
                var p0 = LinePoint(i - 2);
                var p1 = LinePoint(i);
                var p2 = LinePoint(i + 2);
                Curvature[i] = SignedCurvature(p0, p1, p2);
            }
            var smooth = new float[n];
            for (int i = 0; i < n; i++)
            {
                float s = 0;
                for (int j = -2; j <= 2; j++) s += Curvature[track.Wrap(i + j)];
                smooth[i] = s / 5f;
            }
            System.Array.Copy(smooth, Curvature, n);

            // cornering limit: v^2 * k = mu (g + kd v^2)  ->  v^2 = mu g / (k - mu kd)
            const float g = 9.81f;
            float kd = 0.5f * 1.2f * clA / mass;
            for (int i = 0; i < n; i++)
            {
                float k = Mathf.Abs(Curvature[i]);
                float den = k - mu * kd;
                Speed[i] = den <= 1e-5f ? 95f : Mathf.Min(95f, Mathf.Sqrt(mu * g / den));
            }
            // braking: v_i^2 <= v_{i+1}^2 + 2 a(v) ds, two laps backwards so the wrap is consistent
            float ds = track.SampleSpacing;
            for (int pass = 0; pass < 2 * n; pass++)
            {
                int i = track.Wrap(-pass - 1), nx = track.Wrap(i + 1);
                float v = Speed[nx];
                float decel = mu * (g + kd * v * v) * 0.82f + 0.5f * 1.2f * 1.1f * v * v / mass;
                Speed[i] = Mathf.Min(Speed[i], Mathf.Sqrt(v * v + 2f * decel * ds));
            }
        }

        public Vector3 LinePoint(int i)
        {
            i = Track.Wrap(i);
            return Track.Points[i] + Track.Right(i) * Offset[i];
        }

        /// <summary>Point on the line a fractional number of samples ahead of i, with an extra lateral shift.</summary>
        public Vector3 PointAhead(int i, float samples, float extraOffset, float? overrideOffset = null)
        {
            int a = Mathf.FloorToInt(samples);
            float f = samples - a;
            int i0 = Track.Wrap(i + a), i1 = Track.Wrap(i + a + 1);
            float o0 = (overrideOffset ?? Offset[i0]) + extraOffset, o1 = (overrideOffset ?? Offset[i1]) + extraOffset;
            var p0 = Track.Points[i0] + Track.Right(i0) * o0;
            var p1 = Track.Points[i1] + Track.Right(i1) * o1;
            return Vector3.Lerp(p0, p1, f);
        }

        /// <summary>Estimated lap time at a pace factor (strategist predictions).</summary>
        public float LapTime(float pace = 1f)
        {
            float t = 0, ds = Track.SampleSpacing;
            for (int i = 0; i < Speed.Length; i++) t += ds / Mathf.Max(5f, Speed[i] * pace * 0.93f);
            return t;
        }

        static float SignedCurvature(Vector3 a, Vector3 b, Vector3 c)
        {
            var ab = new Vector2(b.x - a.x, b.z - a.z);
            var bc = new Vector2(c.x - b.x, c.z - b.z);
            var ac = new Vector2(c.x - a.x, c.z - a.z);
            float cross = ab.x * bc.y - ab.y * bc.x;          // > 0 = turning left (x right, z forward)
            float den = ab.magnitude * bc.magnitude * ac.magnitude;
            return den < 1e-4f ? 0f : -2f * cross / den;
        }
    }
}
