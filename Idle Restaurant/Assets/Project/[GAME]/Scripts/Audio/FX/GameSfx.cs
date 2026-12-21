using System;
using UnityEngine;

// Short sounds for what happens in the cafe, so the player hears it without looking: money coming in, a
// customer sitting down or leaving hungry, food flying, the chef getting splatted or slipping, a burger
// done, the cafe levelling up - and the kitchen itself: picking food up and putting it down, the knife on the
// board, the patty sizzling, a bun or patty ready (a bright ding) or burnt (a poof), a bin, the dishes. One AudioSource playing one-shots with a little pitch jitter so repeats
// don't grate. Silent while the sound is off (the speaker button, Audio.IsMusicOn).
// Lives on a scene object (<<<Controllers>>>/Sfx): gameplay calls GameSfx.Play(cue); cues that already
// have an event (order rated, customer protest, level up) are picked up here.
[RequireComponent(typeof(AudioSource))]
public class GameSfx : MonoBehaviour
{
    // Append new cues at the end: the scene stores them by index.
    public enum Cue { Coin, Tip, Seated, LeftHungry, CustomerThrow, ChefThrow, Splat, Slip, Bonk, BurgerDone, LevelUp, ArrowShot, ArrowHit,
        Pickup, PutDown, Chop, Ready, Burnt, Trash, Dish }

    [Serializable]
    private struct Sound
    {
        public Cue cue;
        public AudioClip[] clips;
        [Range(0f, 1f)] public float volume;
        public float pitch;
        public float pitchJitter;
    }

    [SerializeField] private Sound[] sounds = Array.Empty<Sound>();
    // A patty on a pan sizzles for as long as it is on the heat (any pan; the loop fades in and out).
    [SerializeField] private AudioClip sizzleLoop;
    [SerializeField, Range(0f, 1f)] private float sizzleVolume = 0.22f;

    private static readonly System.Collections.Generic.HashSet<UnityEngine.Object> sizzlers = new();
    private AudioSource sizzle;

    private static GameSfx instance;
    // A few voices: pitch is per source, so overlapping sounds each get their own.
    private AudioSource[] voices;
    private int nextVoice;
    private readonly float[] lastPlayed = new float[Enum.GetValues(typeof(Cue)).Length];

    // Every cue as it happens, sound on or off: the moments themselves, for whoever wants to react to them
    // (the camera experiment shakes on a few - Experiments/CameraAB).
    public static event Action<Cue> Played;

    public static void Play(Cue cue)
    {
        Played?.Invoke(cue);
        if (instance != null) instance.PlayCue(cue);
    }

    // A pan says whether it is frying right now.
    public static void Sizzle(UnityEngine.Object pan, bool on)
    {
        if (on) sizzlers.Add(pan); else sizzlers.Remove(pan);
    }

    // The fryer says whether its oil is bubbling (its own crackle, not the pan's sizzle).
    public static void Fry(UnityEngine.Object fryer, bool on)
    {
        if (on) friers.Add(fryer); else friers.Remove(fryer);
    }

    // The oven hums while a bun bakes in it (user, 2026-11-07: "a sound for the oven too - you make it, no files"):
    // made here at start-up (OvenHum), so it adds nothing to the download.
    public static void Bake(UnityEngine.Object oven, bool on)
    {
        if (on) bakers.Add(oven); else bakers.Remove(oven);
    }
    private const float BakeVolume = 0.08f;   // (0.14 was too loud - user, 2026-11-07)
    private static readonly System.Collections.Generic.HashSet<UnityEngine.Object> bakers = new();
    private AudioSource bake;

    // A soft wind outside on windy days and in storms (user, 2026-11-29: "a light wind sound for the right weather"):
    // follows CafeWeather (never on themed days - it reports no wind then). A recording, CC0 (OpenGameArt, "wind
    // whoosh loop" by SketchMan3, Resources/Sounds/Wind, see Graphics/Audio/CREDITS.txt).
    private AudioSource wind;
    // Measured in the browser (2026-11-29): music alone ~0.02 rms at the output; a sound needs well over that to be heard.
    // A third of the first levels (0.3 / 0.22 / 0.12 drowned the music - user, 2026-11-29): noise reads louder than its rms.
    private static float WindVolume => CafeWeather.Current switch
    {
        CafeWeather.Sky.Storm => 0.1f,
        _ when CafeWeather.Windy => 0.07f,
        CafeWeather.Sky.Rain or CafeWeather.Sky.Snow => 0.04f,
        _ => 0f,
    };

    // The fryer's crackle: a recording, CC0 (BigSoundBank, Graphics/Audio/CREDITS.txt). (A restaurant murmur that
    // grew with the seated customers was tried and taken out after the user heard it in a build, 2026-10-28.)
    private const float FryVolume = 0.2f;
    private static readonly System.Collections.Generic.HashSet<UnityEngine.Object> friers = new();
    private AudioSource fry;

    private void Awake()
    {
        instance = this;
        var first = GetComponent<AudioSource>();
        first.playOnAwake = false;
        voices = new AudioSource[4];
        voices[0] = first;
        for (int i = 1; i < voices.Length; i++)
        {
            var voice = gameObject.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.outputAudioMixerGroup = first.outputAudioMixerGroup;
            voice.spatialBlend = 0f;
            voice.volume = first.volume;
            voices[i] = voice;
        }
        for (int i = 0; i < lastPlayed.Length; i++) lastPlayed[i] = float.NegativeInfinity;
        dishes = Resources.LoadAll<AudioClip>("Sounds/Plate");
        var steps = Resources.LoadAll<AudioClip>("Sounds/Steps");
        woodSteps = System.Array.FindAll(steps, c => c.name.StartsWith("wood"));
        tileSteps = System.Array.FindAll(steps, c => c.name.StartsWith("tile"));
        // These imports have "Preload Audio Data" off: on the web a clip nothing has loaded plays silent (no step was
        // heard in the build, 2026-11-28; the sizzle had the same trap), so load them now.
        foreach (var clip in steps) if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
        foreach (var clip in dishes) if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
        stepVoice = gameObject.AddComponent<AudioSource>();
        stepVoice.playOnAwake = false;
        stepVoice.spatialBlend = 0f;
        stepVoice.outputAudioMixerGroup = first.outputAudioMixerGroup;

        friers.Clear();
        fry = Loop(Resources.Load<AudioClip>("Sounds/Fryer/fryer_loop"), first);
        bakers.Clear();
        bake = Loop(OvenHum(), first);
        wind = Loop(Resources.Load<AudioClip>("Sounds/Wind/wind_loop"), first);

        sizzlers.Clear();
        if (sizzleLoop != null)
        {
            sizzle = gameObject.AddComponent<AudioSource>();
            sizzle.clip = sizzleLoop;
            sizzle.loop = true;
            sizzle.playOnAwake = false;
            sizzle.volume = 0f;
            sizzle.spatialBlend = 0f;
            sizzle.outputAudioMixerGroup = first.outputAudioMixerGroup;
            // Its import has "Preload Audio Data" off, so nothing loads it until asked: ask now (Update waits
            // for it to be decoded before starting it - the build that only waited never heard it, 2026-10-17).
            if (sizzleLoop.loadState == AudioDataLoadState.Unloaded) sizzleLoop.LoadAudioData();
        }
    }

    // A warm electric oven: a 100 Hz mains hum with a few soft harmonics, the fan's airy rush (filtered noise) and a
    // slow swell, as a 4 s loop. Every tone completes whole cycles in the loop and the noise is cross-faded across the
    // seam, so it loops without a click. ~90k samples, computed once.
    private static AudioClip OvenHum()
    {
        const int Rate = 22050;
        const float Seconds = 4f, Seam = 0.25f;
        int n = (int)(Rate * Seconds), seam = (int)(Rate * Seam);
        var rng = new System.Random(7);
        var noise = new float[n + seam];
        float low = 0f, band = 0f;
        for (int i = 0; i < noise.Length; i++)
        {
            float white = (float)rng.NextDouble() * 2f - 1f;
            low += 0.08f * (white - low);            // fan rush: noise low-passed...
            band += 0.02f * (low - band);
            noise[i] = low - band;                    // ...and its rumble taken out
        }
        var data = new float[n];
        float peak = 1e-6f;
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / Rate;
            float rush = noise[i];
            if (i < seam) { float k = (float)i / seam; rush = noise[i] * k + noise[n + i] * (1f - k); }
            float hum = 0.55f * Mathf.Sin(2f * Mathf.PI * 100f * t) + 0.25f * Mathf.Sin(2f * Mathf.PI * 200f * t)
                      + 0.10f * Mathf.Sin(2f * Mathf.PI * 300f * t) + 0.05f * Mathf.Sin(2f * Mathf.PI * 50f * t);
            float swell = 1f + 0.08f * Mathf.Sin(2f * Mathf.PI * 0.5f * t);   // (0.5 Hz: two swells a loop)
            data[i] = (hum * 0.6f + rush * 2.2f) * swell;
            peak = Mathf.Max(peak, Mathf.Abs(data[i]));
        }
        for (int i = 0; i < n; i++) data[i] *= 0.8f / peak;
        var clip = AudioClip.Create("oven_hum", n, 1, Rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    // A looping source for a recorded loop, silent until asked for (Steer).
    private AudioSource Loop(AudioClip clip, AudioSource like)
    {
        if (clip == null) return null;
        var source = gameObject.AddComponent<AudioSource>();
        source.clip = clip;
        source.loop = true;
        source.playOnAwake = false;
        source.volume = 0f;
        source.spatialBlend = 0f;
        source.outputAudioMixerGroup = like.outputAudioMixerGroup;
        if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
        return source;
    }

    // Fades a loop towards a volume, starting it (once its data is in, at a random point) or stopping it at 0.
    private static void Steer(AudioSource source, float target, float speed)
    {
        if (source == null) return;
        source.volume = Mathf.MoveTowards(source.volume, target, Time.unscaledDeltaTime * speed);
        if (source.volume > 0f && !source.isPlaying)
        {
            var state = source.clip.loadState;
            if (state == AudioDataLoadState.Loaded) { source.time = UnityEngine.Random.Range(0f, source.clip.length); source.Play(); }
            else if (state == AudioDataLoadState.Unloaded) source.clip.LoadAudioData();
        }
        else if (source.volume <= 0f && source.isPlaying) source.Stop();
    }

    private void Update()
    {
        bool live = Audio.IsMusicOn && Time.timeScale > 0f && !LessonIntro.Playing;
        friers.RemoveWhere(x => x == null);
        Steer(fry, live && friers.Count > 0 ? FryVolume : 0f, FryVolume * 4f);
        bakers.RemoveWhere(x => x == null);
        Steer(bake, live && bakers.Count > 0 ? BakeVolume : 0f, BakeVolume * 4f);
        Steer(wind, live ? WindVolume : 0f, 0.05f);   // (a slow swell in and out)

        if (sizzle == null) return;
        sizzlers.RemoveWhere(x => x == null);
        // Paused (menus, the result card): the kitchen goes quiet too.
        float target = sizzlers.Count > 0 && Audio.IsMusicOn && Time.timeScale > 0f ? sizzleVolume : 0f;
        sizzle.volume = Mathf.MoveTowards(sizzle.volume, target, Time.unscaledDeltaTime * sizzleVolume * 4f);
        // (Not before the clip is decoded: on the web its length isn't known until then - "Trying to get length of
        // sound which is not loaded yet" in the console.)
        if (sizzle.volume > 0f && !sizzle.isPlaying)
        {
            var state = sizzle.clip.loadState;
            if (state == AudioDataLoadState.Loaded) { sizzle.time = UnityEngine.Random.Range(0f, sizzle.clip.length); sizzle.Play(); }
            else if (state == AudioDataLoadState.Unloaded) sizzle.clip.LoadAudioData();
        }
        else if (sizzle.volume <= 0f && sizzle.isPlaying) sizzle.Stop();
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    // Dishes (user, 2026-10-28: "plate sounds" - a clink made in code was turned down, real ones were asked for):
    // a light china clink when food goes onto a plate or a burger onto a customer's table. Recorded sounds, CC0
    // (Kenney's "Impact Sounds", Resources/Sounds/Plate, see Graphics/Audio/CREDITS.txt), one of five at random.
    private AudioClip[] dishes;
    private const float DishVolume = 0.26f;   // its peak about the put-down sound's (it rings longer)

    // Footsteps (user, 2026-11-28: "a sound on every step, wood where the customers are"): one per footfall of the chef
    // (PlayerAnimationController), on the kitchen's tiles or the dining room's wooden floor. Recorded footsteps, CC0
    // (OpenGameArt, Resources/Sounds/Steps, see Graphics/Audio/CREDITS.txt), picked by ear by the user (2026-11-29)
    // after Kenney's thumps and knocks and synthesized ticks ("like hitting glass or plastic") were all turned down.
    // Their own source: a step's pitch jitter must not bend a coin or a dish ringing on a shared voice.
    private AudioClip[] woodSteps, tileSteps;
    private AudioSource stepVoice;
    private Bounds kitchenFloor;
    private bool kitchenFloorKnown;
    private int lastStep = -1;
    private const float StepVolume = 1f;   // (0.45 played in the build - measured ~2x the music's level - and was still not heard, 2026-11-29)

    public static void Step(Vector3 at)
    {
        if (instance != null) instance.PlayStep(at);
    }

    private void PlayStep(Vector3 at)
    {
        if (!Audio.IsMusicOn || LessonIntro.Playing || Time.timeScale <= 0f) return;
        if (!kitchenFloorKnown)
        {
            // The kitchen is the tiled floor (the level's floor_kitchen pieces); everything round it is wooden.
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                if (r.name.StartsWith("floor_kitchen"))
                {
                    if (!kitchenFloorKnown) kitchenFloor = r.bounds; else kitchenFloor.Encapsulate(r.bounds);
                    kitchenFloorKnown = true;
                }
            if (!kitchenFloorKnown) return;
        }
        bool tile = at.x > kitchenFloor.min.x && at.x < kitchenFloor.max.x && at.z > kitchenFloor.min.z && at.z < kitchenFloor.max.z;
        var clips = tile ? tileSteps : woodSteps;
        if (clips == null || clips.Length == 0) return;
        // Never the same take twice running, and only a little pitch jitter (user, 2026-11-29: "steps one after another
        // make a pattern that doesn't sound nice" - +-8% and repeats made a lurching, limping rhythm).
        int take = UnityEngine.Random.Range(0, clips.Length - 1);
        if (take >= lastStep) take++;
        lastStep = take % clips.Length;
        stepVoice.pitch = 1f + UnityEngine.Random.Range(-0.03f, 0.03f);
        stepVoice.PlayOneShot(clips[lastStep], StepVolume);
    }

    // Named methods: these events are static and outlive a Replay.
    private void OnEnable()
    {
        EventManager.OnOrderRated.AddListener(OnOrderRated);
        EventManager.OnCustomerProtest.AddListener(OnProtest);
        EventManager.OnFoodHolded.AddListener(OnPickup);
        CafeProgress.LeveledUp += OnLevelUp;
    }

    private void OnDisable()
    {
        EventManager.OnOrderRated.RemoveListener(OnOrderRated);
        EventManager.OnCustomerProtest.RemoveListener(OnProtest);
        EventManager.OnFoodHolded.RemoveListener(OnPickup);
        CafeProgress.LeveledUp -= OnLevelUp;
    }

    private void OnOrderRated() => PlayCue(Cue.Coin);
    private void OnProtest() => PlayCue(Cue.LeftHungry);
    private void OnPickup() => PlayCue(Cue.Pickup);
    private void OnLevelUp(int level) => PlayCue(Cue.LevelUp);

    private void PlayCue(Cue cue)
    {
        if (!Audio.IsMusicOn || LessonIntro.Playing) return;   // (the titles are quiet: music only)
        // The same cue twice in one moment (two tips at once) plays once.
        float now = Time.unscaledTime;
        if (now - lastPlayed[(int)cue] < 0.06f) return;
        lastPlayed[(int)cue] = now;

        if (cue == Cue.Dish)
        {
            if (dishes == null || dishes.Length == 0) return;
            var dishVoice = voices[nextVoice];
            nextVoice = (nextVoice + 1) % voices.Length;
            dishVoice.pitch = 1f + UnityEngine.Random.Range(-0.05f, 0.05f);
            dishVoice.PlayOneShot(dishes[UnityEngine.Random.Range(0, dishes.Length)], DishVolume);
            return;
        }


        foreach (var sound in sounds)
        {
            if (sound.cue != cue || sound.clips == null || sound.clips.Length == 0) continue;
            var clip = sound.clips[UnityEngine.Random.Range(0, sound.clips.Length)];
            if (clip == null) return;
            var voice = voices[nextVoice];
            nextVoice = (nextVoice + 1) % voices.Length;
            voice.pitch = (sound.pitch > 0f ? sound.pitch : 1f) * (1f + UnityEngine.Random.Range(-sound.pitchJitter, sound.pitchJitter));
            voice.PlayOneShot(clip, sound.volume);
            return;
        }
    }
}
