using UnityEngine;

/// <summary>
/// The frog leap launch and the combo that scales it. Hand release / state cleanup is done by
/// GrabLocomotion before Fire() is called.
/// </summary>
public class FrogLaunch : MonoBehaviour
{
    [Header("Launch (frog leap)")]
    public float releaseWindow = 0.2f;
    public float[] launchHeights = { 5f, 7f, 10f }; // last entry repeats and counts as max combo
    public float baseLaunchAngle = 60f;
    public float pitchInfluence = 0.6f;
    public float minLaunchAngle = 35f;
    public float maxLaunchAngle = 88f;
    public float maxLaunchSpeed = 30f;
    public bool debugLaunchRay = true;

    [Header("Combo (resets when you land without grabbing anything)")]
    public float landingResetDelay = 0.25f; // ignore ground contact this long after a launch

    public int ComboLevel { get; private set; }
    public bool AtMaxCombo { get; private set; }
    public event System.Action<bool> MaxComboChanged;

    GrabLocomotion owner;
    PlayerBody body;
    WallClimb wall;
    AirMovement air;
    Rigidbody rb;
    float lastLaunchTime = -10f;

    public void Init(GrabLocomotion owner, PlayerBody body, WallClimb wall, AirMovement air, Rigidbody rb)
    {
        this.owner = owner;
        this.body = body;
        this.wall = wall;
        this.air = air;
        this.rb = rb;

        body.GroundContact += CheckLandingReset;
    }

    void OnDestroy()
    {
        if (body != null) body.GroundContact -= CheckLandingReset;
    }

    // ---------- Combo ----------

    // Landed on a floor without grabbing anything: the combo is over
    void CheckLandingReset()
    {
        if (ComboLevel == 0) return;
        if (rb.isKinematic || owner.GrabCount() > 0 || owner.PendingRelease) return;
        if (Time.time - lastLaunchTime < landingResetDelay) return; // still leaving the floor we jumped from
        if (rb.linearVelocity.y > 0.5f) return;                     // still moving up, not a landing

        ResetCombo();
    }

    public void ResetCombo()
    {
        ComboLevel = 0;
        SetMaxCombo(false);
    }

    void SetMaxCombo(bool value)
    {
        if (AtMaxCombo == value) return;
        AtMaxCombo = value;
        MaxComboChanged?.Invoke(value);
    }

    // ---------- Launching ----------

    // Frog leap: steep by default, looking up steepens, looking down flattens
    Vector3 LaunchDirection()
    {
        Vector3 flat = owner.FlatFacing();

        float pitch = Mathf.Asin(Mathf.Clamp(owner.head.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
        float angle = Mathf.Clamp(baseLaunchAngle + pitch * pitchInfluence, minLaunchAngle, maxLaunchAngle);
        float rad = angle * Mathf.Deg2Rad;

        return flat * Mathf.Cos(rad) + Vector3.up * Mathf.Sin(rad);
    }

    public void Fire()
    {
        int tier = Mathf.Min(ComboLevel, launchHeights.Length - 1);
        float height = launchHeights[tier];

        // Facing a wall? Go straight up instead of along the frog-leap angle
        Vector3 facing = owner.FlatFacing();
        bool wallLaunch = wall.TryDetectLaunchWall(facing, out Vector3 wallNormal);

        Vector3 dir = wallLaunch ? Vector3.up : LaunchDirection();

        // Pick the speed so the vertical rise matches the tier's height
        float g = Mathf.Abs(Physics.gravity.y) * Mathf.Max(air.airGravityScale, 0.01f);
        float vertical = Mathf.Sqrt(2f * g * height);
        float speed = Mathf.Min(vertical / Mathf.Max(dir.y, 0.1f), maxLaunchSpeed);

        if (wallLaunch) wall.BeginClimb(wallNormal);
        else wall.Cancel();

        ComboLevel++;
        lastLaunchTime = Time.time;
        SetMaxCombo(tier >= launchHeights.Length - 1);

        if (debugLaunchRay)
            Debug.DrawRay(owner.head.position, dir * 5f, wallLaunch ? Color.cyan : Color.green, 3f);

        rb.isKinematic = false;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.linearVelocity = dir * speed;
    }
}
