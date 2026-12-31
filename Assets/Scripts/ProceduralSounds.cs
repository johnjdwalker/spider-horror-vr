using System;
using UnityEngine;

/// <summary>Placeholder sounds made in code. Swap them for recorded audio later.</summary>
public static class ProceduralSounds
{
    const int Rate = 44100;

    public static AudioClip Drone() => Make("Drone", 8f, t =>
        // Whole numbers of cycles in 8 seconds, so the loop has no click.
        0.4f * Sin(42f, t) + 0.3f * Sin(42.5f, t) + 0.15f * Sin(63f, t) * Sin(0.125f, t));

    public static AudioClip Heartbeat() => Make("Heartbeat", 0.45f, t =>
        Thump(t) + 0.7f * Thump(t - 0.2f));

    public static AudioClip Clunk() => Make("Clunk", 0.18f, t =>
        0.6f * Mathf.Exp(-32f * t) * (Sin(310f, t) + 0.6f * Sin(787f, t) + 0.35f * Sin(1430f, t)));

    public static AudioClip Chime() => Make("Chime", 1.2f, t =>
        0.3f * Mathf.Exp(-4f * t) * (Sin(660f, t) + 0.5f * Sin(990f, t)));

    public static AudioClip Sting()
    {
        var noise = new System.Random(7);
        return Make("Sting", 1.5f, t =>
            Mathf.Exp(-2.5f * t) * (0.4f * Sin(110f, t) + 0.3f * Sin(155f, t) + 0.3f * Sin(233f, t)
            + 0.3f * ((float)noise.NextDouble() * 2f - 1f)));
    }

    /// <summary>Many hard feet tapping on tiles.</summary>
    public static AudioClip Skitter()
    {
        var random = new System.Random(13);
        var taps = new float[26];
        for (int i = 0; i < taps.Length; i++) taps[i] = (float)random.NextDouble() * 1.45f;
        return Make("Skitter", 1.5f, t =>
        {
            float sum = 0f;
            foreach (float tap in taps)
                if (t >= tap && t < tap + 0.05f)
                    sum += Mathf.Exp(-160f * (t - tap)) * (Sin(1900f + tap * 900f, t) + (float)random.NextDouble() - 0.5f);
            return 0.35f * sum;
        });
    }

    /// <summary>Something soft and heavy that slides along, for arachnophobia mode.</summary>
    public static AudioClip Slime()
    {
        var random = new System.Random(29);
        float soft = 0f, softer = 0f;
        return Make("Slime", 1.5f, t =>
        {
            soft += 0.25f * ((float)random.NextDouble() * 2f - 1f - soft);
            softer += 0.2f * (soft - softer);
            float beat = t % 0.75f, heave = Mathf.Sin(Mathf.PI * Mathf.Clamp01(beat / 0.6f));
            float pop = beat > 0.42f ? Mathf.Exp(-34f * (beat - 0.42f)) * Sin(170f + 700f * (beat - 0.42f), beat) : 0f;
            return 2.4f * softer * heave + 0.3f * pop + 0.12f * heave * Sin(62f, t);
        });
    }

    public static AudioClip Hiss()
    {
        var random = new System.Random(21);
        float last = 0f;
        return Make("Hiss", 1.6f, t =>
        {
            float noise = (float)random.NextDouble() * 2f - 1f;
            float high = noise - last; // keeps only the sharp part of the noise
            last = noise;
            return 0.4f * high * Mathf.Min(1f, t * 12f) * Mathf.Exp(-2.2f * t) * (0.7f + 0.3f * Sin(31f, t));
        });
    }

    /// <summary>A slow, rattling breath in and out.</summary>
    public static AudioClip Breath()
    {
        var random = new System.Random(31);
        float soft = 0f;
        return Make("Breath", 4f, t =>
        {
            soft += 0.12f * ((float)random.NextDouble() * 2f - 1f - soft); // takes the sharp edge off the noise
            float swell = Mathf.Pow(Mathf.Abs(Sin(0.25f, t)), 1.5f);
            return swell * (1.5f * soft * (0.75f + 0.25f * Sin(23f, t)) + 0.05f * Sin(196f, t) + 0.04f * Sin(207.5f, t));
        });
    }

    /// <summary>Something tough and wet tearing apart.</summary>
    public static AudioClip Rip()
    {
        var random = new System.Random(53);
        float soft = 0f, crack = 0f;
        return Make("Rip", 0.9f, t =>
        {
            soft += 0.35f * ((float)random.NextDouble() * 2f - 1f - soft);
            if (random.NextDouble() < 0.004f * Mathf.Exp(-3f * t)) crack = 1f;
            crack *= 0.985f;
            float tear = Mathf.Min(1f, t * 30f) * Mathf.Exp(-4f * t) * (0.6f + 0.4f * Sin(38f - 20f * t, t));
            return 0.9f * soft * tear + 0.5f * crack * soft + 0.35f * Mathf.Exp(-18f * t) * Sin(85f, t);
        });
    }

    /// <summary>Something soft and wet moving. For what grows back.</summary>
    public static AudioClip Squelch()
    {
        var random = new System.Random(67);
        float soft = 0f, softer = 0f;
        return Make("Squelch", 0.7f, t =>
        {
            soft += 0.3f * ((float)random.NextDouble() * 2f - 1f - soft);
            softer += 0.2f * (soft - softer);
            float wet = Mathf.Max(0f, Sin(9f + 6f * t, t)) * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.7f));
            return 2.6f * softer * wet + 0.25f * wet * Sin(120f + 90f * t, t);
        });
    }

    public static AudioClip Bang()
    {
        var random = new System.Random(61);
        float soft = 0f;
        return Make("Bang", 1.1f, t =>
        {
            float noise = (float)random.NextDouble() * 2f - 1f;
            soft += 0.18f * (noise - soft);
            return 0.7f * noise * Mathf.Exp(-45f * t) + 1.6f * soft * Mathf.Exp(-7f * t) + 0.6f * Mathf.Exp(-14f * t) * Sin(62f, t);
        });
    }

    /// <summary>The deer: a bellow that breaks into a scream.</summary>
    public static AudioClip Screech()
    {
        var random = new System.Random(83);
        float turn = 0f, turn2 = 0f, rough = 0f;
        return Make("Screech", 2.1f, t =>
        {
            float rise = Mathf.SmoothStep(0f, 1f, t / 0.45f);
            float pitch = 210f + 1150f * rise * Mathf.Exp(-0.55f * t) + 60f * Sin(23f, t) * rise;
            turn += pitch / Rate;
            turn2 += pitch * 1.47f / Rate;
            float noise = (float)random.NextDouble() * 2f - 1f;
            rough += 0.35f * (noise - rough);
            float voice = Mathf.Sin(2f * Mathf.PI * turn + 1.8f * Mathf.Sin(2f * Mathf.PI * turn2)); // cracked, not a clean note
            float rattle = 0.65f + 0.35f * Sin(41f, t);
            return Mathf.Min(1f, t * 14f) * Mathf.Clamp01((2.1f - t) * 1.6f) * rattle * (0.42f * voice + 0.5f * rough);
        });
    }

    /// <summary>Hard clicks that speed up into a rattle: the Listener has heard something.</summary>
    public static AudioClip Clicks()
    {
        var random = new System.Random(77);
        var at = new System.Collections.Generic.List<float>();
        for (float t = 0.02f, gap = 0.17f; t < 1.5f; t += gap, gap = Mathf.Max(0.016f, gap * 0.87f)) at.Add(t);
        return Make("Clicks", 1.9f, t =>
        {
            float sum = 0f;
            foreach (float click in at)
            {
                float since = t - click;
                if (since >= 0f && since < 0.05f) sum += Mathf.Exp(-120f * since) * (Sin(1250f + 500f * Mathf.Sin(click * 9f), since) + 0.7f * ((float)random.NextDouble() * 2f - 1f));
            }
            float growl = Mathf.Clamp01((t - 0.7f) * 2f) * Mathf.Exp(-2.5f * Mathf.Max(0f, t - 1.3f)) * (Sin(58f, t) + 0.6f * Sin(87f, t) + 0.35f * ((float)random.NextDouble() * 2f - 1f)) * (0.6f + 0.4f * Sin(23f, t));
            return Mathf.Clamp(0.5f * sum + 0.35f * growl, -1f, 1f);
        });
    }

    /// <summary>Dr. Bob: a run of "ha", each a bit lower than the one before.</summary>
    public static AudioClip Laugh()
    {
        var random = new System.Random(91);
        const float beat = 0.205f;
        float turn = 0f, breath = 0f;
        return Make("Laugh", 2.7f, t =>
        {
            int which = (int)(t / beat);
            float into = t - which * beat;
            float pitch = (which < 3 ? 185f + 28f * which : 262f - 11f * (which - 3)) * (1f - 0.55f * into);
            turn += pitch / Rate;
            float voice = 0f;
            for (int h = 1; h <= 12; h++)
            {
                float f = pitch * h; // louder around the two pitches that make an "a"
                float loud = Mathf.Exp(-Mathf.Pow((f - 760f) / 260f, 2f)) + 0.7f * Mathf.Exp(-Mathf.Pow((f - 1250f) / 280f, 2f)) + 0.12f / h;
                voice += loud * Mathf.Sin(2f * Mathf.PI * h * turn);
            }
            float noise = (float)random.NextDouble() * 2f - 1f;
            breath += 0.4f * (noise - breath);
            float say = Mathf.Clamp01((into - 0.045f) * 45f) * Mathf.Exp(-15f * Mathf.Max(0f, into - 0.09f));
            float h0 = Mathf.Clamp01(into * 60f) * Mathf.Exp(-28f * into);
            return Mathf.Clamp01((2.7f - t) * 2f) * (0.3f * say * voice + 0.35f * h0 * breath);
        });
    }

    public static AudioClip Thud()
    {
        var random = new System.Random(29);
        return Make("Thud", 0.22f, t => Mathf.Exp(-30f * t) * (0.7f * Sin(74f, t) + 0.25f * ((float)random.NextDouble() * 2f - 1f)));
    }

    public static AudioClip Shriek()
    {
        var random = new System.Random(47);
        float turn = 0f, turn2 = 0f;
        return Make("Shriek", 1.7f, t =>
        {
            float pitch = 620f + 900f * Mathf.Exp(-3f * t) + 45f * Sin(17f, t);
            turn += pitch / Rate;
            turn2 += pitch * 1.06f / Rate; // two voices, slightly out of tune
            float voice = Mathf.Sin(2f * Mathf.PI * turn) + 0.8f * Mathf.Sin(2f * Mathf.PI * turn2);
            float noise = (float)random.NextDouble() * 2f - 1f;
            return Mathf.Min(1f, t * 25f) * Mathf.Exp(-2.4f * t) * (0.28f * voice + 0.2f * noise);
        });
    }

    static float Thump(float t) => t < 0f ? 0f : 0.8f * Mathf.Exp(-22f * t) * Sin(55f, t);
    static float Sin(float hertz, float t) => Mathf.Sin(2f * Mathf.PI * hertz * t);

    /// <summary>One second that repeats without a click: every note fits a whole number of times.</summary>
    public static AudioClip Chainsaw()
    {
        var random = new System.Random(47);
        float rough = 0f;
        return Make("Chainsaw", 1f, t =>
        {
            float stroke = t * 56f % 1f;
            rough += 0.5f * ((float)random.NextDouble() * 2f - 1f - rough);
            float bang = Mathf.Exp(-5f * stroke);
            return 0.42f * bang * Sin(168f, t) + 0.3f * (stroke * 2f - 1f) + 0.5f * bang * rough + 0.13f * Sin(1240f, t) * (0.6f + 0.4f * Sin(28f, t));
        });
    }

    /// <summary>Glass breaking, and something thick that runs out.</summary>
    public static AudioClip Smash()
    {
        var random = new System.Random(61);
        var bits = new (float at, float pitch)[14];
        for (int i = 0; i < bits.Length; i++) bits[i] = ((float)random.NextDouble() * 0.28f, 2100f + (float)random.NextDouble() * 4200f);
        float low = 0f;
        return Make("Smash", 1f, t =>
        {
            float noise = (float)random.NextDouble() * 2f - 1f, sound = 0.6f * noise * Mathf.Exp(-34f * t);
            foreach (var (at, pitch) in bits) if (t > at) sound += 0.16f * Mathf.Sin(2f * Mathf.PI * pitch * (t - at)) * Mathf.Exp(-26f * (t - at));
            low += 0.05f * (noise - low);
            float wet = Mathf.Max(0f, Sin(9f + 5f * t, t));
            return sound + 1.1f * low * wet * Mathf.Clamp01(t * 6f) * Mathf.Clamp01((1f - t) * 3f);
        });
    }

    /// <summary>A happy monkey: a few quick, rising "ooh"s.</summary>
    public static AudioClip Chatter()
    {
        float turn = 0f;
        return Make("Chatter", 0.75f, t =>
        {
            float call = t / 0.17f, part = call - Mathf.Floor(call);
            turn += (520f + 90f * Mathf.Floor(call) + 260f * Mathf.Sin(part * Mathf.PI)) / Rate;
            float voice = Mathf.Sin(2f * Mathf.PI * turn) + 0.35f * Mathf.Sin(4f * Mathf.PI * turn) + 0.12f * Mathf.Sin(6f * Mathf.PI * turn);
            return call < 4f ? 0.36f * voice * Mathf.Pow(Mathf.Sin(part * Mathf.PI), 1.4f) : 0f;
        });
    }

    /// <summary>A frightened monkey: high and rough.</summary>
    public static AudioClip MonkeyScream()
    {
        var random = new System.Random(29);
        float turn = 0f, rough = 0f;
        return Make("Monkey Scream", 0.9f, t =>
        {
            float part = t / 0.3f - Mathf.Floor(t / 0.3f);
            turn += (1150f + 620f * Mathf.Sin(part * Mathf.PI) + 70f * Sin(47f, t)) / Rate;
            rough += 0.5f * ((float)random.NextDouble() * 2f - 1f - rough);
            return Mathf.Pow(Mathf.Sin(part * Mathf.PI), 0.6f) * (0.4f * Mathf.Sin(2f * Mathf.PI * turn + 1.1f * Mathf.Sin(2f * Mathf.PI * turn * 0.5f)) + 0.2f * rough);
        });
    }

    public static AudioClip Beep() => Make("Beep", 0.28f, t =>
        0.35f * Mathf.Min(1f, t * 200f) * Mathf.Min(1f, (0.28f - t) * 30f) * (Sin(880f, t) + 0.3f * Sin(1760f, t)));

    /// <summary>A small engine, that goes round without a click. The pitch makes it faster.</summary>
    public static AudioClip Engine()
    {
        var random = new System.Random(5);
        var rough = new float[40];
        for (int i = 0; i < rough.Length; i++) rough[i] = 0.75f + 0.25f * (float)random.NextDouble();
        float last = 0f;
        return Make("Engine", 0.5f, t =>
        {
            // Eighty little bangs a second
            float bang = t * 80f, part = bang - Mathf.Floor(bang);
            float strong = rough[(int)bang % rough.Length];
            float wave = strong * Mathf.Exp(-5f * part) * (Mathf.Sin(2f * Mathf.PI * part * 2f) + 0.4f * Mathf.Sin(2f * Mathf.PI * part * 5f)) + 0.25f * Sin(40f, t);
            last += 0.35f * (wave - last);
            return 0.8f * last;
        });
    }

    /// <summary>Hard plastic feet on a floor, two quick steps.</summary>
    public static AudioClip PlasticSteps() => Make("PlasticSteps", 0.52f, t =>
    {
        float step = t % 0.26f, high = t < 0.26f ? 1f : 0.9f;
        return 0.55f * Mathf.Exp(-60f * step) * (Sin(520f * high, t) + 0.7f * Sin(1310f * high, t) + 0.4f * Sin(2270f, t)) + 0.3f * Mathf.Exp(-30f * step) * Sin(120f, t);
    });

    /// <summary>A stiff joint that stops all of a sudden.</summary>
    public static AudioClip Creak() => Make("Creak", 0.45f, t =>
        0.35f * Mathf.Min(1f, t * 40f) * Mathf.Clamp01((0.45f - t) * 8f) * Mathf.Pow(Mathf.Abs(Sin(17f + 20f * t, t)), 6f) * (Sin(410f + 260f * t, t) + 0.5f * Sin(930f, t)));

    /// <summary>A dry foot of nothing but bones.</summary>
    public static AudioClip BoneStep() => Make("BoneStep", 0.16f, t =>
        0.5f * Mathf.Exp(-55f * t) * (Sin(860f, t) + 0.6f * Sin(1730f, t)) + (t > 0.045f ? 0.3f * Mathf.Exp(-80f * (t - 0.045f)) * Sin(1240f, t) : 0f) + (t > 0.08f ? 0.2f * Mathf.Exp(-90f * (t - 0.08f)) * Sin(1510f, t) : 0f));

    /// <summary>All its bones rattle, faster and faster, and its teeth chatter.</summary>
    public static AudioClip Rattle() => Make("Rattle", 1.7f, t =>
    {
        float beat = (t * (13f + 9f * t)) % 1f / (13f + 9f * t), high = 1f + 0.35f * Mathf.Sin(Mathf.Floor(t * (13f + 9f * t)) * 2.4f);
        float body = Mathf.Min(1f, t * 9f) * Mathf.Clamp01((1.7f - t) * 5f);
        return body * (0.5f * Mathf.Exp(-70f * beat) * (Sin(940f * high, t) + 0.6f * Sin(1880f * high, t)) + 0.16f * Sin(74f + 30f * t, t));
    });

    static AudioClip Make(string name, float seconds, Func<float, float> wave)
    {
        var samples = new float[(int)(seconds * Rate)];
        for (int i = 0; i < samples.Length; i++)
            samples[i] = Mathf.Clamp(wave((float)i / Rate), -1f, 1f);
        AudioClip clip = AudioClip.Create(name, samples.Length, 1, Rate, false);
        clip.SetData(samples, 0);
        return clip;
    }
}
