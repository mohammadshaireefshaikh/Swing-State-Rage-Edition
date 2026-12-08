using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// One look for every code-built button: visible hover, press and keyboard /
// gamepad focus states, plus a small press-scale. Unity's default ColorBlock
// changes hover by 4%, which nobody can see.
//
// Motion recipe (same as GameFlow): SmoothStep easing, unscaled time (the
// pause menu holds timeScale at 0). Short tier for UI = 0.12s tint, 0.08s
// press. Reduced motion turns the scale off; the colour change stays, so
// feedback never disappears.
public static class UiStyle
{
    // One palette for the whole game (from ui-ux-pro-max: casual arcade game,
    // "cheerful + reward gold"). Use these instead of raw colours.
    public static readonly Color Gold    = Hex(0xF59E0B); // primary action / reward
    public static readonly Color Go      = Hex(0x16A34A); // accept, ready, invite
    public static readonly Color Info    = Hex(0x2563EB); // secondary action
    public static readonly Color Fun     = Hex(0x8B5CF6); // paint / cosmetic
    public static readonly Color Danger  = Hex(0xDC2626); // remove, quit
    public static readonly Color Neutral = Hex(0x475569); // decline, cancel, back
    public static readonly Color Panel   = new Color(0.06f, 0.07f, 0.11f, 0.94f);
    public static readonly Color TextDim = Hex(0xCBD5E1);

    static Color Hex(int h) => new Color(((h >> 16) & 255) / 255f, ((h >> 8) & 255) / 255f, (h & 255) / 255f);

    // Gives every button under root (scene-authored ones too) the same states,
    // press feedback and a soft drop shadow. Safe to call more than once.
    public static void ApplyAll(Component root)
    {
        foreach (var btn in root.GetComponentsInChildren<Button>(true))
        {
            if (btn.GetComponent<PressScale>() != null) continue;
            var img = btn.targetGraphic as Image;
            if (img == null) continue;
            Apply(btn, img, img.color);
        }
    }

    // Resting tint. The image is drawn brighter by 1/Rest so the button looks
    // exactly the colour the caller asked for, and hover can then go brighter.
    const float Rest = 0.86f;

    public static Color Base(Color c)
    {
        return new Color(Mathf.Min(1f, c.r / Rest), Mathf.Min(1f, c.g / Rest), Mathf.Min(1f, c.b / Rest), c.a);
    }

    public static void Apply(Button btn, Image img, Color colour)
    {
        img.color = Base(colour);
        var cb = btn.colors;
        cb.normalColor = new Color(Rest, Rest, Rest, 1f);
        cb.highlightedColor = Color.white;
        cb.selectedColor = Color.white;                   // keyboard / gamepad focus
        cb.pressedColor = new Color(0.68f, 0.68f, 0.68f, 1f);
        cb.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.5f);
        cb.colorMultiplier = 1f;
        cb.fadeDuration = 0.12f;
        btn.colors = cb;
        btn.transition = Selectable.Transition.ColorTint;
        if (btn.GetComponent<PressScale>() == null) btn.gameObject.AddComponent<PressScale>();
        if (btn.GetComponent<Shadow>() == null)
        {
            var s = btn.gameObject.AddComponent<Shadow>(); // depth without blur cost
            s.effectColor = new Color(0f, 0f, 0f, 0.35f);
            s.effectDistance = new Vector2(0f, -3f);
        }
    }
}

// Squeezes a button slightly while it is held: tactile feedback for taps on
// touch screens, where hover does not exist.
public class PressScale : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
{
    const float Pressed = 0.96f, Seconds = 0.08f;
    Coroutine anim;

    public void OnPointerDown(PointerEventData e) { To(Pressed); var s = GetComponent<Selectable>(); if (s == null || s.IsInteractable()) Juice.Sfx("click", 1f, 0.5f); }
    public void OnPointerUp(PointerEventData e) { To(1f); }
    public void OnPointerExit(PointerEventData e) { To(1f); }

    void OnDisable() { transform.localScale = Vector3.one; anim = null; }

    void To(float target)
    {
        var sel = GetComponent<Selectable>();
        if (sel != null && !sel.IsInteractable()) target = 1f;
        if (ProfileManager.Profile.reducedMotion || !isActiveAndEnabled)
        {
            transform.localScale = Vector3.one; // colour tint still gives feedback
            return;
        }
        if (anim != null) StopCoroutine(anim);
        anim = StartCoroutine(Run(target));
    }

    IEnumerator Run(float target)
    {
        float from = transform.localScale.x;
        for (float t = 0f; t < Seconds; t += Time.unscaledDeltaTime)
        {
            transform.localScale = Vector3.one * Mathf.Lerp(from, target, Mathf.SmoothStep(0f, 1f, t / Seconds));
            yield return null;
        }
        transform.localScale = Vector3.one * target;
        anim = null;
    }
}
