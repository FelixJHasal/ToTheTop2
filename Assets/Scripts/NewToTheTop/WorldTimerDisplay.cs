using TMPro;
using UnityEngine;

/// <summary>
/// Shows the run time on a 3D TextMeshPro object that is part of the map (not a UI canvas).
/// Add one at the start and one at the finish: they both read the same timer.
/// </summary>
public class WorldTimerDisplay : MonoBehaviour
{
    [Tooltip("A 3D 'Text - TextMeshPro' object (NOT the UI one). Found automatically if it's on this object.")]
    public TMP_Text label;

    public Color idleColor = Color.white;
    public Color runningColor = Color.white;
    public Color finishedColor = new Color(1f, 0.85f, 0.2f);

    // "mm:ss.cc" written into a reused buffer, so updating every frame creates no garbage
    readonly char[] buf = "00:00.00".ToCharArray();
    int lastCenti = -1;
    int lastState = -1;

    void Awake()
    {
        if (label == null) label = GetComponent<TMP_Text>();
    }

    void Update()
    {
        if (label == null) return;

        RunTimer timer = RunTimer.Instance;
        double t = timer != null ? timer.Elapsed : 0.0;
        int state = timer != null ? (int)timer.State : (int)RunTimer.RunState.Idle;

        int centi = (int)(System.Math.Min(t, 5999.99) * 100.0);
        if (centi != lastCenti)
        {
            lastCenti = centi;
            int m = centi / 6000, s = (centi / 100) % 60, c = centi % 100;
            buf[0] = (char)('0' + m / 10);
            buf[1] = (char)('0' + m % 10);
            buf[3] = (char)('0' + s / 10);
            buf[4] = (char)('0' + s % 10);
            buf[6] = (char)('0' + c / 10);
            buf[7] = (char)('0' + c % 10);
            label.SetCharArray(buf);
        }

        if (state != lastState)
        {
            lastState = state;
            label.color = state == (int)RunTimer.RunState.Finished ? finishedColor
                        : state == (int)RunTimer.RunState.Running ? runningColor
                        : idleColor;
        }
    }
}
