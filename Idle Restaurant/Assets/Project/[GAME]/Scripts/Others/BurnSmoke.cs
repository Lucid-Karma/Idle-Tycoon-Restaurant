using System.Collections.Generic;
using UnityEngine;

// Smoke when a bun or a patty burns: a grey puff the moment it happens, then a thin wisp rising from it for as
// long as the burnt thing is still on the stove or in the chef's hands (it stops once it is binned, stacked or
// served), so a burnt patty on a pan across the kitchen is visible at a glance, not only on its timer.
// Lives on <<<Controllers>>>/BurnSmoke (step 7 makes its URP particle material); gameplay calls
// BurnSmoke.On(food). The particle systems are built here in code and reused. The smoke starts a little in
// front of the food (toward the camera) and drifts that way as it rises: started on the food it was inside
// the range hood over the pan and inside the oven's box, and nobody saw it.
// Steam (user, 2026-12-04: "effects that show how hot the food is"): thin white wisps over food on the heat while it
// cooks, and once it is done for HotSeconds more wherever it goes - the chef's hands, a plate, inside a burger, Mochi's
// tray - until it reaches a customer or burns (then the smoke takes over). Same particles as the smoke, white and fainter.
public class BurnSmoke : MonoBehaviour
{
    [SerializeField] private Material particleMaterial;   // URP particle material with a soft round blob (step 7)
    // The other kitchen effects (KitchenFx) are hard-edged, not smoke: the food fight's splash material
    // (Hyper Casual FX Circles_AB) with these textures - a four-point sparkle, a disc, a sheet of 2x2 rings.
    [SerializeField] private Material crispMaterial;
    [SerializeField] private Texture2D sparkleTexture, discTexture, ringsTexture;

    private static BurnSmoke instance;

    private ParticleSystem puff;
    private readonly List<(ParticleSystem wisp, EdibleBase food)> wisps = new();
    private readonly List<(ParticleSystem wisp, EdibleBase food)> steams = new();
    private readonly Dictionary<EdibleBase, float> doneAt = new();
    private const float HotSeconds = 30f;
    private static readonly Color SteamWhite = new(1f, 1f, 1f, 1f);

    // Charcoal where it comes off the food, lightening to a pale grey as it thins: all dark, it read as a
    // stain on the floor rather than smoke in the air.
    private static readonly Color Smoke = new(0.36f, 0.33f, 0.35f, 1f);
    private static readonly Color SmokeFaded = new(0.86f, 0.84f, 0.86f, 1f);
    private const float InFront = 0.55f, InOven = 1.1f, Above = 0.2f;
    private Vector3 towardViewer;

    public static void On(EdibleBase food)
    {
        if (instance != null && food != null) instance.Burnt(food);
    }

    public static void Steam(EdibleBase food)
    {
        if (instance == null || food == null || food.Preparation == Prep.Burnt) return;
        if (instance.steams.Exists(s => s.food == food)) return;
        var i = instance.steams.FindIndex(s => s.food == null);
        var wisp = i >= 0 ? instance.steams[i].wisp : instance.Build("Steam", burst: false, steam: true);
        if (i >= 0) instance.steams[i] = (wisp, food); else instance.steams.Add((wisp, food));
        wisp.transform.position = instance.SteamOrigin(food);
        wisp.Play();
    }

    // Steam rises straight off the food's top (user, 2026-12-08: "only from on top of it"), not from in front of it
    // like the smoke - except out of the oven's door, where a bun's top is inside the box.
    private Vector3 SteamOrigin(EdibleBase food) =>
        food.GetComponentInParent<Oven>() != null ? Origin(food) : TopOf(food) + Vector3.up * 0.05f;

    // Where an effect on this food shows best: over it, a little toward the camera (out of the oven's door).
    public static Vector3 InFrontOf(EdibleBase food) => instance != null ? instance.Origin(food) : TopOf(food);

    private void Awake()
    {
        instance = this;
        var cam = Camera.main;
        towardViewer = cam != null ? Vector3.ProjectOnPlane(-cam.transform.forward, Vector3.up).normalized : Vector3.back;
        puff = Build("Puff", burst: true);
        KitchenFx.Create(gameObject, crispMaterial, sparkleTexture, discTexture, ringsTexture);
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    private void Burnt(EdibleBase food)
    {
        puff.transform.position = Origin(food);
        puff.Emit(20);

        var (wisp, _) = wisps.Find(w => w.food == null);
        if (wisp == null)
        {
            wisp = Build("Wisp", burst: false);
            wisps.Add((wisp, food));
        }
        else
        {
            wisps[wisps.FindIndex(w => w.wisp == wisp)] = (wisp, food);
        }
        wisp.transform.position = Origin(food);
        wisp.Play();
    }

    private void LateUpdate()
    {
        for (int i = 0; i < steams.Count; i++)
        {
            var (wisp, food) = steams[i];
            if (food == null) continue;
            if (StillSteaming(food))
            {
                wisp.transform.position = SteamOrigin(food);
                continue;
            }
            wisp.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            doneAt.Remove(food);
            steams[i] = (wisp, null);
        }
        for (int i = 0; i < wisps.Count; i++)
        {
            var (wisp, food) = wisps[i];
            if (food == null) continue;
            if (StillSmoking(food))
            {
                wisp.transform.position = Origin(food);
                continue;
            }
            wisp.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            wisps[i] = (wisp, null);
        }
    }

    // Hot: raw on the heat (cooking), done less than HotSeconds ago, or on the warming cart - and not yet with a customer.
    private bool StillSteaming(EdibleBase food)
    {
        if (!food.gameObject.activeInHierarchy || food.Preparation == Prep.Burnt || food.GetComponentInParent<NpcFsm>() != null) return false;
        if (food.Preparation == Prep.Raw) return food.Placeable is CookingBase;
        if (food.Placeable is WarmSlot) return true;   // kept warm on the cart
        if (!doneAt.TryGetValue(food, out float at)) doneAt[food] = at = Time.time;
        return Time.time - at < HotSeconds;
    }

    // Still burnt and loose: on the stove or carried. Not once it is part of a burger or has been binned.
    private static bool StillSmoking(EdibleBase food) =>
        food.gameObject.activeInHierarchy && food.Preparation == Prep.Burnt
        && food.GetComponentInParent<Plate>() == null && food.GetComponentInParent<Hamburger>() == null
        && food.GetComponentInParent<NpcFsm>() == null;

    // A bun in the oven is deep inside the oven's box: its smoke comes out of the open door, further forward.
    private Vector3 Origin(EdibleBase food) =>
        TopOf(food) + towardViewer * (food.GetComponentInParent<Oven>() != null ? InOven : InFront) + Vector3.up * Above;

    private static Vector3 TopOf(EdibleBase food)
    {
        var renderers = food.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return food.transform.position + Vector3.up * 0.2f;
        var bounds = renderers[0].bounds;
        foreach (var r in renderers) bounds.Encapsulate(r.bounds);
        return new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
    }

    private ParticleSystem Build(string name, bool burst, bool steam = false)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.playOnAwake = false;
        main.loop = !burst;
        main.duration = 1f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = burst ? new ParticleSystem.MinMaxCurve(0.9f, 1.4f) : new ParticleSystem.MinMaxCurve(1.4f, 2f);
        main.startSpeed = burst ? new ParticleSystem.MinMaxCurve(0.5f, 1.0f) : new ParticleSystem.MinMaxCurve(0.35f, 0.6f);
        main.startSize = burst ? new ParticleSystem.MinMaxCurve(0.7f, 1.1f) : new ParticleSystem.MinMaxCurve(0.42f, 0.62f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = Color.white;   // the colour comes from colorOverLifetime
        main.gravityModifier = burst ? -0.05f : -0.02f;
        main.maxParticles = burst ? 40 : 30;
        if (steam)
        {
            // Clean and light, not smoke (user, 2026-12-08: "the hot steam and the burnt smoke look the same"): a few thin
            // pure-white wisps, faint, rising straight up and fading fast - no drift, no thick billow.
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 1f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 0.85f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.2f, 0.3f);
            main.gravityModifier = -0.05f;
            main.maxParticles = 8;
        }

        var emission = ps.emission;
        emission.enabled = !burst;
        emission.rateOverTime = steam ? 3.2f : 6.5f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = burst ? 50f : 10f;
        shape.radius = burst ? 0.18f : steam ? 0.12f : 0.08f;
        if (steam) shape.angle = 4f;
        shape.rotation = new Vector3(-90f, 0f, 0f);   // the cone points up

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, steam ? AnimationCurve.EaseInOut(0f, 0.7f, 1f, 1.7f)
                                                          : AnimationCurve.EaseInOut(0f, 0.6f, 1f, burst ? 2.2f : 2.6f));

        var color = ps.colorOverLifetime;
        color.enabled = true;
        var gradient = new Gradient();
        if (steam)
            gradient.SetKeys(
                new[] { new GradientColorKey(SteamWhite, 0f), new GradientColorKey(SteamWhite, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.5f, 0.2f), new GradientAlphaKey(0.22f, 0.6f), new GradientAlphaKey(0f, 1f) });
        else
            gradient.SetKeys(
                new[] { new GradientColorKey(Smoke, 0f), new GradientColorKey(SmokeFaded, 0.7f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(burst ? 0.95f : 0.9f, 0.1f), new GradientAlphaKey(burst ? 0.6f : 0.55f, 0.55f), new GradientAlphaKey(0f, 1f) });
        color.color = gradient;

        var velocity = ps.velocityOverLifetime;   // a slow drift, so it curls instead of rising like a column
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.World;
        var drift = towardViewer * (burst ? 0.7f : steam ? 0f : 0.45f);
        float sway = steam ? 0.05f : 0.15f;
        velocity.x = new ParticleSystem.MinMaxCurve(drift.x - sway, drift.x + sway);
        velocity.y = new ParticleSystem.MinMaxCurve(0.05f, 0.2f);
        velocity.z = new ParticleSystem.MinMaxCurve(drift.z - sway, drift.z + sway);

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = particleMaterial;
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return ps;
    }
}
