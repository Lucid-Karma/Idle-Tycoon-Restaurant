using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// A new name for the burger book gets a moment of its own (user, 2026-12-07: "a newly found burger goes by with only a
// small toast - give it a celebration of its own, original"): a recipe page opens beside the customer who got it, with
// the burger drawn from what was really in it and its name in marker, then a round berry "NEW! No. 7" stamp slams onto
// it - ink flecks, the page jolts - and the page folds up and flies into the burger book button on the HUD, which
// bounces. It replaces the toast. Built at runtime on its own overlay canvas; it takes no taps and pauses nothing.
public class UIBookStamp : MonoBehaviour
{
    private const float OpenSeconds = 0.3f, StampAfter = 0.45f, StampSeconds = 0.16f, HoldSeconds = 1.1f, FlySeconds = 0.45f;
    private const string BookPath = "<<<UI>>>/StaticCanvas/InGamePanel/HUD/BookBTN";

    private static UIBookStamp runner;
    private static string pendingName;
    private static int pendingCount;
    private readonly Queue<(string name, int count, Vector3 at, List<string> layers)> waiting = new();
    private bool playing;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        BurgerBook.Discovered -= OnDiscovered;
        BurgerBook.Discovered += OnDiscovered;
        NpcFsm.OnRated.RemoveListener(OnRated);
        NpcFsm.OnRated.AddListener(OnRated);
    }

    // The book takes the name while the order is rated; the customer who got it is known a moment later (OnRated).
    private static void OnDiscovered(string name, int count) => (pendingName, pendingCount) = (name, count);

    private static void OnRated(NpcFsm npc, OrderResult order)
    {
        if (pendingName == null) return;
        var layers = new List<string>();
        var table = npc != null && npc.chair != null ? npc.chair.GetTableService() : null;
        var burger = table != null && table.IsHaveFood() ? table.GetHamburger() : null;
        if (burger != null) foreach (var layer in burger.Layers) layers.Add(layer.Name);
        var at = npc != null ? npc.transform.position + Vector3.up * 2.6f : Vector3.zero;
        if (runner == null)
        {
            var go = new GameObject("Book Stamp", typeof(RectTransform));
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 19;   // over the HUD, under the lesson's gift (20)
            runner = go.AddComponent<UIBookStamp>();
        }
        runner.waiting.Enqueue((pendingName, pendingCount, at, layers));
        pendingName = null;
        if (!runner.playing) runner.StartCoroutine(runner.PlayAll());
    }

    private void OnDestroy()
    {
        if (runner == this) runner = null;
    }

    private IEnumerator PlayAll()
    {
        playing = true;
        while (waiting.Count > 0) yield return Play(waiting.Dequeue());
        playing = false;
    }

    private IEnumerator Play((string name, int count, Vector3 at, List<string> layers) entry)
    {
        var root = (RectTransform)transform;
        float h = Screen.height;
        var (marker, body) = Fonts();

        // The page: cream, a little tilted, held beside the customer (kept on the screen, above the HUD's bottom row).
        var page = Box(root, "Page", UIShapes.Pill(), UITokens.Colors.Cream, new Vector2(h * 0.34f, h * 0.36f));
        var pageGroup = page.gameObject.AddComponent<CanvasGroup>();
        pageGroup.blocksRaycasts = false;
        page.GetComponent<Image>().type = Image.Type.Sliced;
        page.GetComponent<Image>().pixelsPerUnitMultiplier = 0.25f;   // (the pill's round ends, as a page's soft corners)
        var shadow = Box(page, "Shadow", UIShapes.Pill(), UITokens.Colors.Shadow, page.sizeDelta);
        shadow.GetComponent<Image>().type = Image.Type.Sliced;
        shadow.GetComponent<Image>().pixelsPerUnitMultiplier = 0.25f;
        shadow.SetAsFirstSibling();
        shadow.anchoredPosition = new Vector2(0f, -h * 0.01f);
        var paper = Box(page, "Paper", UIShapes.Pill(), UITokens.Colors.WarmWhite, page.sizeDelta - Vector2.one * h * 0.016f);
        paper.GetComponent<Image>().type = Image.Type.Sliced;
        paper.GetComponent<Image>().pixelsPerUnitMultiplier = 0.25f;

        var kicker = Words(paper, "NEW IN THE BOOK", body, h * 0.024f, UITokens.Colors.InkMuted, new Vector2(0f, h * 0.135f));
        kicker.characterSpacing = 6f;
        var drawing = Box(paper, "Burger", null, Color.clear, new Vector2(h * 0.2f, h * 0.15f));
        drawing.anchoredPosition = new Vector2(0f, h * 0.035f);
        Draw(drawing, entry.layers);
        var title = Words(paper, entry.name, marker, h * 0.042f, UITokens.Colors.Berry, new Vector2(0f, -h * 0.075f));
        title.enableAutoSizing = true;
        title.fontSizeMin = h * 0.026f;
        title.fontSizeMax = h * 0.042f;
        title.rectTransform.sizeDelta = new Vector2(paper.sizeDelta.x * 0.9f, h * 0.06f);
        Words(paper, $"{entry.count}/{BurgerBook.All.Length}   +${BurgerBook.NewEntryTip}", body, h * 0.026f, UITokens.Colors.DarkTeal,
            new Vector2(0f, -h * 0.128f));

        // The stamp: a berry disc with a white ring, "NEW!" and its number, on the page's top-right corner.
        var stamp = Box(paper, "Stamp", UIShapes.Disc(), UITokens.Colors.Berry, Vector2.one * h * 0.11f);
        stamp.anchoredPosition = new Vector2(paper.sizeDelta.x * 0.36f, paper.sizeDelta.y * 0.3f);
        var ring = Box(stamp, "Ring", UIShapes.Ring(), UITokens.Colors.WarmWhite, stamp.sizeDelta * 0.86f);
        ring.GetComponent<Image>().color = UITokens.WithAlpha(UITokens.Colors.WarmWhite, 0.85f);
        Words(stamp, "NEW!", body, h * 0.026f, UITokens.Colors.WarmWhite, new Vector2(0f, h * 0.012f));
        Words(stamp, "No. " + entry.count, body, h * 0.017f, UITokens.Colors.WarmWhite, new Vector2(0f, -h * 0.018f));
        var stampGroup = stamp.gameObject.AddComponent<CanvasGroup>();
        stampGroup.alpha = 0f;

        var cam = Camera.main;
        Vector2 Spot()
        {
            var p = cam != null && entry.at != Vector3.zero ? cam.WorldToScreenPoint(entry.at) : new Vector3(Screen.width * 0.5f, Screen.height * 0.55f, 1f);
            if (p.z < 0f) p = new Vector3(Screen.width * 0.5f, Screen.height * 0.55f, 1f);
            var half = page.sizeDelta * 0.5f;
            return new Vector2(Mathf.Clamp(p.x, half.x + h * 0.03f, Screen.width - half.x - h * 0.03f),
                               Mathf.Clamp(p.y + half.y * 0.6f, half.y + h * 0.18f, Screen.height - half.y - h * 0.12f));
        }
        var spot = Spot();
        page.position = spot;
        page.localRotation = Quaternion.Euler(0f, 0f, 3f);

        // Opens like a page turning (from its edge), with a little overshoot.
        GameSfx.Play(GameSfx.Cue.Ready);
        for (float t = 0f; t < OpenSeconds; t += Time.unscaledDeltaTime)
        {
            float k = t / OpenSeconds;
            page.localScale = new Vector3(Mathf.Sin(k * Mathf.PI * 0.5f) * (1f + 0.08f * Mathf.Sin(k * Mathf.PI)), 0.85f + 0.15f * k, 1f);
            yield return null;
        }
        page.localScale = Vector3.one;
        for (float t = OpenSeconds; t < StampAfter; t += Time.unscaledDeltaTime) yield return null;

        // The stamp comes down hard: from big and see-through to its place, turned; ink flecks fly; the page jolts.
        for (float t = 0f; t < StampSeconds; t += Time.unscaledDeltaTime)
        {
            float k = t / StampSeconds;
            stamp.localScale = Vector3.one * Mathf.Lerp(2.6f, 1f, k * k);
            stamp.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(18f, -14f, k));
            stampGroup.alpha = k;
            yield return null;
        }
        stamp.localScale = Vector3.one;
        stamp.localRotation = Quaternion.Euler(0f, 0f, -14f);
        stampGroup.alpha = 1f;
        GameSfx.Play(GameSfx.Cue.PutDown);
        var flecks = Flecks(paper, stamp.anchoredPosition, h);
        for (float t = 0f; t < HoldSeconds; t += Time.unscaledDeltaTime)
        {
            float jolt = t < 0.25f ? Mathf.Sin(t / 0.25f * Mathf.PI) * (1f - t / 0.25f) : 0f;
            page.localScale = Vector3.one * (1f - 0.06f * jolt);
            page.localRotation = Quaternion.Euler(0f, 0f, 3f - 2.5f * jolt);
            float s = Mathf.Clamp01(t / 0.5f);
            foreach (var (fleck, dir) in flecks)
            {
                fleck.anchoredPosition = stamp.anchoredPosition + dir * h * (0.05f + 0.06f * (1f - (1f - s) * (1f - s)));
                fleck.GetComponent<Image>().color = UITokens.WithAlpha(UITokens.Colors.Berry, 1f - s);
            }
            yield return null;
        }

        // Folds up and flies into the book (or, while it is hidden - the lesson - just shrinks away where it is).
        var book = GameObject.Find(BookPath);
        bool toBook = book != null && book.activeInHierarchy;
        Vector2 from = page.position;
        for (float t = 0f; t < FlySeconds; t += Time.unscaledDeltaTime)
        {
            float k = t / FlySeconds, ease = k * k * (3f - 2f * k);
            Vector2 to = toBook ? (Vector2)book.transform.position : from + Vector2.up * h * 0.05f;
            page.position = Vector2.Lerp(from, to, ease) + Vector2.up * (Mathf.Sin(k * Mathf.PI) * h * 0.08f);
            page.localScale = Vector3.one * Mathf.Lerp(1f, toBook ? 0.08f : 0.4f, ease);
            page.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(3f, toBook ? -25f : 3f, ease));
            if (!toBook) pageGroup.alpha = 1f - ease;
            yield return null;
        }
        if (toBook) { TapJuice.Boing(book.transform, 0.3f); GameSfx.Play(GameSfx.Cue.Coin); }
        Destroy(page.gameObject);
    }

    // The burger as it was served: its layers drawn bottom to top (the order ticket's pictures).
    private static void Draw(RectTransform box, List<string> layers)
    {
        var sprites = FindFirstObjectByType<UIOrderTicket>(FindObjectsInactive.Include);
        if (sprites == null || layers.Count == 0) return;
        var recipe = new Recipe("served", 1, layers.ToArray());
        UIOrderTicket.Stack(box, recipe, sprites.SpriteOf, sprites.SpriteOf("bun_bottom"), sprites.SpriteOf("bun_top"), box.sizeDelta, 0.4f);
    }

    // Six little ink drops thrown out of the stamp as it lands.
    private static List<(RectTransform, Vector2)> Flecks(RectTransform parent, Vector2 at, float h)
    {
        var list = new List<(RectTransform, Vector2)>();
        for (int i = 0; i < 6; i++)
        {
            float a = (i / 6f + Random.Range(-0.05f, 0.05f)) * Mathf.PI * 2f;
            var fleck = Box(parent, "Fleck", UIShapes.Disc(), UITokens.Colors.Berry, Vector2.one * h * Random.Range(0.008f, 0.014f));
            fleck.anchoredPosition = at;
            list.Add((fleck, new Vector2(Mathf.Cos(a), Mathf.Sin(a))));
        }
        return list;
    }

    // The game's marker title font and its rounded body font, as the break card uses them.
    private static (TMP_FontAsset marker, TMP_FontAsset body) Fonts()
    {
        TMP_FontAsset marker = null, body = null;
        if (UIBreakCard.Instance != null)
            foreach (var text in UIBreakCard.Instance.GetComponentsInChildren<TMP_Text>(true))
            {
                if (text.font == null) continue;
                if (marker == null && text.font.name.Contains("Marker")) marker = text.font;
                if (body == null && text.font.name.Contains("SemiBold")) body = text.font;
            }
        return (marker != null ? marker : TMP_Settings.defaultFontAsset, body != null ? body : TMP_Settings.defaultFontAsset);
    }

    private static RectTransform Box(Transform parent, string name, Sprite sprite, Color color, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var r = (RectTransform)go.transform;
        r.sizeDelta = size;
        if (sprite != null || color.a > 0f)
        {
            var image = go.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
        }
        return r;
    }

    private static TextMeshProUGUI Words(RectTransform parent, string text, TMP_FontAsset font, float size, Color color, Vector2 at)
    {
        var t = new GameObject("Words", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        t.transform.SetParent(parent, false);
        if (font != null) t.font = font;
        t.text = text;
        t.fontSize = size;
        t.color = color;
        t.alignment = TextAlignmentOptions.Center;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.raycastTarget = false;
        t.rectTransform.sizeDelta = new Vector2(parent.sizeDelta.x, size * 1.4f);
        t.rectTransform.anchoredPosition = at;
        return t;
    }
}
