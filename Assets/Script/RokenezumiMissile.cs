using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>ロケネズミの追尾針。接触と爆風の判定は各弾が一度だけ所有する。</summary>
public sealed class RokenezumiMissile : MonoBehaviour
{
    private const float MissileScale = 2f;

    private Transform target;
    private Vector2 direction;
    private float speed;
    private float turnRate;
    private float hitRadius;
    private float blastRadius;
    private float knockback;
    private int damage;
    private float age;
    private float lifetime;
    private float tipOffset;
    private GameObject explosionEffect;
    private bool exploded;
    private readonly RaycastHit2D[] hits = new RaycastHit2D[64];
    private readonly Collider2D[] contacts = new Collider2D[64];

    public void Initialize(Transform player, Vector2 initialDirection, Sprite sprite, Sprite flame,
        GameObject effect, float flightSpeed, float homingDegrees, float flightLife,
        float contactRadius, float explosionRadius, int explosionDamage, float explosionImpulse)
    {
        target = player;
        direction = initialDirection.sqrMagnitude > 0.001f ? initialDirection.normalized : Vector2.up;
        speed = flightSpeed;
        turnRate = homingDegrees;
        lifetime = flightLife;
        hitRadius = contactRadius * MissileScale;
        blastRadius = explosionRadius;
        damage = explosionDamage;
        knockback = explosionImpulse;
        explosionEffect = effect;
        transform.localScale = Vector3.one * MissileScale;
        var renderer = gameObject.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sortingOrder = 6;
        // Collider2D uses local values, while the cast uses world-space distances.
        float localTipOffset = sprite != null ? sprite.bounds.size.y * 0.88f : 0f;
        tipOffset = localTipOffset * MissileScale;
        // The trigger also catches a moving player/ball crossing a slow missile;
        // the swept query below covers the missile's own high-speed movement.
        var trigger = gameObject.AddComponent<CircleCollider2D>();
        trigger.isTrigger = true;
        trigger.radius = contactRadius;
        trigger.offset = Vector2.up * localTipOffset;
        if (flame != null)
        {
            var flameObject = new GameObject("Flame");
            flameObject.transform.SetParent(transform, false);
            flameObject.transform.localPosition = new Vector3(0f, -0.09f, 0f);
            flameObject.transform.localRotation = Quaternion.Euler(0f, 0f, -90f);
            var flameRenderer = flameObject.AddComponent<SpriteRenderer>();
            flameRenderer.sprite = flame;
            flameRenderer.sortingOrder = 5;
        }
        UpdateRotation();
    }

    private void Update()
    {
        if (!exploded && age > 0.15f)
            EnemySfx.Loop("Jet", transform.position, 0.031f);
    }

    private void FixedUpdate()
    {
        if (exploded) return;
        age += Time.fixedDeltaTime;
        if (age >= lifetime) { Destroy(gameObject); return; }
        if (target != null && target.gameObject.activeInHierarchy)
        {
            Vector2 toward = (Vector2)target.position - (Vector2)transform.position;
            if (toward.sqrMagnitude > 0.001f)
                direction = Vector3.RotateTowards(direction, toward.normalized, turnRate * Mathf.Deg2Rad * Time.fixedDeltaTime, 0f).normalized;
        }
        var filter = new ContactFilter2D { useTriggers = true, useLayerMask = false, useDepth = false };
        var physicsScene = gameObject.scene.GetPhysicsScene2D();
        Vector2 basePosition = transform.position;
        Vector2 start = basePosition + direction * tipOffset;
        float distance = speed * Time.fixedDeltaTime;
        int count = physicsScene.CircleCast(start, hitRadius, direction, distance, filter, hits);
        float closest = float.PositiveInfinity;
        Collider2D hit = null;
        for (int i = 0; i < count; i++)
        {
            var candidate = hits[i].collider;
            if (candidate == null || (!PlayerColliderUtility.IsPlayerBody(candidate) && FindBall(candidate) == null)) continue;
            if (hits[i].distance < closest) { closest = hits[i].distance; hit = candidate; }
        }
        if (hit != null)
        {
            transform.position = start + direction * Mathf.Max(0f, closest);
            Explode();
            return;
        }
        transform.position = basePosition + direction * distance;
        UpdateRotation();
    }

    private void UpdateRotation() => transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(-direction.x, direction.y) * Mathf.Rad2Deg);

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (exploded || other == null || (!PlayerColliderUtility.IsPlayerBody(other) && FindBall(other) == null)) return;
        transform.position += (Vector3)(direction * tipOffset);
        Explode();
    }

    private static Rigidbody2D FindBall(Collider2D collider)
    {
        Rigidbody2D rb = collider.attachedRigidbody;
        if (rb != null && rb.GetComponent<MorningStarCollisionReporter>() != null) return rb;
        var reporter = collider.GetComponentInParent<MorningStarCollisionReporter>();
        return reporter != null ? reporter.GetComponent<Rigidbody2D>() : null;
    }

    private void Explode()
    {
        if (exploded) return;
        exploded = true;
        EnemySfx.PlayClip(GameplaySfx.Clip("RocketExplosion"), transform.position, 0.22f, 0.11f);
        Vector2 origin = transform.position;
        var filter = new ContactFilter2D { useTriggers = true, useLayerMask = false, useDepth = false };
        int count = gameObject.scene.GetPhysicsScene2D().OverlapCircle(origin, blastRadius, filter, contacts);
        var players = new HashSet<PlayerHealth>();
        var balls = new HashSet<Rigidbody2D>();
        for (int i = 0; i < count; i++)
        {
            Collider2D c = contacts[i];
            if (c == null) continue;
            Vector2 offset = (Vector2)c.bounds.center - origin;
            Vector2 impulse = (offset.sqrMagnitude > 0.0001f ? offset.normalized : Vector2.up) * knockback;
            var player = c.GetComponentInParent<PlayerHealth>();
            if (player != null && PlayerColliderUtility.IsPlayerBody(c) && players.Add(player))
                player.TakeEnemyDamage(damage, impulse);
            Rigidbody2D ball = FindBall(c);
            if (ball != null && ball.simulated && ball.bodyType == RigidbodyType2D.Dynamic && balls.Add(ball))
            {
                Vector2 ballOffset = ball.worldCenterOfMass - origin;
                ball.AddForce((ballOffset.sqrMagnitude > 0.0001f ? ballOffset.normalized : Vector2.up) * knockback, ForceMode2D.Impulse);
            }
        }
        if (explosionEffect != null)
        {
            GameObject effect = Instantiate(explosionEffect, origin, Quaternion.identity);
            Destroy(effect, 3f);
        }
        Destroy(gameObject);
    }
}
