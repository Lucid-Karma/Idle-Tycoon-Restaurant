using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The chef's waiting taps (PlayerFSM.Queued): a thin teal ring lying round each thing a tap is waiting for, with a small
// "x2" when the same thing waits more than once (the plate: everything onto it, then "done!"). No numbers (user,
// 2026-10-30): the customers' numbered badges (UIOrderTags) are the only numbers in the kitchen.
// The ring lies IN the world, flat on whatever the thing stands on (counter, stove, the customer's spot on the table),
// in perspective and behind what stands in front of it (user, 2026-11-09, screenshot: a flat screen ellipse floated
// over a customer and the table edge - "not good"). Only the "x2" chip is on an overlay canvas, under the HUD.
// Made at runtime by the chef (PlayerFSM.Start).
public class UITapQueue : MonoBehaviour
{
    private PlayerFSM chef;
    private Camera cam;

    private sealed class Mark
    {
        public Transform Ring;
        public SpriteRenderer Edge, Line;
        public RectTransform Chip;
        public TMP_Text Count;
        public Object Key;
        public float Born;
    }

    private readonly List<Mark> marks = new();
    private readonly List<(Object key, Vector3 at, float size, int count)> wanted = new();
    private Transform rings;

    public static void Create(PlayerFSM chef)
    {
        var go = new GameObject("Tap Queue", typeof(RectTransform));
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = -2;   // the chips: over the world, under the order badges and the HUD
        var queue = go.AddComponent<UITapQueue>();
        queue.chef = chef;
        queue.rings = new GameObject("Tap Queue Rings").transform;   // world objects, not under the canvas
    }

    private void OnDestroy()
    {
        if (rings != null) Destroy(rings.gameObject);
    }

    private Mark Make()
    {
        var m = new Mark();
        m.Ring = new GameObject("Queued").transform;
        m.Ring.SetParent(rings, false);
        m.Ring.rotation = Quaternion.Euler(90f, 0f, 0f);   // lying flat, facing up
        m.Edge = Ring(m.Ring, "Edge", UITokens.WithAlpha(UITokens.Colors.WarmWhite, 0.95f), 1.1f, 0);
        m.Line = Ring(m.Ring, "Line", UITokens.Colors.Teal, 1f, 1);
        var chip = new GameObject("Count", typeof(RectTransform));
        chip.transform.SetParent(transform, false);
        m.Chip = (RectTransform)chip.transform;
        var face = chip.AddComponent<Image>();
        face.sprite = UIShapes.Pill();
        face.type = Image.Type.Sliced;
        face.color = UITokens.Colors.Teal;
        face.raycastTarget = false;
        var words = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        words.transform.SetParent(chip.transform, false);
        words.alignment = TextAlignmentOptions.Center;
        words.fontStyle = FontStyles.Bold;
        words.color = UITokens.Colors.WarmWhite;
        words.raycastTarget = false;
        var wr = words.rectTransform;
        wr.anchorMin = Vector2.zero;
        wr.anchorMax = Vector2.one;
        wr.offsetMin = wr.offsetMax = Vector2.zero;
        m.Count = words;
        m.Ring.gameObject.SetActive(false);
        chip.SetActive(false);
        marks.Add(m);
        return m;
    }

    private static SpriteRenderer Ring(Transform parent, string name, Color color, float scale, int order)
    {
        var sprite = new GameObject(name).AddComponent<SpriteRenderer>();
        sprite.transform.SetParent(parent, false);
        sprite.transform.localScale = Vector3.one * scale;
        sprite.sprite = UIShapes.Ring();
        sprite.color = color;
        sprite.sortingOrder = order;
        sprite.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        sprite.receiveShadows = false;
        return sprite;
    }

    private void LateUpdate()
    {
        if (chef == null) { Destroy(gameObject); return; }
        cam = Camera.main;
        wanted.Clear();
        if (cam != null)
        {
            var queued = chef.Queued;
            for (int i = 0; i < queued.Count; i++)
            {
                Object key = queued[i].Customer != null ? queued[i].Customer : queued[i].Thing;
                int at = -1;
                for (int w = 0; w < wanted.Count; w++) if (wanted[w].key == key) { at = w; break; }
                if (at >= 0) { wanted[at] = (key, wanted[at].at, wanted[at].size, wanted[at].count + 1); continue; }
                if (Spot(queued[i], out var where, out float size)) wanted.Add((key, where, size, 1));
            }
        }

        while (marks.Count < wanted.Count) Make();
        float unit = UIShapes.Ring().bounds.size.x;
        for (int i = 0; i < marks.Count; i++)
        {
            var m = marks[i];
            bool on = i < wanted.Count;
            if (m.Ring.gameObject.activeSelf != on) m.Ring.gameObject.SetActive(on);
            if (!on)
            {
                m.Key = null;
                if (m.Chip.gameObject.activeSelf) m.Chip.gameObject.SetActive(false);
                continue;
            }
            var (key, where, size, count) = wanted[i];
            if (m.Key != key) { m.Key = key; m.Born = Time.unscaledTime; }
            // It settles in from a little bigger as it appears, then breathes very gently.
            float t = Mathf.Clamp01((Time.unscaledTime - m.Born) / 0.22f);
            float s = Mathf.Lerp(1.3f, 1f, 1f - (1f - t) * (1f - t)) * (1f + 0.04f * Mathf.Sin((Time.unscaledTime - m.Born) * 4f));
            m.Ring.position = where;
            m.Ring.localScale = Vector3.one * (size / unit * s);
            var line = m.Line.color; line.a = t; m.Line.color = line;
            var edge = m.Edge.color; edge.a = 0.95f * t; m.Edge.color = edge;
            bool chip = count > 1;
            if (m.Chip.gameObject.activeSelf != chip) m.Chip.gameObject.SetActive(chip);
            if (chip)
            {
                float h = Screen.height * 0.03f;
                m.Count.text = "x" + count;
                m.Count.fontSize = h * 0.72f;
                m.Chip.sizeDelta = new Vector2(h * 1.7f, h);
                m.Chip.position = cam.WorldToScreenPoint(where + new Vector3(size * 0.4f, 0f, size * 0.25f));
            }
        }
    }

    // Its renderers, looked up once a second at most (not every frame: the lookup makes garbage).
    private readonly Dictionary<Object, (Renderer[] shapes, float at)> shapesOf = new();

    private Renderer[] Shapes(Collider thing)
    {
        if (shapesOf.TryGetValue(thing, out var known) && Time.unscaledTime - known.at < 1f) return known.shapes;
        var shapes = thing.GetComponentsInChildren<Renderer>();
        shapesOf[thing] = (shapes, Time.unscaledTime);
        if (shapesOf.Count > 64) shapesOf.Clear();
        return shapes;
    }

    // Where the ring lies and how wide: round the foot of the thing (on what it stands on), or round the customer's
    // spot on their table (where the burger goes).
    private bool Spot(PlayerFSM.QueuedTap tap, out Vector3 where, out float size)
    {
        where = default;
        size = 0f;
        if (tap.Customer != null)
        {
            if (!tap.Customer.isActiveAndEnabled) return false;
            var spot = tap.Customer.chair != null ? tap.Customer.chair.GetTableService() : null;
            where = (spot != null ? spot.transform.position : tap.Customer.transform.position) + Vector3.up * 0.03f;
            size = 0.85f;
            return true;
        }
        if (tap.Thing == null) return false;
        Bounds b;
        var shapes = Shapes(tap.Thing);
        if (shapes.Length > 0)
        {
            b = shapes[0].bounds;
            foreach (var r in shapes) if (r != null && r is not ParticleSystemRenderer) b.Encapsulate(r.bounds);
        }
        else b = tap.Thing.bounds;
        if (b.size.sqrMagnitude < 1e-6f || b.size.magnitude > 6f) b = new Bounds(tap.Point, Vector3.one * 0.5f);
        where = new Vector3(b.center.x, b.min.y + 0.03f, b.center.z);
        size = Mathf.Clamp(Mathf.Max(b.size.x, b.size.z) * 1.25f, 0.6f, 2.2f);
        return true;
    }
}
