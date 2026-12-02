using System;
using PitLaneDreams.Car;
using UnityEngine;

namespace PitLaneDreams.Race
{
    /// <summary>
    /// Tracks a car along the centre line: laps, sectors, lap times, live delta to the best lap, race distance
    /// (for positions), X-mode zones and track limits. Feeds the car its track index for surface detection.
    /// </summary>
    public class LapTimer : MonoBehaviour
    {
        public TrackData Track { get; private set; }
        public int TotalLaps { get; set; } = 12;
        public int Lap { get; private set; } = 1;
        public float Distance { get; private set; }
        public int Sector { get; private set; }
        public float CurrentLapTime { get; private set; }
        public float LastLapTime { get; private set; }
        public float BestLapTime { get; private set; } = float.PositiveInfinity;
        public float RaceTime { get; private set; }
        public float[] SectorTimes { get; } = new float[3];
        public float[] LastSectorTimes { get; } = new float[3];
        public float[] BestSectors { get; } = { float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity };
        public bool InXModeZone { get; private set; }
        public bool Finished => Lap > TotalLaps;
        public bool Running { get; set; } = true;
        public int Index => _index;
        public float Delta { get; private set; }
        public float LateralOffset { get; private set; }
        public bool InPitLane { get; private set; }
        public int TrackLimitWarnings { get; private set; }

        /// <summary>Distance covered since the start (negative while still behind the line on the grid).</summary>
        public float RaceDistance => !_startCrossed && Distance > Track.length_m * 0.5f ? Distance - Track.length_m : (Lap - 1) * Track.length_m + Distance;

        public event Action<float> OnLapCompleted;
        public event Action<int, float> OnSectorCompleted;
        public event Action OnTrackLimits;

        int _index = -1;
        float _sectorStart;
        bool _armed, _startCrossed;
        float[] _bestTrace, _trace;
        CarController _car;
        float _offTrackTime;

        public void Init(TrackData track, int laps)
        {
            Track = track;
            TotalLaps = laps;
            _index = -1;
            _trace = new float[track.Count];
            _car = GetComponent<CarController>();
        }

        void Update() => Tick(Time.deltaTime);

        public void Tick(float dt)
        {
            if (Track == null) return;
            _index = Track.Nearest(transform.position, _index, _index < 0 ? 0 : 30);
            if (_car) { _car.Track = Track; _car.TrackIndex = _index; }
            LateralOffset = Track.LateralOffset(transform.position, _index);
            int pj = Track.PitIndex(_index);
            InPitLane = pj >= 0 && LateralOffset > Track.HalfWidth(_index, true) + 2.5f;
            if (Finished || !Running) { Distance = Track.distance[_index]; return; }

            float d = Track.distance[_index];
            CurrentLapTime += dt;
            RaceTime += dt;

            // arm only after passing the middle of the lap, so starting on the grid (just behind the line)
            // doesn't count the first line crossing as a completed lap
            if (d > Track.length_m * 0.4f && d < Track.length_m * 0.6f) _armed = true;
            bool crossed = d < Track.length_m * 0.1f && Distance > Track.length_m * 0.9f;
            if (crossed && !_startCrossed) _startCrossed = true;
            if (_armed && crossed)
            {
                CompleteSector(2);
                _armed = false;
                LastLapTime = CurrentLapTime;
                for (int s = 0; s < 3; s++) LastSectorTimes[s] = SectorTimes[s];
                if (LastLapTime < BestLapTime)
                {
                    BestLapTime = LastLapTime;
                    _bestTrace = (float[])_trace.Clone();
                }
                OnLapCompleted?.Invoke(LastLapTime);
                if (_car) { _car.ResetLapEnergy(); _car.TyreAgeLaps += 1f; }
                CurrentLapTime = 0f;
                _sectorStart = 0f;
                Array.Clear(_trace, 0, _trace.Length);
                Lap++;
            }
            int sector = Track.SectorOf(d);
            if (sector > Sector && sector - Sector == 1) CompleteSector(Sector);
            Sector = sector;
            Distance = d;
            InXModeZone = Track.InXModeZone(d);
            if (_startCrossed) _trace[_index] = CurrentLapTime;
            if (_bestTrace != null && _bestTrace[_index] > 0f) Delta = Mathf.Lerp(Delta, CurrentLapTime - _bestTrace[_index], 1f - Mathf.Exp(-dt * 6f));

            // track limits: all four wheels beyond the white line for a moment
            float half = Track.HalfWidth(_index, LateralOffset > 0);
            bool off = Mathf.Abs(LateralOffset) > half + 1.4f && !InPitLane && pj < 0;
            _offTrackTime = off ? _offTrackTime + dt : 0f;
            if (_offTrackTime > 0.6f && _offTrackTime - dt <= 0.6f)
            {
                TrackLimitWarnings++;
                OnTrackLimits?.Invoke();
            }
        }

        void CompleteSector(int s)
        {
            float t = CurrentLapTime - _sectorStart;
            SectorTimes[s] = t;
            if (t < BestSectors[s]) BestSectors[s] = t;
            _sectorStart = CurrentLapTime;
            OnSectorCompleted?.Invoke(s, t);
        }

        /// <summary>Pose on the centre line closest to the car (for the reset key).</summary>
        public Pose ResetPose()
        {
            int i = Mathf.Max(0, _index);
            var fwd = Track.Tangent(i);
            return new Pose(Track.Points[i] + Vector3.up * 0.5f, Quaternion.LookRotation(fwd, Vector3.up));
        }

        public static string FormatTime(float t)
        {
            if (float.IsInfinity(t) || t <= 0f) return "-:--.---";
            int m = (int)(t / 60f);
            return $"{m}:{t - m * 60f:00.000}";
        }
    }
}
