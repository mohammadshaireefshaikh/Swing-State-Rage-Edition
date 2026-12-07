using UnityEngine;

// Day -> dusk -> night -> dawn cycle driven by how high the player has climbed.
// Everything (sun angle, sky tint, fog, ambient) is derived from one phase
// value so the pieces can never drift out of sync.
public class AtmosphereController : MonoBehaviour
{
    public Transform player;
    public Light sun;

    [Header("Cycle")]
    [Tooltip("World height the player climbs for one full day/night cycle.")]
    public float heightPerCycle = 260f;
    [Tooltip("0 = midnight, 0.25 = sunrise, 0.5 = noon, 0.75 = sunset.")]
    [Range(0f, 1f)] public float startPhase = 0.42f;

    [Header("Palette")]
    public Color nightColor = new Color(0.05f, 0.07f, 0.16f);
    public Color duskColor = new Color(0.95f, 0.45f, 0.22f);
    public Color dayColor = new Color(0.72f, 0.80f, 0.95f);

    [Header("Fog")]
    public float fogDensityDay = 0.009f;
    public float fogDensityNight = 0.020f;

    [Header("Sun")]
    public float sunIntensityDay = 1.35f;
    public float sunIntensityNight = 0.12f;

    [Header("Sky")]
    public float skyExposureDay = 1.15f;
    public float skyExposureNight = 0.28f;

    Material skyInstance;

    void Start()
    {
        if (player == null)
        {
            var w = Object.FindFirstObjectByType<WebShooterController>();
            if (w != null) player = w.transform;
        }
        if (sun == null)
        {
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional) { sun = l; break; }
        }

        // Work on a runtime copy so the skybox asset on disk is never modified.
        if (RenderSettings.skybox != null)
        {
            skyInstance = new Material(RenderSettings.skybox);
            RenderSettings.skybox = skyInstance;
        }
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
    }

    void Update()
    {
        // Co-op: the scene's offline player is destroyed and the real (local)
        // one spawns later, so look it up whenever it is missing.
        if (player == null)
        {
            var w = Object.FindFirstObjectByType<WebShooterController>();
            if (w != null) player = w.transform;
        }
        float h = player != null ? player.position.y : 0f;
        float phase = Mathf.Repeat(startPhase + h / Mathf.Max(1f, heightPerCycle), 1f);

        // 0 at midnight, 1 at noon.
        float daylight = 0.5f - 0.5f * Mathf.Cos(phase * Mathf.PI * 2f);
        // Peaks at the two horizon crossings (sunrise / sunset).
        float dusk = 1f - Mathf.Abs(daylight - 0.5f) * 2f;

        Color tint = Color.Lerp(nightColor, dayColor, daylight);
        tint = Color.Lerp(tint, duskColor, dusk * 0.75f);

        RenderSettings.fogColor = tint;
        RenderSettings.fogDensity = Mathf.Lerp(fogDensityNight, fogDensityDay, daylight);
        RenderSettings.ambientIntensity = Mathf.Lerp(0.25f, 1f, daylight);

        if (sun != null)
        {
            // Sweep the sun across the sky: below the horizon at night.
            sun.transform.rotation = Quaternion.Euler(phase * 360f - 90f, -35f, 0f);
            sun.color = Color.Lerp(new Color(0.6f, 0.7f, 1f), Color.Lerp(duskColor, Color.white, 0.4f), daylight);
            sun.intensity = Mathf.Lerp(sunIntensityNight, sunIntensityDay, daylight);
        }

        if (skyInstance != null)
        {
            if (skyInstance.HasProperty("_Tint")) skyInstance.SetColor("_Tint", tint);
            if (skyInstance.HasProperty("_Exposure"))
                skyInstance.SetFloat("_Exposure", Mathf.Lerp(skyExposureNight, skyExposureDay, daylight));
        }
    }
}
