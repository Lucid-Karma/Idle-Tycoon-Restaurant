using System.Collections;
using UnityEngine;

// The chef is never just frozen (user, 2026-11-04: "life in the quiet moments"): left standing with nothing to do for a
// while, he does a little flourish - with empty hands a happy twirl, with things in his hands a juggle (they go up a
// little and come back down into his hands: CarryStack.Scatter, a small one). Once per idle spell, and then not
// again for a good while. Not in the first lesson. Added by PlayerFSM at runtime.
public class ChefIdle : MonoBehaviour
{
    private const float After = 7f, Again = 18f;
    private PlayerFSM chef;
    private CarryStack stack;
    private float idleSince = -1f, lastFlourish = -100f;
    private bool done;

    private void Start()
    {
        chef = GetComponent<PlayerFSM>();
        stack = GetComponent<CarryStack>();
        FindModel();   // (at rest now: every turn ends in this pose)
    }

    private void OnEnable()
    {
        EventManager.OnLevelFinish.AddListener(OnShiftEnd);
        CafeShop.BigArrived += OnBigArrival;
    }

    private void OnDisable()
    {
        EventManager.OnLevelFinish.RemoveListener(OnShiftEnd);
        CafeShop.BigArrived -= OnBigArrival;
    }

    // He jumps up and spins twice in a column of light, throwing out sparkles (user, 2026-11-09: "the player could rise
    // where he stands and spin, scattering lights"). Only at the end of a shift, once, and when something big he
    // bought (a table, a station) appears while his hands are empty (user, same day: it went off again and again at
    // the end of the first level - every cheer sound set it off - "once at the end of a level at most").
    private bool celebrating;

    private void OnShiftEnd() => Celebrate(needEmptyHands: false);

    private void OnBigArrival() => Celebrate(needEmptyHands: true);

    private void Celebrate(bool needEmptyHands)
    {
        if (celebrating || Tutorial.Running || LessonIntro.Playing || chef == null) return;
        if (needEmptyHands && chef.Carried.Count > 0) return;
        StartCoroutine(Celebrating());
    }

    // The model's own pose, taken once: a turn always ends there (two overlapping cheers each took the other's
    // half-turned pose as theirs, and he walked on backwards - user, 2026-11-09).
    private Transform model;
    private Quaternion modelRot;
    private Vector3 modelPos;

    private bool FindModel()
    {
        if (model != null) return true;
        var body = chef != null ? chef.GetComponentInChildren<Animator>() : null;
        if (body == null || body.transform == transform) return false;
        model = body.transform;
        modelRot = model.localRotation;
        modelPos = model.localPosition;
        return true;
    }

    private bool FreeToCheer => chef.Idle && !chef.IsStunned;

    // Unscaled: the break card pauses the game behind it.
    private IEnumerator Celebrating()
    {
        if (!FindModel()) yield break;
        celebrating = true;
        // Only with his hands free to do it: busy (at the bin, on his way somewhere) he gets a few seconds to finish,
        // or there is no cheer at all - never the light without the spin (user, 2026-11-10: the light came on while he
        // was throwing something in the bin, and he did not spin).
        for (float wait = 0f; !FreeToCheer; wait += Time.unscaledDeltaTime)
        {
            if (wait > 4f) { celebrating = false; yield break; }
            yield return null;
        }
        var light = LightPillar.Play(chef.transform.position, 0.7f, ringsAfter: 0.05f, seconds: 1.3f);
        const float seconds = 1.1f;
        float burstAt = 0.45f;
        for (float t = 0f; t < 1f; t += Mathf.Min(Time.unscaledDeltaTime, 1f / 30f) / seconds)   // (a hitch never skips it)
        {
            if (!FreeToCheer) { light.End(); break; }   // sent off somewhere: it ends at once, light and all
            float k = t * t * (3f - 2f * t);
            model.localRotation = modelRot * Quaternion.Euler(0f, 720f * k, 0f);
            model.localPosition = modelPos + Vector3.up * (0.55f * Mathf.Sin(Mathf.PI * t));
            if (t >= burstAt) { burstAt = 2f; KitchenFx.BurgerDone(chef.transform.position + Vector3.up * 1.2f); }
            yield return null;
        }
        model.localRotation = modelRot;
        model.localPosition = modelPos;
        celebrating = false;
    }

    private void Update()
    {
        bool idle = chef != null && chef.Idle && !chef.IsStunned && !chef.Steering && Time.timeScale > 0f && !Tutorial.Running
                    && (stack == null || !stack.Scattering);
        if (!idle) { idleSince = -1f; done = false; return; }
        if (idleSince < 0f) idleSince = Time.time;
        if (done || Time.time - idleSince < After || Time.time - lastFlourish < Again) return;
        done = true;
        lastFlourish = Time.time;
        if (chef.Carried.Count > 0 && stack != null) stack.Scatter(0.75f, height: 0.7f, spread: 0.12f);
        else StartCoroutine(Twirl());
    }

    // A full turn on the spot with a little hop.
    private IEnumerator Twirl()
    {
        if (celebrating || !FindModel()) yield break;
        var rest = modelRot;
        TapJuice.Hop(model, 0.25f);
        for (float t = 0f; t < 1f; t += Time.deltaTime / 0.6f)
        {
            if (!chef.Idle) break;   // he was asked to do something: the turn ends at once
            float k = t * t * (3f - 2f * t);
            model.localRotation = rest * Quaternion.Euler(0f, 360f * k, 0f);
            yield return null;
        }
        model.localRotation = rest;
    }
}
