using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Grappling gun: hold the button, the hand becomes a gun and hooks the first grapple surface it points at.
/// </summary>
public class GrappleGun : MonoBehaviour
{
    [Header("Input (hold A on the right / X on the left)")]
    public InputActionProperty leftGrappleAction;   // Button, e.g. <XRController>{LeftHand}/primaryButton  (X)
    public InputActionProperty rightGrappleAction;  // Button, e.g. <XRController>{RightHand}/primaryButton (A)

    [Header("Grappling")]
    public LayerMask grappleMask;                   // surfaces the grapple can hook. Must NOT overlap Grabbable Mask
    public float grappleDistance = 30f;
    public float minRopeLength = 1.5f;              // shortest rope, so hooking something very close still swings
    public float swingGravityScale = 0.7f;          // gravity while roped (higher = heavier, faster swing)
    public Color grappleColor = new Color(0.3f, 0.9f, 1f, 0.9f);

    [Header("Gun Models (optional, shown instead of the hand)")]
    public GameObject leftGunModel;
    public GameObject rightGunModel;

    GrabLocomotion owner;
    PlayerBody body;
    WallClimb wall;
    Rigidbody rb;
    HandState left, right;
    readonly RaycastHit[] castBuf = new RaycastHit[16];

    public bool IsGrappling => left != null && (left.hooked || right.hooked);

    /// <summary>The raw layer mask, used by GrabLocomotion so the grab and grapple masks never overlap.</summary>
    public int RawMask => grappleMask.value;

    // A layer in both masks works for neither
    int EffectiveMask => grappleMask.value & ~owner.grabbableMask.value;

    public void Init(GrabLocomotion owner, PlayerBody body, WallClimb wall, Rigidbody rb, HandState left, HandState right)
    {
        this.owner = owner;
        this.body = body;
        this.wall = wall;
        this.rb = rb;
        this.left = left;
        this.right = right;

        left.grapple = leftGrappleAction;
        left.gun = leftGunModel;
        right.grapple = rightGrappleAction;
        right.gun = rightGunModel;

        if (leftGunModel != null) leftGunModel.SetActive(false);
        if (rightGunModel != null) rightGunModel.SetActive(false);
    }

    void OnEnable()
    {
        leftGrappleAction.action?.Enable();
        rightGrappleAction.action?.Enable();
    }

    void OnDisable()
    {
        if (left != null) { EndGun(left); EndGun(right); }
    }

    // ---------- Per-frame ----------

    // Hold the button: the hand becomes a gun and hooks the first grapple surface it points at
    public void UpdateGrapple(HandState h, bool anyHandGrabbing)
    {
        bool held = h.grapple.action != null && h.grapple.action.IsPressed();

        // No gun while any hand is grabbing a platform
        if (!held || anyHandGrabbing)
        {
            EndGun(h);
            return;
        }

        if (!h.gunMode) StartGun(h);

        if (!h.hooked && GrappleCast(h, out RaycastHit hit))
            Hook(h, hit.point);
    }

    // Nearest thing along the aim line. It only counts if it's on the grapple layer,
    // so walls and platforms in the way block the shot.
    bool GrappleCast(HandState h, out RaycastHit best)
    {
        best = default;
        int n = Physics.SphereCastNonAlloc(h.ray.position, owner.aimAssistRadius, h.ray.forward, castBuf,
                                           grappleDistance, ~0, QueryTriggerInteraction.Ignore);
        float bestDist = float.MaxValue;
        bool found = false;

        for (int i = 0; i < n; i++)
        {
            var hit = castBuf[i];
            if (hit.collider == null || hit.collider.transform.IsChildOf(transform)) continue;
            if (hit.distance < bestDist)
            {
                bestDist = hit.distance;
                best = hit;
                found = true;
            }
        }

        if (!found) return false;
        return (EffectiveMask & (1 << best.collider.gameObject.layer)) != 0;
    }

    void StartGun(HandState h)
    {
        h.gunMode = true;
        SetGunVisible(h, true);
    }

    public void EndGun(HandState h)
    {
        if (!h.gunMode && !h.hooked) return;
        h.gunMode = false;
        h.hooked = false;
        SetGunVisible(h, false);
    }

    void SetGunVisible(HandState h, bool on)
    {
        if (h.gun == null) return; // no gun model: the hand just stays visible
        h.gun.SetActive(on);
        if (h.visual != null && !h.visualDetached) h.visual.gameObject.SetActive(!on);
    }

    void Hook(HandState h, Vector3 point)
    {
        h.hooked = true;
        h.hookPoint = point;
        // Rope is as long as the distance when you hooked: slack when closer, taut when swung out
        h.ropeLength = Mathf.Max(Vector3.Distance(body.BodyPoint(), point), minRopeLength);
        wall.Cancel();
    }

    // ---------- Physics ----------

    public void ApplyRope()
    {
        ApplyRope(left);
        ApplyRope(right);
    }

    // Rope constraint: you can swing anywhere inside the rope's length. When it goes taut it
    // removes the outward part of your velocity and keeps the rest, which gives a pendulum.
    // It never pulls you in.
    void ApplyRope(HandState h)
    {
        if (!h.hooked) return;

        Vector3 offset = body.BodyPoint() - h.hookPoint;
        float dist = offset.magnitude;
        if (dist < 0.0001f || dist < h.ropeLength) return; // slack

        Vector3 dir = offset / dist;
        rb.position -= dir * (dist - h.ropeLength); // pull back onto the rope's sphere

        float outward = Vector3.Dot(rb.linearVelocity, dir);
        if (outward > 0f)
            rb.linearVelocity -= dir * outward;
    }
}
