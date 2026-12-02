using UnityEngine;

namespace PitLaneDreams.Livery
{
    /// <summary>Composes a final pixel texture from a LiveryAtlas and player LiveryData (CPU, point-filtered).</summary>
    public static class LiveryBuilder
    {
        const byte MaskOn = 30;
        const byte MaskOff = 24;

        public static Texture2D Build(LiveryAtlas atlas, LiveryData data, Texture2D reuse = null)
        {
            int p = Mathf.Clamp(data.pattern, 0, atlas.PatternCount - 1);
            var baseTex = atlas.baseTextures[p];
            var maskTex = atlas.maskTextures[p];
            int w = baseTex.width, h = baseTex.height;

            var tex = reuse != null && reuse.width == w && reuse.height == h
                ? reuse
                : new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "Livery_" + atlas.name };
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;

            var px = baseTex.GetPixels32();
            var mask = maskTex.GetPixels32();
            for (int i = 0; i < px.Length; i++)
            {
                var role = RoleOf(mask[i]);
                if (role == LiveryColorRole.None) continue;
                var tint = data.GetColor(role);
                var b = px[i];
                int lum = Mathf.Max(b.r, Mathf.Max(b.g, b.b));   // neutral base: grey value = shading
                px[i] = new Color32((byte)(tint.r * lum / 255), (byte)(tint.g * lum / 255), (byte)(tint.b * lum / 255), 255);
            }

            var layout = atlas.Layout;
            foreach (var slot in layout.slots)
                DrawText(px, w, h, slot, data);
            foreach (var placement in data.stickers)
                DrawSticker(px, w, h, atlas, layout, placement);

            tex.SetPixels32(px);
            tex.Apply(false);
            return tex;
        }

        static LiveryColorRole RoleOf(Color32 m)
        {
            if (m.r > MaskOn && m.g < MaskOff && m.b < MaskOff) return LiveryColorRole.Primary;
            if (m.g > MaskOn && m.r < MaskOff && m.b < MaskOff) return LiveryColorRole.Secondary;
            if (m.b > MaskOn && m.r < MaskOff && m.g < MaskOff) return LiveryColorRole.Accent;
            return LiveryColorRole.None;
        }

        static LiveryColorRole ParseRole(string role) => role switch
        {
            "primary" => LiveryColorRole.Primary,
            "secondary" => LiveryColorRole.Secondary,
            "accent" => LiveryColorRole.Accent,
            _ => LiveryColorRole.None,
        };

        static void DrawText(Color32[] px, int w, int h, LiveryTextSlot slot, LiveryData data)
        {
            string text = data.GetText(slot.kind);
            if (string.IsNullOrEmpty(text) || slot.rect == null || slot.rect.Length < 4) return;
            int x0 = slot.rect[0], y0 = slot.rect[1], x1 = slot.rect[2], y1 = slot.rect[3];
            int boxW = x1 - x0, boxH = y1 - y0;

            // shrink to fit: requested scale down, then fall back from the 5x7 to the 3x5 font
            int font = slot.font, scale = Mathf.Max(1, slot.scale);
            while (PixelFont.MeasureWidth(text, font, scale) > boxW || PixelFont.GlyphHeight(font) * scale > boxH)
            {
                if (scale > 1) scale--;
                else if (font == 7) { font = 5; scale = Mathf.Max(1, slot.scale); }
                else break;
            }
            int tw = PixelFont.MeasureWidth(text, font, scale);
            int th = PixelFont.GlyphHeight(font) * scale;
            int ox = x0 + (boxW - tw) / 2, oy = y0 + (boxH - th) / 2;
            float[] mask = SmoothGlyphs(text, font, scale, out int mw, out int mh, out int pad);

            var shadowRole = ParseRole(slot.shadow);
            int sh = Mathf.Max(1, scale / 2);
            if (shadowRole != LiveryColorRole.None)
                Blend(px, w, h, mask, mw, mh, ox - pad + sh, oy - pad + sh, data.GetColor(shadowRole), slot.rect);
            Blend(px, w, h, mask, mw, mh, ox - pad, oy - pad, data.GetColor(ParseRole(slot.color)), slot.rect);
        }

        /// <summary>Glyphs rendered blocky, then rounded and anti-aliased (blur + soft threshold).</summary>
        static float[] SmoothGlyphs(string text, int font, int scale, out int mw, out int mh, out int pad)
        {
            pad = scale;
            int tw = PixelFont.MeasureWidth(text, font, scale), th = PixelFont.GlyphHeight(font) * scale;
            int W = tw + pad * 2, H = th + pad * 2;
            mw = W; mh = H;
            var m = new float[W * H];
            int p = pad;
            PixelFont.Draw(text, font, scale, (x, y) => m[(y + p) * W + x + p] = 1f);
            if (scale < 2) return m;
            int r = Mathf.Max(1, Mathf.RoundToInt(scale * 0.3f));
            m = BoxBlur(BoxBlur(m, W, H, r), W, H, r);
            for (int i = 0; i < m.Length; i++) m[i] = Mathf.Clamp01((m[i] - 0.5f) * 3f + 0.5f);
            return m;
        }

        static float[] BoxBlur(float[] src, int W, int H, int r)
        {
            var tmp = new float[src.Length];
            var dst = new float[src.Length];
            float k = 1f / (2 * r + 1);
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float s = 0f;
                    for (int d = -r; d <= r; d++) s += src[y * W + Mathf.Clamp(x + d, 0, W - 1)];
                    tmp[y * W + x] = s * k;
                }
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float s = 0f;
                    for (int d = -r; d <= r; d++) s += tmp[Mathf.Clamp(y + d, 0, H - 1) * W + x];
                    dst[y * W + x] = s * k;
                }
            return dst;
        }

        static void Blend(Color32[] px, int w, int h, float[] mask, int mw, int mh, int ox, int oy, Color32 c, int[] clip)
        {
            for (int y = 0; y < mh; y++)
                for (int x = 0; x < mw; x++)
                {
                    float a = mask[y * mw + x];
                    if (a <= 0.01f) continue;
                    int X = ox + x, Y = oy + y;
                    if (X < clip[0] || X >= clip[2] || Y < clip[1] || Y >= clip[3] || X < 0 || X >= w || Y < 0 || Y >= h) continue;
                    int i = (h - 1 - Y) * w + X;
                    px[i] = Color32.Lerp(px[i], c, a);
                }
        }

        static void DrawSticker(Color32[] px, int w, int h, LiveryAtlas atlas, LiveryLayout layout, StickerPlacement placement)
        {
            if (!atlas.stickerSheet || !atlas.TryGetSticker(placement.stickerId, out var def)) return;
            var slot = layout.stickerSlots.Find(s => s.id == placement.slotId);
            if (slot == null) return;
            var sheet = atlas.stickerSheet;
            int dw = slot.rect[2] - slot.rect[0], dh = slot.rect[3] - slot.rect[1];
            float sw = def.rect[2] - def.rect[0], sh = def.rect[3] - def.rect[1];
            for (int y = 0; y < dh; y++)
            {
                for (int x = 0; x < dw; x++)
                {
                    // sample the sticker with bilinear filtering so it scales smoothly onto the 2x livery
                    float u = (def.rect[0] + (x + 0.5f) / dw * sw) / sheet.width;
                    float v = 1f - (def.rect[1] + (y + 0.5f) / dh * sh) / sheet.height;
                    Color c = sheet.GetPixelBilinear(u, v);
                    if (c.a < 0.05f) continue;
                    int X = slot.rect[0] + x, Y = slot.rect[1] + y;
                    if (X < 0 || X >= w || Y < 0 || Y >= h) continue;
                    int i = (h - 1 - Y) * w + X;
                    px[i] = Color32.Lerp(px[i], (Color32)c, c.a);
                }
            }
        }

        static void Plot(Color32[] px, int w, int h, int x, int yTop, Color32 c, int[] clip)
        {
            if (x < clip[0] || x >= clip[2] || yTop < clip[1] || yTop >= clip[3]) return;
            if (x < 0 || x >= w || yTop < 0 || yTop >= h) return;
            px[(h - 1 - yTop) * w + x] = c;
        }
    }
}
