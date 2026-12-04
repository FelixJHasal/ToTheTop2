using UnityEngine;

/// <summary>
/// The player's physical body: the capsule that follows your head, collision-safe movement
/// while being dragged by a grab, and ground / wall contact tracking.
/// Must live on the same GameObject as the Rigidbody so it receives the collision callbacks.
/// </summary>
[RequireComponent(typeof(CapsuleCollider))]
public class PlayerBody : MonoBehaviour
{
    [Header("Body Collider")]
    public float bodyRadius = 0.3f;       // wider keeps your face away from walls
    public float bodyMinHeight = 0.6f;
    public float bodyMaxHeight = 2.2f;
    public float headTopPadding = 0.1f;

    [Header("Grab Safety")]
    [Tooltip("While grabbing, the body is moved with a capsule cast so it can't be dragged through terrain.")]
    public bool collideWhileGrabbing = true;
    [Tooltip("Gap kept between the body and any surface it is blocked by.")]
    public float bodyCollisionSkin = 0.02f;

    public CapsuleCollider Capsule { get; private set; }
    public Vector3 WallNormal { get; private set; }
    public float LastWallTime { get; private set; } = -10f;
    public float LastGroundTime { get; private set; } = -10f;
    public bool Grounded => Time.time - LastGroundTime < 0.12f;

    /// <summary>Raised for every contact with a floor-like surface.</summary>
    public event System.Action GroundContact;

    GrabLocomotion owner;
    readonly RaycastHit[] castBuf = new RaycastHit[16];

    public void Init(GrabLocomotion owner)
    {
        this.owner = owner;

        Capsule = GetComponent<CapsuleCollider>();
        Capsule.direction = 1; // Y axis
        Capsule.radius = bodyRadius;

        // Frictionless everywhere. Floor friction is applied in code (AirMovement.ApplyGroundFriction),
        // so walls never steal momentum.
        var slide = new PhysicsMaterial("PlayerSlide") // PhysicMaterial on Unity 2022 or older
        {
            dynamicFriction = 0f,
            staticFriction = 0f,
            bounciness = 0f,
            frictionCombine = PhysicsMaterialCombine.Minimum,
            bounceCombine = PhysicsMaterialCombine.Minimum
        };
        Capsule.sharedMaterial = slide;
    }

    // The rope attaches at your body, not your hand, so waving your arms doesn't move the swing
    public Vector3 BodyPoint() => transform.TransformPoint(Capsule.center);

    /// <summary>Tells the contact tracker a wall is beside you (used by the climb code).</summary>
    public void MarkWall(Vector3 normal)
    {
        WallNormal = normal;
        LastWallTime = Time.time;
    }

    // ---------- Body collider ----------

    public void UpdateBodyCollider()
    {
        Vector3 hl = transform.InverseTransformPoint(owner.head.position);
        float h = Mathf.Clamp(hl.y + headTopPadding, bodyMinHeight, bodyMaxHeight);
        Capsule.height = h;
        Capsule.center = new Vector3(hl.x, h * 0.5f, hl.z);
    }

    // ---------- Contacts ----------

    void OnCollisionEnter(Collision c) { ReadContacts(c); }
    void OnCollisionStay(Collision c) { ReadContacts(c); }

    void ReadContacts(Collision c)
    {
        for (int i = 0; i < c.contactCount; i++)
        {
            Vector3 n = c.GetContact(i).normal; // points from the other collider toward us
            if (n.y > 0.6f)
            {
                LastGroundTime = Time.time;
                GroundContact?.Invoke();
            }
            else if (n.y > -0.5f)
            {
                MarkWall(n);
            }
        }
    }

    // ---------- Collision-safe movement ----------

    // Moves the rig by 'delta' but stops at solid geometry (slides along it) instead of passing through.
    // The rigidbody is kinematic while grabbing, so without this nothing stops the move.
    public void MoveBodyClamped(Vector3 delta)
    {
        if (!collideWhileGrabbing)
        {
            transform.position += delta;
            return;
        }

        for (int iteration = 0; iteration < 2; iteration++)
        {
            float dist = delta.magnitude;
            if (dist < 0.0001f) return;
            Vector3 dir = delta / dist;

            GetBodyCapsule(out Vector3 p1, out Vector3 p2, out float r);
            int n = Physics.CapsuleCastNonAlloc(p1, p2, r, dir, castBuf, dist + bodyCollisionSkin,
                                                ~0, QueryTriggerInteraction.Ignore);

            bool blocked = false;
            RaycastHit best = default;
            float bestDist = float.MaxValue;

            for (int i = 0; i < n; i++)
            {
                var hit = castBuf[i];
                if (hit.collider == null || IsOwnCollider(hit.collider)) continue;
                // Already overlapping at the start of the cast: ignore it, so we can always move back out
                if (hit.distance <= 0f && hit.point == Vector3.zero) continue;
                if (hit.distance < bestDist)
                {
                    bestDist = hit.distance;
                    best = hit;
                    blocked = true;
                }
            }

            if (!blocked)
            {
                transform.position += delta;
                return;
            }

            // Move up to the surface (keeping a small gap), then slide the leftover along it
            Vector3 move = dir * Mathf.Clamp(bestDist - bodyCollisionSkin, 0f, dist);
            transform.position += move;
            delta = Vector3.ProjectOnPlane(delta - move, best.normal);
        }
    }

    void GetBodyCapsule(out Vector3 p1, out Vector3 p2, out float radius)
    {
        Vector3 c = BodyPoint();
        radius = Capsule.radius;
        float half = Mathf.Max(Capsule.height * 0.5f - radius, 0f);
        p1 = c + transform.up * half;
        p2 = c - transform.up * half;
    }

    // The player's own colliders: the rig itself, plus the hand visuals / ghosts that get detached from it
    bool IsOwnCollider(Collider c)
    {
        Transform t = c.transform;
        if (t.IsChildOf(transform)) return true;

        foreach (var h in new[] { owner.Left, owner.Right })
        {
            if (h.visual != null && t.IsChildOf(h.visual)) return true;
            if (h.ghost != null && t.IsChildOf(h.ghost)) return true;
        }
        return false;
    }
}
