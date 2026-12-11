using UnityEngine;
using UnityEngine.UI;

internal sealed class BossIntroOverlay
{
    internal GameObject Root { get; }
    internal Image Shade { get; }
    internal RectTransform TopBar { get; }
    internal RectTransform BottomBar { get; }
    internal CanvasGroup Title { get; }

    internal BossIntroOverlay(Transform parent, Sprite titleSprite, string overlayName, string nameplateName)
    {
        Root = new GameObject(overlayName, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        Root.transform.SetParent(parent, false);
        var canvas = Root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 360;
        var scaler = Root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280f, 720f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

        Shade = Strip("Stage dim", Color.clear, Vector2.zero, Vector2.one);
        var black = new Color(0.018f, 0.012f, 0.023f, 1f);
        TopBar = Strip("Upper curtain", black, new Vector2(0f, 1f), Vector2.one).rectTransform;
        BottomBar = Strip("Lower curtain", black, Vector2.zero, new Vector2(1f, 0f)).rectTransform;
        var banner = Strip(nameplateName, Color.white, new Vector2(0.09f, 0.145f), new Vector2(0.91f, 0.34f));
        banner.sprite = titleSprite;
        banner.preserveAspect = true;
        banner.useSpriteMesh = true;
        banner.enabled = titleSprite != null;
        Title = banner.gameObject.AddComponent<CanvasGroup>();
        Title.blocksRaycasts = Title.interactable = false;
    }

    private Image Strip(string name, Color color, Vector2 min, Vector2 max)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(Root.transform, false);
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        var image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }
}
