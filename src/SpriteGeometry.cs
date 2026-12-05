using System.Collections.Generic;
using UnityEngine;

namespace TakamatsuPet
{
    internal static class SpriteGeometry
    {
        private static readonly Dictionary<string, Sprite> replacements = new Dictionary<string, Sprite>();

        internal static Sprite Create(string key, Sprite original, int? heightCells = null)
        {
            if (original == null)
            {
                return null;
            }
            if (replacements.TryGetValue(key, out Sprite cached) && cached != null)
            {
                return cached;
            }
            LoadedMod mod = ModLoader.Mods.Find(m => m.Manifest.ID == ModEntry.ModId);
            if (mod == null || !mod.Sprites.TryGetValue(key, out Sprite source) || source == null)
            {
                return null;
            }
            Texture2D texture = source.texture;
            float width = texture.width;
            float height = texture.height;
            float referenceHeight = heightCells.HasValue && UISettings.current != null
                ? heightCells.Value * UISettings.current.gridSize
                : original.rect.height;
            float pixelsPerUnit = original.pixelsPerUnit * height / referenceHeight;
            Vector2 pivot = new Vector2(
                original.pivot.x / original.rect.width,
                original.pivot.y / original.rect.height);
            Sprite replacement = Sprite.Create(
                texture,
                new Rect(0f, 0f, width, height),
                pivot,
                pixelsPerUnit,
                0,
                SpriteMeshType.FullRect);
            replacement.name = key + "_aligned";
            replacement.hideFlags = HideFlags.DontUnloadUnusedAsset;
            replacements[key] = replacement;
            return replacement;
        }
    }
}
