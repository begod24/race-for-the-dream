using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PitLaneDreams.UI
{
    /// <summary>Tiny pixel-art icons drawn as quads (roles, menu entries). 12x12 patterns, '#' = colour, '+' = dim.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class PixelIcon : MaskableGraphic
    {
        public string icon = "flag";
        public Color dimColor = new Color(1, 1, 1, 0.45f);

        static readonly Dictionary<string, string[]> Icons = new Dictionary<string, string[]>
        {
            ["helmet"] = new[]
            {
                "............", "...######...", "..########..", ".##########.", ".####+++++#.", "####+++++++.",
                "####+++++++.", "############", "############", ".##########.", "..#######...", "............",
            },
            ["headset"] = new[]
            {
                "............", "....####....", "..##....##..", ".#........#.", ".#........#.", "##........##",
                "###......###", "###......###", "###.......#.", "##........#.", "........###.", "............",
            },
            ["laptop"] = new[]
            {
                "............", ".##########.", ".#++++++++#.", ".#+#++++++#.", ".#+##+++#+#.", ".#++##+##+#.",
                ".#+++###++#.", ".##########.", "...........", "############", "############", "............",
            },
            ["wrench"] = new[]
            {
                "............", ".......##...", "......#..#..", "......#..##.", ".....###.#..", "....###.....",
                "...###......", "..###.......", ".###........", ".##.........", "............", "............",
            },
            ["flag"] = new[]
            {
                "............", ".#.##..##...", ".###..##..#.", ".#.##..##...", ".###..##..#.", ".#.##..##...",
                ".###..##..#.", ".#..........", ".#..........", ".#..........", ".#..........", "............",
            },
            ["gear"] = new[]
            {
                "............", ".....##.....", "..#.####.#..", "..########..", "...##..##...", ".###....###.",
                ".###....###.", "...##..##...", "..########..", "..#.####.#..", ".....##.....", "............",
            },
            ["team"] = new[]
            {
                "............", "..##....##..", ".####..####.", ".####..####.", "..##....##..", "............",
                ".####..####.", "############", "############", "############", "............", "............",
            },
            ["exit"] = new[]
            {
                "............", ".######.....", ".#....#.....", ".#....#..#..", ".#....#..##.", ".#..#######.",
                ".#....#..##.", ".#....#..#..", ".#....#.....", ".######.....", "............", "............",
            },
            ["car"] = new[]
            {
                "............", "............", "....##......", "...####.....", "#..####..#..", "############",
                "############", "##.######.##", "##........##", "............", "............", "............",
            },
        };

        public void Set(string name)
        {
            icon = name;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (!Icons.TryGetValue(icon, out var rows)) return;
            var r = rectTransform.rect;
            float px = Mathf.Min(r.width, r.height) / 12f;
            float x0 = r.center.x - px * 6f, y0 = r.center.y + px * 6f;
            for (int y = 0; y < rows.Length; y++)
                for (int x = 0; x < rows[y].Length; x++)
                {
                    char ch = rows[y][x];
                    if (ch != '#' && ch != '+') continue;
                    Color32 c = ch == '#' ? color : color * dimColor;
                    int i = vh.currentVertCount;
                    float ax = x0 + x * px, ay = y0 - (y + 1) * px;
                    vh.AddVert(new Vector3(ax, ay), c, Vector4.zero);
                    vh.AddVert(new Vector3(ax, ay + px), c, Vector4.zero);
                    vh.AddVert(new Vector3(ax + px, ay + px), c, Vector4.zero);
                    vh.AddVert(new Vector3(ax + px, ay), c, Vector4.zero);
                    vh.AddTriangle(i, i + 1, i + 2);
                    vh.AddTriangle(i + 2, i + 3, i);
                }
        }
    }
}
