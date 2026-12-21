using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// The cafe's sky follows the player's (user, 2026-11-27: "except on themed days, rain or snow and wind by the weather
// where the player is, small touches for each; day and night by the time of day - it can slowly become night; and
// show the ground under the floor, like a diorama, not just the restaurant's floor").
//   - The ground: one block of earth under the whole floor, warm brown shading darker downwards (four layered blocks
//     and little stones were tried first and looked patchy), so the cafe reads as a little 3D island. Always there.
//   - Day and night: from the player's own clock, blended smoothly (dawn, day, golden evening, blue hour, night),
//     re-read every 20 s. Fireflies on clear nights.
//   - Weather: the browser's time zone ("Europe/Istanbul") picks a big city in it - never the player's own position -
//     and our Worker (Tools/weather-worker) asks MET Norway for that city's weather (they need an identifying
//     User-Agent a browser cannot send). Kept 3 hours. Rain (streaks + splashes on the floor, a cool grade), storm
//     (heavier rain + lightning), snow, fog (drifting mist bands and a haze on the floor, soft grade), clouds (a duller grade), wind (leaves and gust lines blowing
//     across, rain and snow slanted). Customers mention it (CafeChatter.Weather). Weather data: MET Norway, CC BY 4.0.
// Not on themed days (SeasonalDecor.Current: Halloween, winter, Valentine bring their own sky).
// Everything is made in code (cube meshes, painted particle textures): nothing is added to the download.
// Try: ?weather=rain / storm / snow / fog / cloudy / wind / clear, ?hour=22.
public static class CafeWeather
{
    public enum Sky { Clear, Cloudy, Rain, Storm, Snow, Fog }

    public static Sky Current { get; private set; } = Sky.Clear;
    public static bool Windy { get; private set; }
    public static bool Night => runner != null && runner.night > 0.6f;

    // The Worker that asks MET Norway (deployed with `npx wrangler deploy` in Tools/weather-worker).
    public static string Api = "https://chibi-weather.beyzaalways.workers.dev/";
    private const string CacheKey = "Cafe.Weather", CacheAtKey = "Cafe.WeatherAt";
    private const int CacheSeconds = 3 * 3600;

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] private static extern string ChibiTimeZone();
    [DllImport("__Internal")] private static extern int ChibiLocalMinutes();
#else
    private static string ChibiTimeZone() => "Europe/Istanbul";
    private static int ChibiLocalMinutes() { var n = System.DateTime.Now; return n.Hour * 60 + n.Minute; }
#endif

    private static Runner runner;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Hook()
    {
        SceneManager.sceneLoaded -= OnLoaded;
        SceneManager.sceneLoaded += OnLoaded;
        Build();
    }

    private static void OnLoaded(Scene scene, LoadSceneMode mode) => Build();

    private static void Build()
    {
        var level = GameObject.Find("Level");
        var cam = Camera.main;
        if (level == null || cam == null || runner != null) return;
        var go = new GameObject("Cafe Weather");
        runner = go.AddComponent<Runner>();
        runner.Setup(level, cam);
    }

    // A line for a waiting customer about the weather or the late hour, now and then (CafeChatter).
    public static string ChatLine()
    {
        if (runner == null || !runner.Live) return null;
        string[] lines = Current switch
        {
            Sky.Rain => new[] { "Nice and dry in here!", "Raining cats and dogs!", "Forgot my umbrella..." },
            Sky.Storm => new[] { "Did you hear that thunder?!", "Safe and cozy in here~" },
            Sky.Snow => new[] { "Brr! Snowy out there!", "Warm burger, cold day!" },
            Sky.Fog => new[] { "Couldn't see the street!", "So foggy today..." },
            _ => null,
        };
        if (lines == null && Windy) lines = new[] { "So windy today!", "My hat nearly flew off!" };
        if (lines == null && Night) lines = new[] { "Late-night burgers!", "Open this late? Yay!" };
        return lines != null ? lines[Random.Range(0, lines.Length)] : null;
    }

    // Tests in the editor (no address bar): CafeWeather.Test("weather=rain&hour=22").
    private static string testQuery = "";
    public static void Test(string query)
    {
        testQuery = "?" + (query ?? "").ToLowerInvariant();
        if (runner != null) Object.Destroy(runner.gameObject);
        runner = null;
        Build();
    }

    private static string Url(string key)
    {
        var url = (Application.absoluteURL ?? "").ToLowerInvariant() + testQuery;
        int at = url.IndexOf(key + "=");
        if (at < 0) return null;
        int end = url.IndexOfAny(new[] { '&', '#' }, at);
        return url.Substring(at + key.Length + 1, (end < 0 ? url.Length : end) - at - key.Length - 1);
    }

    // MET Norway's symbol ("lightrainshowers_day", "heavysnow", "fog"...) and wind (m/s) to our sky.
    private static void Read(string symbol, float wind)
    {
        symbol = (symbol ?? "").ToLowerInvariant();
        Current = symbol.Contains("thunder") || symbol.Contains("storm") ? Sky.Storm
            : symbol.Contains("snow") || symbol.Contains("sleet") ? Sky.Snow
            : symbol.Contains("rain") ? Sky.Rain
            : symbol.Contains("fog") ? Sky.Fog
            : symbol.Contains("cloudy") && !symbol.Contains("partly") ? Sky.Cloudy
            : Sky.Clear;
        Windy = wind >= 8f;
    }

    // --- the runner ------------------------------------------------------------------------------

    private sealed class Runner : MonoBehaviour
    {
        public float night;
        public bool Live { get; private set; }

        private Camera cam;
        private Color baseBackground;
        private static Camera bgCamera;
        private static Color bgColor;
        private Volume volume;
        private ColorAdjustments adjust;
        private Material lit, particles;
        private Transform island;
        private GameObject sky;
        private float nextClock, flashUntil, nextFlash;

        public void Setup(GameObject level, Camera camera)
        {
            cam = camera;
            if (bgCamera != cam) { bgCamera = cam; bgColor = cam.backgroundColor; }   // (the scene's own, before any of ours)
            baseBackground = bgColor;
            foreach (var r in level.GetComponentsInChildren<MeshRenderer>(true))
            {
                var m = r.sharedMaterial;
                if (m != null && m.HasProperty("_BaseColor") && m.HasProperty("_BaseMap")) { lit = m; break; }
            }
            var ff = FindFirstObjectByType<FoodFight>();
            if (ff != null && ff.SplatMaterial != null)
            {
                particles = new Material(ff.SplatMaterial) { name = "Weather Particles", mainTexture = Texture2D.whiteTexture };
                if (particles.HasProperty("_TintColor")) particles.SetColor("_TintColor", new Color(0.5f, 0.5f, 0.5f, 0.5f));
            }
            BuildIsland();
            if (SeasonalDecor.Current != SeasonalDecor.Season.None) return;   // themed days have their own sky
            BuildLights(level);
            StartCoroutine(BuildClouds());
            Live = true;
            volume = new GameObject("Weather Grade").AddComponent<Volume>();
            volume.transform.SetParent(transform, false);
            volume.isGlobal = true;
            volume.priority = 40f;   // under a theme's (50)
            volume.profile = ScriptableObject.CreateInstance<VolumeProfile>();
            adjust = volume.profile.Add<ColorAdjustments>(true);
            StartCoroutine(Fetch());
        }

        private void OnDestroy()
        {
            if (volume != null && volume.profile != null) Destroy(volume.profile);
            if (cam != null) cam.backgroundColor = baseBackground;
            if (runner == this) runner = null;
        }

        // --- the ground under the floor ---

        // The floor's whole footprint (kitchen and dining room) and its underside.
        private const float MinX = -3.74f, MaxX = 22.28f, MinZ = 7.63f, MaxZ = 35.63f, FloorBottom = 1.0f;

        // One block of earth (user, 2026-11-27: "why several pieces, and such bad colours?"): a single piece, warm brown
        // shading darker downwards, painted into a tiny gradient texture on the cafe's own lit material.
        private void BuildIsland()
        {
            if (lit == null) return;
            island = new GameObject("Island").transform;
            island.SetParent(transform, false);
            var block = Block("Earth", MinX, MaxX, MinZ, MaxZ, -2.2f, FloorBottom, Color.white);
            var m = new Material(lit) { name = "Island Earth" };
            m.SetTexture("_BaseMap", EarthGradient());
            m.SetColor("_BaseColor", Color.white);
            if (m.HasProperty("_Color")) m.SetColor("_Color", Color.white);
            block.sharedMaterial = m;
        }

        // Bottom to top (a cube's side faces run v 0 at the bottom to 1 at the top): deep cocoa, warm earth, and a soft
        // darker seam just under the floor so the floor's edge reads.
        private static Texture2D EarthGradient()
        {
            const int h = 64;
            var deep = new Color(0.33f, 0.22f, 0.2f);
            var earth = new Color(0.56f, 0.39f, 0.31f);
            var seam = new Color(0.42f, 0.29f, 0.24f);
            var pixels = new Color[h];
            for (int j = 0; j < h; j++)
            {
                float v = (j + 0.5f) / h;
                var c = Color.Lerp(deep, earth, Mathf.SmoothStep(0f, 1f, v / 0.85f));
                if (v > 0.93f) c = Color.Lerp(c, seam, (v - 0.93f) / 0.07f);
                pixels[j] = c;
            }
            var t = new Texture2D(1, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "Earth" };
            t.SetPixels(pixels);
            t.Apply(false, true);
            return t;
        }

        private static readonly Dictionary<Color, Material> tints = new();

        private Renderer Block(string name, float x0, float x1, float z0, float z1, float y0, float y1, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.name = name;
            go.transform.SetParent(island, false);
            go.transform.position = new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f);
            go.transform.localScale = new Vector3(x1 - x0, y1 - y0, z1 - z0);
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = Tint(color);
            r.shadowCastingMode = ShadowCastingMode.Off;
            return r;
        }

        private Material Tint(Color c)
        {
            if (tints.TryGetValue(c, out var m) && m != null) return m;
            m = new Material(lit) { name = "Island " + ColorUtility.ToHtmlStringRGB(c) };
            m.SetTexture("_BaseMap", null);
            m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            return tints[c] = m;
        }

        // --- clouds round the island ---

        // Puffy clouds drifting past behind the cafe (user, 2026-11-28: "soft puffy clouds in the background, as if the
        // kitchen were flying among the clouds"). Painted at start-up (three shapes, nothing downloaded) and drawn far
        // behind everything, laid out on the screen - the camera is orthographic, so they are a distant backdrop that keeps
        // its look at any zoom. Two layers sliding the same way, small faint ones slower than big ones, so the island seems
        // to fly. And a ring of clouds round the island just under its floor, gliding round it - in front of the earth
        // block they half hide it, behind it the island hides them - so it sits among them. Tinted with the hour and the
        // weather. Not on themed days (they keep their own look).
        private struct Puff { public SpriteRenderer R; public Vector2 At; public float Width, Speed, Bob; public bool Overcast; }
        private readonly List<Puff> puffs = new();
        private struct Drift { public SpriteRenderer R; public float Along, Out, Y, Size, Bob; public bool Overcast; }
        private readonly List<Drift> drifts = new();
        // Slow drift (user, 2026-11-28: "they needn't move so fast - maybe on windy days"): three times as fast in wind.
        private const float RingSpeed = 0.15f;   // m/s round the island
        private static float WindPace => Windy ? 3f : 1f;
        private Transform clouds;
        private bool cloudsPlaced;

        // Made after the kitchen is on screen (user, 2026-11-28: "loading got noticeably longer"; painting cloud
        // textures was the costly part then - the shapes are geometry now and cost next to nothing).
        private IEnumerator BuildClouds()
        {
            yield return null;
            yield return null;
            var shapes = new Sprite[3];
            for (int i = 0; i < shapes.Length; i++) shapes[i] = PuffSprite(i);
            var root = new GameObject("Clouds").transform;
            root.SetParent(transform, false);
            // Overcast skies (cloudy, rain, storm, snow) bring as many again: the weather shows in the sky (user,
            // 2026-11-28: "I still see nothing special for the weather" - a cloudy day only dulled the colours).
            const int Far = 6, Near = 5, FarMore = 4, NearMore = 3;
            for (int i = 0; i < Far + Near + FarMore + NearMore; i++)
            {
                bool more = i >= Far + Near;
                int k = more ? i - Far - Near : i;
                bool far = more ? k < FarMore : k < Far;
                var r = new GameObject("Cloud").AddComponent<SpriteRenderer>();
                r.transform.SetParent(root, false);
                r.sprite = shapes[i % shapes.Length];
                r.flipX = Random.value < 0.5f;
                r.sortingOrder = far ? -101 : -100;   // (far ones first, everything else over them)
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                // Heights spread over the screen (in half-heights of the view, -1 bottom .. 1 top), a slot each.
                int slot = more ? (far ? k : k - FarMore) + 1 : (far ? k : k - Far), slots = more ? (far ? FarMore : NearMore) + 1 : (far ? Far : Near);
                // The first of each layer is a giant, kept low on the screen where the sky shows under the island (user,
                // 2026-11-28: "some can be much bigger" - random sizes left the big ones rare and hidden behind it). None
                // reaches the top: the white "CHIBI BURGER" sign over the kitchen is unreadable against a white cloud.
                bool big = slot == 0;
                float width = big ? (far ? Random.Range(1.6f, 2.2f) : Random.Range(2.6f, 3.4f)) : (far ? Random.Range(0.35f, 0.9f) : Random.Range(0.8f, 1.5f));
                float y = big ? LowDown() : Mathf.Lerp(-0.95f, 0.3f, (slot + Random.Range(0.2f, 0.8f)) / slots);
                puffs.Add(new Puff { R = r, At = new Vector2(Random.Range(-1f, 1f), y), Width = width,
                    Speed = far ? 0.012f : 0.025f, Bob = Random.Range(0f, 6.28f), Overcast = more });
            }
            const int Round = 12, RoundMore = 8;
            for (int i = 0; i < Round + RoundMore; i++)
            {
                bool more = i >= Round;
                var r = new GameObject("Cloud Ring").AddComponent<SpriteRenderer>();
                r.transform.SetParent(root, false);
                r.sprite = shapes[i % shapes.Length];
                r.flipX = Random.value < 0.5f;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                float size = i % 4 == 0 ? Random.Range(12f, 16f) : Random.Range(4f, 8f);   // every fourth a giant
                // Its top stays under the floor (a billboard tilted with the camera: half its height x cos 29 deg up).
                float along = more ? (i - Round + 0.5f) / RoundMore : (i + Random.Range(-0.3f, 0.3f)) / Round;
                drifts.Add(new Drift { R = r, Along = along * Perimeter, Out = Random.Range(1.5f, 3.5f),
                    Y = FloorBottom - 0.4f - 0.22f * size - Random.Range(0f, 0.6f), Size = size, Bob = Random.Range(0f, 6.28f), Overcast = more });
            }
            clouds = root;
        }

        private static bool Overcast => Current is Sky.Cloudy or Sky.Rain or Sky.Storm or Sky.Snow;

        private static float LowDown() => Random.Range(-0.95f, -0.55f);

        private static float Perimeter => 2f * ((MaxX - MinX) + (MaxZ - MinZ));

        // A point on the island's outline, d metres along it, pushed out by `out`: down the +x side towards -z, then the
        // -z side towards -x, and round - so on the two sides the camera sees, clouds move to the left of the screen.
        private static Vector3 Outline(float d, float pushOut)
        {
            float a = MaxZ - MinZ, b = MaxX - MinX;
            d = Mathf.Repeat(d, Perimeter);
            if (d < a) return new Vector3(MaxX + pushOut, 0f, MaxZ - d);
            d -= a;
            if (d < b) return new Vector3(MaxX - d, 0f, MinZ - pushOut);
            d -= b;
            if (d < a) return new Vector3(MinX - pushOut, 0f, MinZ + d);
            d -= a;
            return new Vector3(MinX + d, 0f, MaxZ + pushOut);
        }

        private void Clouds()
        {
            if (clouds == null) return;
            float h = cam.orthographicSize, aspect = cam.aspect;
            var view = cam.transform;
            var tint = Color.Lerp(Color.white, new Color(1f, 0.88f, 0.86f), dusk * 0.6f);
            tint = Color.Lerp(tint, new Color(0.72f, 0.7f, 0.86f), night);
            switch (Current)
            {
                case Sky.Cloudy: tint *= new Color(0.88f, 0.88f, 0.92f); break;
                case Sky.Rain: case Sky.Fog: tint *= new Color(0.86f, 0.87f, 0.92f); break;
                case Sky.Storm: tint *= new Color(0.7f, 0.72f, 0.8f); break;
            }
            for (int i = 0; i < puffs.Count; i++)
            {
                var p = puffs[i];
                if (p.R.enabled != (!p.Overcast || Overcast)) p.R.enabled = !p.Overcast || Overcast;
                float edge = aspect + p.Width * 0.5f;   // off the screen's side, in half-heights
                if (!cloudsPlaced) p.At.x *= edge;
                p.At.x -= p.Speed * WindPace * Time.deltaTime;
                if (p.At.x < -edge) { p.At.x = edge; p.At.y = p.Width > 1.55f ? LowDown() : Random.Range(-0.95f, 0.3f); }
                puffs[i] = p;
                bool far = p.R.sortingOrder < -100;
                float y = p.At.y + 0.02f * Mathf.Sin(Time.time * 0.35f + p.Bob);
                var t = p.R.transform;
                t.SetPositionAndRotation(view.position + view.forward * (far ? 320f : 300f) + view.right * (p.At.x * h) + view.up * (y * h), view.rotation);
                t.localScale = Vector3.one * (p.Width * h);
                var c = tint;
                if (far) c = Color.Lerp(c, cam.backgroundColor, 0.3f);   // farther: closer to the sky's colour (never see-through)
                c.a = 1f;
                p.R.color = c;
            }
            cloudsPlaced = true;
            // A flat cloud standing where the island is would be sliced by the earth block (user, 2026-11-28: "the clouds
            // get cut at the earth block"). The camera is orthographic, so moving one along the view changes nothing on the
            // screen but its depth: a cloud on the near side is drawn wholly in front of the island, one on the far side
            // wholly behind it. Where it goes round a side corner and changes side it shrinks away to nothing and grows
            // back (user: "either wholly behind or wholly in front - no see-through look"; a fade was tried). Opaque.
            float islandNear = float.MaxValue, islandFar = float.MinValue;
            for (int k = 0; k < 8; k++)
            {
                var corner = new Vector3((k & 1) == 0 ? MinX : MaxX, (k & 2) == 0 ? -2.2f : 9f, (k & 4) == 0 ? MinZ : MaxZ);
                float depth = Vector3.Dot(corner - view.position, view.forward);
                islandNear = Mathf.Min(islandNear, depth);
                islandFar = Mathf.Max(islandFar, depth);
            }
            float frontLength = (MaxZ - MinZ) + (MaxX - MinX);   // the two sides the camera sees come first along the outline
            for (int i = 0; i < drifts.Count; i++)
            {
                var d = drifts[i];
                if (d.R.enabled != (!d.Overcast || Overcast)) d.R.enabled = !d.Overcast || Overcast;
                d.Along += RingSpeed * WindPace * Time.deltaTime;
                drifts[i] = d;
                var at = Outline(d.Along, d.Out);
                at.y = d.Y + 0.08f * Mathf.Sin(Time.time * 0.4f + d.Bob);
                var rel = at - view.position;
                float along = Mathf.Repeat(d.Along, Perimeter);
                bool near = along < frontLength;
                float toCorner = Mathf.Min(along, Mathf.Abs(along - frontLength), Perimeter - along);
                float depth = near ? Mathf.Max(islandNear - 1f - i * 0.01f, cam.nearClipPlane + 0.5f) : islandFar + 1f + i * 0.01f;
                var placed = view.position + view.right * Vector3.Dot(rel, view.right) + view.up * Vector3.Dot(rel, view.up) + view.forward * depth;
                d.R.transform.SetPositionAndRotation(placed, view.rotation);
                d.R.transform.localScale = Vector3.one * (d.Size * Mathf.SmoothStep(0f, 1f, toCorner / 6f));
                var c = tint;
                c.a = 1f;
                d.R.color = c;
            }
        }

        // A flat-bottomed heap of round puffs (a row along the bottom, two or three bigger ones on top), white on top
        // shading to a soft lavender underneath. The outline is geometry - each puff a fan of triangles, the bottom cut
        // flat - laid over a tiny shading texture, so it stays sharp however big a cloud is drawn (user, 2026-11-29:
        // "close up you can see the clouds' pixels"; a 192 x 96 painted texture was being stretched across the screen).
        private static Texture2D puffShade;

        private static Sprite PuffSprite(int seed)
        {
            const int W = 64, H = 32, Segments = 64;
            const float k = W / 256f;          // (the shapes are laid out at 256 x 128)
            const float Bottom = 20f * k;      // the flat underside
            if (puffShade == null)
            {
                var shade = new Color(0.84f, 0.82f, 0.94f);
                var pixels = new Color[W * H];
                for (int j = 0; j < H; j++)
                {
                    var c = Color.Lerp(shade, Color.white, Mathf.SmoothStep(20f * k, 80f * k, j + 0.5f));
                    for (int i = 0; i < W; i++) pixels[j * W + i] = c;
                }
                puffShade = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Cloud Shade" };
                puffShade.SetPixels(pixels);
                puffShade.Apply(false, false);
            }
            var rng = new System.Random(11 + seed * 7);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var balls = new List<Vector3>();
            for (int i = 0; i < 4; i++) balls.Add(new Vector3((48f + i * 52f + R(-6f, 6f)) * k, 40f * k, R(22f, 30f) * k));
            int top = 2 + seed % 2;
            for (int i = 0; i < top; i++) balls.Add(new Vector3((Mathf.Lerp(84f, 172f, i / (top - 1f)) + R(-10f, 10f)) * k, R(60f, 72f) * k, R(30f, 40f) * k));

            var vertices = new List<Vector2>();
            var triangles = new List<ushort>();
            foreach (var b in balls)
            {
                int centre = vertices.Count;
                vertices.Add(new Vector2(b.x, Mathf.Max(b.y, Bottom)));
                for (int i = 0; i < Segments; i++)
                {
                    float angle = i * Mathf.PI * 2f / Segments;
                    float x = Mathf.Clamp(b.x + Mathf.Cos(angle) * b.z, 0f, W), y = Mathf.Clamp(b.y + Mathf.Sin(angle) * b.z, Bottom, H);
                    vertices.Add(new Vector2(x, y));
                    triangles.Add((ushort)centre);
                    triangles.Add((ushort)(centre + 1 + i));
                    triangles.Add((ushort)(centre + 1 + (i + 1) % Segments));
                }
            }
            var sprite = Sprite.Create(puffShade, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), W, 0, SpriteMeshType.FullRect);
            sprite.OverrideGeometry(vertices.ToArray(), triangles.ToArray());
            return sprite;
        }

        // --- the kitchen's lights at night ---

        // Lamps that come on as it gets dark, like a real kitchen's at night (user, 2026-11-27, with a photo: warm light
        // under the wall cabinets and the range hood washing the wall and the counter): under the hood and each wall
        // cabinet a thin bright strip along its front edge and a real point light just below it, so the wall, the
        // counter and what stands on it are lit; the standing lamps (cosy corner, terrace, while bought) light the floor
        // round them. Glowing sprites with soft cones and pools were tried first and looked fake. Real lights: at most
        // eight, small ranges, no shadows, only on at night - URP lights them in the same pass (up to four per object).
        private struct Lamp { public Light Light; public SpriteRenderer Strip; public Renderer Owner; public float Intensity; }
        private readonly List<Lamp> lamps = new();
        private static readonly Color LampColor = new(1f, 0.74f, 0.46f);
        private static readonly Vector3 KitchenMiddle = new(4.5f, 0f, 26f);

        private void BuildLights(GameObject level)
        {
            var root = new GameObject("Night Lights").transform;
            root.SetParent(transform, false);
            var additive = Resources.Load<Material>("Fx/LightPillarAdd");
            var strip = Sprite.Create(Strip(), new Rect(0, 0, 64, 8), new Vector2(0.5f, 0.5f), 64f, 0, SpriteMeshType.FullRect);
            foreach (var r in level.GetComponentsInChildren<Renderer>(true))
            {
                var n = r.name.ToLowerInvariant();
                bool hood = n.Contains("extractorhood"), cabinet = n.Contains("kitchencabinet");
                if (!hood && !cabinet) continue;
                var b = r.bounds;
                if (b.min.y < 3.5f) continue;   // only the wall-hung ones
                // Its front edge, on the room's side (from above, the cabinet hides what is under its middle).
                var to = Vector3.ProjectOnPlane(KitchenMiddle - b.center, Vector3.up);
                var into = Mathf.Abs(to.x) > Mathf.Abs(to.z) ? new Vector3(Mathf.Sign(to.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(to.z));
                float depth = into.x != 0f ? b.extents.x : b.extents.z, width = into.x != 0f ? b.size.z : b.size.x;
                if (hood) width *= 0.7f;
                var edge = new Vector3(b.center.x, b.min.y, b.center.z) + into * depth;
                var lamp = new Lamp { Owner = r, Intensity = hood ? 4.8f : 3.8f };
                lamp.Light = PointLight(root, edge + into * 0.1f - Vector3.up * 0.35f, hood ? 3.8f : 3.4f);
                if (additive != null)
                {
                    var s = new GameObject("Strip").AddComponent<SpriteRenderer>();
                    s.transform.SetParent(root, false);
                    s.transform.position = edge + into * 0.03f - Vector3.up * 0.04f;
                    s.transform.rotation = Quaternion.LookRotation(-into);   // facing the room
                    s.transform.localScale = new Vector3(width * 0.85f, 0.7f, 1f);
                    s.sprite = strip;
                    s.sharedMaterial = additive;
                    s.color = Color.clear;
                    s.shadowCastingMode = ShadowCastingMode.Off;
                    s.enabled = false;
                    lamp.Strip = s;
                }
                lamps.Add(lamp);
            }
            foreach (var r in level.GetComponentsInChildren<Renderer>(true))
                if (r.name.ToLowerInvariant().Contains("lamp_standing"))
                {
                    // From where it stands, not its bounds: a lamp just bought is still growing in from nothing.
                    var feet = r.transform.position;
                    var lamp = new Lamp { Owner = r, Intensity = 3.2f, Light = PointLight(root, feet + Vector3.up * 2.4f, 4.8f) };
                    // Its shade glows: a soft light in front of it (toward the camera, so the shade does not hide it).
                    if (additive != null)
                    {
                        var g = new GameObject("Shade").AddComponent<SpriteRenderer>();
                        g.transform.SetParent(root, false);
                        g.transform.position = feet + Vector3.up * 3.05f - cam.transform.forward * 0.9f;
                        g.transform.localScale = Vector3.one * 1.8f;
                        g.sprite = Sprite.Create(Halo(), new Rect(0, 0, 64, 64), new Vector2(0.5f, 0.5f), 64f, 0, SpriteMeshType.FullRect);
                        g.sharedMaterial = additive;
                        g.color = Color.clear;
                        g.shadowCastingMode = ShadowCastingMode.Off;
                        g.enabled = false;
                        lamp.Strip = g;
                    }
                    lamps.Add(lamp);
                }
        }

        private static Light PointLight(Transform root, Vector3 at, float range)
        {
            var light = new GameObject("Lamp").AddComponent<Light>();
            light.transform.SetParent(root, false);
            light.transform.position = at;
            light.type = LightType.Point;
            light.range = range;
            light.color = LampColor;
            light.intensity = 0f;
            light.shadows = LightShadows.None;
            light.renderMode = LightRenderMode.ForcePixel;
            light.enabled = false;
            return light;
        }

        private void Lamps()
        {
            float on = Mathf.Clamp01(night * 1.25f + dusk * 0.3f);
            float flicker = 1f + 0.02f * Mathf.Sin(Time.unscaledTime * 2.3f);
            foreach (var lamp in lamps)
            {
                bool shown = on > 0.01f && lamp.Owner != null && lamp.Owner.enabled && lamp.Owner.gameObject.activeInHierarchy;
                if (lamp.Light.enabled != shown) lamp.Light.enabled = shown;
                if (shown) lamp.Light.intensity = lamp.Intensity * on * flicker;
                if (lamp.Strip == null) continue;
                if (lamp.Strip.enabled != shown) lamp.Strip.enabled = shown;
                if (!shown) continue;
                if (lamp.Strip.name == "Shade") lamp.Strip.transform.rotation = cam.transform.rotation;
                var c = LampColor * (1.2f * on);
                c.a = 1f;
                lamp.Strip.color = c;
            }
        }

        // --- the weather ---

        private IEnumerator Fetch()
        {
            var forced = Url("weather");
            if (forced != null)
            {
                Read(forced == "wind" ? "" : forced, forced == "wind" ? 12f : 0f);
                Apply();
                yield break;
            }
            // Kept for 3 hours (the Worker caches as long): "symbol|wind".
            int now = (int)System.DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var cached = PlayerPrefs.GetString(CacheKey, "");
            if (cached.Length > 0 && now - PlayerPrefs.GetInt(CacheAtKey, 0) < CacheSeconds)
            {
                Parse(cached);
                Apply();
                yield break;
            }
            Apply();   // clear until it is known
            var city = City(ChibiTimeZone());
            if (city == null || string.IsNullOrEmpty(Api)) yield break;
            var url = $"{Api}?lat={city.Value.x.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)}" +
                      $"&lon={city.Value.y.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)}";
            using var request = UnityWebRequest.Get(url);
            request.timeout = 8;
            yield return request.SendWebRequest();
            if (request.result != UnityWebRequest.Result.Success) yield break;   // no weather today, nothing breaks
            var reply = JsonUtility.FromJson<Reply>(request.downloadHandler.text);
            if (reply == null) yield break;
            var value = reply.symbol + "|" + reply.wind.ToString(System.Globalization.CultureInfo.InvariantCulture);
            PlayerPrefs.SetString(CacheKey, value);
            PlayerPrefs.SetInt(CacheAtKey, now);
            Parse(value);
            Apply();
        }

        [System.Serializable] private class Reply { public string symbol; public float wind; }

        private static void Parse(string value)
        {
            var parts = value.Split('|');
            float wind = parts.Length > 1 && float.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var w) ? w : 0f;
            Read(parts[0], wind);
        }

        private void Apply()
        {
            if (sky != null) Destroy(sky);
            sky = new GameObject("Sky");
            sky.transform.SetParent(transform, false);
            float slant = Windy ? -0.35f : -0.08f;   // radians off vertical on screen
            switch (Current)
            {
                case Sky.Rain: Rain(sky.transform, 320f, slant); Splashes(sky.transform, 60f); break;
                case Sky.Storm: Rain(sky.transform, 560f, slant - 0.1f); Splashes(sky.transform, 100f); nextFlash = Time.time + 3f; break;
                case Sky.Snow: Snow(sky.transform, Windy ? 0.9f : 0.25f); break;
                case Sky.Fog: Fog(sky.transform); break;
            }
            if (Windy) Wind(sky.transform, Current != Sky.Snow);
            nextClock = 0f;
        }

        // --- the clock ---

        private void Update()
        {
            if (!Live) return;
            if (Time.unscaledTime >= nextClock)
            {
                nextClock = Time.unscaledTime + 20f;
                var forced = Url("hour");
                float hour = forced != null && float.TryParse(forced, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var h)
                    ? h : ChibiLocalMinutes() / 60f;
                Clock(hour);
            }
            if (Current == Sky.Storm) Lightning();
            Grade();
            Lamps();
            Clouds();
        }

        private float dusk;

        // 0 day .. 1 night, and how golden the light is (dawn and evening).
        private void Clock(float hour)
        {
            float Ramp(float from, float to) => Mathf.Clamp01((hour - from) / (to - from));
            night = hour < 12f ? 1f - Ramp(5f, 7f) : Ramp(19f, 21f);
            dusk = Mathf.Max(hour < 12f ? Ramp(5f, 6.5f) * (1f - Ramp(7f, 8.5f)) : Ramp(17f, 18.5f) * (1f - Ramp(20f, 21f)), 0f);
            if (Current == Sky.Clear && night > 0.6f && fireflies == null) fireflies = Fireflies(transform);
            if (fireflies != null && night <= 0.6f) { Destroy(fireflies); fireflies = null; }
        }

        private GameObject fireflies;

        private void Grade()
        {
            if (adjust == null) return;
            var filter = Color.Lerp(Color.white, new Color(1f, 0.9f, 0.8f), dusk * 0.6f);
            filter = Color.Lerp(filter, new Color(0.86f, 0.86f, 1f), night);
            float exposure = -0.32f * night, saturation = -6f * night, contrast = 0f;
            var background = Color.Lerp(baseBackground, new Color(0.74f, 0.55f, 0.55f), dusk * 0.35f);
            background = Color.Lerp(background, new Color(0.36f, 0.29f, 0.4f), night);
            switch (Current)
            {
                case Sky.Cloudy: exposure -= 0.1f; saturation -= 12f; background = Color.Lerp(background, new Color(0.55f, 0.52f, 0.58f), 0.4f); break;
                case Sky.Rain: exposure -= 0.18f; saturation -= 15f; filter *= new Color(0.9f, 0.95f, 1.05f); background = Color.Lerp(background, new Color(0.38f, 0.42f, 0.52f), 0.45f); break;
                case Sky.Storm: exposure -= 0.22f; saturation -= 18f; filter *= new Color(0.85f, 0.9f, 1.05f); background = Color.Lerp(background, new Color(0.25f, 0.27f, 0.38f), 0.55f); break;
                case Sky.Snow: exposure += 0.12f; saturation -= 8f; filter *= new Color(0.98f, 0.99f, 1.02f); background = Color.Lerp(background, new Color(0.78f, 0.8f, 0.9f), 0.45f); break;
                case Sky.Fog: saturation -= 18f; contrast -= 18f; filter *= new Color(0.95f, 0.94f, 0.99f); background = Color.Lerp(background, new Color(0.8f, 0.77f, 0.84f), 0.6f); break;
            }
            if (Time.time < flashUntil) exposure += 1.1f;
            filter.a = 1f;
            adjust.colorFilter.value = filter;
            adjust.postExposure.value = exposure;
            adjust.saturation.value = saturation;
            adjust.contrast.value = contrast;
            cam.backgroundColor = background;
        }

        // Two quick flashes every 6-14 seconds.
        private void Lightning()
        {
            if (Time.time < nextFlash) return;
            flashUntil = Time.time + 0.09f;
            nextFlash = Time.time + (Random.value < 0.4f ? 0.18f : Random.Range(6f, 14f));
        }

        // --- particles (in front of the camera, so nothing in the cafe hides them) ---

        private ParticleSystem Screen(Transform parent, string name, Texture2D texture, float rate, float life, Vector2 size, Color color, float area = 2.6f)
        {
            if (particles == null) return null;
            var go = new GameObject(name);
            go.transform.SetParent(cam.transform, false);
            go.transform.localPosition = new Vector3(0f, 0f, cam.nearClipPlane + 1.2f);
            go.AddComponent<FollowParent>().owner = parent;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startLifetime = life;
            main.startSpeed = 0f;
            main.startSize3D = true;
            main.startSizeX = new ParticleSystem.MinMaxCurve(size.x * 0.8f, size.x * 1.2f);
            main.startSizeY = new ParticleSystem.MinMaxCurve(size.y * 0.8f, size.y * 1.2f);
            main.startSizeZ = 1f;
            main.startColor = color;
            main.maxParticles = 1500;
            main.prewarm = true;
            var emission = ps.emission;
            emission.rateOverTime = rate;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            float h = cam.orthographicSize * 1.25f, w = h * Mathf.Max(1f, cam.aspect);
            shape.scale = new Vector3(w * area, h * area, 0.01f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = new Material(particles) { mainTexture = texture, name = name };
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        private void Rain(Transform parent, float rate, float slant)
        {
            float h = cam.orthographicSize * 1.25f;
            var ps = Screen(parent, "Rain", Streak(), rate, 0.9f, new Vector2(0.08f, 1.1f), new Color(0.88f, 0.93f, 1f, 0.6f), 1.7f);
            if (ps == null) return;
            var main = ps.main;
            main.startRotation = -slant;
            var v = ps.velocityOverLifetime;
            v.enabled = true;
            v.space = ParticleSystemSimulationSpace.Local;
            float speed = h * 2.2f;
            v.x = new ParticleSystem.MinMaxCurve(Mathf.Sin(slant) * speed);
            v.y = new ParticleSystem.MinMaxCurve(-Mathf.Cos(slant) * speed);
            v.z = new ParticleSystem.MinMaxCurve(0f);
            Fade(ps, 0.1f, 0.85f);
            ps.Play();
        }

        // Snow in depth (user, 2026-11-27: the first version - one layer of round dots - "not realistic"): many small far
        // flakes drifting slowly and a few big soft near ones falling faster and swaying, each flake its own size.
        private void Snow(Transform parent, float drift)
        {
            var far = Screen(parent, "Snow Far", Flake(), 110f, 12f, new Vector2(0.09f, 0.09f), Color.white, 1.8f);
            if (far == null) return;
            var main = far.main;
            main.startSize3D = false;
            main.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.17f);
            Fall(far, drift * 0.6f, -0.55f, -0.95f, 0.18f, 0.35f);
            var near = Screen(parent, "Snow Near", SoftFlake(), 12f, 6f, new Vector2(0.4f, 0.4f), new Color(1f, 1f, 1f, 0.9f), 1.8f);
            main = near.main;
            main.startSize3D = false;
            main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
            Fall(near, drift, -1.4f, -2.4f, 0.45f, 0.5f);
        }

        private static void Fall(ParticleSystem ps, float drift, float slowY, float fastY, float sway, float swayFrequency)
        {
            var v = ps.velocityOverLifetime;
            v.enabled = true;
            v.space = ParticleSystemSimulationSpace.Local;
            v.x = new ParticleSystem.MinMaxCurve(drift * 0.6f, drift * 1.4f);
            v.y = new ParticleSystem.MinMaxCurve(fastY, slowY);
            v.z = new ParticleSystem.MinMaxCurve(0f);
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = sway;
            noise.frequency = swayFrequency;
            noise.scrollSpeed = 0.2f;
            Fade(ps, 0.12f, 0.85f);
            ps.Play();
        }

        // Mist (user: the round puffs were "not realistic"): long soft bands of cloud drifting slowly across the screen,
        // and a thin haze lying on the floor, both from a painted cloud texture.
        private void Fog(Transform parent)
        {
            var bands = Screen(parent, "Mist", Cloud(), 0.7f, 22f, new Vector2(26f, 7f), new Color(1f, 0.98f, 1f, 0.3f), 1.6f);
            if (bands == null) return;
            var main = bands.main;
            main.startRotation = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);
            var v = bands.velocityOverLifetime;
            v.enabled = true;
            v.space = ParticleSystemSimulationSpace.Local;
            v.x = new ParticleSystem.MinMaxCurve(0.35f, 0.8f);
            v.y = new ParticleSystem.MinMaxCurve(-0.03f, 0.03f);
            v.z = new ParticleSystem.MinMaxCurve(0f);
            Fade(bands, 0.25f, 0.75f);
            bands.Play();
            Floor(parent, "Ground Mist", Cloud(), 0.9f, 18f, new Vector2(9f, 14f), new Color(1f, 0.97f, 1f, 0.32f), FloorBottom + 0.9f);
        }

        // Wind you can see (user: "is anything blowing about?"): leaves tumbling across, and now and then a long white
        // gust line sweeping over the screen.
        private void Wind(Transform parent, bool leaves)
        {
            float h = cam.orthographicSize;
            if (leaves)
            {
                var ps = Screen(parent, "Leaves", Leaf(), 16f, 3.2f, new Vector2(0.5f, 0.3f), Color.white, 1.8f);
                if (ps == null) return;
                var main = ps.main;
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.96f, 0.6f, 0.3f), new Color(0.62f, 0.8f, 0.36f));
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
                var v = ps.velocityOverLifetime;
                v.enabled = true;
                v.space = ParticleSystemSimulationSpace.Local;
                v.x = new ParticleSystem.MinMaxCurve(h * 1.1f, h * 1.8f);
                v.y = new ParticleSystem.MinMaxCurve(-1.2f, 0.8f);
                v.z = new ParticleSystem.MinMaxCurve(0f);
                var spin = ps.rotationOverLifetime;
                spin.enabled = true;
                spin.z = new ParticleSystem.MinMaxCurve(-7f, 7f);
                var noise = ps.noise;
                noise.enabled = true;
                noise.strength = 1.4f;
                noise.frequency = 0.6f;
                Fade(ps, 0.08f, 0.9f);
                ps.Play();
            }
            var gusts = Screen(parent, "Gusts", Gust(), 1.6f, 1.1f, new Vector2(5f, 0.12f), new Color(1f, 1f, 1f, 0.55f), 1.4f);
            if (gusts == null) return;
            var g = gusts.velocityOverLifetime;
            g.enabled = true;
            g.space = ParticleSystemSimulationSpace.Local;
            g.x = new ParticleSystem.MinMaxCurve(h * 2.2f, h * 3f);
            g.y = new ParticleSystem.MinMaxCurve(-0.2f, 0.2f);
            g.z = new ParticleSystem.MinMaxCurve(0f);
            Fade(gusts, 0.25f, 0.6f);
            gusts.Play();
        }

        // A world-space layer lying flat over the floor (mist).
        private void Floor(Transform parent, string name, Texture2D texture, float rate, float life, Vector2 size, Color color, float y)
        {
            if (particles == null) return;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3((MinX + MaxX) * 0.5f, y, (MinZ + MaxZ) * 0.5f);
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.startLifetime = life;
            main.startSpeed = 0f;
            main.startSize3D = true;
            main.startSizeX = new ParticleSystem.MinMaxCurve(size.x * 0.8f, size.x * 1.2f);
            main.startSizeY = new ParticleSystem.MinMaxCurve(size.y * 0.8f, size.y * 1.2f);
            main.startSizeZ = 1f;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
            main.startColor = color;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.prewarm = true;
            main.maxParticles = 60;
            var emission = ps.emission;
            emission.rateOverTime = rate;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(MaxX - MinX, MaxZ - MinZ, 0.01f);
            var v = ps.velocityOverLifetime;
            v.enabled = true;
            v.space = ParticleSystemSimulationSpace.World;
            v.x = new ParticleSystem.MinMaxCurve(0.15f, 0.4f);
            v.y = new ParticleSystem.MinMaxCurve(0f);
            v.z = new ParticleSystem.MinMaxCurve(-0.1f, 0.1f);
            Fade(ps, 0.3f, 0.7f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = new Material(particles) { mainTexture = texture, name = name };
            r.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            r.shadowCastingMode = ShadowCastingMode.Off;
            ps.Play();
        }

        // Little rings where drops land on the floor (in the world, on the cafe's floor).
        private void Splashes(Transform parent, float rate)
        {
            if (particles == null) return;
            var go = new GameObject("Splashes");
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3((MinX + MaxX) * 0.5f, FloorBottom + 0.24f, (MinZ + MaxZ) * 0.5f);
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.startLifetime = 0.4f;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.45f, 0.8f);
            main.startColor = new Color(0.92f, 0.96f, 1f, 0.85f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 200;
            var emission = ps.emission;
            emission.rateOverTime = rate;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(MaxX - MinX, MaxZ - MinZ, 0.01f);
            var grow = ps.sizeOverLifetime;
            grow.enabled = true;
            grow.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.3f, 1f, 1f));
            Fade(ps, 0.05f, 0.4f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = new Material(particles) { mainTexture = Ring(), name = "Splashes" };
            r.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            r.shadowCastingMode = ShadowCastingMode.Off;
            ps.Play();
        }

        private GameObject Fireflies(Transform parent)
        {
            var ps = Screen(parent, "Fireflies", Flake(), 3f, 6f, new Vector2(0.14f, 0.14f), new Color(1f, 0.93f, 0.55f, 1f));
            if (ps == null) return null;
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.6f;
            noise.frequency = 0.35f;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            var flicker = new AnimationCurve();
            for (int i = 0; i <= 10; i++) flicker.AddKey(i / 10f, i % 2 == 0 ? 0.5f : 1f);
            size.size = new ParticleSystem.MinMaxCurve(1f, flicker);
            Fade(ps, 0.2f, 0.75f);
            ps.Play();
            return ps.gameObject;
        }

        private static void Fade(ParticleSystem ps, float inAt, float outAt)
        {
            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, inAt), new GradientAlphaKey(1f, outAt), new GradientAlphaKey(0f, 1f) });
            fade.color = g;
        }

        // --- painted textures ---

        private static Texture2D streak, flake, softFlake, leaf, ring, cloud, gust, strip;
        private static Texture2D SoftFlake() => softFlake ??= Paint(32, 32, (x, y) => Mathf.Pow(Mathf.Clamp01(1f - Mathf.Sqrt(x * x + y * y)), 1.5f));
        private static Texture2D Gust() => gust ??= Paint(128, 8, (x, y) => (1f - y * y) * Mathf.Sin(Mathf.Clamp01((x + 1f) * 0.5f) * Mathf.PI) * Mathf.Clamp01((x + 1f) * 0.8f));
        // A bright line, soft at its ends and edges (the light strip under a cabinet).
        private static Texture2D halo;
        private static Texture2D Halo() => halo ??= Paint(64, 64, (x, y) => Mathf.Pow(Mathf.Clamp01(1f - Mathf.Sqrt(x * x + y * y)), 2f));
        private static Texture2D Strip() => strip ??= Paint(64, 8, (x, y) => Mathf.Clamp01((1f - Mathf.Abs(x)) * 6f) * (1f - y * y));

        // Soft cloud: a few octaves of value noise under a round falloff (mist).
        private static Texture2D Cloud()
        {
            if (cloud != null) return cloud;
            const int n = 128;
            cloud = Paint(n, n, (x, y) =>
            {
                float u = (x + 1f) * 2.5f, w = (y + 1f) * 2.5f;
                float f = 0.5f * Value(u, w) + 0.25f * Value(u * 2f, w * 2f) + 0.125f * Value(u * 4f, w * 4f);
                float edge = Mathf.Clamp01(1f - Mathf.Sqrt(x * x + y * y));
                return Mathf.Clamp01((f - 0.3f) * 1.8f) * edge * edge;
            });
            return cloud;
        }

        private static float Hash(int x, int y)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263;
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0xffff) / 65535f;
            }
        }

        private static float Value(float x, float y)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float fx = x - xi, fy = y - yi;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            return Mathf.Lerp(Mathf.Lerp(Hash(xi, yi), Hash(xi + 1, yi), fx), Mathf.Lerp(Hash(xi, yi + 1), Hash(xi + 1, yi + 1), fx), fy);
        }
        private static Texture2D Streak() => streak ??= Paint(8, 48, (x, y) => (1f - x * x) * Mathf.Clamp01(1f - Mathf.Abs(y)) * Mathf.Clamp01((y + 1f) * 1.5f));
        private static Texture2D Flake() => flake ??= Paint(32, 32, (x, y) => 1f - Mathf.SmoothStep(0.55f, 1f, Mathf.Sqrt(x * x + y * y)));
        private static Texture2D Leaf() => leaf ??= Paint(32, 32, (x, y) => Mathf.Clamp01((1f - (x * x + y * y * 3f)) * 8f));
        private static Texture2D Ring() => ring ??= Paint(32, 32, (x, y) => Mathf.Clamp01(1f - Mathf.Abs(Mathf.Sqrt(x * x + y * y) - 0.75f) * 8f));

        // White, alpha from f(x, y) with x and y in -1..1.
        private static Texture2D Paint(int w, int h, System.Func<float, float, float> alpha)
        {
            var pixels = new Color32[w * h];
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                {
                    float x = (i + 0.5f) / w * 2f - 1f, y = (j + 0.5f) / h * 2f - 1f;
                    pixels[j * w + i] = new Color(1f, 1f, 1f, Mathf.Clamp01(alpha(x, y)));
                }
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            t.SetPixels32(pixels);
            t.Apply(false, true);
            return t;
        }
    }

    // Weather particles live under the camera (so they fall the same wherever it looks): this removes them with the sky.
    private sealed class FollowParent : MonoBehaviour
    {
        public Transform owner;
        private void Update() { if (owner == null) Destroy(gameObject); }
    }

    // --- the city for a time zone ---

    // Big cities by IANA time zone (lat, lon); a zone not listed has no weather (the sky stays clear).
    private static readonly Dictionary<string, Vector2> Cities = new()
    {
        ["Europe/Istanbul"] = new(41.01f, 28.98f), ["Europe/London"] = new(51.51f, -0.13f), ["Europe/Dublin"] = new(53.35f, -6.26f),
        ["Europe/Lisbon"] = new(38.72f, -9.14f), ["Europe/Madrid"] = new(40.42f, -3.70f), ["Europe/Paris"] = new(48.86f, 2.35f),
        ["Europe/Brussels"] = new(50.85f, 4.35f), ["Europe/Amsterdam"] = new(52.37f, 4.90f), ["Europe/Berlin"] = new(52.52f, 13.40f),
        ["Europe/Zurich"] = new(47.38f, 8.54f), ["Europe/Rome"] = new(41.90f, 12.50f), ["Europe/Vienna"] = new(48.21f, 16.37f),
        ["Europe/Prague"] = new(50.08f, 14.44f), ["Europe/Warsaw"] = new(52.23f, 21.01f), ["Europe/Budapest"] = new(47.50f, 19.04f),
        ["Europe/Stockholm"] = new(59.33f, 18.07f), ["Europe/Oslo"] = new(59.91f, 10.75f), ["Europe/Copenhagen"] = new(55.68f, 12.57f),
        ["Europe/Helsinki"] = new(60.17f, 24.94f), ["Europe/Athens"] = new(37.98f, 23.73f), ["Europe/Bucharest"] = new(44.43f, 26.10f),
        ["Europe/Sofia"] = new(42.70f, 23.32f), ["Europe/Belgrade"] = new(44.79f, 20.45f), ["Europe/Kiev"] = new(50.45f, 30.52f),
        ["Europe/Kyiv"] = new(50.45f, 30.52f), ["Europe/Moscow"] = new(55.76f, 37.62f), ["Europe/Minsk"] = new(53.90f, 27.56f),
        ["Asia/Baku"] = new(40.41f, 49.87f), ["Asia/Tbilisi"] = new(41.72f, 44.79f), ["Asia/Dubai"] = new(25.20f, 55.27f),
        ["Asia/Riyadh"] = new(24.71f, 46.68f), ["Asia/Tehran"] = new(35.69f, 51.39f), ["Asia/Karachi"] = new(24.86f, 67.01f),
        ["Asia/Kolkata"] = new(19.08f, 72.88f), ["Asia/Calcutta"] = new(19.08f, 72.88f), ["Asia/Dhaka"] = new(23.81f, 90.41f),
        ["Asia/Bangkok"] = new(13.76f, 100.50f), ["Asia/Jakarta"] = new(-6.21f, 106.85f), ["Asia/Singapore"] = new(1.35f, 103.82f),
        ["Asia/Kuala_Lumpur"] = new(3.14f, 101.69f), ["Asia/Manila"] = new(14.60f, 120.98f), ["Asia/Ho_Chi_Minh"] = new(10.82f, 106.63f),
        ["Asia/Shanghai"] = new(31.23f, 121.47f), ["Asia/Hong_Kong"] = new(22.32f, 114.17f), ["Asia/Taipei"] = new(25.03f, 121.57f),
        ["Asia/Seoul"] = new(37.57f, 126.98f), ["Asia/Tokyo"] = new(35.68f, 139.69f), ["Asia/Almaty"] = new(43.24f, 76.89f),
        ["Asia/Tashkent"] = new(41.30f, 69.24f), ["Asia/Jerusalem"] = new(31.77f, 35.21f), ["Asia/Amman"] = new(31.95f, 35.93f),
        ["Asia/Beirut"] = new(33.89f, 35.50f), ["Africa/Cairo"] = new(30.04f, 31.24f), ["Africa/Casablanca"] = new(33.57f, -7.59f),
        ["Africa/Lagos"] = new(6.52f, 3.38f), ["Africa/Nairobi"] = new(-1.29f, 36.82f), ["Africa/Johannesburg"] = new(-26.20f, 28.05f),
        ["Africa/Algiers"] = new(36.75f, 3.06f), ["Africa/Tunis"] = new(36.81f, 10.18f),
        ["America/New_York"] = new(40.71f, -74.01f), ["America/Toronto"] = new(43.65f, -79.38f), ["America/Chicago"] = new(41.88f, -87.63f),
        ["America/Denver"] = new(39.74f, -104.99f), ["America/Phoenix"] = new(33.45f, -112.07f), ["America/Los_Angeles"] = new(34.05f, -118.24f),
        ["America/Vancouver"] = new(49.28f, -123.12f), ["America/Anchorage"] = new(61.22f, -149.90f), ["Pacific/Honolulu"] = new(21.31f, -157.86f),
        ["America/Mexico_City"] = new(19.43f, -99.13f), ["America/Bogota"] = new(4.71f, -74.07f), ["America/Lima"] = new(-12.05f, -77.04f),
        ["America/Santiago"] = new(-33.45f, -70.67f), ["America/Argentina/Buenos_Aires"] = new(-34.60f, -58.38f), ["America/Buenos_Aires"] = new(-34.60f, -58.38f),
        ["America/Sao_Paulo"] = new(-23.55f, -46.63f), ["America/Caracas"] = new(10.48f, -66.90f), ["America/Halifax"] = new(44.65f, -63.57f),
        ["Australia/Sydney"] = new(-33.87f, 151.21f), ["Australia/Melbourne"] = new(-37.81f, 144.96f), ["Australia/Brisbane"] = new(-27.47f, 153.03f),
        ["Australia/Perth"] = new(-31.95f, 115.86f), ["Australia/Adelaide"] = new(-34.93f, 138.60f), ["Pacific/Auckland"] = new(-36.85f, 174.76f),
    };

    private static Vector2? City(string zone) => zone != null && Cities.TryGetValue(zone, out var c) ? c : null;
}
