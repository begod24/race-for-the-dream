using System.Collections.Generic;
using PitLaneDreams.Car;
using UnityEngine;

namespace PitLaneDreams.Race
{
    public enum CrewRole { Driver, Strategist, Engineer, Mechanic }
    public enum TeamOrder { Push, Balanced, SaveTyres, Harvest }
    public enum PitPhase { None, Entering, InLane, Stopped, Leaving }

    /// <summary>Per-car race state shared by every role: identity, standings, strategy, pit-stop phase.</summary>
    public class RaceCar : MonoBehaviour
    {
        public string teamName = "DREAM";
        public new string tag = "DRM";      // 3-letter timing-tower tag (hides Component.tag on purpose)
        public int number = 1;
        public Color teamColor = Color.red;
        public bool isPlayerTeam;

        public CarController Car { get; private set; }
        public LapTimer Timer { get; private set; }
        public AIDriver AI { get; private set; }
        public CarVisuals Visuals { get; private set; }

        // standings
        public int Position { get; set; } = 1;
        public float GapToLeader { get; set; }
        public float Interval { get; set; }
        public bool Finished { get; set; }
        public float FinishTime { get; set; }

        // strategy
        public bool BoxRequested { get; set; }
        public TyreCompound NextCompound { get; set; } = TyreCompound.Medium;
        /// <summary>Fit a spare front wing (nose) at the next stop.</summary>
        public bool ChangeNose { get; set; }
        /// <summary>Fit a spare rear wing at the next stop (slower: the whole assembly comes off).</summary>
        public bool ChangeRearWing { get; set; }
        /// <summary>Spare wings in the garage for this race.</summary>
        public int SpareFrontWings { get; set; } = 2;
        public int SpareRearWings { get; set; } = 1;
        public TeamOrder Order { get; set; } = TeamOrder.Balanced;
        public int Stops { get; set; }
        public readonly List<Vector2Int> Stints = new List<Vector2Int>();   // (compound, start lap)
        public float LastStopTime { get; set; }
        public float BestStopTime { get; set; } = float.PositiveInfinity;
        public int PlannedStopLap { get; set; }

        // pit lane
        public PitPhase Pit { get; set; }
        public Transform Box { get; set; }
        public int BoxIndex { get; set; }
        public float BoxOffset { get; set; }
        public bool ReleaseRequested { get; set; }
        public float StoppedAt { get; set; }
        public bool DriveThrough { get; set; }
        /// <summary>A human driver is driving the pit lane (limiter, hitting the marks); only parking is automatic.</summary>
        public bool ManualPit { get; set; }
        /// <summary>Metres from the box marks when the car stopped (0 = perfect).</summary>
        public float MarksError { get; set; }
        public bool SpeedingFlagged { get; set; }
        public float PenaltySeconds { get; set; }

        // gaps: race time when passing each 100 m mark
        public readonly List<float> MarkTimes = new List<float>();

        void Awake()
        {
            Car = GetComponent<CarController>();
            Timer = GetComponent<LapTimer>();
            AI = GetComponent<AIDriver>();
            Visuals = GetComponent<CarVisuals>();
        }

        public void Bind()
        {
            Car = GetComponent<CarController>();
            Timer = GetComponent<LapTimer>();
            AI = GetComponent<AIDriver>();
            Visuals = GetComponent<CarVisuals>();
        }

        public void StartStint(TyreCompound c)
        {
            Stints.Add(new Vector2Int((int)c, Timer ? Mathf.Min(Timer.Lap, Timer.TotalLaps) : 1));
        }

        /// <summary>Pose of the car stopped in its box.</summary>
        public Pose BoxPose()
        {
            var track = Timer.Track;
            var p = track.Points[track.Wrap(BoxIndex)] + track.Right(BoxIndex) * BoxOffset;
            return new Pose(p, Quaternion.LookRotation(track.Tangent(track.Wrap(BoxIndex)), Vector3.up));
        }
    }
}
