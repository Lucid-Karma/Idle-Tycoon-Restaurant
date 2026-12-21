using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// World-space speech bubble over a customer (Npc_WS_Canvas):
// - sitting down (adventurers): their quirk ("MAKE IT MESSY!"), raised above the order bubble;
// - burger served: what they say about it (NpcFsm.ServedLine) with a mood face, while they eat;
// - paid: a "+$7" pill that floats up and fades;
// - out of patience: "Too slow!" as they get up.
// Presentation only: it listens to the customer's events and never changes gameplay state.
public class UICustomerReaction : MonoBehaviour
{
    [SerializeField] private RectTransform bubble;      // Shadow, Surface, Tail, Face, Line
    [SerializeField] private RectTransform surface, shadow;
    [SerializeField] private Image face;
    [SerializeField] private TMP_Text line;
    [SerializeField] private RectTransform moneyPill;
    [SerializeField] private TMP_Text moneyLabel;
    [SerializeField] private Sprite faceLove, faceLaugh, faceShock;
    [SerializeField] private float lineHold = 3.1f, moneyTime = 1.7f, moneyRise = 70f;
    [SerializeField] private float padding = 26f, gap = 12f, iconSize = 52f, minWidth = 150f;

    [SerializeField] private float raise = 110f;   // lift above the order bubble while it's showing

    private NpcFsm npc;
    private CanvasGroup bubbleGroup, moneyGroup;
    private Vector2 moneyRest, moneyBase, bubbleRest;
    private float lineAge = float.MaxValue, moneyAge = float.MaxValue, hold;
    private float pop = 1f, popVelocity;

    // The customers saying something right now (their bubble on screen): UIOrderTags keeps its badges off them.
    public static readonly List<UICustomerReaction> Speaking = new();
    public NpcFsm Npc => npc;
    public RectTransform Surface => surface;
    // What they are saying, for the badge at the screen's edge when they are out of the picture (UIOrderTags).
    public string Line => line.text;
    public Sprite FaceSprite => face.sprite;
    public Color FaceTint => face.color;
    public float Alpha => bubbleGroup != null ? bubbleGroup.alpha : 1f;

    private void Awake()
    {
        // Over every customer's order bubble, not only their own: each customer is one world canvas, drawn back to
        // front, so a customer sitting in front covered what the one behind was saying (user, 2026-11-07).
        var own = gameObject.AddComponent<Canvas>();
        own.overrideSorting = true;
        own.sortingOrder = 1;
        npc = GetComponentInParent<NpcFsm>();
        bubbleGroup = bubble.GetComponent<CanvasGroup>();
        moneyGroup = moneyPill.GetComponent<CanvasGroup>();
        moneyRest = moneyBase = moneyPill.anchoredPosition;
        bubbleRest = bubble.anchoredPosition;
    }

    private void OnEnable()
    {
        npc.OnNpcServed.AddListener(OnServed);
        npc.OnNpcPaid.AddListener(OnPaid);
        npc.OnNpcWaitEnd.AddListener(OnGaveUp);
        npc.OnNpcSays.AddListener(OnSays);
        npc.OnNpcTipped.AddListener(OnTipped);
        HideAll();
    }

    private void OnDisable()
    {
        npc.OnNpcServed.RemoveListener(OnServed);
        npc.OnNpcPaid.RemoveListener(OnPaid);
        npc.OnNpcWaitEnd.RemoveListener(OnGaveUp);
        npc.OnNpcSays.RemoveListener(OnSays);
        npc.OnNpcTipped.RemoveListener(OnTipped);
        Speaking.Remove(this);
    }

    private void OnServed()
    {
        if (npc.LastReview == null) return;
        Say(npc.ServedLine, npc.ServedMood, lineHold, false);
    }

    private void OnPaid()
    {
        lineAge = float.MaxValue;
        bubble.gameObject.SetActive(false);
        ShowMoney(ScoreManager.Instance.LastOrder.Earned, false);
    }

    private void OnGaveUp() => Say(npc.GiveUpLine, Mood.Shocked, 2.2f, false);

    // Snack / bonk while they're still waiting: said above their order bubble, which stays up.
    private void OnSays(string text, Mood mood) => Say(text, mood, 2.2f, true);
    private void OnTipped(int amount) => ShowMoney(amount, true);

    private void ShowMoney(int amount, bool raised)
    {
        moneyLabel.text = "+$" + amount;
        moneyPill.sizeDelta = new Vector2(moneyLabel.GetPreferredValues(moneyLabel.text).x + 2f * padding, moneyPill.sizeDelta.y);
        moneyBase = moneyRest + (raised ? Vector2.up * (raise + 90f) : Vector2.zero);
        moneyPill.gameObject.SetActive(true);
        moneyAge = 0f;
    }

    private void Say(string text, Mood mood, float seconds, bool raised)
    {
        bubble.anchoredPosition = bubbleRest + (raised ? Vector2.up * raise : Vector2.zero);
        line.text = text;
        face.sprite = mood == Mood.Delighted ? faceLove : mood == Mood.Amused ? faceLaugh : faceShock;
        face.color = UITokens.MoodColor(mood);

        float width = Mathf.Max(minWidth, line.GetPreferredValues(text).x + iconSize + gap + 2f * padding);
        surface.sizeDelta = new Vector2(width, surface.sizeDelta.y);
        shadow.sizeDelta = new Vector2(width + 24f, shadow.sizeDelta.y);
        float left = -width * 0.5f + padding;
        ((RectTransform)face.transform).anchoredPosition = new Vector2(left + iconSize * 0.5f, 0f);
        ((RectTransform)line.transform).anchoredPosition = new Vector2(left + iconSize + gap, 0f);

        bubble.gameObject.SetActive(true);
        lineAge = 0f;
        hold = seconds;
        pop = 0.4f;
        popVelocity = 0f;
    }

    private void HideAll()
    {
        lineAge = moneyAge = float.MaxValue;
        bubble.gameObject.SetActive(false);
        moneyPill.gameObject.SetActive(false);
    }

    private void LateUpdate()
    {
        float dt = Mathf.Min(Time.deltaTime, 1f / 30f);

        if (bubble.gameObject.activeSelf)
        {
            lineAge += dt;
            UITokens.Spring(ref pop, ref popVelocity, 1f, dt);
            bubble.localScale = Vector3.one * pop;
            bubbleGroup.alpha = 1f - Mathf.Clamp01((lineAge - hold) / UITokens.Motion.Slow);
            if (lineAge > hold + UITokens.Motion.Slow) bubble.gameObject.SetActive(false);
        }
        bool speaking = bubble.gameObject.activeSelf;
        if (speaking != Speaking.Contains(this)) { if (speaking) Speaking.Add(this); else Speaking.Remove(this); }

        if (moneyPill.gameObject.activeSelf)
        {
            moneyAge += dt;
            float t = Mathf.Clamp01(moneyAge / moneyTime);
            float rise = 1f - Mathf.Pow(1f - t, 3f);
            moneyPill.anchoredPosition = moneyBase + Vector2.up * (moneyRise * rise);
            moneyPill.localScale = Vector3.one * (t < 0.12f ? Mathf.Lerp(0.6f, 1.08f, t / 0.12f) : Mathf.Lerp(1.08f, 1f, Mathf.Clamp01((t - 0.12f) / 0.1f)));
            moneyGroup.alpha = 1f - Mathf.Clamp01((t - 0.6f) / 0.4f);
            if (t >= 1f) moneyPill.gameObject.SetActive(false);
        }
    }
}
