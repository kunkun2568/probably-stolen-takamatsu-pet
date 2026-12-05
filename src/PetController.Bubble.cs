using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TakamatsuPet
{
    public sealed partial class PetController
    {
        private static void CreateBubble(GameObject root, out GameObject bubble, out RectTransform bubbleRect, out TMP_Text text)
        {
            bubble = new GameObject("TakamatsuPetBubble", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            bubble.transform.SetParent(root.transform, false);
            bubbleRect = bubble.GetComponent<RectTransform>();
            bubbleRect.pivot = new Vector2(0.5f, 0f);
            bubbleRect.sizeDelta = new Vector2(620f, 130f);
            Image background = bubble.GetComponent<Image>();
            background.color = new Color(0.025f, 0.035f, 0.06f, 0.94f);
            background.raycastTarget = false;

            GameObject textObject = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            textObject.transform.SetParent(bubble.transform, false);
            RectTransform textRect = textObject.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(14f, 10f);
            textRect.offsetMax = new Vector2(-14f, -10f);
            TextMeshProUGUI textComponent = textObject.GetComponent<TextMeshProUGUI>();
            textComponent.font = GameFont.Find();
            textComponent.fontSize = 20f;
            textComponent.alignment = TextAlignmentOptions.Center;
            textComponent.color = Color.white;
            textComponent.enableWordWrapping = true;
            textComponent.raycastTarget = false;
            DialogueStyle.Apply(background, textComponent);
            text = textComponent;
            bubble.SetActive(false);
        }

        internal void Say(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }
            ShowBubbleText(message);
            bubble.SetActive(true);
            VoiceRuntime.Speak(message);
            passiveBubbleUntil = Time.unscaledTime + SpokenFor(2.5f);
        }

        private void SetBubbleText(string message)
        {
            ShowBubbleText(message);
            VoiceRuntime.Speak(message);
        }

        private void ShowBubbleText(string message)
        {
            DialogueStyle.Apply(bubble.GetComponent<Image>(), bubbleText);
            bubbleText.text = message;
            Vector2 preferred = bubbleText.GetPreferredValues();
            float width = Mathf.Clamp(preferred.x + 28f, 180f, 420f);
            bubbleRect.sizeDelta = new Vector2(width, 40f);
            float height = Mathf.Clamp(bubbleText.GetPreferredValues().y + 20f, 48f, 220f);
            bubbleRect.sizeDelta = new Vector2(width, height);
        }

        internal void ShowText(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }
            ShowBubbleText(message);
            bubble.SetActive(true);
            passiveBubbleUntil = Time.unscaledTime + 3f;
        }

    }
}
