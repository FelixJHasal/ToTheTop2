using UnityEngine;

/// <summary>
/// Custom gravity, mid-air steering and code-driven ground friction.
/// </summary>
public class AirMovement : MonoBehaviour
{
    [Header("Air Movement")]
    public float airGravityScale = 0.3f;  // 1 = normal gravity, lower = floatier

    [Header("Air Steering")]
    public bool airSteering = true;
    public float airTurnRate = 120f;      // degrees per second your velocity can turn toward your head
    public float minSteerSpeed = 1f;      // below this horizontal speed there's nothing to steer

    [Header("Ground Friction (done in code so it works on every layer)")]
    public float groundFriction = 14f;    // m/s^2 of horizontal slowdown while touching a floor

    GrabLocomotion owner;
    PlayerBody body;
    WallClimb wall;
    GrappleGun grapple;
    Rigidbody rb;

    public void Init(GrabLocomotion owner, PlayerBody body, WallClimb wall, GrappleGun grapple, Rigidbody rb)
    {
        this.owner = owner;
        this.body = body;
        this.wall = wall;
        this.grapple = grapple;
        this.rb = rb;
    }

    // Floaty gravity in the air, heavier while swinging on a rope
    public void ApplyGravity()
    {
        float scale = grapple.IsGrappling ? grapple.swingGravityScale : airGravityScale;
        rb.AddForce(Physics.gravity * scale, ForceMode.Acceleration);
    }

    // Mid-air steering: your horizontal velocity turns toward where your head is facing
    public void ApplyAirSteering()
    {
        if (!airSteering || body.Grounded || wall.IsClimbing) return;
        if (Time.time - body.LastWallTime < wall.ledgeGrace) return; // don't fight the ledge roll-over

        Vector3 v = rb.linearVelocity;
        Vector3 horiz = new Vector3(v.x, 0f, v.z);
        float speed = horiz.magnitude;
        if (speed < minSteerSpeed) return;

        Vector3 target = owner.FlatFacing() * speed;
        horiz = Vector3.RotateTowards(horiz, target, airTurnRate * Mathf.Deg2Rad * Time.fixedDeltaTime, 0f);
        rb.linearVelocity = new Vector3(horiz.x, v.y, horiz.z);
    }

    // Floor friction in code: works on any layer, never applies to walls
    public void ApplyGroundFriction()
    {
        if (!body.Grounded) return;

        Vector3 v = rb.linearVelocity;
        if (v.y > 0.5f) return; // don't eat a launch that's leaving the floor

        Vector3 flat = new Vector3(v.x, 0f, v.z);
        float speed = flat.magnitude;
        if (speed < 0.0001f) return;

        float newSpeed = Mathf.Max(0f, speed - groundFriction * Time.fixedDeltaTime);
        flat *= newSpeed / speed;
        rb.linearVelocity = new Vector3(flat.x, v.y, flat.z);
    }
}
