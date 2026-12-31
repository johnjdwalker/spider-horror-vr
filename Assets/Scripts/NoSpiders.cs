using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

/// <summary>
/// Arachnophobia mode, for people who are afraid of spiders. Every spider is a slime blob then, in what it looks and sounds like
/// and in what the game says. Only this player sees it that way: the monster does the same as before.
/// </summary>
public static class NoSpiders
{
    const string Saved = "nospiders";
    static int on = -1;

    public static bool On
    {
        get
        {
            if (on < 0) on = PlayerPrefs.GetInt(Saved, 0);
            return on == 1;
        }
        set
        {
            on = value ? 1 : 0;
            PlayerPrefs.SetInt(Saved, on);
            PlayerPrefs.Save();
            Apply();
        }
    }

    /// <summary>The same words without the spider.</summary>
    public static string Words(string text) => !On || text == null ? text : Regex.Replace(text, "spider", m => m.Value == "SPIDER" ? "BLOB" : m.Value[0] == 'S' ? "Blob" : "blob", RegexOptions.IgnoreCase);

    static readonly Dictionary<TextMesh, string> signs = new Dictionary<TextMesh, string>();

    /// <summary>The cobwebs and the signs of this level. The spiders look after themselves.</summary>
    public static void Apply()
    {
        foreach (MeshRenderer web in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include))
            if (web.name == "Cobweb") web.enabled = !On;
        foreach (TextMesh gone in signs.Keys.Where(s => s == null).ToArray()) signs.Remove(gone);
        if (On)
        {
            foreach (TextMesh sign in Object.FindObjectsByType<TextMesh>(FindObjectsInactive.Include))
            {
                string words = Words(sign.text);
                if (words == sign.text) continue;
                signs[sign] = sign.text;
                sign.text = words;
            }
            return;
        }
        foreach (var (sign, words) in signs.Select(s => (s.Key, s.Value)))
            if (sign.text == words.Replace("SPIDER", "BLOB").Replace("Spider", "Blob").Replace("spider", "blob")) sign.text = words; // it may say something else by now
        signs.Clear();
    }
}
