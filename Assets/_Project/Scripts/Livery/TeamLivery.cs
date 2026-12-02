using UnityEngine;

namespace PitLaneDreams.Livery
{
    /// <summary>A saved team livery (AI teams, default player team, or a player's saved design).</summary>
    [CreateAssetMenu(menuName = "Pit Lane Dreams/Team Livery", fileName = "Team_New")]
    public class TeamLivery : ScriptableObject
    {
        public LiveryData livery = new LiveryData();
    }
}
