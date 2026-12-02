using UnityEngine;

namespace PitLaneDreams.Render
{
    /// <summary>
    /// Procedural particle textures and materials (no art files): a soft round puff, a thin soft streak (rain,
    /// sparks), a billowy cloud and a carbon chip. Built once, bilinear-filtered so effects stay soft even through
    /// the low-res "pixel" render.
    /// </summary>
    public static class FxTextures
    {
        static Texture2D _soft, _streak, _cloud, _chip;
        static Material _alpha, _add, _streakAlpha, _streakAdd, _cloudMat, _chipMat;

        public static Texture2D Soft => _soft ? _soft : (_soft = Build(64, 64, (u, v) =>
        {
            float d = Mathf.Sqrt(u * u + v * v);
            float a = Mathf.Clamp01(1f - d);
            return a * a * (3f - 2f * a);
        }));

        public static Texture2D Streak => _streak ? _streak : (_streak = Build(16, 64, (u, v) =>
        {
            float x = Mathf.Clamp01(1f - Mathf.Abs(u) * 1.15f);
            float y = Mathf.Clamp01(1f - Mathf.Abs(v));
            return Mathf.Pow(x, 2.2f) * Mathf.Sqrt(y);
        }));

        public static Texture2D Cloud => _cloud ? _cloud : (_cloud = Build(128, 128, (u, v) =>
        {
            // a few overlapping puffs, eroded by value noise
            float n = Fbm(u * 2.2f + 7.1f, v * 2.2f + 3.3f);
            float d = Mathf.Sqrt(u * u * 0.8f + v * v * 1.6f);
            float body = Mathf.Clamp01(1.05f - d * 1.1f + (n - 0.5f) * 0.9f);
            return Mathf.SmoothStep(0f, 1f, body) * (v < 0.25f ? 1f : Mathf.Lerp(1f, 0.75f, (v - 0.25f)));
        }));

        public static Texture2D Chip => _chip ? _chip : (_chip = Build(16, 16, (u, v) =>
            Mathf.Abs(u) < 0.8f && Mathf.Abs(v + u * 0.4f) < 0.55f ? 1f : 0f, FilterMode.Point));

        public static Material Alpha => _alpha ? _alpha : (_alpha = Make(Soft, false, "Fx_SoftAlpha"));
        public static Material Additive => _add ? _add : (_add = Make(Soft, true, "Fx_SoftAdd"));
        public static Material StreakAlpha => _streakAlpha ? _streakAlpha : (_streakAlpha = Make(Streak, false, "Fx_StreakAlpha"));
        public static Material StreakAdditive => _streakAdd ? _streakAdd : (_streakAdd = Make(Streak, true, "Fx_StreakAdd"));
        public static Material Clouds => _cloudMat ? _cloudMat : (_cloudMat = Make(Cloud, false, "Fx_Clouds"));
        public static Material Chips => _chipMat ? _chipMat : (_chipMat = Make(Chip, false, "Fx_Chips"));

        static Texture2D Build(int w, int h, System.Func<float, float, float> alpha, FilterMode filter = FilterMode.Bilinear)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = filter, hideFlags = HideFlags.DontSave };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w * 2f - 1f, v = (y + 0.5f) / h * 2f - 1f;
                    px[y * w + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(alpha(u, v)) * 255f));
                }
            tex.SetPixels32(px);
            tex.Apply(true, false);
            return tex;
        }

        static Material Make(Texture2D tex, bool additive, string name)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit")) { name = name, hideFlags = HideFlags.DontSave };
            m.SetTexture("_BaseMap", tex);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", additive ? 2f : 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
            m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            if (additive) m.EnableKeyword("_BLENDMODE_ADD");
            m.renderQueue = 3000;
            return m;
        }

        static float Fbm(float x, float y)
        {
            float s = 0f, a = 0.5f;
            for (int o = 0; o < 4; o++)
            {
                s += a * Mathf.PerlinNoise(x, y);
                x *= 2.03f;
                y *= 2.03f;
                a *= 0.5f;
            }
            return s / 0.9375f;
        }
    }
}
