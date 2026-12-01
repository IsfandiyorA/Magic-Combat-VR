using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Unified Polished Fantasy UI theme & procedural 9-slice rounded-panel factory for all
/// World Space VR menus (Main Menu Hub, Controls & Spellbook, Pause Menu, Level-Up Cards, Game Over).
/// Uses TextMeshProUGUI for crisp typography on Meta Quest.
/// </summary>
public static class FantasyUITheme
{
    // Core Obsidian & Magic Palette (#12141D @ 93% alpha)
    public static readonly Color PanelBg        = new Color(0.071f, 0.078f, 0.114f, 0.93f);
    public static readonly Color CardBg         = new Color(0.110f, 0.125f, 0.180f, 0.95f);
    public static readonly Color CardBgDark     = new Color(0.085f, 0.095f, 0.140f, 0.95f);
    public static readonly Color GoldAccent     = new Color(0.95f, 0.76f, 0.28f, 1.00f);
    public static readonly Color GoldGlow       = new Color(1.00f, 0.88f, 0.48f, 1.00f);
    public static readonly Color ArcaneCyan     = new Color(0.28f, 0.85f, 1.00f, 1.00f);
    public static readonly Color ForestEmerald  = new Color(0.22f, 0.78f, 0.42f, 1.00f);
    public static readonly Color InfernoOrange  = new Color(1.00f, 0.42f, 0.14f, 1.00f);
    public static readonly Color DangerRed      = new Color(0.94f, 0.26f, 0.24f, 1.00f);
    public static readonly Color SubtleBorder   = new Color(0.36f, 0.42f, 0.56f, 0.65f);
    public static readonly Color TextPrimary    = new Color(0.96f, 0.97f, 1.00f, 1.00f);
    public static readonly Color TextMuted      = new Color(0.72f, 0.77f, 0.88f, 1.00f);

    private static Sprite cachedRoundedFillSprite;
    private static Sprite cachedRoundedBorderSprite;

    public class UIButtonEntry
    {
        public RectTransform Rect;
        public Image Background;
        public Image Border;
        public TextMeshProUGUI Label;
        public Color BaseBgColor;
        public Color BaseBorderColor;
        public Color HoverBorderColor;
        public Action OnClick;
        public float CurrentScale = 1f;
    }

    public static Sprite GetRoundedFillSprite()
    {
        if (cachedRoundedFillSprite == null)
        {
            cachedRoundedFillSprite = CreateRoundedRectSprite(64, 14, borderOnly: false, borderThickness: 0);
        }
        return cachedRoundedFillSprite;
    }

    public static Sprite GetRoundedBorderSprite()
    {
        if (cachedRoundedBorderSprite == null)
        {
            cachedRoundedBorderSprite = CreateRoundedRectSprite(64, 14, borderOnly: true, borderThickness: 3);
        }
        return cachedRoundedBorderSprite;
    }

    private static Sprite CreateRoundedRectSprite(int size, int radius, bool borderOnly, int borderThickness)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;

        Color[] pixels = new Color[size * size];
        float r = radius;
        float innerR = Mathf.Max(1f, r - borderThickness);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Max(0f, Mathf.Max(r - x, x - (size - 1 - r)));
                float dy = Mathf.Max(0f, Mathf.Max(r - y, y - (size - 1 - r)));
                float dist = Mathf.Sqrt(dx * dx + dy * dy);

                float outerAlpha = Mathf.Clamp01(r + 0.5f - dist);
                float alpha = outerAlpha;

                if (borderOnly)
                {
                    bool insideFlat = x >= borderThickness && x <= size - 1 - borderThickness &&
                                      y >= borderThickness && y <= size - 1 - borderThickness;
                    if (insideFlat)
                    {
                        float idx = Mathf.Max(0f, Mathf.Max(r - x, x - (size - 1 - r)));
                        float idy = Mathf.Max(0f, Mathf.Max(r - y, y - (size - 1 - r)));
                        float iDist = Mathf.Sqrt(idx * idx + idy * idy);
                        float innerHole = Mathf.Clamp01(innerR + 0.5f - iDist);
                        alpha = Mathf.Clamp01(outerAlpha - innerHole);
                    }
                }

                pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();

        Vector4 border = new Vector4(radius + 2, radius + 2, radius + 2, radius + 2);
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
    }

    public static GameObject CreateRoundedPanel(
        string name,
        Transform parent,
        Vector2 anchoredPos,
        Vector2 size,
        Color bgColor,
        Color borderColor,
        out Image bgImage,
        out Image borderImage)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;

        bgImage = go.GetComponent<Image>();
        bgImage.sprite = GetRoundedFillSprite();
        bgImage.type = Image.Type.Sliced;
        bgImage.color = bgColor;
        bgImage.raycastTarget = false;

        GameObject borderGo = new GameObject("Border", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        RectTransform brt = borderGo.GetComponent<RectTransform>();
        brt.SetParent(rt, false);
        brt.anchorMin = Vector2.zero;
        brt.anchorMax = Vector2.one;
        brt.offsetMin = Vector2.zero;
        brt.offsetMax = Vector2.zero;

        borderImage = borderGo.GetComponent<Image>();
        borderImage.sprite = GetRoundedBorderSprite();
        borderImage.type = Image.Type.Sliced;
        borderImage.color = borderColor;
        borderImage.raycastTarget = false;

        return go;
    }

    public static TextMeshProUGUI CreateTMP(
        string name,
        Transform parent,
        Vector2 anchoredPos,
        Vector2 size,
        string content,
        float fontSize,
        FontStyles style,
        Color color,
        TextAlignmentOptions alignment = TextAlignmentOptions.Center)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;

        TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
        if (TMP_Settings.defaultFontAsset != null)
        {
            tmp.font = TMP_Settings.defaultFontAsset;
        }
        tmp.text = content;
        tmp.fontSize = fontSize;
        tmp.fontStyle = style;
        tmp.color = color;
        tmp.alignment = alignment;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        tmp.overflowMode = TextOverflowModes.Overflow;
        tmp.raycastTarget = false;
        return tmp;
    }

    public static UIButtonEntry CreateButton(
        string name,
        Transform parent,
        Vector2 anchoredPos,
        Vector2 size,
        string label,
        float fontSize,
        Color bgColor,
        Color borderColor,
        Color hoverBorderColor,
        Action onClick)
    {
        GameObject go = CreateRoundedPanel(name, parent, anchoredPos, size, bgColor, borderColor, out Image bg, out Image border);
        bg.raycastTarget = true;

        Button btn = go.AddComponent<Button>();
        btn.targetGraphic = bg;
        if (onClick != null)
        {
            btn.onClick.AddListener(() => onClick());
        }

        TextMeshProUGUI labelTmp = null;
        if (!string.IsNullOrEmpty(label))
        {
            labelTmp = CreateTMP("Label", go.transform, Vector2.zero, size - new Vector2(16f, 8f),
                label, fontSize, FontStyles.Bold, TextPrimary, TextAlignmentOptions.Center);
        }

        return new UIButtonEntry
        {
            Rect = go.GetComponent<RectTransform>(),
            Background = bg,
            Border = border,
            Label = labelTmp,
            BaseBgColor = bgColor,
            BaseBorderColor = borderColor,
            HoverBorderColor = hoverBorderColor,
            OnClick = onClick,
            CurrentScale = 1f
        };
    }

    public static void CreateDividerLine(Transform parent, Vector2 anchoredPos, float width, Color color)
    {
        GameObject go = new GameObject("Divider", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = new Vector2(width, 2f);
        Image img = go.GetComponent<Image>();
        img.sprite = PlayerHealth.GetSolidSprite();
        img.color = color;
        img.raycastTarget = false;
    }
}
