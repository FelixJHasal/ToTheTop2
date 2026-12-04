using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Plays a playlist on a loop and keeps playing across scene loads.
/// Safe to put in every scene: if a player already exists, the new copy removes itself
/// and the music carries on without a restart.
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class MusicPlayer : MonoBehaviour
{
    public static MusicPlayer Instance { get; private set; }

    [Header("Playlist")]
    public AudioClip[] tracks;
    [Tooltip("Random order. Every song plays once before any repeats, and the same song never plays twice in a row.")]
    public bool shuffle = true;
    [Tooltip("Start on a random song each launch, even with Shuffle off (then it carries on in order).")]
    public bool randomStartTrack = true;
    public bool playOnStart = true;

    [Header("Sound")]
    [Range(0f, 1f)] public float volume = 0.5f;
    [Tooltip("Each song fades in over this many seconds.")]
    public float fadeInTime = 2f;
    [Tooltip("Silence between songs.")]
    public float gapBetweenTracks = 1f;

    AudioSource source;
    readonly List<int> order = new List<int>();
    int orderIndex = -1;
    int lastTrack = -1;
    bool userPaused;
    bool hasFocus = true;
    Coroutine loop;
    bool firstRound = true;

    // Own random generator, seeded fresh each launch, so it doesn't depend on Unity's global Random state
    readonly System.Random rng = new System.Random(System.Guid.NewGuid().GetHashCode());

    public AudioClip CurrentTrack => source != null ? source.clip : null;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject); // already have one from an earlier scene
            return;
        }

        Instance = this;
        if (transform.parent != null) transform.SetParent(null); // DontDestroyOnLoad needs a root object
        DontDestroyOnLoad(gameObject);

        source = GetComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = false;
        source.spatialBlend = 0f; // plain 2D music, not positioned in the world
    }

    void Start()
    {
        if (Instance == this && playOnStart) Play();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // Don't mistake the game losing focus (headset off, alt-tab) for a song ending
    void OnApplicationFocus(bool focus) { hasFocus = focus; }

    // ---------- Controls ----------

    public void Play()
    {
        if (loop == null) loop = StartCoroutine(PlayLoop());
    }

    public void Pause()
    {
        userPaused = true;
        source.Pause();
    }

    public void Resume()
    {
        userPaused = false;
        source.UnPause();
    }

    /// <summary>Skip to the next song.</summary>
    public void Next()
    {
        userPaused = false;
        source.Stop(); // the loop sees the song ended and moves on
    }

    public void SetVolume(float v)
    {
        volume = Mathf.Clamp01(v);
        if (source != null) source.volume = volume;
    }

    // ---------- Playlist ----------

    IEnumerator PlayLoop()
    {
        while (true)
        {
            AudioClip clip = NextClip();
            if (clip == null) { loop = null; yield break; } // nothing to play

            source.clip = clip;
            source.volume = 0f;
            source.Play();

            // Fade in
            float t = 0f;
            while (t < fadeInTime && source.isPlaying)
            {
                t += Time.unscaledDeltaTime;
                source.volume = Mathf.Lerp(0f, volume, t / fadeInTime);
                yield return null;
            }
            source.volume = volume;

            // Wait for the song to finish (or to be skipped)
            while (source.isPlaying || userPaused || !hasFocus)
                yield return null;

            if (gapBetweenTracks > 0f)
                yield return new WaitForSecondsRealtime(gapBetweenTracks);
        }
    }

    AudioClip NextClip()
    {
        if (tracks == null || tracks.Length == 0) return null;

        orderIndex++;
        if (orderIndex >= order.Count)
        {
            BuildOrder();
            orderIndex = 0;
        }

        int i = order[orderIndex];
        lastTrack = i;
        return tracks[i];
    }

    void BuildOrder()
    {
        order.Clear();
        for (int i = 0; i < tracks.Length; i++)
            if (tracks[i] != null) order.Add(i);

        if (shuffle)
        {
            for (int i = order.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (order[i], order[j]) = (order[j], order[i]);
            }

            // Don't open the new round with the song that just played
            if (order.Count > 1 && order[0] == lastTrack)
                (order[0], order[order.Count - 1]) = (order[order.Count - 1], order[0]);
        }
        else if (firstRound && randomStartTrack && order.Count > 1)
        {
            // Not shuffling: still begin somewhere random, then play on in order
            int shift = rng.Next(order.Count);
            var rotated = new List<int>(order.Count);
            for (int i = 0; i < order.Count; i++)
                rotated.Add(order[(i + shift) % order.Count]);
            order.Clear();
            order.AddRange(rotated);
        }

        firstRound = false;
    }
}