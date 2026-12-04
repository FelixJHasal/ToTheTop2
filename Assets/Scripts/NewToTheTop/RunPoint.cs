using UnityEngine;
using UnityEngine.Events;

public enum RunPointType { Start, Checkpoint }

/// <summary>
/// A start point or checkpoint. Put it on a sphere on the Grabbable layer.
/// Grabbing it pulls you in very fast, it never launches you when you let go,
/// and it can only be grabbed once.
///   Start      - starts the timer, and is also your first respawn spot.
///   Checkpoint - becomes your respawn spot.
/// </summary>
public class RunPoint : MonoBehaviour
{
    [Header("Type")]
    public RunPointType type = RunPointType.Checkpoint;

    [Header("Pull-in (much faster than a normal hold)")]
    public float pullDelay = 0f;
    public float pullSpeed = 60f;
    public float pullEase = 25f;
    public float minPullSpeed = 10f;

    [Header("Respawn (where the reset button puts you)")]
    [Tooltip("Optional. An empty object where the player's FEET should go. If empty, a spot in front of the point is used (the side you grabbed it from).")]
    public Transform respawnPoint;
    [Tooltip("How far in front of the point (horizontally) you're put back.")]
    public float respawnDistance = 0.9f;
    [Tooltip("Looks this far below the respawn spot for a floor to stand on.")]
    public float groundSnapRange = 2.5f;
    [Tooltip("If there's no floor in range, your feet are put this far below the point.")]
    public float airFeetDrop = 1f;

    [Header("Look")]
    public Renderer targetRenderer;
    public Color availableColor = new Color(0.2f, 1f, 0.4f);
    public Color usedColor = new Color(0.4f, 0.4f, 0.4f);

    [Header("Events")]
    public UnityEvent onGrabbed;

    public bool Used { get; private set; }

    Collider[] colliders;
    Vector3 approachFlat;

    void Awake()
    {
        colliders = GetComponentsInChildren<Collider>();
        if (targetRenderer == null) targetRenderer = GetComponentInChildren<Renderer>();
        ApplyColor(availableColor);
    }

    /// <summary>Called by GrabLocomotion the moment a hand grabs this point.</summary>
    public void Claim(Vector3 approachDir)
    {
        if (Used) return;
        Used = true;

        approachFlat = new Vector3(approachDir.x, 0f, approachDir.z);

        // Gone for good: can't be hovered or grabbed again, and doesn't block shots behind it
        foreach (var c in colliders) c.enabled = false;
        ApplyColor(usedColor);

        if (type == RunPointType.Start)
        {
            if (RunTimer.Instance != null) RunTimer.Instance.StartRun();
            else Debug.LogWarning("RunPoint: no RunTimer in the scene, so the timer can't start.", this);
        }

        if (PlayerRespawn.Instance != null) PlayerRespawn.Instance.SetCheckpoint(this);

        onGrabbed?.Invoke();
    }

    /// <summary>Makes the point grabbable again (for restarting a run).</summary>
    public void ResetPoint()
    {
        Used = false;
        foreach (var c in colliders) c.enabled = true;
        ApplyColor(availableColor);
    }

    /// <summary>Where the player's feet go on a reset, and what they should face.</summary>
    public void GetRespawn(Transform playerRoot, out Vector3 feet, out Vector3 lookAt)
    {
        Vector3 p = transform.position;
        lookAt = p;

        if (respawnPoint != null)
        {
            feet = respawnPoint.position;
            return;
        }

        // In front of the point: on the side the player came from
        Vector3 dir = approachFlat;
        if (dir.sqrMagnitude < 0.0001f) { dir = -transform.forward; dir.y = 0f; }
        if (dir.sqrMagnitude < 0.0001f) dir = Vector3.back;
        dir.Normalize();

        Vector3 spot = p + dir * respawnDistance;

        // Stand on the floor below if there is one
        Vector3 origin = new Vector3(spot.x, p.y + 0.5f, spot.z);
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, groundSnapRange + 0.5f,
                                               ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        bool found = false;
        Vector3 ground = default;

        foreach (var h in hits)
        {
            if (h.collider.transform.IsChildOf(playerRoot)) continue;
            if (h.normal.y < 0.5f) continue; // walls aren't floors
            if (h.distance < best)
            {
                best = h.distance;
                ground = h.point;
                found = true;
            }
        }

        feet = found
            ? ground + Vector3.up * 0.02f
            : new Vector3(spot.x, p.y - airFeetDrop, spot.z);
    }

    void ApplyColor(Color c)
    {
        if (targetRenderer != null) targetRenderer.material.color = c;
    }
}
