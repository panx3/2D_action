using UnityEngine;

/// <summary>
/// Orthographic Cameraを基準に、縦横比を維持したCover表示と穏やかな視差移動を行う背景レイヤー。
/// CameraFollowには手を加えず、このオブジェクト側だけをLateUpdateで追従させる。
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(SpriteRenderer))]
[DefaultExecutionOrder(1010)] // After camera shake, before chimney smoke.
public sealed class ParallaxBackgroundLayer : MonoBehaviour
{
    [SerializeField] private Camera targetCamera;
    [SerializeField, Range(0f, 0.5f)] private float parallaxFactor;
    [SerializeField, Range(0f, 1f), Tooltip("縦方向の視差の倍率。小さくすると、上昇・下降時の画面内での背景移動を穏やかにします。")]
    private float verticalParallaxMultiplier = 0.25f;
    [SerializeField] private Vector2 screenOffset;
    [SerializeField, Min(1f)] private float coverPadding = 1.05f;
    [SerializeField, Tooltip("左右反転した画像を隣接表示し、横方向の視差移動を止めずに続けます。")]
    private bool loopHorizontally;
    [SerializeField, Min(0f), Tooltip("ループ端の重なり（画像ピクセル）。ぼかし・小数座標で生じる細い隙間を防ぎます。")]
    private float loopOverlapPixels = 2f;

    private SpriteRenderer spriteRenderer;
    private Vector3 cameraOrigin;
    private CameraFollow follow;
    private UnityEngine.U2D.PixelPerfectCamera pixelCamera;
    private static readonly int PixelOffsetId = Shader.PropertyToID("_SV_PixelOffset");
    private MaterialPropertyBlock pixelProperties;
    private bool offsetApplied;
    private float depth;
    private bool originalFlipX;
    private SpriteRenderer leftCopy;
    private SpriteRenderer rightCopy;
    private float? visualScrollFactor;
    private float lastCoverScale = -1f;
    private Vector2 lastCameraTravel;
    private Vector2 pinnedCameraTravel;
    private float pinnedOrthographicSize;

    public float ScrollFactor => parallaxFactor;
    public bool LoopsHorizontally => loopHorizontally;
    public void SetVisualScrollFactor(float? factor) => visualScrollFactor = factor;

    internal void PinScreenComposition(Camera camera)
    {
        if (targetCamera != camera || !camera.orthographic) return;
        pinnedCameraTravel = (Vector2)(camera.transform.position - cameraOrigin);
        pinnedOrthographicSize = camera.orthographicSize;
    }

    internal void UnpinScreenComposition() => pinnedOrthographicSize = 0f;

    internal int GetVisibleTiles(SpriteRenderer[] tiles)
    {
        if (spriteRenderer == null || !isActiveAndEnabled || !spriteRenderer.enabled) return 0;
        tiles[0] = spriteRenderer;
        int count = 1;
        if (leftCopy != null && leftCopy.enabled) tiles[count++] = leftCopy;
        if (rightCopy != null && rightCopy.enabled) tiles[count++] = rightCopy;
        return count;
    }

    private void Awake()
    {
        spriteRenderer = GetComponent<SpriteRenderer>();
        originalFlipX = spriteRenderer.flipX;
        if (targetCamera == null || !targetCamera.isActiveAndEnabled)
            targetCamera = Camera.main;

        if (targetCamera == null || spriteRenderer.sprite == null)
        {
            return;
        }

        follow = targetCamera.GetComponent<CameraFollow>();
        pixelCamera = targetCamera.GetComponent<UnityEngine.U2D.PixelPerfectCamera>();
        cameraOrigin = targetCamera.transform.position;
        depth = transform.position.z;
        UpdateCoverScale();
        UpdatePosition();
    }

    private void LateUpdate()
    {
        if (spriteRenderer == null || spriteRenderer.sprite == null)
            return;
        if (targetCamera == null || !targetCamera.isActiveAndEnabled)
        {
            targetCamera = Camera.main;
            if (targetCamera == null) return;
            follow = targetCamera.GetComponent<CameraFollow>();
            pixelCamera = targetCamera.GetComponent<UnityEngine.U2D.PixelPerfectCamera>();
            cameraOrigin = targetCamera.transform.position - (Vector3)lastCameraTravel;
            depth = transform.position.z;
            lastCoverScale = -1f;
        }

        UpdateCoverScale();
        UpdatePosition();
    }

    private void UpdateCoverScale()
    {
        Vector2 spriteSize = spriteRenderer.sprite.bounds.size;
        float viewHeight = targetCamera.orthographicSize * 2f;
        float viewWidth = viewHeight * targetCamera.aspect;
        float coverScale = Mathf.Max(viewWidth / spriteSize.x, viewHeight / spriteSize.y);
        float scale = coverScale * coverPadding;
        if (!Mathf.Approximately(scale, lastCoverScale))
        {
            transform.localScale = new Vector3(scale, scale, 1f);
            lastCoverScale = scale;
        }
    }

    private void UpdatePosition()
    {
        Vector3 cameraPosition = targetCamera.transform.position;
        bool industrial = follow != null && follow.HasIndustrialBackdrop && follow.BaseOrthographicSize > 0f;
        Vector2 cameraTravel = (Vector2)((industrial ? follow.BackdropPosition : cameraPosition) - cameraOrigin);
        lastCameraTravel = cameraTravel;
        if (pinnedOrthographicSize > 0f) cameraTravel = pinnedCameraTravel;
        Vector2 relativeOffset = screenOffset - new Vector2(
            cameraTravel.x * (visualScrollFactor ?? parallaxFactor),
            cameraTravel.y * (visualScrollFactor ?? parallaxFactor) * verticalParallaxMultiplier);
        // Keep the same screen-space placement and tile phase when the live camera changes its lens.
        // Keep long-distance scroll in base-view units so zoom cannot change the repeating tile phase.
        if (industrial)
            relativeOffset *= targetCamera.orthographicSize / follow.BaseOrthographicSize;
        else if (pinnedOrthographicSize > 0f)
            relativeOffset *= targetCamera.orthographicSize / pinnedOrthographicSize;

        Vector2 scaledSize = Vector2.Scale(spriteRenderer.sprite.bounds.size, transform.lossyScale);
        float viewHeight = targetCamera.orthographicSize * 2f;
        float viewWidth = viewHeight * targetCamera.aspect;
        float maxX = Mathf.Max(0f, (scaledSize.x - viewWidth) * 0.5f);
        float maxY = Mathf.Max(0f, (scaledSize.y - viewHeight) * 0.5f);
        int centerTile = 0;
        float tileStride = LoopStride * Mathf.Abs(transform.lossyScale.x);
        if (loopHorizontally && tileStride > 0.001f)
        {
            // カメラに最も近いタイルを中心にする。折り返し時には左右のコピーと
            // 同じ絵柄・位置に入れ替わるため、移動の停止や画面内のポップを起こさない。
            int wrappedTiles = Mathf.FloorToInt((relativeOffset.x + tileStride * 0.5f) / tileStride);
            relativeOffset.x -= wrappedTiles * tileStride;
            centerTile = -wrappedTiles;
        }
        else
            relativeOffset.x = Mathf.Clamp(relativeOffset.x, -maxX, maxX);
        relativeOffset.y = Mathf.Clamp(relativeOffset.y, -maxY, maxY);

        // Compute travel at full precision, then anchor the layer to the same origin
        // PixelPerfectCamera will use for rendering. Rounding travel loses slow scroll.
        if (industrial && pixelCamera != null && pixelCamera.isActiveAndEnabled)
            cameraPosition = pixelCamera.RoundToPixel(cameraPosition);
        transform.position = new Vector3(
            cameraPosition.x + relativeOffset.x,
            cameraPosition.y + relativeOffset.y,
            depth);
        UpdateLoopCopies(centerTile);
        // Native rendering can resolve smaller steps than the 32 PPU sprite grid.
        // Correct each mirrored tile independently, without changing the gameplay camera.
        bool correct = industrial && pixelCamera != null && pixelCamera.isActiveAndEnabled
            && pixelCamera.pixelSnapping && !pixelCamera.upscaleRT;
        if (correct || offsetApplied)
        {
            SetPixelOffset(spriteRenderer, correct);
            if (leftCopy != null) SetPixelOffset(leftCopy, correct);
            if (rightCopy != null) SetPixelOffset(rightCopy, correct);
            offsetApplied = correct;
        }
    }

    private void SetPixelOffset(SpriteRenderer tile, bool correct)
    {
        Vector3 position = tile.transform.position;
        Vector3 offset = correct ? position - pixelCamera.RoundToPixel(position) : Vector3.zero;
        pixelProperties ??= new MaterialPropertyBlock();
        tile.GetPropertyBlock(pixelProperties);
        pixelProperties.SetVector(PixelOffsetId, offset);
        tile.SetPropertyBlock(pixelProperties);
    }

    private void UpdateLoopCopies(int centerTile)
    {
        bool show = loopHorizontally && spriteRenderer.enabled;
        if (loopHorizontally)
        {
            if (leftCopy == null) leftCopy = CreateLoopCopy("Background Loop Left");
            if (rightCopy == null) rightCopy = CreateLoopCopy("Background Loop Right");
            spriteRenderer.flipX = originalFlipX ^ ((centerTile & 1) != 0);
            ConfigureCopy(leftCopy, -1, centerTile - 1, show);
            ConfigureCopy(rightCopy, 1, centerTile + 1, show);
        }
        else
        {
            spriteRenderer.flipX = originalFlipX;
            if (leftCopy != null) leftCopy.enabled = false;
            if (rightCopy != null) rightCopy.enabled = false;
        }
    }

    private SpriteRenderer CreateLoopCopy(string objectName)
    {
        // 描画専用のコピー2枚だけを使い回す。Scene/Prefabには保存しない。
        var copy = new GameObject(objectName) { hideFlags = HideFlags.DontSave };
        copy.transform.SetParent(transform, false);
        return copy.AddComponent<SpriteRenderer>();
    }

    private void ConfigureCopy(SpriteRenderer copy, int side, int tileIndex, bool show)
    {
        copy.transform.localPosition = new Vector3(side * LoopStride, 0f, 0f);
        copy.sprite = spriteRenderer.sprite;
        copy.gameObject.layer = gameObject.layer;
        copy.sharedMaterial = spriteRenderer.sharedMaterial;
        copy.color = spriteRenderer.color;
        copy.sortingLayerID = spriteRenderer.sortingLayerID;
        copy.sortingOrder = spriteRenderer.sortingOrder;
        copy.maskInteraction = spriteRenderer.maskInteraction;
        copy.spriteSortPoint = spriteRenderer.spriteSortPoint;
        copy.flipX = originalFlipX ^ ((tileIndex & 1) != 0);
        copy.flipY = spriteRenderer.flipY;
        copy.enabled = show;
    }

    private float LoopStride => Mathf.Max(spriteRenderer.sprite.bounds.size.x * 0.5f,
        spriteRenderer.sprite.bounds.size.x - loopOverlapPixels / spriteRenderer.sprite.pixelsPerUnit);

    private void OnDisable()
    {
        if (offsetApplied && spriteRenderer != null) SetPixelOffset(spriteRenderer, false);
        if (leftCopy != null) leftCopy.enabled = false;
        if (rightCopy != null) rightCopy.enabled = false;
        if (spriteRenderer != null) spriteRenderer.flipX = originalFlipX;
    }

    private void OnDestroy()
    {
        DestroyCopy(leftCopy);
        DestroyCopy(rightCopy);
    }

    private static void DestroyCopy(SpriteRenderer copy)
    {
        if (copy == null) return;
        if (Application.isPlaying) Destroy(copy.gameObject);
        else DestroyImmediate(copy.gameObject);
    }
}
