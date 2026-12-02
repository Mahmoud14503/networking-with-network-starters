using System.Linq;
using Unity.Netcode;
using UnityEngine;

// Study-leader panel on the PC (server only): who controls each object, and reset buttons.
// Reset puts an object back at its reset point (where it started, or where it was when
// "Save current positions" was pressed) and gives it back to the PC.
public class AdminPanel : MonoBehaviour
{
    const float Width = 520f, RowHeight = 46f;

    // one colour per headset (by client id), grey for the PC
    static readonly Color[] HeadsetColors =
    {
        new Color(0.20f, 0.55f, 0.95f),   // blue
        new Color(0.96f, 0.55f, 0.15f),   // orange
        new Color(0.20f, 0.75f, 0.45f),   // green
        new Color(0.65f, 0.40f, 0.90f),   // purple
    };
    static readonly Color PcColor = new Color(0.38f, 0.41f, 0.47f);

    GUIStyle panel, title, info, objectName, badge, button, footerButton;
    Texture2D white;

    public static Color OwnerColor(ulong owner) =>
        owner == NetworkManager.ServerClientId ? PcColor : HeadsetColors[(int)((owner - 1) % (ulong)HeadsetColors.Length)];

    static Texture2D Solid(Color c)
    {
        var t = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
        t.SetPixel(0, 0, c);
        t.Apply();
        return t;
    }

    void CreateStyles()
    {
        if (panel != null) return;
        white = Solid(Color.white);
        panel = new GUIStyle { padding = new RectOffset(20, 20, 18, 20) };
        panel.normal.background = Solid(new Color(0.07f, 0.08f, 0.10f, 0.93f));
        title = new GUIStyle(GUI.skin.label) { fontSize = 24, fontStyle = FontStyle.Bold };
        title.normal.textColor = Color.white;
        info = new GUIStyle(GUI.skin.label) { fontSize = 15 };
        info.normal.textColor = new Color(0.75f, 0.78f, 0.83f);
        objectName = new GUIStyle(GUI.skin.label) { fontSize = 18, alignment = TextAnchor.MiddleLeft };
        objectName.normal.textColor = Color.white;
        badge = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        badge.normal.background = white;          // tinted per owner with GUI.backgroundColor
        badge.normal.textColor = Color.white;
        button = new GUIStyle(GUI.skin.button) { fontSize = 15, fontStyle = FontStyle.Bold };
        footerButton = new GUIStyle(GUI.skin.button) { fontSize = 16, fontStyle = FontStyle.Bold };
    }

    void OnGUI()
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsServer) return;
        GUI.depth = -10;   // draw above the camera views
        CreateStyles();

        var objects = FindObjectsByType<NetworkOwnershipRequest>().OrderBy(o => o.name).ToArray();
        int headsets = nm.ConnectedClientsIds.Count;
        float height = 150f + RowHeight * objects.Length + 110f;

        GUILayout.BeginArea(new Rect(16, 16, Width, height), panel);

        GUILayout.Label("Study Admin", title);
        GUILayout.BeginHorizontal();
        foreach (var id in nm.ConnectedClientsIds) Badge($"Headset {id}", OwnerColor(id), 110);
        if (headsets == 0) GUILayout.Label("No headsets connected", info);
        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();
        GUILayout.Space(14);
        Divider();

        foreach (var o in objects)
        {
            var row = GUILayoutUtility.GetRect(Width - 40, RowHeight);
            Color c = OwnerColor(o.OwnerClientId);
            bool held = o.OwnerClientId != NetworkManager.ServerClientId;

            // tinted row with a coloured bar on the left when a headset controls the object
            DrawRect(new Rect(row.x, row.y + 3, row.width, row.height - 6), held ? new Color(c.r, c.g, c.b, 0.18f) : new Color(1, 1, 1, 0.04f));
            DrawRect(new Rect(row.x, row.y + 3, 6, row.height - 6), c);

            GUI.Label(new Rect(row.x + 18, row.y, 200, row.height), o.name, objectName);
            GUI.backgroundColor = c;
            GUI.Label(new Rect(row.x + 225, row.y + 9, 150, row.height - 18), held ? $"Headset {o.OwnerClientId}" : "PC (free)", badge);
            GUI.backgroundColor = Color.white;
            if (GUI.Button(new Rect(row.xMax - 100, row.y + 7, 100, row.height - 14), "Reset", button)) o.ResetToStart();
        }

        GUILayout.Space(12);
        Divider();
        GUILayout.Space(6);
        if (GUILayout.Button("Reset all", footerButton, GUILayout.Height(40))) foreach (var o in objects) o.ResetToStart();
        GUILayout.Space(4);
        if (GUILayout.Button("Save current positions as reset points", footerButton, GUILayout.Height(40)))
            foreach (var o in objects) o.SaveResetPose();

        GUILayout.EndArea();
    }

    void Badge(string text, Color c, float width)
    {
        GUI.backgroundColor = c;
        GUILayout.Label(text, badge, GUILayout.Width(width), GUILayout.Height(28));
        GUI.backgroundColor = Color.white;
        GUILayout.Space(6);
    }

    void Divider() => DrawRect(GUILayoutUtility.GetRect(Width - 40, 1), new Color(1, 1, 1, 0.12f));

    void DrawRect(Rect r, Color c)
    {
        var old = GUI.color;
        GUI.color = c;
        GUI.DrawTexture(r, white);
        GUI.color = old;
    }
}
