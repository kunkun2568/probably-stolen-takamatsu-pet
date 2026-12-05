using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TakamatsuPet
{
    internal static class DialogueStyle
    {
        internal static void Apply(Image background, TMP_Text text)
        {
            DialoguePhoneUIManager manager = DialoguePhoneUIManager.Instance;
            if (manager != null && manager.clientBubble != null)
            {
                Image templateBackground = manager.clientBubble.backgroundImage;
                if (templateBackground != null)
                {
                    background.sprite = templateBackground.sprite;
                    background.type = templateBackground.type;
                    background.color = templateBackground.color;
                    background.pixelsPerUnitMultiplier = templateBackground.pixelsPerUnitMultiplier;
                }
                TMP_Text templateText = manager.clientBubble.textfield;
                if (templateText != null)
                {
                    text.fontSize = templateText.fontSize;
                    text.color = templateText.color;
                }
            }
            else
            {
                background.color = new Color(0.12f, 0.10f, 0.14f, 0.94f);
                text.color = Color.white;
            }
            text.font = GameFont.Find();
            text.fontSize = 24f;
        }
    }
}
