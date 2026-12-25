using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Presentiment
{
    // The few widgets the demo's screens are made of.
    internal static class DemoUI
    {
        public static readonly Color Button = new(0.20f, 0.33f, 0.62f);

        public static RectTransform Root(string name, Transform parent)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }

        public static TextMeshProUGUI Text(Transform parent, string name, float size, Vector2 anchor,
            Vector2 position, Vector2 box)
        {
            var text = new GameObject(name, typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            text.fontSize = size;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
            Place(text.rectTransform, parent, anchor, position, box);
            return text;
        }

        public static TextMeshProUGUI AddButton(Transform parent, string label, Vector2 anchor,
            Vector2 position, Vector2 box, Action action)
        {
            var go = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Button));
            Place((RectTransform)go.transform, parent, anchor, position, box);
            go.GetComponent<Image>().color = Button;
            go.GetComponent<Button>().onClick.AddListener(() => action());

            var text = Text(go.transform, "Label", 40f, new Vector2(0.5f, 0.5f), Vector2.zero, box);
            text.text = label;
            return text;
        }

        // Anchored and pivoted at the same point, so `position` is an inset from there.
        private static void Place(RectTransform rect, Transform parent, Vector2 anchor, Vector2 position,
            Vector2 box)
        {
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = box;
        }
    }
}
