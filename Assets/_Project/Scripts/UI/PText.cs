using PitLaneDreams.Livery;
using UnityEngine;
using UnityEngine.UI;

namespace PitLaneDreams.UI
{
    /// <summary>
    /// Pixel-font text as a uGUI graphic: each lit font pixel is a quad (horizontal runs merged), snapped to the
    /// screen pixel grid so it stays crisp at any resolution. 5x7 or 3x5 glyphs, integer scale, optional drop shadow.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class PText : MaskableGraphic
    {
        [SerializeField] string _text = "";
        [SerializeField] int _scale = 3;
        [SerializeField] int _font = 7;
        public TextAnchor alignment = TextAnchor.UpperLeft;
        public bool shadow = true;
        public Color shadowColor = new Color(0f, 0f, 0f, 0.55f);
        public int letterSpacing;

        public string text
        {
            get => _text;
            set
            {
                if (_text == value) return;
                _text = value ?? "";
                SetVerticesDirty();
            }
        }

        public int scale
        {
            get => _scale;
            set { if (_scale == value) return; _scale = Mathf.Max(1, value); SetVerticesDirty(); }
        }

        public int font
        {
            get => _font;
            set { if (_font == value) return; _font = value == 5 ? 5 : 7; SetVerticesDirty(); }
        }

        public float PreferredWidth => Measure(_text, _font, _scale, letterSpacing);

        /// <summary>Width of the longest line.</summary>
        public static float Measure(string s, int font, int scale, int spacing = 0)
        {
            if (string.IsNullOrEmpty(s)) return 0f;
            int adv = PixelFont.AdvanceOf(font) + spacing;
            float w = 0f;
            foreach (var line in s.Split('\n'))
                if (line.Length > 0) w = Mathf.Max(w, (line.Length * adv - 1 - spacing) * scale);
            return w;
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (string.IsNullOrEmpty(_text)) return;
            var r = rectTransform.rect;
            int gw = PixelFont.GlyphWidth(_font), gh = PixelFont.GlyphHeight(_font);
            int adv = PixelFont.AdvanceOf(_font) + letterSpacing;
            var lines = _text.Split('\n');
            float lineH = (gh + 3) * _scale;
            float h = gh * _scale + (lines.Length - 1) * lineH;
            float yTop = alignment switch
            {
                TextAnchor.MiddleLeft or TextAnchor.MiddleCenter or TextAnchor.MiddleRight => r.center.y + h * 0.5f,
                TextAnchor.LowerLeft or TextAnchor.LowerCenter or TextAnchor.LowerRight => r.yMin + h,
                _ => r.yMax,
            };
            float sf = canvas ? canvas.scaleFactor : 1f;
            _builtSf = sf;
            var shadowCol = shadowColor * new Color(1, 1, 1, color.a);
            for (int pass = shadow ? 0 : 1; pass < 2; pass++)
                for (int li = 0; li < lines.Length; li++)
                {
                    string line = lines[li];
                    float w = Measure(line, _font, _scale, letterSpacing);
                    float x0 = alignment switch
                    {
                        TextAnchor.UpperCenter or TextAnchor.MiddleCenter or TextAnchor.LowerCenter => r.center.x - w * 0.5f,
                        TextAnchor.UpperRight or TextAnchor.MiddleRight or TextAnchor.LowerRight => r.xMax - w,
                        _ => r.xMin,
                    };
                    float o = pass == 0 ? Mathf.Max(1f, _scale * 0.67f) : 0f;
                    Emit(vh, line, x0 + o, yTop - li * lineH - o, gw, adv, pass == 0 ? shadowCol : color, sf);
                }
        }

        void Emit(VertexHelper vh, string line, float x0, float yTop, int gw, int adv, Color col, float sf)
        {
            float s = _scale;
            float cx = x0;
            foreach (char ch in line)
            {
                if (PixelFont.TryGlyph(ch, _font, out string bits))
                {
                    int rows = bits.Length / gw;
                    for (int gy = 0; gy < rows; gy++)
                    {
                        int gx = 0;
                        while (gx < gw)
                        {
                            if (bits[gy * gw + gx] != '1') { gx++; continue; }
                            int start = gx;
                            while (gx < gw && bits[gy * gw + gx] == '1') gx++;
                            Quad(vh, cx + start * s, yTop - (gy + 1) * s, cx + gx * s, yTop - gy * s, col, sf);
                        }
                    }
                }
                cx += adv * s;
            }
        }

        float _builtSf = -1f;

        void LateUpdate() => Resnap();

        /// <summary>Rebuild when the canvas scale changed since the glyphs were snapped (window resize, render to texture).</summary>
        public void Resnap()
        {
            if (_builtSf > 0f && canvas && !Mathf.Approximately(canvas.scaleFactor, _builtSf)) SetVerticesDirty();
        }

        static float Snap(float v, float sf) => Mathf.Round(v * sf) / sf;

        static void Quad(VertexHelper vh, float xa, float ya, float xb, float yb, Color c, float sf)
        {
            xa = Snap(xa, sf); xb = Snap(xb, sf); ya = Snap(ya, sf); yb = Snap(yb, sf);
            int i = vh.currentVertCount;
            Color32 c32 = c;
            vh.AddVert(new Vector3(xa, ya), c32, Vector4.zero);
            vh.AddVert(new Vector3(xa, yb), c32, Vector4.zero);
            vh.AddVert(new Vector3(xb, yb), c32, Vector4.zero);
            vh.AddVert(new Vector3(xb, ya), c32, Vector4.zero);
            vh.AddTriangle(i, i + 1, i + 2);
            vh.AddTriangle(i + 2, i + 3, i);
        }
    }
}
