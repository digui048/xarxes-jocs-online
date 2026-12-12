using UnityEngine;

// One for each player of a full room
public static class CapsuleColors
{
    const float TextLight = 0.4f;

    static readonly Color[] Colors =
    {
        new Color(0.9f, 0.25f, 0.25f), new Color(0.25f, 0.45f, 0.95f), new Color(0.95f, 0.8f, 0.2f),
        new Color(0.65f, 0.3f, 0.85f), new Color(1f, 0.55f, 0.15f), new Color(0.2f, 0.8f, 0.8f),
    };
    static readonly string[] Names = { "red", "blue", "yellow", "purple", "orange", "cyan" };

    public static int Count { get { return Colors.Length; } }

    public static Color Get(int color)
    {
        return Colors[color % Colors.Length];
    }

    public static string Name(int color)
    {
        return Names[color % Names.Length];
    }

    // For a TMP text, lighter so it can be read. The server takes the < and > out of the names
    public static string Paint(string text, int color)
    {
        Color light = Color.Lerp(Get(color), Color.white, TextLight);
        return "<color=#" + ColorUtility.ToHtmlStringRGB(light) + ">" + text + "</color>";
    }
}
