using System;
using System.Collections.Generic;
using UnityEngine;

namespace PitLaneDreams.Livery
{
    public enum LiveryColorRole { None, Primary, Secondary, Accent }

    [Serializable]
    public struct StickerPlacement
    {
        [Tooltip("Sticker slot on the car, e.g. st_nose_R, st_cover_L, st_endplate_f")]
        public string slotId;
        [Tooltip("Sticker id from Stickers.json, e.g. grip, star, checker")]
        public string stickerId;
    }

    /// <summary>Everything a player can customise on a team livery. Shared by car, crew suits and pit equipment.</summary>
    [Serializable]
    public class LiveryData
    {
        public string teamName = "DREAM";
        public string tag = "DRM";
        [Range(LiveryRules.MinNumber, LiveryRules.MaxNumber)] public int number = 1;
        public Color32 primary = new Color32(150, 34, 40, 255);
        public Color32 secondary = new Color32(214, 210, 202, 255);
        public Color32 accent = new Color32(26, 26, 30, 255);
        [Tooltip("Index into LiveryAtlas.patterns (Swoosh, Line, Rise)")]
        public int pattern;
        public List<StickerPlacement> stickers = new List<StickerPlacement>();

        public Color32 GetColor(LiveryColorRole role) => role switch
        {
            LiveryColorRole.Primary => primary,
            LiveryColorRole.Secondary => secondary,
            LiveryColorRole.Accent => accent,
            _ => new Color32(0, 0, 0, 0),
        };

        public string GetText(string kind) => kind switch
        {
            "sponsor" or "name" => LiveryRules.SanitizeName(teamName),
            "number" => LiveryRules.ClampNumber(number).ToString(),
            "tag" => LiveryRules.SanitizeTag(tag),
            _ => string.Empty,
        };

        public LiveryData Clone()
        {
            var copy = (LiveryData)MemberwiseClone();
            copy.stickers = new List<StickerPlacement>(stickers);
            return copy;
        }
    }
}
