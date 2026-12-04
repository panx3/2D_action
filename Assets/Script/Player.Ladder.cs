using System.Collections.Generic;
using UnityEngine;

public partial class Player
{
    private const float LadderSpeed = 3f;
    private const float LadderInputThreshold = 0.5f;
    private const float LadderClearance = 0.06f;
    private const float LadderPositionTolerance = 0.015f;
    private const float LadderTopEntryHeight = 0.35f;
    private readonly HashSet<IndustrialLadder> nearbyLadders = new();
    private readonly List<Collider2D> ladderOverlapHits = new(8);
    private readonly RaycastHit2D[] ladderCastHits = new RaycastHit2D[16];
    private IndustrialLadder activeLadder;
    private IndustrialLadder ladderAwaitingNeutral;
    private IndustrialLadder ladderReleasedForThrow;
    private bool ladderAttached;
    private bool leavingLadderTop;
    private float ladderGravityBefore;

    public bool IsLadderClimbing => ladderAttached;
    internal static readonly Vector2 LadderChainAnchor = new(0f, -0.125f);

    public int LadderFrameIndex(int frameCount)
    {
        if (!ladderAttached || activeLadder == null || frameCount <= 0) return 0;
        float rise = GetLadderFootY() - activeLadder.BottomY;
        float phase = Mathf.Repeat(rise / (2f * IndustrialLadder.RungSpacing), 1f);
        return Mathf.RoundToInt(phase * frameCount) % frameCount;
    }

    internal void NotifyLadderOverlap(IndustrialLadder ladder, Collider2D playerCollider, bool overlapping)
    {
        if (playerCollider != _groundCheckCollider) return;
        if (overlapping) nearbyLadders.Add(ladder);
        else nearbyLadders.Remove(ladder);
    }

    private float GetLadderFootY() => _groundCheckCollider.bounds.min.y;

    private bool UpdateLadderMovement()
    {
        float vertical = _moveInput.y;
        if (Mathf.Abs(vertical) < LadderInputThreshold) ladderAwaitingNeutral = null;
        if (ladderReleasedForThrow != null && (_groundCheckCollider == null || !ladderReleasedForThrow.Contains(_groundCheckCollider)))
            ladderReleasedForThrow = null;
        bool transferringFromChain = _morningStarLauncher != null && _morningStarLauncher.CanTransferFromChainToLadder;
        if (!ladderAttached && nearbyLadders.Count == 0 && !transferringFromChain) return false;
        bool canClimb = InputEnabled && !_goalInputBlocked && !_gimmickInputBlocked && !_startIntroControlled
            && !IsElectricStunned && !IsEnemyHitStunned && !IsItemDrinking && _rigid != null && _rigid.simulated
            && _groundCheckCollider != null && _groundCheckCollider.enabled
            && (_playerHealth == null || (!_playerHealth.IsDead && !_playerHealth.IsRespawning))
            && (_morningStarLauncher == null || _morningStarLauncher.CanUseLadder);
        if (!canClimb)
        {
            EndLadderClimb();
            return false;
        }
        if (ladderAttached && (activeLadder == null || !activeLadder.Contains(_groundCheckCollider)))
        {
            EndLadderClimb();
            return false;
        }
        if (!ladderAttached)
        {
            if (Mathf.Abs(vertical) < LadderInputThreshold) return false;
            var ladder = FindLadder(vertical, transferringFromChain);
            if (ladder == null) return false;
            BeginLadderClimb(ladder);
        }

        float footY = GetLadderFootY();
        float top = activeLadder.TopY + LadderClearance;
        bool atTop = footY >= activeLadder.TopY - LadderPositionTolerance;
        if (atTop && _moveInput.x * activeLadder.ExitDirection >= LadderInputThreshold)
            leavingLadderTop = true;
        if (leavingLadderTop && vertical <= -LadderInputThreshold
            && _moveInput.x * activeLadder.ExitDirection < LadderInputThreshold)
            leavingLadderTop = false;

        float targetX = leavingLadderTop ? activeLadder.ExitX : activeLadder.CenterX;
        float dx = targetX - _rigid.position.x;
        if (leavingLadderTop && Mathf.Abs(dx) <= LadderPositionTolerance)
        {
            EndLadderClimb();
            return false;
        }
        if (!leavingLadderTop && footY <= activeLadder.BottomY + LadderPositionTolerance
            && vertical <= -LadderInputThreshold)
        {
            EndLadderClimb();
            return false;
        }

        float step = LadderSpeed * Time.fixedDeltaTime;
        Vector2 displacement;
        // At the upper landing, keep the feet clear of the platform until horizontally past its edge.
        if ((leavingLadderTop || (atTop && Mathf.Abs(dx) > LadderPositionTolerance))
            && footY < top - LadderPositionTolerance)
            displacement = Vector2.up * Mathf.Min(step, top - footY);
        else if (Mathf.Abs(dx) > LadderPositionTolerance)
            displacement = Vector2.right * Mathf.Clamp(dx, -step, step);
        else if (Mathf.Abs(vertical) >= LadderInputThreshold)
            displacement = Vector2.up * (Mathf.MoveTowards(footY,
                vertical > 0f ? top : activeLadder.BottomY, step) - footY);
        else
            displacement = Vector2.zero;

        displacement = LimitLadderDisplacement(displacement);
        _rigid.linearVelocity = displacement / Time.fixedDeltaTime;
        return true;
    }

    private IndustrialLadder FindLadder(float vertical, bool transferringFromChain)
    {
        IndustrialLadder best = null;
        float nearest = float.PositiveInfinity;
        float footY = GetLadderFootY();
        if (transferringFromChain)
        {
            // A joint anchored to the world can suppress trigger callbacks while hanging.
            Bounds body = _groundCheckCollider.bounds;
            var filter = new ContactFilter2D { useTriggers = true };
            Physics2D.OverlapBox(body.center, body.size, 0f, filter, ladderOverlapHits);
            foreach (var hit in ladderOverlapHits)
                if (hit.isTrigger && hit.TryGetComponent(out IndustrialLadder ladder)) Consider(ladder);
        }
        else
        {
            nearbyLadders.RemoveWhere(ladder => ladder == null);
            foreach (var ladder in nearbyLadders) Consider(ladder);
        }
        return best;

        void Consider(IndustrialLadder ladder)
        {
            // A throw should lift the player clear of the ladder they just released.
            if (ladder == ladderAwaitingNeutral || (transferringFromChain && ladder == ladderReleasedForThrow)) return;
            if (!ladder.Contains(_groundCheckCollider) || footY > ladder.TopY + LadderTopEntryHeight
                || (vertical < 0f && footY <= ladder.BottomY + LadderPositionTolerance)) return;
            float dx = Mathf.Abs(_rigid.position.x - ladder.CenterX);
            if (vertical > 0f && (dx > 1.15f || footY >= ladder.TopY - LadderPositionTolerance)) return;
            if (vertical < 0f && footY < ladder.TopY - LadderTopEntryHeight && dx > 1.15f) return;
            if (dx >= nearest) return;
            best = ladder;
            nearest = dx;
        }
    }

    private Vector2 LimitLadderDisplacement(Vector2 displacement)
    {
        float distance = displacement.magnitude;
        if (distance < 0.0001f) return Vector2.zero;
        Vector2 direction = displacement / distance;
        var filter = new ContactFilter2D { useTriggers = false };
        filter.SetLayerMask(Physics2D.GetLayerCollisionMask(_groundCheckCollider.gameObject.layer));
        int count = _rigid.Cast(direction, filter, ladderCastHits, distance);
        for (int i = 0; i < count; i++)
        {
            var hit = ladderCastHits[i];
            if (hit.collider == null || Vector2.Dot(direction, hit.normal) >= -0.0001f) continue;
            var oneWay = hit.collider.GetComponentInParent<OneWayPlatform>();
            if (oneWay != null && !oneWay.BlocksBodyCorrection(_rigid, direction, hit.normal)) continue;
            distance = Mathf.Min(distance, Mathf.Max(0f, hit.distance - 0.005f));
        }
        return direction * distance;
    }

    private void BeginLadderClimb(IndustrialLadder ladder)
    {
        activeLadder = ladder;
        ladderAttached = true;
        ladderReleasedForThrow = null;
        leavingLadderTop = false;
        ladderGravityBefore = _rigid.gravityScale;
        _rigid.gravityScale = 0f;
        _bjump = _jumpHeld = false;
        _jumpBufferTimer = _coyoteTimer = 0f;
        _trampolineJumpUntil = _lastJumpPressedAt = float.NegativeInfinity;
        ClearGroundedStateForJump();
        StopFootstepAudio();
        if (_morningStarLauncher != null) _morningStarLauncher.BeginLadderClimb();
        SetWeaponHandAnchorPose(LadderChainAnchor);
    }

    internal void ReleaseLadderForThrow()
    {
        ladderReleasedForThrow = activeLadder;
        EndLadderClimb();
    }

    private void EndLadderClimb()
    {
        if (!ladderAttached) return;
        ladderAttached = false;
        ladderAwaitingNeutral = activeLadder;
        activeLadder = null;
        leavingLadderTop = false;
        if (_rigid != null)
        {
            _rigid.gravityScale = ladderGravityBefore;
            if (_rigid.simulated) _rigid.linearVelocity = Vector2.zero;
        }
        ClearWeaponHandAnchorPose();
        if (_morningStarLauncher != null) _morningStarLauncher.EndLadderClimb();
        ApplyMovementFacingVisual();
        _groundStateInitialized = false;
    }

    private void HandleLadderDamage() => EndLadderClimb();
}
