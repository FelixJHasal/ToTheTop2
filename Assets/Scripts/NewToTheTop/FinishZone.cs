using UnityEngine;

/// <summary>
/// The finish line. Put it on an object with a Box Collider set to Is Trigger.
/// Entering it stops the timer (only if a run is in progress).
/// </summary>
[RequireComponent(typeof(Collider))]
public class FinishZone : MonoBehaviour
{
    void Reset()
    {
        GetComponent<Collider>().isTrigger = true;
    }

    void Awake()
    {
        if (!GetComponent<Collider>().isTrigger)
            Debug.LogWarning("FinishZone: the collider is not set to Is Trigger, so it will block you and never finish the run.", this);
    }

    void OnTriggerEnter(Collider other)
    {
        var timer = RunTimer.Instance;
        if (timer == null || !timer.IsRunning) return;
        if (other.GetComponentInParent<GrabLocomotion>() == null) return;

        timer.StopRun();
    }
}
