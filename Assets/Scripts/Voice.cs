using System;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

/// <summary>
/// Sends what this player says to their friends, and tells the monsters that listen how loud it was.
/// The microphone is only on while it is not muted, and the player is in a lobby or on a map that listens. Nothing is ever saved.
/// </summary>
public class Voice : MonoBehaviour
{
    public const int Rate = 16000;
    public const int Block = 640; // 40 ms
    const string MutedKey = "voice.muted";
    const float Quietest = 0.006f; // below this it is just the room
    const float KeepOpen = 0.6f;   // so the ends of words are not cut off

    static Voice instance;

    readonly float[] block = new float[Block];
    AudioClip microphone;
    float[] fresh = new float[0];
    int readAt, filled, micRate;
    float openUntil, step, lastSample, retryAt, room = 0.004f, level, loudUntil, deafUntil;

    public static bool Muted { get; private set; }
    /// <summary>True while friends are being sent this player's voice.</summary>
    public static bool Talking => instance != null && Time.unscaledTime < instance.openUntil;

    /// <summary>How loud this player is right now, from 0 to 1. Without a microphone, running makes the noise.</summary>
    public static float Noise
    {
        get
        {
            if (instance == null) return 0f;
            if (instance.microphone == null) return PlayerMenu.Running ? 0.45f : 0f;
            return Time.unscaledTime < instance.loudUntil ? instance.level : 0f;
        }
    }

    /// <summary>Something loud is coming out of the headset, so for a moment nothing counts as this player's voice.</summary>
    public static void Deafen(float seconds)
    {
        if (instance != null) instance.deafUntil = Time.unscaledTime + seconds;
    }

    public static string Label => !Allowed ? "Microphone: NOT ALLOWED, press to ask" : Muted ? "Microphone: MUTED" : Talking ? "Microphone: ON  (((" : "Microphone: ON";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Begin()
    {
        instance = new GameObject("Voice").AddComponent<Voice>();
        DontDestroyOnLoad(instance.gameObject);
        Muted = PlayerPrefs.GetInt(MutedKey, 0) == 1;
        if (!Allowed) Ask();
    }

    static bool Allowed
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        get => Permission.HasUserAuthorizedPermission(Permission.Microphone);
#else
        get => true;
#endif
    }

    static void Ask()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        Permission.RequestUserPermission(Permission.Microphone);
#endif
    }

    /// <summary>The menu's microphone line.</summary>
    public static void Press()
    {
        if (!Allowed)
        {
            Ask();
            return;
        }
        Muted = !Muted;
        PlayerPrefs.SetInt(MutedKey, Muted ? 1 : 0);
        PlayerPrefs.Save();
    }

    void Update()
    {
        bool wanted = (Coop.Online || CoopLevel.Current != null && CoopLevel.Current.Listens) && !Muted && Allowed;
        if (!wanted)
        {
            StopListening();
            return;
        }
        if (microphone == null)
        {
            if (Time.unscaledTime >= retryAt) StartListening();
            return;
        }
        if (!Microphone.IsRecording(null))
        {
            StopListening(); // the headset went to sleep, or something else took the microphone
            return;
        }

        int now = Microphone.GetPosition(null);
        int count = (now - readAt + microphone.samples) % microphone.samples;
        if (count == 0) return;
        if (fresh.Length != count) fresh = new float[count];
        microphone.GetData(fresh, readAt); // carries on from the start when it reaches the end
        readAt = now;
        Feed(fresh, micRate);
    }

    void StartListening()
    {
        retryAt = Time.unscaledTime + 5f;
        if (Microphone.devices.Length == 0) return;
        Microphone.GetDeviceCaps(null, out int lowest, out int highest);
        micRate = highest == 0 ? Rate : Mathf.Clamp(Rate, lowest, highest); // 0 means any
        microphone = Microphone.Start(null, true, 1, micRate);
        readAt = filled = 0;
        Debug.Log($"[Horror] Microphone {(microphone == null ? "did not start" : $"on at {micRate} Hz")}");
    }

    void StopListening()
    {
        if (microphone == null) return;
        Microphone.End(null);
        Destroy(microphone);
        microphone = null;
        openUntil = 0f;
    }

    void OnApplicationPause(bool paused)
    {
        if (paused) StopListening();
    }

    /// <summary>Cuts sound into blocks at the rate everyone uses, and sends the ones with a voice in them.</summary>
    void Feed(float[] sound, int rate)
    {
        float each = (float)rate / Rate;
        foreach (float sample in sound)
        {
            step += 1f;
            while (step >= each)
            {
                step -= each;
                block[filled++] = Mathf.Lerp(sample, lastSample, step);
                if (filled < Block) continue;
                filled = 0;
                SendBlock();
            }
            lastSample = sample;
        }
    }

    void SendBlock()
    {
        float sum = 0f;
        foreach (float sample in block) sum += sample * sample;
        float loudness = Mathf.Sqrt(sum / Block);
        // While a friend is talking, their voice comes out of the headset and back in. Only a louder voice gets past it.
        if (loudness > (RemoteVoice.AnyoneTalking ? Quietest * 3f : Quietest)) openUntil = Time.unscaledTime + KeepOpen;
        // What counts as talking depends on the room: a fan should not call a monster.
        room += (loudness - room) * (loudness > room ? 0.0008f : 0.15f);
        float loud = Mathf.Clamp(room * 3f, 0.012f, 0.045f) * (RemoteVoice.AnyoneTalking ? 2f : 1f);
        bool deaf = Time.unscaledTime < deafUntil;
        if (loudness > loud && !deaf)
        {
            level = Mathf.Max(Time.unscaledTime < loudUntil ? level * 0.9f : 0f, Mathf.InverseLerp(loud, loud + 0.11f, loudness));
            level = Mathf.Max(level, 0.05f);
            loudUntil = Time.unscaledTime + 0.35f;
        }
        if (!deaf) Echo.Hear(Echo.Me, block, Time.unscaledTime < loudUntil);
        if (Talking) Coop.SendVoice(VoiceCode.Pack(block));
    }
}

/// <summary>Makes sound four times smaller: IMA ADPCM, four bits a sample.</summary>
public static class VoiceCode
{
    static readonly int[] IndexMoves = { -1, -1, -1, -1, 2, 4, 6, 8 };
    static readonly int[] Steps = MakeSteps();

    static int[] MakeSteps()
    {
        // Each step is about a tenth bigger than the one before, from 7 up to 32767.
        var steps = new int[89];
        double step = 7;
        for (int i = 0; i < steps.Length; i++)
        {
            steps[i] = (int)Math.Min(32767, Math.Round(step));
            step *= Math.Pow(32767.0 / 7.0, 1.0 / 88.0);
        }
        return steps;
    }

    /// <summary>Each message can be read without the one before it, because some get lost.</summary>
    public static byte[] Pack(float[] sound)
    {
        int guess = ToShort(sound[0]), index = 0;
        // Start with a step that suits how fast this piece moves.
        int move = 0;
        for (int i = 1; i < 20 && i < sound.Length; i++) move = Math.Max(move, Math.Abs(ToShort(sound[i]) - ToShort(sound[i - 1])));
        while (index < 88 && Steps[index] < move) index++;

        var packed = new byte[3 + (sound.Length + 1) / 2];
        packed[0] = (byte)(guess & 255);
        packed[1] = (byte)(guess >> 8 & 255);
        packed[2] = (byte)index;
        for (int i = 0; i < sound.Length; i++)
        {
            int gap = ToShort(sound[i]) - guess, step = Steps[index], code = 0;
            if (gap < 0) { code = 8; gap = -gap; }
            if (gap >= step) { code |= 4; gap -= step; }
            if (gap >= step >> 1) { code |= 2; gap -= step >> 1; }
            if (gap >= step >> 2) code |= 1;
            Follow(code, ref guess, ref index);
            packed[3 + i / 2] |= (byte)(i % 2 == 0 ? code : code << 4);
        }
        return packed;
    }

    public static float[] Unpack(byte[] packed)
    {
        if (packed.Length < 4 || packed[2] > 88) return new float[0];
        int guess = (short)(packed[0] | packed[1] << 8), index = packed[2];
        var sound = new float[(packed.Length - 3) * 2];
        for (int i = 0; i < sound.Length; i++)
        {
            int code = i % 2 == 0 ? packed[3 + i / 2] & 15 : packed[3 + i / 2] >> 4;
            Follow(code, ref guess, ref index);
            sound[i] = guess / 32768f;
        }
        return sound;
    }

    static void Follow(int code, ref int guess, ref int index)
    {
        int step = Steps[index], change = step >> 3;
        if ((code & 4) != 0) change += step;
        if ((code & 2) != 0) change += step >> 1;
        if ((code & 1) != 0) change += step >> 2;
        guess = Mathf.Clamp((code & 8) != 0 ? guess - change : guess + change, short.MinValue, short.MaxValue);
        index = Mathf.Clamp(index + IndexMoves[code & 7], 0, 88);
    }

    static int ToShort(float sample) => (int)(Mathf.Clamp(sample, -1f, 1f) * 32767f);
}
