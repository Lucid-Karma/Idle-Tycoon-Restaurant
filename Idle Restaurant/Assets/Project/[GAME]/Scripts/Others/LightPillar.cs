using UnityEngine;

// A column of warm light rising from the floor, with rings rippling out across it (user, 2026-11-09: "add light pillars
// - rings ripple out across the floor - at fitting places and times"). The chef spins in one when he cheers
// (ChefIdle). Bought things no longer drop into one (user, 2026-11-09: "ugly on the new item - the old pop was better"). Drawn with sprites made here (nothing added to the download), on unscaled time (the
// result screen pauses the game behind it). Cleans itself up.
public class LightPillar : MonoBehaviour
{
    private const float Rise = 0.25f, Fade = 0.5f, RingGap = 0.16f, RingLife = 0.9f;
    private const int Rings = 3;

    private SpriteRenderer glow, core;
    private readonly SpriteRenderer[] rings = new SpriteRenderer[Rings];
    private float age, life, ringsAt, radius, height;
    private Color tint;

    private static Sprite beam, ring;
    private static Material glowMaterial;   // additive (Resources/Fx/LightPillarAdd): light adds, it does not paint over

    // floor: where it stands; radius: how wide the thing is; ringsAfter: when the rings set off (the moment something
    // lands in it); seconds: how long it stays lit before fading.
    public static LightPillar Play(Vector3 floor, float radius, float ringsAfter = 0.2f, float seconds = 1.2f, float height = 5f)
    {
        var pillar = new GameObject("Light Pillar").AddComponent<LightPillar>();
        pillar.transform.position = floor + Vector3.up * 0.04f;
        pillar.radius = Mathf.Max(0.3f, radius);
        pillar.height = height;
        pillar.ringsAt = ringsAfter;
        pillar.life = seconds;
        pillar.tint = UITokens.Colors.Yellow;
        pillar.Build();
        return pillar;
    }

    // Goes out now (what it lit up for was cut short): it fades as it would at the end.
    public void End() => life = Mathf.Min(life, age);

    private void Build()
    {
        age = 0f;
        glow = Sprite(transform, Beam(), tint, 10);
        core = Sprite(transform, Beam(), UITokens.Colors.WarmWhite, 11);
        if (glowMaterial == null) glowMaterial = Resources.Load<Material>("Fx/LightPillarAdd");
        if (glowMaterial != null) glow.sharedMaterial = core.sharedMaterial = glowMaterial;
        for (int i = 0; i < Rings; i++)
        {
            rings[i] = Sprite(transform, RingSprite(), tint, 9);
            rings[i].transform.localRotation = Quaternion.Euler(90f, 0f, 0f);   // flat on the floor
            rings[i].enabled = false;
        }
        Update();
    }

    private static SpriteRenderer Sprite(Transform parent, Sprite sprite, Color color, int order)
    {
        var s = new GameObject("Light").AddComponent<SpriteRenderer>();
        s.transform.SetParent(parent, false);
        s.sprite = sprite;
        s.color = color;
        s.sortingOrder = order;
        s.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        s.receiveShadows = false;
        return s;
    }

    private void Update()
    {
        age += Mathf.Min(Time.unscaledDeltaTime, 1f / 30f);   // (a hitch never skips it)
        float t = age;
        float lastRing = ringsAt + (Rings - 1) * RingGap + RingLife;
        if (t > Mathf.Max(life + Fade, lastRing)) { Destroy(gameObject); return; }

        // The beam: rises out of the floor, stands, fades; turned to face the camera (it is a flat picture of a column).
        var cam = Camera.main;
        if (cam != null)
        {
            var facing = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
            if (facing.sqrMagnitude > 1e-4f) glow.transform.rotation = core.transform.rotation = Quaternion.LookRotation(facing);
        }
        float up = Ease(Mathf.Clamp01(t / Rise));
        float alpha = 1f - Mathf.Clamp01((t - life) / Fade);
        float unit = beam.bounds.size.y, across = beam.bounds.size.x;
        glow.transform.localScale = new Vector3(Mathf.Min(radius, 0.9f) * 2f / across, height * up / unit, 1f);
        core.transform.localScale = new Vector3(Mathf.Min(radius, 0.9f) * 0.75f / across, height * 0.85f * up / unit, 1f);
        glow.transform.localPosition = Vector3.up * height * up * 0.5f;
        core.transform.localPosition = Vector3.up * height * 0.85f * up * 0.5f;
        glow.color = WithAlpha(tint, 0.8f * alpha);
        core.color = WithAlpha(UITokens.Colors.WarmWhite, 0.95f * alpha);

        // The rings: one after another, from the foot of the beam out across the floor.
        float ringUnit = ring.bounds.size.x;
        for (int i = 0; i < Rings; i++)
        {
            float k = (t - ringsAt - i * RingGap) / RingLife;
            bool on = k > 0f && k < 1f;
            rings[i].enabled = on;
            if (!on) continue;
            float width = radius * 2f * Mathf.Lerp(0.7f, 2.6f, Ease(k));
            rings[i].transform.localScale = Vector3.one * (width / ringUnit);
            rings[i].color = WithAlpha(i == 0 ? UITokens.Colors.WarmWhite : tint, (1f - k) * 0.9f);
        }
    }

    private static float Ease(float k) => 1f - (1f - k) * (1f - k) * (1f - k);

    private static Color WithAlpha(Color c, float a) { c.a = a; return c; }

    // White, soft at the sides, brightest at the foot and fading out towards the top.
    private static Sprite Beam()
    {
        if (beam != null) return beam;
        const int w = 32, h = 128;
        var pixels = new Color32[w * h];
        for (int j = 0; j < h; j++)
            for (int i = 0; i < w; i++)
            {
                float x = (i + 0.5f) / w * 2f - 1f, v = (j + 0.5f) / h;
                float side = Mathf.Clamp01(1f - Mathf.Pow(Mathf.Abs(x), 2.5f));
                float a = side * Mathf.Pow(1f - v, 0.7f) * Mathf.Clamp01(v * 10f);
                pixels[j * w + i] = new Color(1f, 1f, 1f, a);
            }
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        return beam = UnityEngine.Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
    }

    // A soft ring, thicker than the tap queue's (it is seen spreading over the floor).
    private static Sprite RingSprite()
    {
        if (ring != null) return ring;
        const int n = 128;
        var pixels = new Color32[n * n];
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                float dx = (i + 0.5f) / n * 2f - 1f, dy = (j + 0.5f) / n * 2f - 1f;
                float d = Mathf.Abs(Mathf.Sqrt(dx * dx + dy * dy) - 0.82f);
                pixels[j * n + i] = new Color(1f, 1f, 1f, Mathf.Clamp01(1f - d / 0.14f));
            }
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        return ring = UnityEngine.Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
    }
}
