using UnityEngine;

/// <summary>
/// A looping wind sound that gets louder (and slightly higher in pitch) the faster you move through the air.
/// Silent on the ground and while holding on to something.
/// Put this on the same object as GrabLocomotion (the XR Origin).
/// </summary>
[RequireComponent(typeof(AudioSource))]
[RequireComponent(typeof(GrabLocomotion))]
[RequireComponent(typeof(Rigidbody))]
public class WindAudio : MonoBehaviour
{
    [Tooltip("A seamlessly looping wind noise.")]
    public AudioClip windClip;

    [Header("Loudness")]
    [Range(0f, 1f)] public float maxVolume = 0.8f;
    [Tooltip("At or below this speed (m/s) there's no wind.")]
    public float minSpeed = 4f;
    [Tooltip("At or above this speed (m/s) the wind is at full volume.")]
    public float maxSpeed = 25f;
    [Tooltip("1 = volume rises evenly with speed. Higher = stays quiet longer, then ramps up near top speed.")]
    public float loudnessCurve = 1.5f;

    [Header("Pitch")]
    public float minPitch = 0.85f;
    public float maxPitch = 1.25f;

    [Header("Smoothing")]
    [Tooltip("Seconds the wind takes to fade in and out, so it never snaps on or off.")]
    public float smoothTime = 0.25f;

    GrabLocomotion locomotion;
    Rigidbody rb;
    AudioSource source;
    float level;          // 0..1 smoothed loudness
    float levelVelocity;

    void Awake()
    {
        locomotion = GetComponent<GrabLocomotion>();
        rb = GetComponent<Rigidbody>();

        source = GetComponent<AudioSource>();
        source.clip = windClip;
        source.loop = true;
        source.playOnAwake = false;
        source.spatialBlend = 0f; // plain 2D, same in both ears
        source.volume = 0f;
    }

    // The loop runs the whole time and only its volume changes. Starting, stopping or seeking a clip
    // during play is what causes audio hitches (seeking in a compressed clip is especially slow).
    void Start()
    {
        if (windClip == null) return;
        source.Play();
        source.time = Random.value * Mathf.Max(windClip.length - 0.1f, 0f); // once, at load, not mid-game
    }

    void Update()
    {
        if (windClip == null) return;

        // Wind only while flying: not on the ground, and not while holding on (the rig is kinematic then)
        bool flying = !locomotion.Grounded && !rb.isKinematic;

        float target = 0f;
        if (flying)
        {
            float speed = rb.linearVelocity.magnitude; // falling counts too
            target = Mathf.Pow(Mathf.InverseLerp(minSpeed, maxSpeed, speed), loudnessCurve);
        }

        level = Mathf.SmoothDamp(level, target, ref levelVelocity, smoothTime);

        if (!source.isPlaying) source.Play(); // e.g. after the app lost focus

        source.volume = level * maxVolume;
        if (level > 0.001f) source.pitch = Mathf.Lerp(minPitch, maxPitch, level);
    }
}