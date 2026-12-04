using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Times a run. Started by the Start point, stopped by the Finish zone. One per scene.
/// </summary>
public class RunTimer : MonoBehaviour
{
    public enum RunState { Idle, Running, Finished }

    public static RunTimer Instance { get; private set; }

    public UnityEvent onRunStarted;
    public UnityEvent<float> onRunFinished;   // final time in seconds

    public RunState State { get; private set; } = RunState.Idle;
    public bool IsRunning => State == RunState.Running;

    double startTime;
    double finalTime;

    /// <summary>Seconds on the clock: 0 before the run, live while running, frozen after the finish.</summary>
    public double Elapsed
    {
        get
        {
            switch (State)
            {
                case RunState.Running: return Time.timeAsDouble - startTime;
                case RunState.Finished: return finalTime;
                default: return 0.0;
            }
        }
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
            Debug.LogWarning("RunTimer: more than one in the scene. Only the newest one is used.", this);
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public void StartRun()
    {
        if (State != RunState.Idle) return;
        startTime = Time.timeAsDouble;
        State = RunState.Running;
        onRunStarted?.Invoke();
    }

    public void StopRun()
    {
        if (State != RunState.Running) return;
        finalTime = Time.timeAsDouble - startTime;
        State = RunState.Finished;
        onRunFinished?.Invoke((float)finalTime);
    }

    /// <summary>Back to 0:00.00, ready for a new run. Also call RunPoint.ResetPoint() on the points.</summary>
    public void ResetRun()
    {
        State = RunState.Idle;
        finalTime = 0.0;
    }

    /// <summary>"mm:ss.cc" (allocates, so don't call it every frame).</summary>
    public static string Format(double seconds)
    {
        int centi = (int)(System.Math.Min(seconds, 5999.99) * 100.0);
        return $"{centi / 6000:00}:{(centi / 100) % 60:00}.{centi % 100:00}";
    }
}
