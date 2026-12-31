using System;
using UnityEngine;

/// <summary>A friend's voice, coming from their head. Quieter the further away they are.</summary>
public class RemoteVoice : MonoBehaviour
{
    const int Length = Voice.Rate * 2;
    const int Lead = Voice.Rate * 3 / 25;  // 120 ms in hand, for messages that take longer than others
    const int TooFar = Voice.Rate * 2 / 5; // further behind than this and it catches up
    const int Quiet = Voice.Rate / 4;

    static float anyoneUntil;

    AudioSource source;
    AudioClip clip;
    long played, written; // counted in samples since it started
    int lastTime;
    float heardUntil;

    public static bool AnyoneTalking => Time.unscaledTime < anyoneUntil;
    public bool Talking => Time.unscaledTime < heardUntil;
    /// <summary>How loud the last piece was, from 0 to 1.</summary>
    public float Loudness { get; private set; }

    void Awake()
    {
        clip = AudioClip.Create("Friend's voice", Length, 1, Voice.Rate, false);
        source = gameObject.AddComponent<AudioSource>();
        source.clip = clip;
        source.loop = true;
        source.playOnAwake = false;
        source.spatialBlend = 1f;
        source.dopplerLevel = 0f;
        source.rolloffMode = AudioRolloffMode.Logarithmic;
        source.minDistance = 3f;
        source.maxDistance = 40f;
        source.priority = 0;
    }

    void OnDestroy() => Destroy(clip);

    public void Hear(byte[] packed)
    {
        float[] sound = VoiceCode.Unpack(packed);
        if (sound.Length == 0 || sound.Length > Voice.Block * 2) return;
        float sum = 0f;
        foreach (float sample in sound) sum += sample * sample;
        Loudness = Mathf.Sqrt(sum / sound.Length);
        heardUntil = anyoneUntil = Time.unscaledTime + 0.3f;

        Advance();
        if (!source.isPlaying)
        {
            clip.SetData(new float[Length], 0);
            source.timeSamples = lastTime = 0;
            played = 0;
            written = Lead;
            source.Play();
        }
        else if (written < played || written - played > TooFar) written = played + Lead;

        // Silence after it, so that nothing old is heard again if the next piece is late.
        var piece = new float[sound.Length + Quiet];
        Array.Copy(sound, piece, sound.Length);
        clip.SetData(piece, (int)(written % Length));
        written += sound.Length;
    }

    void Update()
    {
        Advance();
        if (source.isPlaying && played > written + Quiet / 2) source.Stop();
    }

    void Advance()
    {
        if (!source.isPlaying) return;
        int now = source.timeSamples;
        played += (now - lastTime + Length) % Length;
        lastTime = now;
    }
}
