using UnityEngine;

/// <summary>安定した円範囲と鉄球の Collider を照合する電源。物理状態は変更しない。</summary>
public sealed class TeslaCoil : MonoBehaviour
{
    internal static readonly System.Collections.Generic.List<TeslaCoil> ActiveSources = new System.Collections.Generic.List<TeslaCoil>();
    [SerializeField] private Vector2 center = new Vector2(0f, 1.9f);
    [SerializeField, Min(0.05f)] private float radius = 1f;
    [SerializeField, Min(0f)] private float effectIntensity = 1f;
    [SerializeField] private SpriteRenderer body;
    [SerializeField] private ElectricEquipmentVisuals equipment;
    [Header("コイルの放電音")]
    [SerializeField] private AudioClip dischargeSound;
    [SerializeField, Range(0f, 10f)] private float dischargeVolume = 0.5f;
    [SerializeField, Range(0f, 10f), Tooltip("放電音の増幅倍率。1で元の音量、2で振幅が2倍。上げすぎると音割れします。")]
    private float dischargeGain = 2f;
    [SerializeField, Min(0.1f)] private float dischargeMaxDistance = 15f;
    [Header("鉄球の弱い保持（力の適用はMorningStarLauncherが所有）")]
    [SerializeField] private bool holdEnabled = true;
    [SerializeField, Tooltip("コイル下側の保持目標。放電範囲の中心とは独立しています")]
    private Vector2 holdPoint = new Vector2(0f, 0.85f);
    [SerializeField, Min(0f)] private float captureSpeed = 2f;
    [SerializeField, Min(0f)] private float holdSpring = 4f;
    [SerializeField, Min(0f)] private float holdDamping = 3f;
    [SerializeField, Min(0f)] private float holdGravityLimit = 1.25f;
    private ElectricArcEffect arc, contactArc;
    private readonly System.Collections.Generic.List<ElectricReceiverCable> receivers = new System.Collections.Generic.List<ElectricReceiverCable>();
    private AudioSource dischargeAudio;
    private SpriteRenderer contactVisual;
    public Vector2 CenterWorld => transform.TransformPoint(center);
    internal float ContactRadius => radius * Mathf.Max(Mathf.Abs(transform.lossyScale.x), Mathf.Abs(transform.lossyScale.y));
    public Vector2 HoldPointWorld => transform.TransformPoint(holdPoint);
    public bool HoldEnabled => holdEnabled && isActiveAndEnabled;
    public float CaptureSpeed => captureSpeed;

    public Vector2 GetHoldAcceleration(Rigidbody2D ball)
    {
        Vector2 gravity = Physics2D.gravity * ball.gravityScale;
        Vector2 acceleration = (HoldPointWorld - ball.position) * holdSpring - ball.linearVelocity * holdDamping - gravity;
        return Vector2.ClampMagnitude(acceleration, gravity.magnitude * holdGravityLimit);
    }

    public bool Contains(Rigidbody2D ball)
        => isActiveAndEnabled && ContainsBall(ball, CenterWorld, ContactRadius);

    internal static bool ContainsBall(Rigidbody2D ball, Vector2 point, float worldRadius)
    {
        if (ball == null || !ball.gameObject.activeInHierarchy || !ball.simulated) return false;
        foreach (Collider2D c in ball.GetComponentsInChildren<Collider2D>())
            if (c.enabled && c.gameObject.activeInHierarchy && c.attachedRigidbody == ball &&
                (c.ClosestPoint(point) - point).sqrMagnitude <= worldRadius * worldRadius) return true;
        return false;
    }
    internal void SetContact(SpriteRenderer visual) => contactVisual = visual;
    internal void AttachReceiver(ElectricReceiverCable receiver) => receivers.Add(receiver);
    internal void DetachReceiver(ElectricReceiverCable receiver) => receivers.Remove(receiver);
    private void Awake()
    {
        arc = gameObject.AddComponent<ElectricArcEffect>();
        contactArc = gameObject.AddComponent<ElectricArcEffect>();
        arc.UseFilaments = contactArc.UseFilaments = equipment != null;
        if (dischargeSound != null)
        {
            dischargeAudio = gameObject.AddComponent<AudioSource>();
            dischargeAudio.playOnAwake = false;
            dischargeAudio.clip = dischargeSound;
            dischargeAudio.loop = true;
            dischargeAudio.volume = Mathf.Clamp01(dischargeVolume);
            // 放電音の増幅は AudioSource.volume の上限とは別に処理する。
            gameObject.AddComponent<TeslaCoilAudioGain>().Gain = dischargeGain;
            dischargeAudio.spatialBlend = 1f;
            dischargeAudio.maxDistance = dischargeMaxDistance;
        }
    }
    private void OnEnable() { if (!ActiveSources.Contains(this)) ActiveSources.Add(this); if (dischargeAudio != null) dischargeAudio.Play(); }
    private void LateUpdate()
    {
        if (equipment != null)
        {
            bool conducting = false;
            bool powered = false;
            float dt = Time.deltaTime;
            foreach (var receiver in receivers)
            {
                conducting |= receiver.IsConducting;
                powered |= receiver.IsPowered;
                if (receiver.IsPowered) dt = receiver.VisualDeltaTime;
            }
            equipment.DrawSource(arc, contactArc, CenterWorld, contactVisual, conducting, powered, effectIntensity, dt);
            return;
        }
        bool touching = contactVisual != null;
        if (body != null) body.color = touching ? new Color(1f, 0.95f, 0.73f) : Color.white;
        arc.DrawOutline(body, effectIntensity * (touching ? 1.5f : 1f), CenterWorld,
            touching ? (Vector2?)HoldPointWorld : null, 0.6f);
        contactArc.DrawBetweenOutlines(body, contactVisual, touching ? effectIntensity : 0f);
    }
    private void OnDisable()
    {
        ActiveSources.Remove(this);
        if (dischargeAudio != null) dischargeAudio.Stop();
        if (arc != null) arc.Hide();
        if (contactArc != null) contactArc.Hide();
        if (body != null) body.color = Color.white;
        if (equipment != null) equipment.ResetLights();
        contactVisual = null;
    }
    private void OnDrawGizmosSelected() { Gizmos.color = Color.yellow; Gizmos.matrix = transform.localToWorldMatrix; Gizmos.DrawWireSphere(center, radius); }
}


internal sealed class TeslaCoilAudioGain : MonoBehaviour
{
    public volatile float Gain = 1f;

    private void OnAudioFilterRead(float[] data, int channels)
    {
        float gain = Gain;
        for (int i = 0; i < data.Length; i++)
            data[i] *= gain;
    }
}
