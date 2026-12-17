using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ArShooter.UI
{
    /// <summary>Generated sprites so the HUD needs no art assets. Swap for real art later.</summary>
    public static class SpriteFactory
    {
        static Sprite circle, ring, softCircle, vignette;

        public static Sprite Circle => circle ??= Make(128, (x, y) => Edge(Dist(x, y), 1f));
        public static Sprite Ring => ring ??= Make(128, (x, y) => { float d = Dist(x, y); return Edge(d, 1f) * (1f - Edge(d, 0.86f)); });
        public static Sprite SoftCircle => softCircle ??= Make(64, (x, y) => Mathf.Pow(Mathf.Clamp01(1f - Dist(x, y)), 1.6f));
        public static Sprite Vignette => vignette ??= Make(256, (x, y) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((Dist(x, y) - 0.55f) / 0.6f)));

        static float Dist(float x, float y) => Mathf.Sqrt(x * x + y * y);
        static float Edge(float d, float radius) => Mathf.Clamp01((radius - d) * 64f); // anti-aliased edge

        static Sprite Make(int size, Func<float, float, float> alpha)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) / size * 2f - 1f, ny = (y + 0.5f) / size * 2f - 1f;
                    px[y * size + x] = new Color(1, 1, 1, alpha(nx, ny));
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }
    }

    /// <summary>Button that reports press and release, for hold-to-fire. Keeps firing if the thumb slides off, until it lifts.</summary>
    public class HoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        public event Action Pressed;
        public event Action Released;
        public bool IsHeld { get; private set; }

        Vector3 baseScale = Vector3.one;

        void Awake() => baseScale = transform.localScale;

        public void OnPointerDown(PointerEventData e)
        {
            IsHeld = true;
            transform.localScale = baseScale * 0.92f;
            Pressed?.Invoke();
        }

        public void OnPointerUp(PointerEventData e) => Release();

        void Release()
        {
            if (!IsHeld) return;
            IsHeld = false;
            transform.localScale = baseScale;
            Released?.Invoke();
        }

        void OnDisable() => Release();
    }

    /// <summary>Small helpers to build uGUI from code.</summary>
    public static class Ui
    {
        static Font font;
        public static Font Font => font != null ? font : (font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));

        public static RectTransform Rect(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        public static RectTransform Stretch(Transform parent, string name)
        {
            var rt = Rect(parent, name, Vector2.zero, Vector2.zero, Vector2.zero);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        public static Image Image(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Color color, Sprite sprite = null, bool raycast = false)
        {
            var img = Rect(parent, name, anchor, pos, size).gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = raycast;
            return img;
        }

        public static Text Text(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, string value, int fontSize, TextAnchor align = TextAnchor.MiddleCenter, Color? color = null)
        {
            var t = Rect(parent, name, anchor, pos, size).gameObject.AddComponent<Text>();
            t.font = Font;
            t.text = value;
            t.fontSize = fontSize;
            t.fontStyle = FontStyle.Bold;
            t.alignment = align;
            t.color = color ?? Color.white;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            var shadow = t.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0, 0, 0, 0.75f);
            shadow.effectDistance = new Vector2(2, -2);
            return t;
        }

        /// <summary>Round button with an icon label. Returns the HoldButton for press/release.</summary>
        public static HoldButton RoundButton(Transform parent, string name, Vector2 anchor, Vector2 pos, float diameter, Color fill, string label, int fontSize)
        {
            var bg = Image(parent, name, anchor, pos, new Vector2(diameter, diameter), fill, SpriteFactory.Circle, raycast: true);
            Image(bg.transform, "Ring", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(diameter, diameter), new Color(1, 1, 1, 0.55f), SpriteFactory.Ring);
            Text(bg.transform, "Label", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(diameter, diameter), label, fontSize);
            return bg.gameObject.AddComponent<HoldButton>();
        }

        public static Button TextButton(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, string label, Action onClick)
        {
            var bg = Image(parent, name, anchor, pos, size, new Color(0.08f, 0.1f, 0.14f, 0.85f), null, raycast: true);
            var outline = bg.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0.2f, 0.9f, 1f, 0.8f);
            outline.effectDistance = new Vector2(2, 2);
            Text(bg.transform, "Label", new Vector2(0.5f, 0.5f), Vector2.zero, size, label, 34);
            var b = bg.gameObject.AddComponent<Button>();
            b.onClick.AddListener(() => onClick());
            return b;
        }
    }
}
