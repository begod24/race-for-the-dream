using System;
using System.Collections.Generic;
using UnityEngine;

namespace PitLaneDreams.Livery
{
    [Serializable]
    public class LiveryTextSlot
    {
        public string id;
        public string kind;     // sponsor | number | tag
        public int[] rect;      // x0, y0, x1, y1 — top-left pixel coords
        public string color;    // primary | secondary | accent
        public string shadow;   // optional role for a 1-scale drop shadow
        public int font;        // 5 (3x5) or 7 (5x7)
        public int scale;
    }

    [Serializable]
    public class LiveryStickerSlot
    {
        public string id;
        public int[] rect;
    }

    [Serializable]
    public class LiveryLayout
    {
        public int width;
        public int height;
        public List<LiveryTextSlot> slots = new List<LiveryTextSlot>();
        public List<LiveryStickerSlot> stickerSlots = new List<LiveryStickerSlot>();
        public List<string> patterns = new List<string>();
    }

    [Serializable]
    public class StickerDef
    {
        public string id;
        public int[] rect;
    }

    [Serializable]
    public class StickerSheetLayout
    {
        public int width;
        public int height;
        public List<StickerDef> stickers = new List<StickerDef>();
    }

    /// <summary>
    /// Layers for one customisable texture (car, crew suit, pit equipment), exported by ArtSource/tools/pld_livery.py.
    /// Base = neutral shading, Mask = pure R/G/B for primary/secondary/accent areas.
    /// </summary>
    [CreateAssetMenu(menuName = "Pit Lane Dreams/Livery Atlas", fileName = "LA_New")]
    public class LiveryAtlas : ScriptableObject
    {
        public string[] patternNames = { "Swoosh" };
        [Tooltip("One base texture per pattern (same order as patternNames). Must be Read/Write enabled.")]
        public Texture2D[] baseTextures;
        public Texture2D[] maskTextures;
        public TextAsset layoutJson;
        public Texture2D stickerSheet;
        public TextAsset stickerJson;

        [NonSerialized] LiveryLayout _layout;
        [NonSerialized] Dictionary<string, StickerDef> _stickers;

        public LiveryLayout Layout => _layout ??= layoutJson ? JsonUtility.FromJson<LiveryLayout>(layoutJson.text) : new LiveryLayout();

        public int PatternCount => Mathf.Max(1, baseTextures?.Length ?? 0);

        public bool TryGetSticker(string id, out StickerDef def)
        {
            if (_stickers == null)
            {
                _stickers = new Dictionary<string, StickerDef>();
                if (stickerJson)
                    foreach (var s in JsonUtility.FromJson<StickerSheetLayout>(stickerJson.text).stickers)
                        _stickers[s.id] = s;
            }
            return _stickers.TryGetValue(id, out def);
        }

        public IEnumerable<string> StickerIds
        {
            get
            {
                TryGetSticker(string.Empty, out _);
                return _stickers.Keys;
            }
        }

        void OnValidate()
        {
            _layout = null;
            _stickers = null;
        }
    }
}
