using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace TakamatsuPet
{
    // Marks the item under appraisal. Two layers: the game's own red slot squares behind the item
    // (the ones a drag shows), and on the pet's canvas a pulsing red frame with an arrow that points
    // from the pet at it. Nothing on the game's side is written except the slot images HighlightSlot
    // hands back, and those are switched off again when the mark is cleared.
    // All rectangles and points it draws are in the pet canvas's own coordinates.
    internal sealed class ItemHighlight : MonoBehaviour
    {
        private const float Thickness = 3f;
        private const float Padding = 6f;
        private const float ArrowSize = 26f;
        private static readonly Color Red = new Color(1f, 0.24f, 0.2f, 1f);

        private RectTransform frame;
        private Image[] bars;
        private Image arrow;
        private readonly List<TreeNodeRender> native = new List<TreeNodeRender>();
        private bool nativeUnavailable;
        private float age;

        internal static ItemHighlight Create(GameObject root)
        {
            ItemHighlight highlight = root.AddComponent<ItemHighlight>();
            // The frame is only a holder for the bars and the arrow. It must not carry an Image of
            // its own: an Image with no sprite draws a red square, and the holder never moves from
            // the centre of the canvas, so that square sat in the middle of the screen.
            GameObject holder = new GameObject("TakamatsuPetHighlight", typeof(RectTransform));
            holder.transform.SetParent(root.transform, false);
            highlight.frame = holder.GetComponent<RectTransform>();
            highlight.frame.anchorMin = highlight.frame.anchorMax = new Vector2(0.5f, 0.5f);
            highlight.frame.pivot = new Vector2(0.5f, 0.5f);
            highlight.frame.sizeDelta = Vector2.zero;
            highlight.bars = new Image[8];
            for (int i = 0; i < highlight.bars.Length; i++)
            {
                highlight.bars[i] = MakePart(highlight.frame, "Bar" + i).image;
            }
            highlight.arrow = MakePart(highlight.frame, "Arrow").image;
            highlight.arrow.sprite = ArrowSprite();
            highlight.arrow.rectTransform.sizeDelta = new Vector2(ArrowSize, ArrowSize * 5f / 6f);
            highlight.frame.gameObject.SetActive(false);
            return highlight;
        }

        private sealed class Part
        {
            internal RectTransform rectTransform;
            internal Image image;
        }

        // A red rectangle centred on its parent; UGUI draws a plain quad when an Image has no sprite.
        private static Part MakePart(Transform parent, string name)
        {
            GameObject gameObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            gameObject.transform.SetParent(parent, false);
            RectTransform rect = gameObject.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            Image image = gameObject.GetComponent<Image>();
            image.color = Red;
            image.raycastTarget = false;
            return new Part { rectTransform = rect, image = image };
        }

        internal void Show(GameItem gameItem)
        {
            ClearNative();
            age = 0f;
            ShowNative(gameItem);
        }

        internal void Hide()
        {
            frame.gameObject.SetActive(false);
            ClearNative();
        }

        // Called every frame while an item is being pointed at; pet is the penguin's position.
        internal void Place(Rect item, Vector2 pet)
        {
            age += Time.unscaledDeltaTime;
            float alpha = 0.72f + 0.28f * (0.5f + 0.5f * Mathf.Sin(age * 7f));
            Color colour = new Color(Red.r, Red.g, Red.b, alpha);
            for (int i = 0; i < bars.Length; i++)
            {
                bars[i].color = colour;
            }
            PlaceFrame(item);
            PlaceArrow(item, pet, colour);
            if (!frame.gameObject.activeSelf)
            {
                frame.gameObject.SetActive(true);
            }
        }

        // Eight bars, two at every corner, leaving the middle of each side open so the goods stay visible.
        private void PlaceFrame(Rect item)
        {
            float left = item.xMin - Padding, right = item.xMax + Padding;
            float bottom = item.yMin - Padding, top = item.yMax + Padding;
            float reach = Mathf.Clamp(Mathf.Min(right - left, top - bottom) * 0.3f, 14f, 46f);
            float half = Thickness * 0.5f;
            Put(bars[0], left + reach * 0.5f, top - half, reach, Thickness);
            Put(bars[1], left + half, top - reach * 0.5f, Thickness, reach);
            Put(bars[2], right - reach * 0.5f, top - half, reach, Thickness);
            Put(bars[3], right - half, top - reach * 0.5f, Thickness, reach);
            Put(bars[4], left + reach * 0.5f, bottom + half, reach, Thickness);
            Put(bars[5], left + half, bottom + reach * 0.5f, Thickness, reach);
            Put(bars[6], right - reach * 0.5f, bottom + half, reach, Thickness);
            Put(bars[7], right - half, bottom + reach * 0.5f, Thickness, reach);
        }

        // The arrow sits just outside the frame on the pet's side, points at the item and bobs.
        private void PlaceArrow(Rect item, Vector2 pet, Color colour)
        {
            Vector2 towards = pet - item.center;
            towards = towards.sqrMagnitude < 1f ? Vector2.left : towards.normalized;
            float halfWidth = (item.width * 0.5f + Padding) / Mathf.Max(Mathf.Abs(towards.x), 1e-4f);
            float halfHeight = (item.height * 0.5f + Padding) / Mathf.Max(Mathf.Abs(towards.y), 1e-4f);
            RectTransform rect = arrow.rectTransform;
            rect.anchoredPosition = item.center + towards * (Mathf.Min(halfWidth, halfHeight) + ArrowSize * 0.75f + Mathf.Sin(age * 6f) * 4f);
            rect.localEulerAngles = new Vector3(0f, 0f, Mathf.Atan2(-towards.y, -towards.x) * Mathf.Rad2Deg);
            arrow.color = colour;
        }

        private static void Put(Image bar, float x, float y, float width, float height)
        {
            bar.rectTransform.anchoredPosition = new Vector2(x, y);
            bar.rectTransform.sizeDelta = new Vector2(width, height);
        }

        private void ShowNative(GameItem gameItem)
        {
            if (nativeUnavailable || gameItem == null)
            {
                return;
            }
            try
            {
                GameInventory inventory = gameItem.parentInventory;
                SlotMarker slot = inventory != null ? inventory.GetItemInventorySlot(gameItem) : null;
                if (slot == null || slot.itemGridShape == null)
                {
                    return;
                }
                List<TreeNodeRender> lit = inventory.HighlightSlot(slot, RenderHandler.BackgroundColor.Red, false);
                if (lit != null)
                {
                    native.AddRange(lit);
                }
            }
            catch (Exception ex)
            {
                nativeUnavailable = true;
                native.Clear();
                ModEntry.LogInfo("Native slot highlight unavailable: " + ex.Message);
            }
        }

        // Only the squares this mark switched on are switched off; ones a drag is using stay lit.
        private void ClearNative()
        {
            for (int i = 0; i < native.Count; i++)
            {
                TreeNodeRender node = native[i];
                if (node != null && node.image != null)
                {
                    node.image.enabled = false;
                }
            }
            native.Clear();
        }

        private static Sprite ArrowSprite()
        {
            const int width = 48, height = 40;
            var pixels = new Color32[width * height];
            for (int x = 0; x < width; x++)
            {
                float half = 19f * (1f - x / (float)(width - 1));
                for (int y = 0; y < height; y++)
                {
                    bool inside = Mathf.Abs(y - (height - 1) * 0.5f) <= half;
                    pixels[y * width + x] = inside ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
                }
            }
            Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0f, 0f, width, height), new Vector2(0.5f, 0.5f), 100f);
        }
    }
}
