using UnityEngine;
using UnityEngine.UI;

/// <summary>Draws the world tilt shift before the camera-space UI and the final CRT pass.</summary>
[DisallowMultipleComponent]
public sealed class TiltShiftFilterController : MonoBehaviour
{
    internal static int ScreenSortingLayerId => SortingLayer.NameToID("Screen Effects");
    private static readonly int FocusSettingsId = Shader.PropertyToID("_FocusSettings");
    private static readonly int BlurStrengthId = Shader.PropertyToID("_BlurStrength");
    private static readonly int DarkeningStrengthId = Shader.PropertyToID("_DarkeningStrength");

    [SerializeField] private bool tiltShiftEnabled = true;

    [Header("Blur")]
    [SerializeField, InspectorName("Blur Enabled")] private bool effectEnabled = true;
    [SerializeField, Range(0f, 2f), InspectorName("Master Strength")] private float blurMultiplier = 1f;
    [SerializeField, Range(0f, 1f), InspectorName("Top Blur Strength")] private float upperBlur = 1f;
    [SerializeField, Range(0f, 1f), InspectorName("Bottom Blur Strength")] private float lowerBlur = 0.9f;

    [Header("Darkening")]
    [SerializeField] private bool darkeningEnabled = true;
    [SerializeField, Range(0f, 1f)] private float topDarkeningStrength = 0.2f;
    [SerializeField, Range(0f, 1f)] private float bottomDarkeningStrength = 0.25f;

    [Header("Shared Focus")]
    [SerializeField, Range(0f, 1f), Tooltip("Focus position from the top of the frame. The band stays within the frame.")]
    private float focusCenter = 0.5f;
    [SerializeField, Range(0.1f, 0.9f), InspectorName("Focus Range"), Tooltip("Fraction of the frame height that stays sharp.")]
    private float focusBandHeight = 0.55f;
    [SerializeField, Range(0.01f, 0.5f), Tooltip("Fraction of the frame height over which the upper effect ramps in.")]
    private float topTransitionRange = 0.125f;
    [SerializeField, Range(0.01f, 0.5f), Tooltip("Fraction of the frame height over which the lower effect ramps in.")]
    private float bottomTransitionRange = 0.125f;

    [Header("References")]
    [SerializeField] private Camera targetCamera;
    [SerializeField] private Shader tiltShiftShader;

    private Canvas effectCanvas;
    private Material material;
    private bool settingsDirty;
    private ScreenVisualController screenVisuals;
    private bool dioramaActive;

    private void OnEnable()
    {
        foreach (var candidate in FindObjectsByType<ScreenVisualController>(FindObjectsInactive.Include))
        {
            if (candidate.gameObject.scene != gameObject.scene) continue;
            screenVisuals = candidate;
            break;
        }
        ApplySettings();
    }

    private void OnDisable()
    {
        if (effectCanvas != null)
            effectCanvas.enabled = false;
    }

    private void OnDestroy()
    {
        if (effectCanvas != null)
            Destroy(effectCanvas.gameObject);
        if (material != null)
            Destroy(material);
    }

    private void OnValidate()
    {
        settingsDirty = true;
    }

    private void LateUpdate()
    {
        bool useDiorama = screenVisuals != null && screenVisuals.IsDioramaActive;
        if (settingsDirty || useDiorama != dioramaActive || (effectCanvas != null && effectCanvas.enabled && targetCamera == null))
            ApplySettings();
    }

    private void CreatePass()
    {
        material = new Material(tiltShiftShader) { hideFlags = HideFlags.HideAndDontSave };
        var canvasObject = new GameObject("Tilt Shift (World Pass)", typeof(RectTransform), typeof(Canvas));
        canvasObject.hideFlags = HideFlags.DontSave;
        canvasObject.transform.SetParent(transform, false);
        effectCanvas = canvasObject.GetComponent<Canvas>();
        effectCanvas.renderMode = RenderMode.ScreenSpaceCamera;

        var imageObject = new GameObject("World Tilt Shift", typeof(RectTransform), typeof(RawImage));
        imageObject.transform.SetParent(canvasObject.transform, false);
        var image = imageObject.GetComponent<RawImage>();
        image.rectTransform.anchorMin = Vector2.zero;
        image.rectTransform.anchorMax = Vector2.one;
        image.rectTransform.offsetMin = Vector2.zero;
        image.rectTransform.offsetMax = Vector2.zero;
        image.raycastTarget = false;
        image.material = material;
    }

    private void ApplySettings()
    {
        settingsDirty = false;
        dioramaActive = screenVisuals != null && screenVisuals.IsDioramaActive;
        bool blurActive = effectEnabled && blurMultiplier > 0f && (upperBlur > 0f || lowerBlur > 0f);
        bool darkeningActive = darkeningEnabled && (topDarkeningStrength > 0f || bottomDarkeningStrength > 0f);
        bool shouldRender = isActiveAndEnabled && tiltShiftEnabled && !dioramaActive && (blurActive || darkeningActive)
            && targetCamera != null && tiltShiftShader != null && tiltShiftShader.isSupported;
        if (!shouldRender)
        {
            if (effectCanvas != null)
                effectCanvas.enabled = false;
            return;
        }

        if (effectCanvas == null)
            CreatePass();
        if (effectCanvas.worldCamera != targetCamera)
        {
            effectCanvas.worldCamera = targetCamera;
            effectCanvas.planeDistance = targetCamera.nearClipPlane + 0.01f;
            effectCanvas.sortingLayerID = ScreenSortingLayerId;
            effectCanvas.sortingOrder = short.MinValue;
        }

        float halfRange = focusBandHeight * 0.5f;
        float center = Mathf.Clamp(focusCenter, halfRange, 1f - halfRange);
        material.SetVector(FocusSettingsId, new Vector4(center - halfRange, center + halfRange,
            topTransitionRange, bottomTransitionRange));
        material.SetVector(BlurStrengthId, blurActive
            ? new Vector4(upperBlur * blurMultiplier, lowerBlur * blurMultiplier, 0f, 0f)
            : Vector4.zero);
        material.SetVector(DarkeningStrengthId, darkeningActive
            ? new Vector4(topDarkeningStrength, bottomDarkeningStrength, 0f, 0f)
            : Vector4.zero);
        effectCanvas.enabled = true;
    }
}
