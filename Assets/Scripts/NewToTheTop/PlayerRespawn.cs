using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The reset button. Hold it to go back to the last checkpoint you grabbed (in front of it, not inside it).
/// Before you've grabbed anything, it puts you back where the rig started.
/// Put this on the same object as GrabLocomotion (the XR Origin).
/// </summary>
[RequireComponent(typeof(GrabLocomotion))]
public class PlayerRespawn : MonoBehaviour
{
    public static PlayerRespawn Instance { get; private set; }

    [Header("Input (a button, e.g. <XRController>{LeftHand}/secondaryButton = Y)")]
    public InputActionProperty resetAction;
    [Tooltip("Hold the button this long to reset, so a stray press can't teleport you. 0 = instant.")]
    public float holdTime = 0.6f;

    [Header("Reset")]
    [Tooltip("Turn you to face the checkpoint after a reset.")]
    public bool faceCheckpoint = true;

    public RunPoint CurrentCheckpoint { get; private set; }

    GrabLocomotion locomotion;
    Vector3 initialPosition;
    Vector3 initialForward;
    float heldTime;
    bool fired;

    void Awake()
    {
        Instance = this;
        locomotion = GetComponent<GrabLocomotion>();

        initialPosition = transform.position;
        initialForward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        if (initialForward.sqrMagnitude < 0.0001f) initialForward = Vector3.forward;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void OnEnable() { resetAction.action?.Enable(); }
    void OnDisable() { resetAction.action?.Disable(); }

    void Update()
    {
        bool held = resetAction.action != null && resetAction.action.IsPressed();

        if (!held)
        {
            heldTime = 0f;
            fired = false;
            return;
        }

        heldTime += Time.unscaledDeltaTime;
        if (!fired && heldTime >= holdTime)
        {
            fired = true; // once per press
            Respawn();
        }
    }

    public void SetCheckpoint(RunPoint point) { CurrentCheckpoint = point; }

    public void Respawn()
    {
        if (CurrentCheckpoint != null)
        {
            CurrentCheckpoint.GetRespawn(transform, out Vector3 feet, out Vector3 look);
            locomotion.TeleportTo(feet, faceCheckpoint ? look : (Vector3?)null);
        }
        else
        {
            locomotion.TeleportTo(initialPosition, initialPosition + initialForward * 5f);
        }
    }
}
