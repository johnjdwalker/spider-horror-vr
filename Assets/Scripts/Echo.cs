using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// What the house remembers of everyone's voice, so that the imposter can say it back. A few short pieces for each player,
/// only while a map with an imposter is loaded. They stay in this headset's memory, and are gone when the level is.
/// </summary>
public static class Echo
{
    public const ulong Me = ulong.MaxValue;
    const int Kept = 6, Longest = Voice.Rate * 3, Shortest = Voice.Rate * 2 / 5;

    class Memory
    {
        public readonly List<float[]> Pieces = new List<float[]>();
        public readonly List<float> Now = new List<float>();
        public float Last;
    }

    static readonly Dictionary<ulong, Memory> all = new Dictionary<ulong, Memory>();

    public static void Forget() => all.Clear();

    public static void Hear(ulong who, float[] sound, bool talking)
    {
        if (CoopLevel.Current == null || !CoopLevel.Current.Copies) return;
        if (!all.TryGetValue(who, out Memory memory)) all[who] = memory = new Memory();
        bool pause = Time.unscaledTime - memory.Last > 0.5f;
        if (memory.Now.Count > 0 && (pause || !talking || memory.Now.Count >= Longest))
        {
            if (memory.Now.Count >= Shortest)
            {
                memory.Pieces.Add(memory.Now.ToArray());
                if (memory.Pieces.Count > Kept) memory.Pieces.RemoveAt(0);
            }
            memory.Now.Clear();
        }
        if (!talking) return;
        memory.Last = Time.unscaledTime;
        memory.Now.AddRange(sound);
    }

    /// <summary>Something they said before, or null.</summary>
    public static AudioClip Say(ulong who)
    {
        if (!all.TryGetValue(who, out Memory memory) || memory.Pieces.Count == 0) return null;
        float[] piece = memory.Pieces[Random.Range(0, memory.Pieces.Count)];
        AudioClip clip = AudioClip.Create("Echo", piece.Length, 1, Voice.Rate, false);
        clip.SetData(piece, 0);
        return clip;
    }
}
