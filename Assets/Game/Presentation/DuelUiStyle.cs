using System;
using UnityEngine;
using UnityEngine.UI;

namespace Riftbound
{
    internal sealed class DuelUiStyle
    {
        public static readonly Color Ink = new Color32(17, 23, 33, 255);
        public static readonly Color Plate = new Color32(28, 37, 52, 255);
        public static readonly Color Light = new Color32(237, 239, 230, 255);
        public static readonly Color Muted = new Color32(171, 184, 203, 255);
        public static readonly Color Gold = new Color32(240, 191, 116, 255);
        private readonly Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        public static RectTransform Frame(Transform parent, string name, Rect box)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
            rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(box.x, -box.y);
            rect.sizeDelta = box.size;
            return rect;
        }

        public static Image Panel(Transform parent, Rect box, Color color)
        {
            var panel = Frame(parent, "Panel", box).gameObject.AddComponent<Image>();
            panel.color = color;
            panel.raycastTarget = false;
            return panel;
        }

        public Text Label(Transform parent, Rect box, string text, int size)
        {
            var label = Frame(parent, "Label", box).gameObject.AddComponent<Text>();
            label.font = font;
            label.fontSize = size;
            label.color = Light;
            label.text = text;
            label.alignment = TextAnchor.MiddleLeft;
            label.raycastTarget = false;
            return label;
        }

        public Button Button(Transform parent, Rect box, string title, Action click)
        {
            var panel = Panel(parent, box, Plate);
            panel.raycastTarget = true;
            var button = panel.gameObject.AddComponent<Button>();
            button.targetGraphic = panel;
            button.colors = ButtonColors();
            button.onClick.AddListener(() => click());
            panel.gameObject.AddComponent<FocusOutline>();
            var label = Label(panel.transform, new Rect(8, 0, box.width - 16, box.height), title, 18);
            label.fontStyle = FontStyle.Bold;
            label.alignment = TextAnchor.MiddleCenter;
            return button;
        }

        public static void Art(Transform parent, Rect box, Texture texture, Rect crop)
        {
            if (texture == null)
                return;
            var art = Frame(parent, texture.name, box).gameObject.AddComponent<RawImage>();
            art.raycastTarget = false;
            art.texture = texture;
            art.uvRect = crop;
        }

        private static ColorBlock ButtonColors()
        {
            var colors = ColorBlock.defaultColorBlock;
            colors.normalColor = Light;
            colors.highlightedColor = new Color32(203, 222, 255, 255);
            colors.selectedColor = Gold;
            colors.pressedColor = new Color32(181, 155, 111, 255);
            colors.disabledColor = new Color32(140, 146, 157, 210);
            colors.fadeDuration = 0.075f;
            return colors;
        }
    }
}
