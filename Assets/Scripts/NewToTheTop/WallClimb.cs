using UnityEngine;

/// <summary>
/// Wall launches (straight up when facing a wall) and the ledge assist that rolls you over the top.
/// </summary>
public class WallClimb : MonoBehaviour
{
    [Header("Wall Launch")]
    public float wallLaunchDistance = 1.2f;   // facing a wall closer than this = straight-up launch
    [Range(0f, 1f)]
    public float wallFacingDot = 0.5f;        // how directly you must face the wall (1 = head on)
    public float wallComfortDistance = 0.6f;  // while climbing, you're nudged back to at least this far from the wall
    public float wallPushOutSpeed = 1.5f;

    [Header("Glide Over Geometry")]
    public float ledgeGrace = 0.15f;
    public float ledgeProbeDistance = 0.5f;
    public float ledgeCarrySpeed = 3f;
    public float ledgeLift = 1.2f;
    public float minRiseSpeed = 0.3f;

    public bool IsClimbing { get; private set; }

    GrabLocomotion owner;
    PlayerBody body;
    Rigidbody rb;
    Vector3 climbNormal; // flat, points away from the wall
    readonly RaycastHit[] probeHits = new RaycastHit[8];

    public void Init(GrabLocomotion owner, PlayerBody body, Rigidbody rb)
    {
        this.owner = owner;
        this.body = body;
        this.rb = rb;
    }

    // ---------- Climb state ----------

    public void BeginClimb(Vector3 flatNormal)
    {
        climbNormal = flatNormal;
        IsClimbing = true;
    }

    public void Cancel() { IsClimbing = false; }

    /// <summary>Called every physics step while airborne.</summary>
    public void FixedTick()
    {
        if (IsClimbing) TickWallClimb();
        ApplyLedgeAssist();
    }

    // ---------- Detection ----------

    /// <summary>Facing a wall close and head-on enough for a straight-up launch?</summary>
    public bool TryDetectLaunchWall(Vector3 facing, out Vector3 flatNormal)
    {
        flatNormal = Vector3.zero;

        if (ProbeWall(facing, body.Capsule.height * 0.5f, wallLaunchDistance, out RaycastHit hit)
            && Vector3.Dot(-hit.normal, facing) > wallFacingDot)
        {
            flatNormal = new Vector3(hit.normal.x, 0f, hit.normal.z).normalized;
            return true;
        }
        return false;
    }

    // Finds the nearest near-vertical surface in a horizontal direction from the body.
    // heightAbove is measured from the rig origin (feet).
    bool ProbeWall(Vector3 dir, float heightAbove, float extraDistance, out RaycastHit best)
    {
        best = default;
        Vector3 head = owner.head.position;
        Vector3 origin = new Vector3(head.x, transform.position.y + heightAbove, head.z);

        int n = Physics.RaycastNonAlloc(origin, dir, probeHits, body.Capsule.radius + extraDistance,
                                        ~0, QueryTriggerInteraction.Ignore);
        float bestDist = float.MaxValue;
        bool found = false;

        for (int i = 0; i < n; i++)
        {
            var hit = probeHits[i];
            if (hit.collider == null || hit.collider.transform.IsChildOf(transform)) continue;
            if (Mathf.Abs(hit.normal.y) > 0.5f) continue; // floors and ceilings aren't walls
            if (hit.distance < bestDist)
            {
                bestDist = hit.distance;
                best = hit;
                found = true;
            }
        }
        return found;
    }

    // ---------- Climbing ----------

    // While launched straight up a wall: stay vertical (no horizontal drift) and keep a
    // comfortable distance, until the top of your head has cleared the edge.
    void TickWallClimb()
    {
        Vector3 v = rb.linearVelocity;

        if (v.y <= 0.1f || owner.GrabCount() > 0)
        {
            IsClimbing = false;
            return;
        }

        Vector3 inward = -climbNormal;
        bool lowHit = ProbeWall(inward, 0.3f, 0.5f, out RaycastHit lowH);
        bool midHit = ProbeWall(inward, body.Capsule.height * 0.5f, 0.5f, out RaycastHit midH);

        if (!lowHit && !midHit)
        {
            IsClimbing = false; // nothing in front of you anymore
            return;
        }

        RaycastHit h = midHit ? midH : lowH;
        body.MarkWall(climbNormal); // keeps the ledge roll-over armed while the wall is beside you

        // Wall still above your head: go straight up. Otherwise the ledge roll-over takes it from here.
        if (!TopOfBodyIsClear(inward))
        {
            Vector3 push = h.distance < wallComfortDistance ? climbNormal * wallPushOutSpeed : Vector3.zero;
            rb.linearVelocity = new Vector3(push.x, v.y, push.z);
        }
    }

    // Rolling up a wall and over the top: once your head clears the edge,
    // carry you inward and keep you rising until your feet clear it too
    void ApplyLedgeAssist()
    {
        if (Time.time - body.LastWallTime > ledgeGrace) return;

        Vector3 v = rb.linearVelocity;
        if (v.y < minRiseSpeed) return; // only while moving upward, never while falling

        Vector3 inward = -body.WallNormal;
        inward.y = 0f;
        if (inward.sqrMagnitude < 0.0001f) return;
        inward.Normalize();

        if (!TopOfBodyIsClear(inward)) return;

        Vector3 horiz = new Vector3(v.x, 0f, v.z);
        float along = Vector3.Dot(horiz, inward);
        if (along < ledgeCarrySpeed)
            horiz += inward * (ledgeCarrySpeed - along);

        rb.linearVelocity = new Vector3(horiz.x, Mathf.Max(v.y, ledgeLift), horiz.z);
    }

    bool TopOfBodyIsClear(Vector3 inward)
    {
        float topY = transform.position.y + body.Capsule.height + 0.05f;
        Vector3 head = owner.head.position;
        Vector3 origin = new Vector3(head.x, topY, head.z);
        float dist = body.Capsule.radius + ledgeProbeDistance;

        int n = Physics.RaycastNonAlloc(origin, inward, probeHits, dist, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            var col = probeHits[i].collider;
            if (col == null || col.transform.IsChildOf(transform)) continue;
            return false; // something at head height, not at the edge yet
        }
        return true;
    }
}
