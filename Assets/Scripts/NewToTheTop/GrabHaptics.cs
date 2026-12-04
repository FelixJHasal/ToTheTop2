using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Buzzes the controller of the hand that just grabbed something.
/// Put this on the same object as GrabLocomotion (the XR Origin).
/// </summary>
[RequireComponent(typeof(GrabLocomotion))]
public class GrabHaptics : MonoBehaviour
{
    [Header("Normal grab")]
    [Range(0f, 1f)] public float grabAmplitude = 0.5f;
    public float grabDuration = 0.08f;   // seconds

    [Header("Start point / checkpoint (a stronger buzz)")]
    [Range(0f, 1f)] public float runPointAmplitude = 0.9f;
    public float runPointDuration = 0.2f;

    GrabLocomotion locomotion;

    void Awake() { locomotion = GetComponent<GrabLocomotion>(); }
    void OnEnable() { locomotion.Grabbed += OnGrabbed; }
    void OnDisable() { locomotion.Grabbed -= OnGrabbed; }

    void OnGrabbed(HandState h)
    {
        XRNode node = h == locomotion.Left ? XRNode.LeftHand : XRNode.RightHand;

        if (h.special) Pulse(node, runPointAmplitude, runPointDuration);
        else Pulse(node, grabAmplitude, grabDuration);
    }

    /// <summary>Vibrate one controller. Other scripts can call this too (launch, landing, ...).</summary>
    public static void Pulse(XRNode hand, float amplitude, float duration)
    {
        InputDevice device = InputDevices.GetDeviceAtXRNode(hand);
        if (!device.isValid) return;

        if (device.TryGetHapticCapabilities(out HapticCapabilities caps) && caps.supportsImpulse)
            device.SendHapticImpulse(0, amplitude, duration);
    }
}
