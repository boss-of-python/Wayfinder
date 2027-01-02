using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Wayfinder.Presentation
{
    /// <summary>Small offline prototype UI, not the final campaign presentation.</summary>
    public static class PrototypeUi
    {
        public static RectTransform CreateRoot(string name)
        {
            var go = new GameObject(name, typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.matchWidthOrHeight = 0.5f;
            if (Object.FindFirstObjectByType<EventSystem>() == null)
            {
                var events = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                events.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
            }
            var safe = new GameObject("Safe Area", typeof(RectTransform), typeof(PrototypeSafeArea));
            safe.transform.SetParent(go.transform, false);
            return safe.GetComponent<RectTransform>();
        }

        public static RectTransform Rect(string name, Transform parent, Vector2 min, Vector2 max)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }

        /// <summary>
        /// A frosted card (Phase I5): <c>rgba(15,19,24,0.78)</c> with a hairline along its top edge. Every screen
        /// — title, slots, map, garage, journal, settings, tutorial — mounts its content on one of these.
        /// </summary>
        public static RectTransform Panel(Transform parent, string name, Vector2 min, Vector2 max, bool modal = false)
        {
            var rect = Rect(name, parent, min, max);
            UiTheme.Frost(rect, modal);
            var hairline = Rect("Hairline", rect, new Vector2(0f, 1f), new Vector2(1f, 1f));
            hairline.offsetMin = new Vector2(0f, -1f);
            hairline.offsetMax = Vector2.zero;
            var edge = hairline.gameObject.AddComponent<Image>();
            edge.color = UiTheme.Hairline;
            edge.raycastTarget = false;
            return rect;
        }

        public static Text Label(Transform parent, string value, Vector2 min, Vector2 max, int size = 24)
        {
            var text = Rect("Label", parent, min, max).gameObject.AddComponent<Text>();
            text.text = value;
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = size;
            text.alignment = TextAnchor.MiddleCenter;
            UiTheme.StyleText(text);
            return text;
        }

        /// <summary>A label in a role colour, so a status line can be amber, sage or clay without a new path.</summary>
        public static Text Label(Transform parent, string value, Vector2 min, Vector2 max, int size, UiTone tone)
        {
            var text = Label(parent, value, min, max, size);
            UiTheme.StyleText(text, tone);
            return text;
        }

        public static Button Button(Transform parent, string label, Vector2 min, Vector2 max)
        {
            var rect = Rect(label, parent, min, max);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = UiTheme.Panel();
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var text = Label(rect, label, Vector2.zero, Vector2.one);
            // The label is styled by the theme (off-white plus a shadow) and the button carries the fill.
            UiTheme.StyleButtonLabel(text);
            UiTheme.StyleButton(button);
            return button;
        }
    }
}
