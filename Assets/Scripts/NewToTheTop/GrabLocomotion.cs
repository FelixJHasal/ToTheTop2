using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;

/// <summary>
/// Coordinator for the climbing locomotion. Owns grabbing, the pull-in and the climb/follow logic,
/// and runs the other components in a fixed order each frame:
///   PlayerBody   - body capsule, collision-safe movement, ground/wall contacts
///   HandVisuals  - visual hands, ghost hands, lasers
///   GrappleGun   - grappling gun and rope
///   WallClimb    - wall launch and ledge roll-over
///   AirMovement  - gravity, air steering, ground friction
///   FrogLaunch   - launch and combo
/// Put this on the XR Origin (or a parent of it). The other components are added automatically.
/// </summary>
[DefaultExecutionOrder(100)] // run after the Tracked Pose Drivers
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(CapsuleCollider))]
[RequireComponent(typeof(PlayerBody))]
[RequireComponent(typeof(HandVisuals))]
[RequireComponent(typeof(GrappleGun))]
[RequireComponent(typeof(WallClimb))]
[RequireComponent(typeof(AirMovement))]
[RequireComponent(typeof(FrogLaunch))]
public class GrabLocomotion : MonoBehaviour
{
    [Header("Rig")]
    public Transform head; // must be Main Camera
    public Transform leftHandTransform;
    public Transform rightHandTransform;
    [Tooltip("Optional. Transform whose forward is the pointing direction. Falls back to the hand transform.")]
    public Transform leftRayOrigin;
    public Transform rightRayOrigin;

    [Header("Input (float actions, e.g. XRI Left/Right Select Value)")]
    public InputActionProperty leftGrabAction;
    public InputActionProperty rightGrabAction;

    [Header("Grabbing (ray based)")]
    public LayerMask grabbableMask;
    public float grabDistance = 20f;
    public float aimAssistRadius = 0.05f;
    public float pressThreshold = 0.7f;
    public float releaseThreshold = 0.3f;

    [Header("Pull-in (before the hand is anchored)")]
    public float pullDelay = 0.08f;
    public float pullSpeed = 20f;
    public float pullEase = 10f;
    public float minPullSpeed = 2f;
    public float standoffDistance = 0.6f;
    public float arriveDistance = 0.03f;

    [Header("Grab Safety")]
    [Tooltip("If the pull-in hasn't arrived after this many seconds, the grab is dropped. Prevents endless drifting.")]
    public float maxPullTime = 2.5f;
    [Tooltip("Once anchored, a single-frame correction bigger than this (metres) means something is broken. The grab is dropped.")]
    public float maxAnchoredStep = 2f;

    [Header("Climbing / Swinging")]
    [Range(0f, 1.5f)]
    public float swingMomentum = 1f;
    public float maxSwingSpeed = 15f;

    [Header("Events")]
    public UnityEvent<bool> onMaxComboChanged;

    // Components (all on this GameObject)
    Rigidbody rb;
    PlayerBody body;
    HandVisuals visuals;
    GrappleGun grapple;
    WallClimb wall;
    AirMovement air;
    FrogLaunch launch;

    HandState left, right;

    bool arrived;
    float pullTimer;
    bool pendingRelease;
    float pendingTimer;

    Vector3 lastPos;
    Vector3 swingVelocity;

    // External turns (snap turn, teleport rotation, ...)
    Quaternion lastRotation;
    bool restoreInterpolation;

    readonly Collider[] overlapBuf = new Collider[4];

    // Public API (same as before)
    public int ComboLevel => launch.ComboLevel;
    public bool AtMaxCombo => launch.AtMaxCombo;
    public bool Grounded => body.Grounded;
    public bool IsGrappling => grapple.IsGrappling;

    /// <summary>Raised when a hand grabs something (a normal hold or a run point).</summary>
    public event System.Action<HandState> Grabbed;

    // Used by the other components
    public HandState Left => left;
    public HandState Right => right;
    public bool PendingRelease => pendingRelease;
    public int GrabCount() => (left.grabbing ? 1 : 0) + (right.grabbing ? 1 : 0);

    // The two masks can never overlap. A layer in both works for neither.
    int GrabMaskValue => grabbableMask.value & ~grapple.RawMask;

    // ---------- Setup ----------

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.freezeRotation = true;
        rb.useGravity = false;     // we apply our own gravity
        rb.linearDamping = 0f;     // no air drag
        rb.angularDamping = 0f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        lastPos = transform.position;
        lastRotation = transform.rotation;

        body = GetComponent<PlayerBody>();
        visuals = GetComponent<HandVisuals>();
        grapple = GetComponent<GrappleGun>();
        wall = GetComponent<WallClimb>();
        air = GetComponent<AirMovement>();
        launch = GetComponent<FrogLaunch>();

        left = MakeHand(leftHandTransform, leftRayOrigin, leftGrabAction);
        right = MakeHand(rightHandTransform, rightRayOrigin, rightGrabAction);

        body.Init(this);
        visuals.Init(this, grapple, left, right);
        grapple.Init(this, body, wall, rb, left, right);
        wall.Init(this, body, rb);
        air.Init(this, body, wall, grapple, rb);
        launch.Init(this, body, wall, air, rb);
        launch.MaxComboChanged += v => onMaxComboChanged?.Invoke(v);

        ValidateSetup();
    }

    HandState MakeHand(Transform t, Transform rayOrigin, InputActionProperty input)
    {
        return new HandState
        {
            t = t,
            ray = rayOrigin != null ? rayOrigin : t,
            input = input
        };
    }

    // Grabbing moves THIS transform so the hand lands on its anchor. That only settles if the tracked hand
    // moves along with this transform. If it doesn't, the rig drifts toward the anchor forever.
    void ValidateSetup()
    {
        foreach (var h in new[] { left, right })
        {
            if (h.t != null && !h.t.IsChildOf(transform))
                Debug.LogError($"GrabLocomotion: hand '{h.t.name}' is not a child of '{name}'. " +
                               "The rig can't move it, so grabbing will drift forever. " +
                               "Put this script on the XR Origin (or a parent of it).", this);

            if (h.visual != null && h.t != null && (h.visual == h.t || h.t.IsChildOf(h.visual)))
                Debug.LogError($"GrabLocomotion: the Visual Hand for '{h.t.name}' is the tracked hand itself (or one of its parents). " +
                               "It must be a CHILD of the tracked hand, because it gets detached while grabbing.", this);
        }
    }

    void OnEnable()
    {
        leftGrabAction.action?.Enable();
        rightGrabAction.action?.Enable();
        Application.onBeforeRender += OnBeforeRenderFollow;
    }

    void OnDisable()
    {
        Application.onBeforeRender -= OnBeforeRenderFollow;
        if (visuals != null) visuals.RestoreAll();
    }

    // ---------- Main loop ----------

    void Update()
    {
        // Run points (start / checkpoints) never count as a two-handed grab, so they never launch you
        bool wasTwoHanded = left.grabbing && right.grabbing && !left.special && !right.special;
        bool hadRunPoint = left.special || right.special;

        bool newGrab = UpdateHand(left);
        newGrab |= UpdateHand(right);
        if (newGrab)
        {
            arrived = false;
            pullTimer = 0f;
            wall.Cancel();
            grapple.EndGun(left);   // grabbing a platform drops any rope
            grapple.EndGun(right);
        }

        int count = GrabCount();

        // Just lost a hand from a two-handed grab: maybe a launch
        if (wasTwoHanded && count < 2)
        {
            if (count == 0) { Launch(); return; } // both released on the same frame
            pendingRelease = true;
            pendingTimer = 0f;
        }

        if (pendingRelease)
        {
            if (count == 0)
            {
                Launch(); // second hand released within the window
                return;
            }
            if (count == 2)
            {
                pendingRelease = false; // re-grabbed in time
            }
            else
            {
                pendingTimer += Time.deltaTime;
                if (pendingTimer >= launch.releaseWindow)
                {
                    pendingRelease = false; // it was a normal one-handed grab
                    if (arrived) RebaseAnchors();
                }
            }
        }

        if (count == 0)
        {
            if (rb.isKinematic)
            {
                // Let go of a climb: keep the momentum
                rb.isKinematic = false;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                // Letting go of a start point / checkpoint never carries momentum
                rb.linearVelocity = hadRunPoint
                    ? Vector3.zero
                    : Vector3.ClampMagnitude(swingVelocity * swingMomentum, maxSwingSpeed);
                swingVelocity = Vector3.zero;
            }
            return;
        }

        if (!rb.isKinematic)
        {
            rb.linearVelocity = Vector3.zero;
            rb.interpolation = RigidbodyInterpolation.None;
            rb.isKinematic = true;
        }

        if (!arrived) pullTimer += Time.deltaTime;
    }

    void FixedUpdate()
    {
        // The physics step has now picked up an external turn, so interpolation can resume
        if (restoreInterpolation)
        {
            restoreInterpolation = false;
            if (!rb.isKinematic) rb.interpolation = RigidbodyInterpolation.Interpolate;
        }

        if (rb.isKinematic) return;

        air.ApplyGravity();
        grapple.ApplyRope();
        wall.FixedTick();
        if (!grapple.IsGrappling) air.ApplyAirSteering(); // steering would fight the swing
        air.ApplyGroundFriction();
    }

    void LateUpdate()
    {
        HandleExternalTurn();

        // Track how fast we're moving while anchored, for swing momentum
        if (GrabCount() > 0 && arrived && Time.deltaTime > 0f)
        {
            Vector3 v = (transform.position - lastPos) / Time.deltaTime;
            swingVelocity = Vector3.Lerp(swingVelocity, v, 0.35f);
        }
        else
        {
            swingVelocity = Vector3.zero;
        }

        ApplyFollow(true);
        lastPos = transform.position;

        body.UpdateBodyCollider();
        visuals.Draw(left);
        visuals.Draw(right);
    }

    void OnBeforeRenderFollow()
    {
        ApplyFollow(false);
    }

    // ---------- External turning (snap turn etc.) ----------

    // Snap turn rotates this transform from outside. Nothing in this script rotates the rig, but two things
    // here fight a turn, so we handle them when we see one:
    //  1) A non-kinematic Rigidbody with interpolation rewrites the transform from its own (old) pose every
    //     frame until the next physics step, which shows up as the turn snapping back.
    //  2) While grabbing, the hands are anchored in the world. A turn swings them around your head, so the
    //     follow code would yank the whole rig back to put them on their anchors, and the position jump
    //     would also be read as swing speed.
    void HandleExternalTurn()
    {
        float angle = Quaternion.Angle(transform.rotation, lastRotation);
        if (angle < 0.5f) return;

        Quaternion turn = transform.rotation * Quaternion.Inverse(lastRotation);
        lastRotation = transform.rotation;

        // 1) Make physics adopt the new pose now, and stop interpolation from overwriting it
        if (!rb.isKinematic && rb.interpolation != RigidbodyInterpolation.None)
        {
            rb.interpolation = RigidbodyInterpolation.None;
            restoreInterpolation = true;
        }
        Physics.SyncTransforms();

        // 2) Turn the anchors with the rig (snap turn pivots around the head)
        Vector3 pivot = head.position;
        if (left.grabbing) left.anchor = pivot + turn * (left.anchor - pivot);
        if (right.grabbing) right.anchor = pivot + turn * (right.anchor - pivot);

        // The body capsule follows the head, so refresh it now, and don't count the turn as movement
        body.UpdateBodyCollider();
        lastPos = transform.position;
    }

    // ---------- Following / climbing (hands) ----------

    void ApplyFollow(bool allowPull)
    {
        int count = GrabCount();
        if (count == 0 || pendingRelease || !rb.isKinematic) return;

        Vector3 delta = Vector3.zero;
        if (left.grabbing) delta += left.anchor - left.t.position;
        if (right.grabbing) delta += right.anchor - right.t.position;
        delta /= count;

        // Start points / checkpoints pull in much faster than normal holds
        RunPoint run = left.grabbing && left.special ? left.target
                     : right.grabbing && right.special ? right.target : null;
        float delay = run != null ? run.pullDelay : pullDelay;
        float maxSpeed = run != null ? run.pullSpeed : pullSpeed;
        float ease = run != null ? run.pullEase : pullEase;
        float minSpeed = run != null ? run.minPullSpeed : minPullSpeed;

        if (!arrived)
        {
            if (!allowPull || pullTimer < delay) return;

            // Safety: the pull should arrive well within this. If it doesn't, the hand can't follow
            // the rig or the body is blocked. Drop the grab instead of drifting forever.
            if (pullTimer > maxPullTime)
            {
                EmergencyRelease("the pull-in never arrived (hand not following the rig, or body blocked)");
                return;
            }

            float dist = delta.magnitude;
            if (dist <= arriveDistance)
            {
                arrived = true;
            }
            else
            {
                float speed = Mathf.Min(maxSpeed, Mathf.Max(dist * ease, minSpeed));
                body.MoveBodyClamped(Vector3.ClampMagnitude(delta, speed * Time.deltaTime));
                return;
            }
        }

        // Safety: once anchored, per-frame corrections are tiny. A huge one means the setup is broken.
        if (delta.magnitude > maxAnchoredStep)
        {
            if (allowPull)
                EmergencyRelease($"anchored correction of {delta.magnitude:F1} m in one frame");
            return;
        }

        // Anchored: hands stay put in the world, your body moves opposite your arms
        body.MoveBodyClamped(delta);
    }

    // Drops both hands and lets physics take over, without launching or carrying momentum.
    void EmergencyRelease(string reason)
    {
        Debug.LogWarning("GrabLocomotion: grab dropped, " + reason + ".", this);
        ReleaseHand(left);
        ReleaseHand(right);
        arrived = false;
        pendingRelease = false;
        swingVelocity = Vector3.zero;
    }

    void RebaseAnchors()
    {
        if (left.grabbing) left.anchor = left.t.position;
        if (right.grabbing) right.anchor = right.t.position;
    }

    // ---------- Grabbing ----------

    bool UpdateHand(HandState h)
    {
        grapple.UpdateGrapple(h, GrabCount() > 0);

        float v = h.input.action.ReadValue<float>();
        bool pressed = h.wasPressed ? v > releaseThreshold : v > pressThreshold;
        bool started = false;

        if (h.gunMode)
        {
            // This hand is a grappling gun right now: its grip can't grab anything
            h.hovering = false;
        }
        else
        {
            UpdateHover(h);

            if (!pressed)
            {
                ReleaseHand(h);
            }
            else if (!h.wasPressed && h.hovering)
            {
                StartGrab(h);
                started = true;
            }
        }

        h.wasPressed = pressed;
        return started;
    }

    // A hand is "in range" if its ray hits a grabbable within grabDistance,
    // OR if the hand is already touching a grabbable (a sphere cast misses things it starts inside of)
    void UpdateHover(HandState h)
    {
        if (h.grabbing) return;

        Vector3 origin = h.ray.position;

        if (Physics.SphereCast(origin, aimAssistRadius, h.ray.forward, out RaycastHit hit,
                               grabDistance, GrabMaskValue, QueryTriggerInteraction.Ignore))
        {
            h.hoverTarget = hit.collider.GetComponentInParent<RunPoint>();
            h.hovering = h.hoverTarget == null || !h.hoverTarget.Used;
            h.hoverPoint = hit.point;
            h.hoverNormal = hit.normal;
            return;
        }

        int n = Physics.OverlapSphereNonAlloc(origin, aimAssistRadius + 0.05f, overlapBuf,
                                              GrabMaskValue, QueryTriggerInteraction.Ignore);
        if (n > 0)
        {
            Vector3 p = overlapBuf[0].ClosestPoint(origin);
            Vector3 away = origin - p;

            h.hoverTarget = overlapBuf[0].GetComponentInParent<RunPoint>();
            h.hovering = h.hoverTarget == null || !h.hoverTarget.Used;
            h.hoverPoint = p;
            h.hoverNormal = away.sqrMagnitude > 0.000001f ? away.normalized : -h.ray.forward;
            return;
        }

        h.hovering = false;
        h.hoverTarget = null;
    }

    void StartGrab(HandState h)
    {
        h.grabbing = true;
        h.point = h.hoverPoint;
        h.grabNormal = h.hoverNormal;

        Vector3 handPos = h.t.position;
        Vector3 toHand = handPos - h.point;
        float dist = toHand.magnitude;
        h.approachDir = dist > 0.0001f ? toHand / dist : h.grabNormal;

        h.anchor = dist > standoffDistance ? h.point + h.approachDir * standoffDistance : handPos;

        visuals.SpawnVisualOnSurface(h);

        // Start point / checkpoint: mark it used (starts the timer / sets the respawn)
        h.target = h.hoverTarget;
        h.special = h.target != null;
        if (h.special) h.target.Claim(h.approachDir);

        Grabbed?.Invoke(h);
    }

    void ReleaseHand(HandState h)
    {
        if (!h.grabbing) return;
        h.grabbing = false;
        h.special = false;
        h.target = null;
        visuals.RestoreVisual(h);
    }

    // ---------- Respawning ----------

    /// <summary>Drops every hold, rope and climb and stops all motion.</summary>
    public void ForceRelease()
    {
        ReleaseHand(left);
        ReleaseHand(right);
        grapple.EndGun(left);
        grapple.EndGun(right);
        wall.Cancel();
        arrived = false;
        pendingRelease = false;
        swingVelocity = Vector3.zero;

        if (rb.isKinematic)
        {
            rb.isKinematic = false;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
        }
        rb.linearVelocity = Vector3.zero;
        launch.ResetCombo();
    }

    /// <summary>
    /// Puts the player's feet at feetTarget (under the head, not at the rig origin) and optionally turns
    /// them to face lookAt. Drops everything and kills all momentum.
    /// </summary>
    public void TeleportTo(Vector3 feetTarget, Vector3? lookAt)
    {
        ForceRelease();

        if (lookAt.HasValue)
        {
            Vector3 to = lookAt.Value - head.position;
            to.y = 0f;
            if (to.sqrMagnitude > 0.01f)
            {
                float yaw = Vector3.SignedAngle(FlatFacing(), to.normalized, Vector3.up);
                transform.RotateAround(head.position, Vector3.up, yaw);
            }
        }

        Vector3 feet = new Vector3(head.position.x, transform.position.y, head.position.z);
        transform.position += feetTarget - feet;

        // Make physics adopt the new pose now, and stop interpolation from overwriting it
        if (rb.interpolation != RigidbodyInterpolation.None)
        {
            rb.interpolation = RigidbodyInterpolation.None;
            restoreInterpolation = true;
        }
        Physics.SyncTransforms();
        rb.linearVelocity = Vector3.zero;

        lastPos = transform.position;
        lastRotation = transform.rotation;
        body.UpdateBodyCollider();
    }

    // ---------- Launching ----------

    // Facing direction on the ground plane
    public Vector3 FlatFacing()
    {
        Vector3 f = head.forward;
        Vector3 flat = new Vector3(f.x, 0f, f.z);

        // Looking straight up/down: fall back to the head's up axis
        if (flat.sqrMagnitude < 0.01f)
        {
            Vector3 alt = -head.up * Mathf.Sign(f.y);
            flat = new Vector3(alt.x, 0f, alt.z);
            if (flat.sqrMagnitude < 0.0001f) flat = transform.forward;
        }
        return flat.normalized;
    }

    void Launch()
    {
        ReleaseHand(left);
        ReleaseHand(right);
        arrived = false;
        pendingRelease = false;
        swingVelocity = Vector3.zero;

        launch.Fire();
    }
}
