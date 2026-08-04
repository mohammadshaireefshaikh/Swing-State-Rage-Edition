#if UNITY_EDITOR
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

// Batch-converts legacy UnityEngine.UI.Text into TextMeshProUGUI while
// preserving content, size, color, alignment, and RectTransform.
//
// Usage:
//   Tools > TMP > Convert Selected Hierarchy   (select a Canvas/panel first)
//   Tools > TMP > Convert Whole Active Scene
//
// Requires TMP Essentials imported (Window > TextMeshPro > Import TMP
// Essential Resources) so a default font asset exists.
public static class TextToTMPConverter
{
    [MenuItem("Tools/TMP/Convert Selected Hierarchy")]
    static void ConvertSelection()
    {
        if (Selection.activeGameObject == null)
        {
            Debug.LogWarning("Select a GameObject (e.g. the Canvas) first.");
            return;
        }
        var texts = Selection.activeGameObject.GetComponentsInChildren<Text>(true);
        Convert(texts);
    }

    [MenuItem("Tools/TMP/Convert Whole Active Scene")]
    static void ConvertScene()
    {
        var texts = Object.FindObjectsByType<Text>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        Convert(texts);
    }

    static void Convert(Text[] texts)
    {
        var font = TMP_Settings.defaultFontAsset;
        if (font == null)
        {
            Debug.LogError("No TMP default font. Window > TextMeshPro > Import TMP Essential Resources first.");
            return;
        }

        int n = 0;
        foreach (Text t in texts)
        {
            if (t == null) continue;
            GameObject go = t.gameObject;

            // Capture properties before destroying the Text component.
            string content = t.text;
            float size = t.fontSize;
            Color color = t.color;
            FontStyle style = t.fontStyle;
            TextAnchor anchor = t.alignment;
            bool rich = t.supportRichText;
            bool wrap = t.horizontalOverflow == HorizontalWrapMode.Wrap;
            bool bestFit = t.resizeTextForBestFit;

            Undo.RegisterFullObjectHierarchyUndo(go, "Convert Text to TMP");

            // A GameObject can hold only one Graphic, so remove Text first.
            Object.DestroyImmediate(t);

            var tmp = Undo.AddComponent<TextMeshProUGUI>(go);
            tmp.text = content;
            tmp.font = font;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.richText = rich;
            tmp.enableWordWrapping = wrap;
            tmp.enableAutoSizing = bestFit;
            tmp.fontStyle = style == FontStyle.Bold ? FontStyles.Bold
                          : style == FontStyle.Italic ? FontStyles.Italic
                          : style == FontStyle.BoldAndItalic ? (FontStyles.Bold | FontStyles.Italic)
                          : FontStyles.Normal;
            tmp.alignment = MapAlign(anchor);

            EditorUtility.SetDirty(go);
            n++;
        }
        Debug.Log($"Converted {n} Text component(s) to TextMeshProUGUI.");
    }

    static TextAlignmentOptions MapAlign(TextAnchor a)
    {
        switch (a)
        {
            case TextAnchor.UpperLeft: return TextAlignmentOptions.TopLeft;
            case TextAnchor.UpperCenter: return TextAlignmentOptions.Top;
            case TextAnchor.UpperRight: return TextAlignmentOptions.TopRight;
            case TextAnchor.MiddleLeft: return TextAlignmentOptions.Left;
            case TextAnchor.MiddleCenter: return TextAlignmentOptions.Center;
            case TextAnchor.MiddleRight: return TextAlignmentOptions.Right;
            case TextAnchor.LowerLeft: return TextAlignmentOptions.BottomLeft;
            case TextAnchor.LowerCenter: return TextAlignmentOptions.Bottom;
            case TextAnchor.LowerRight: return TextAlignmentOptions.BottomRight;
            default: return TextAlignmentOptions.Center;
        }
    }
}
#endif
