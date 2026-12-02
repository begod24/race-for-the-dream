using UnityEngine;

namespace PitLaneDreams.Livery
{
    /// <summary>
    /// Curated colours for the livery editor. Free colour picking is allowed but clamped so every livery keeps the
    /// muted retro look (no neon, no pure black/white).
    /// </summary>
    [CreateAssetMenu(menuName = "Pit Lane Dreams/Livery Palette", fileName = "LiveryPalette")]
    public class LiveryPalette : ScriptableObject
    {
        public Color32[] presets =
        {
            new Color32(150, 34, 40, 255), new Color32(120, 30, 34, 255), new Color32(178, 74, 40, 255),
            new Color32(196, 120, 44, 255), new Color32(178, 146, 54, 255), new Color32(176, 150, 86, 255),
            new Color32(22, 82, 66, 255), new Color32(46, 104, 70, 255), new Color32(70, 110, 96, 255),
            new Color32(34, 52, 96, 255), new Color32(44, 84, 128, 255), new Color32(84, 110, 150, 255),
            new Color32(74, 52, 104, 255), new Color32(120, 70, 96, 255), new Color32(214, 210, 202, 255),
            new Color32(176, 172, 164, 255), new Color32(110, 112, 118, 255), new Color32(62, 64, 70, 255),
            new Color32(36, 36, 40, 255), new Color32(26, 26, 30, 255),
        };
        public bool allowCustomColors = true;
        [Range(0f, 1f)] public float maxSaturation = 0.75f;
        [Range(0f, 1f)] public float minValue = 0.10f;
        [Range(0f, 1f)] public float maxValue = 0.88f;

        public Color32 ClampToStyle(Color color)
        {
            Color.RGBToHSV(color, out float h, out float s, out float v);
            s = Mathf.Min(s, maxSaturation);
            v = Mathf.Clamp(v, minValue, maxValue);
            return Color.HSVToRGB(h, s, v);
        }
    }
}
