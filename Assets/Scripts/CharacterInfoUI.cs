using UnityEngine;
using UnityEngine.UI;
using System.Text;

// Character detail panel: level, XP progress, achievements list.
// Reads from the offline JSON profile every time it opens.
public class CharacterInfoUI : MonoBehaviour
{
    public Text nameText;
    public Text levelText;
    public Text xpText;
    public RectTransform xpFill; // anchored 0..parent width by xp fraction
    public Text achievementsText;

    void OnEnable()
    {
        var p = ProfileManager.Profile;
        if (nameText != null) nameText.text = p.playerName;
        if (levelText != null) levelText.text = "LEVEL " + p.level;
        if (xpText != null) xpText.text = p.xp + " / " + p.xpToNext + " XP";
        if (xpFill != null)
        {
            float frac = Mathf.Clamp01((float)p.xp / p.xpToNext);
            xpFill.anchorMax = new Vector2(frac, 1f);
            xpFill.offsetMin = Vector2.zero;
            xpFill.offsetMax = Vector2.zero;
        }
        if (achievementsText != null)
        {
            StringBuilder sb = new StringBuilder();
            foreach (string a in p.achievements)
                sb.Append("★  ").Append(a).Append('\n');
            achievementsText.text = sb.Length > 0 ? sb.ToString() : "No achievements yet.";
        }
    }
}
