using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace PitLaneDreams.UI
{
    /// <summary>
    /// Code-first uGUI kit in the game's style: dark navy panels with a pixel border and a coloured top strip,
    /// crisp pixel-font text (<see cref="PText"/>), chunky buttons, segmented bars. 1920x1080 reference canvas.
    /// </summary>
    public static class UIKit
    {
        public static readonly Color Bg = new Color(0.055f, 0.06f, 0.08f, 1f);
        public static readonly Color Panel = new Color(0.075f, 0.085f, 0.11f, 0.94f);
        public static readonly Color Panel2 = new Color(0.14f, 0.15f, 0.19f, 0.96f);
        public static readonly Color Row = new Color(0.11f, 0.12f, 0.155f, 1f);
        public static readonly Color Line = new Color(0.27f, 0.29f, 0.35f, 1f);
        public static readonly Color TextCol = new Color(0.93f, 0.92f, 0.88f, 1f);
        public static readonly Color Dim = new Color(0.52f, 0.55f, 0.62f, 1f);
        public static readonly Color Ink = new Color(0.07f, 0.07f, 0.09f, 1f);
        public static readonly Color Amber = new Color(0.90f, 0.75f, 0.20f, 1f);
        public static readonly Color Green = new Color(0.36f, 0.78f, 0.47f, 1f);
        public static readonly Color Red = new Color(0.86f, 0.27f, 0.23f, 1f);
        public static readonly Color Blue = new Color(0.30f, 0.54f, 0.87f, 1f);
        public static readonly Color Purple = new Color(0.66f, 0.40f, 0.88f, 1f);
        public static readonly Color White = new Color(0.92f, 0.92f, 0.9f, 1f);

        public static readonly Vector2 TL = new Vector2(0, 1), TC = new Vector2(0.5f, 1), TR = new Vector2(1, 1);
        public static readonly Vector2 ML = new Vector2(0, 0.5f), MC = new Vector2(0.5f, 0.5f), MR = new Vector2(1, 0.5f);
        public static readonly Vector2 BL = new Vector2(0, 0), BC = new Vector2(0.5f, 0), BR = new Vector2(1, 0);

        public static Color CompoundColor(Car.TyreCompound c) => c switch
        {
            Car.TyreCompound.Soft => Red,
            Car.TyreCompound.Medium => Amber,
            Car.TyreCompound.Hard => White,
            Car.TyreCompound.Inter => Green,
            _ => Blue,
        };

        public static string CompoundLetter(Car.TyreCompound c) => c switch
        {
            Car.TyreCompound.Soft => "S",
            Car.TyreCompound.Medium => "M",
            Car.TyreCompound.Hard => "H",
            Car.TyreCompound.Inter => "I",
            _ => "W",
        };

        public static Color TempColor(float t, Car.TyreCompound c)
        {
            var (lo, hi) = Car.CarController.Window(c);
            if (t < lo - 12f) return Blue;
            if (t < lo) return Color.Lerp(Blue, Green, (t - lo + 12f) / 12f);
            if (t <= hi) return Green;
            if (t <= hi + 10f) return Amber;
            return Red;
        }

        // ------------------------------------------------------------------ canvas
        public static Canvas CreateCanvas(string name, int sortOrder = 0)
        {
            var go = new GameObject(name, typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortOrder;
            canvas.pixelPerfect = true;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            EnsureEventSystem();
            return canvas;
        }

        public static void EnsureEventSystem()
        {
            if (UnityEngine.Object.FindFirstObjectByType<EventSystem>()) return;
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        }

        public static RectTransform Rect(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = anchor;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        public static RectTransform Stretch(Transform parent, string name)
        {
            var rt = Rect(parent, name, Vector2.zero, Vector2.zero, Vector2.zero);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = MC;
            rt.sizeDelta = Vector2.zero;
            return rt;
        }

        static Sprite _frame, _white;

        /// <summary>9-sliced panel: flat fill with a 2-pixel lighter border.</summary>
        public static Sprite FrameSprite
        {
            get
            {
                if (_frame) return _frame;
                var tex = new Texture2D(8, 8, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[64];
                for (int y = 0; y < 8; y++)
                    for (int x = 0; x < 8; x++)
                    {
                        bool edge = x < 2 || y < 2 || x > 5 || y > 5;
                        px[y * 8 + x] = edge ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
                    }
                tex.SetPixels32(px);
                tex.Apply();
                _frame = Sprite.Create(tex, new UnityEngine.Rect(0, 0, 8, 8), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(3, 3, 3, 3));
                return _frame;
            }
        }

        public static Sprite WhiteSprite => _white ? _white : (_white = Sprite.Create(Texture2D.whiteTexture, new UnityEngine.Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f)));

        public static Image Box(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Color color, Color? accent = null, bool border = true)
        {
            var rt = Rect(parent, name, anchor, pos, size);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            if (border)
            {
                var b = Stretch(rt, "Border").gameObject.AddComponent<Image>();
                b.sprite = FrameSprite;
                b.type = Image.Type.Sliced;
                b.pixelsPerUnitMultiplier = 0.667f;   // 3-unit border lines
                b.color = Line;
                b.raycastTarget = false;
            }
            if (accent.HasValue)
            {
                var bar = Rect(rt, "Accent", TL, Vector2.zero, new Vector2(size.x, 5f));
                bar.anchorMin = TL;
                bar.anchorMax = TR;
                bar.pivot = TC;
                bar.sizeDelta = new Vector2(0f, 5f);
                var bi = bar.gameObject.AddComponent<Image>();
                bi.color = accent.Value;
                bi.raycastTarget = false;
            }
            return img;
        }

        /// <summary>A flat rectangle without border (bars, chips, LEDs).</summary>
        public static Image Fill(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Color color) =>
            Box(parent, name, anchor, pos, size, color, null, false);

        public static PText Label(Transform parent, string name, string text, int scale, Color color, TextAnchor align,
                                  Vector2 anchor, Vector2 pos, Vector2 boxSize, int font = 7)
        {
            var rt = Rect(parent, name, anchor, pos, boxSize);
            var t = rt.gameObject.AddComponent<PText>();
            t.font = font;
            t.scale = scale;
            t.text = text;
            t.color = color;
            t.alignment = align;
            t.raycastTarget = false;
            return t;
        }

        public static Button Button(Transform parent, string label, Vector2 anchor, Vector2 pos, Vector2 size, Action onClick,
                                    bool primary = false, int textScale = 4)
        {
            var img = Box(parent, "Button_" + label, anchor, pos, size, primary ? Amber : Panel2);
            img.raycastTarget = true;
            // pressed-look bottom edge
            var lip = Rect(img.transform, "Lip", BL, Vector2.zero, new Vector2(size.x, 5f));
            lip.anchorMin = BL;
            lip.anchorMax = BR;
            lip.pivot = BC;
            lip.sizeDelta = new Vector2(0, 5f);
            var li = lip.gameObject.AddComponent<Image>();
            li.color = new Color(0, 0, 0, 0.35f);
            li.raycastTarget = false;
            var b = img.gameObject.AddComponent<Button>();
            var colors = b.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.22f, 1.22f, 1.22f, 1f);
            colors.selectedColor = new Color(1.12f, 1.12f, 1.12f, 1f);
            colors.pressedColor = new Color(0.78f, 0.78f, 0.78f, 1f);
            colors.colorMultiplier = 1.25f;
            colors.fadeDuration = 0.05f;
            b.colors = colors;
            b.onClick.AddListener(() => onClick?.Invoke());
            Label(img.transform, "Label", label, textScale, primary ? Ink : TextCol, TextAnchor.MiddleCenter, MC, new Vector2(0, 2), size);
            return b;
        }

        public static PText ButtonLabel(Button b) => b.GetComponentInChildren<PText>();

        /// <summary>Set a toggle-style button's look (selected = filled with the accent colour).</summary>
        public static void SetSelected(Button b, bool on, Color accent)
        {
            var img = b.GetComponent<Image>();
            img.color = on ? accent : Panel2;
            var t = ButtonLabel(b);
            if (t) t.color = on ? Ink : TextCol;
        }

        /// <summary>Horizontal fill bar: returns the fill image (set fillAmount 0..1).</summary>
        public static Image Bar(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Color fill)
        {
            var bg = Fill(parent, name, anchor, pos, size, new Color(0, 0, 0, 0.55f));
            var f = Fill(bg.transform, "Fill", ML, Vector2.zero, size, fill);
            f.type = Image.Type.Filled;
            f.fillMethod = Image.FillMethod.Horizontal;
            f.sprite = WhiteSprite;
            f.fillAmount = 0.5f;
            return f;
        }

        /// <summary>Segmented bar (battery style): returns the segment images, left to right.</summary>
        public static Image[] Segments(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, int count, float gap = 4f)
        {
            var root = Rect(parent, name, anchor, pos, size);
            var list = new Image[count];
            float w = (size.x - gap * (count - 1)) / count;
            for (int i = 0; i < count; i++)
                list[i] = Fill(root, $"Seg{i}", BL, new Vector2(i * (w + gap), 0), new Vector2(w, size.y), Panel2);
            return list;
        }

        public static void SetSegments(Image[] segs, float value01, Color on, Color off)
        {
            float v = value01 * segs.Length;
            for (int i = 0; i < segs.Length; i++)
            {
                float f = Mathf.Clamp01(v - i);
                segs[i].color = f >= 0.999f ? on : f > 0f ? Color.Lerp(off, on, 0.35f + 0.4f * f) : off;
            }
        }

        /// <summary>A small pixel tyre icon: coloured ring with the compound letter.</summary>
        public static RectTransform TyreIcon(Transform parent, string name, Vector2 anchor, Vector2 pos, float size, Car.TyreCompound c)
        {
            var rt = Rect(parent, name, anchor, pos, new Vector2(size, size));
            var ring = rt.gameObject.AddComponent<Ring>();
            ring.color = CompoundColor(c);
            ring.raycastTarget = false;
            Label(rt, "L", CompoundLetter(c), Mathf.Max(1, Mathf.RoundToInt(size / 14f)), TextCol, TextAnchor.MiddleCenter, MC, new Vector2(1, 0), new Vector2(size, size));
            return rt;
        }

        public static void SetTyreIcon(RectTransform icon, Car.TyreCompound c)
        {
            icon.GetComponent<Ring>().color = CompoundColor(c);
            icon.GetComponentInChildren<PText>().text = CompoundLetter(c);
        }
    }

    /// <summary>A chunky pixel ring (tyre icons, lights).</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class Ring : MaskableGraphic
    {
        public bool filled;

        public void SetFilled(bool f)
        {
            if (filled == f) return;
            filled = f;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = rectTransform.rect;
            const int n = 12;                       // 12x12 pixel disc
            float px = r.width / n;
            float c = (n - 1) * 0.5f, ro = n * 0.5f, ri = filled ? -1f : n * 0.5f - 2.2f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    if (d > ro - 0.3f || d < ri) continue;
                    int i = vh.currentVertCount;
                    float x0 = r.xMin + x * px, y0 = r.yMin + y * px;
                    Color32 col = color;
                    vh.AddVert(new Vector3(x0, y0), col, Vector4.zero);
                    vh.AddVert(new Vector3(x0, y0 + px), col, Vector4.zero);
                    vh.AddVert(new Vector3(x0 + px, y0 + px), col, Vector4.zero);
                    vh.AddVert(new Vector3(x0 + px, y0), col, Vector4.zero);
                    vh.AddTriangle(i, i + 1, i + 2);
                    vh.AddTriangle(i + 2, i + 3, i);
                }
        }
    }
}
