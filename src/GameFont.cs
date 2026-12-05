using System;
using TMPro;
using UnityEngine;
using UnityEngine.Localization.Settings;

namespace TakamatsuPet
{
    internal static class GameFont
    {
        internal static TMP_FontAsset Find()
        {
            try
            {
                FontLoader loader = FontLoader.Instance;
                if (loader == null)
                {
                    foreach (FontLoader candidate in Resources.FindObjectsOfTypeAll<FontLoader>())
                    {
                        loader = candidate;
                        break;
                    }
                }
                var locale = LocalizationSettings.SelectedLocale;
                if (loader != null && locale != null)
                {
                    TMP_FontAsset font = loader.GetFontByRole(FontLoader.FontRole.Noto_Sans, locale);
                    if (font == null && locale.Identifier.Code.StartsWith("zh", StringComparison.Ordinal))
                    {
                        font = loader.simplifiedChineseFont;
                    }
                    if (font != null)
                    {
                        return font;
                    }
                }
            }
            catch (Exception ex)
            {
                ModEntry.LogInfo("Game font lookup failed: " + ex.Message);
            }
            return TMP_Settings.defaultFontAsset;
        }
    }
}
