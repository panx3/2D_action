using UnityEngine;

/// <summary>
/// カメラ移動量に応じて、係数だけ遅れて追従する単一スプライト層。
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(1000)]
public class ParallaxLayer2D : MonoBehaviour
{
    [SerializeField, Range(-1f, 1f), Tooltip("カメラへの追従率。0はワールド固定、負の値はカメラより手前の視差です。")]
    private float _parallaxX = 0.25f;
    [SerializeField, Range(-1f, 1f)] private float _parallaxY = 0.12f;
    [SerializeField, Tooltip("遠景の横移動速度。0で通常の視差のみ。")] private float horizontalDrift;
    private float drift;

    private Transform _cameraTransform;
    private Vector3 _startLocalPosition;
    private Vector3 _cameraStartPosition;
    private CameraFollow _backdropFollow;
    private Camera _lens;
    private UnityEngine.U2D.PixelPerfectCamera _pixelCamera;

    public float ParallaxX
    {
        get => _parallaxX;
        set => _parallaxX = Mathf.Clamp(value, -1f, 1f);
    }

    public float ParallaxY
    {
        get => _parallaxY;
        set => _parallaxY = Mathf.Clamp(value, -1f, 1f);
    }

    public void Initialize(Transform cameraTransform)
    {
        _cameraTransform = cameraTransform;
        if (cameraTransform != null && TryGetComponent<BackgroundScreenSize>(out _))
        {
            _backdropFollow = cameraTransform.GetComponent<CameraFollow>();
            _lens = cameraTransform.GetComponent<Camera>();
            _pixelCamera = cameraTransform.GetComponent<UnityEngine.U2D.PixelPerfectCamera>();
        }
        _startLocalPosition = transform.localPosition;
        _cameraStartPosition = _cameraTransform != null ? _cameraTransform.position : Vector3.zero;
    }

    private void LateUpdate()
    {
        if (_cameraTransform == null)
            return;

        Vector3 cameraDelta = _cameraTransform.position - _cameraStartPosition;
        bool backdrop = _backdropFollow != null && _backdropFollow.HasIndustrialBackdrop && _lens != null;
        if (backdrop)
        {
            cameraDelta = _backdropFollow.BackdropPosition - _cameraStartPosition;
            drift += horizontalDrift * Time.deltaTime;
        }
        Vector3 offset = new Vector3(
            cameraDelta.x * _parallaxX + drift,
            cameraDelta.y * _parallaxY,
            0f);
        // Prefabの親を拡大・回転しても視差のワールド移動量を維持する。
        transform.localPosition = _startLocalPosition +
            (transform.parent != null ? transform.parent.InverseTransformVector(offset) : offset);
        if (backdrop && _backdropFollow.BaseOrthographicSize > 0f)
        {
            Vector2 relative = transform.position - _backdropFollow.BackdropPosition;
            Vector3 origin = _cameraTransform.position;
            if (_pixelCamera != null && _pixelCamera.isActiveAndEnabled)
                origin = _pixelCamera.RoundToPixel(origin);
            Vector2 screen = (Vector2)origin + relative * (_lens.orthographicSize / _backdropFollow.BaseOrthographicSize);
            transform.position = new Vector3(screen.x, screen.y, transform.position.z);
        }
    }
}
