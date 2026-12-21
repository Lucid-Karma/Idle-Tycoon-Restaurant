using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Money coming into the wallet is seen (user, 2026-11-26: "I want the money to be added and the player to notice it;
// every time the money goes up, the wallet UI should animate or be backed by particles"): the whole wallet pops, its
// coin flips round, a ring of little coins bursts out of it and "+$40" slides out under it (the wallet is at the
// top of the screen). Added to the wallet by
// its EarningTextController, which calls Gain when its number goes up. Made of copies of the wallet's own coin and
// text (nothing added to the download); unscaled time (the cards and the shop pause the game).
public class UIWalletGain : MonoBehaviour
{
    private const int Coins = 9;
    private const float BurstSeconds = 0.7f, LabelSeconds = 1.3f;

    private RectTransform wallet, coin;
    private Image coinImage;
    private TMP_Text template;
    private float scale = 1f, velocity, flipAge = 1f;

    private sealed class Spark { public RectTransform Rect; public Image Image; public Vector2 Velocity; public float Age; public float Spin; }
    private readonly List<Spark> sparks = new();
    private readonly List<(TMP_Text text, float age)> labels = new();

    public static UIWalletGain On(Transform wallet, TMP_Text amount)
    {
        var gain = wallet.GetComponent<UIWalletGain>();
        if (gain == null) gain = wallet.gameObject.AddComponent<UIWalletGain>();
        gain.template = amount;
        return gain;
    }

    private void Awake()
    {
        wallet = (RectTransform)transform;
        var c = transform.Find("Coin");
        if (c != null) { coin = (RectTransform)c; coinImage = c.GetComponent<Image>(); }
    }

    public void Gain(int amount)
    {
        if (amount <= 0 || !isActiveAndEnabled) return;
        scale = 1.16f;
        velocity = 0f;
        flipAge = 0f;
        if (coinImage != null)
            for (int i = 0; i < Coins; i++)
            {
                var s = FreeSpark();
                float angle = (i / (float)Coins) * Mathf.PI * 2f + Random.Range(-0.25f, 0.25f);
                float speed = Random.Range(170f, 260f);
                s.Velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * speed;
                s.Rect.anchoredPosition = coin.anchoredPosition;
                s.Rect.sizeDelta = coin.rect.size * Random.Range(0.4f, 0.6f);
                s.Spin = Random.Range(-540f, 540f);
                s.Age = 0f;
                s.Rect.gameObject.SetActive(true);
            }
        if (template != null)
        {
            var label = Instantiate(template, wallet);
            foreach (var mb in label.GetComponents<MonoBehaviour>()) if (mb != label) Destroy(mb);
            label.name = "Gain";
            label.text = "+$" + amount;
            label.color = UITokens.Colors.DarkTeal;
            label.raycastTarget = false;
            var r = label.rectTransform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);   // centred under the wallet, whatever the text's own layout
            r.sizeDelta = new Vector2(wallet.rect.width, wallet.rect.height);
            label.alignment = TextAlignmentOptions.Center;
            label.enableAutoSizing = false;
            label.fontSize = template.fontSize * 0.9f;
            r.localScale = Vector3.one;
            labels.Add((label, 0f));
        }
    }

    private Spark FreeSpark()
    {
        foreach (var s in sparks) if (!s.Rect.gameObject.activeSelf) return s;
        var go = new GameObject("CoinSpark", typeof(RectTransform));
        go.transform.SetParent(wallet, false);
        var image = go.AddComponent<Image>();
        image.sprite = coinImage.sprite;
        image.color = coinImage.color;   // (the coin is a white shape tinted gold)
        image.raycastTarget = false;
        var spark = new Spark { Rect = (RectTransform)go.transform, Image = image };
        spark.Rect.anchorMin = coin.anchorMin;
        spark.Rect.anchorMax = coin.anchorMax;
        spark.Rect.pivot = coin.pivot;
        sparks.Add(spark);
        return spark;
    }

    private void LateUpdate()
    {
        float dt = Mathf.Min(Time.unscaledDeltaTime, 1f / 30f);

        // The wallet pops and springs back.
        if (scale != 1f || velocity != 0f)
        {
            UITokens.Spring(ref scale, ref velocity, 1f, dt);
            if (Mathf.Abs(scale - 1f) < 0.001f && Mathf.Abs(velocity) < 0.01f) { scale = 1f; velocity = 0f; }
            wallet.localScale = new Vector3(scale, scale, 1f);
        }

        // Its coin flips once round.
        if (coin != null && flipAge < 1f)
        {
            flipAge = Mathf.Min(1f, flipAge + dt / 0.5f);
            float k = 1f - (1f - flipAge) * (1f - flipAge);
            coin.localRotation = Quaternion.Euler(0f, 360f * k, 0f);
            if (flipAge >= 1f) coin.localRotation = Quaternion.identity;
        }

        // The burst of little coins: out, slowing, falling a little, fading.
        foreach (var s in sparks)
        {
            if (!s.Rect.gameObject.activeSelf) continue;
            s.Age += dt;
            float k = s.Age / BurstSeconds;
            if (k >= 1f) { s.Rect.gameObject.SetActive(false); continue; }
            s.Velocity *= Mathf.Pow(0.04f, dt);
            s.Velocity.y -= 420f * dt;
            s.Rect.anchoredPosition += s.Velocity * dt;
            s.Rect.localRotation = Quaternion.Euler(0f, 0f, s.Spin * s.Age);
            var c = coinImage.color; c.a *= 1f - k * k; s.Image.color = c;
        }

        // "+$40" slides down out of the wallet and fades.
        for (int i = labels.Count - 1; i >= 0; i--)
        {
            var (text, age) = labels[i];
            age += dt;
            if (text == null) { labels.RemoveAt(i); continue; }
            if (age >= LabelSeconds) { Destroy(text.gameObject); labels.RemoveAt(i); continue; }
            labels[i] = (text, age);
            float k = age / LabelSeconds;
            float pop = age < 0.15f ? Mathf.Lerp(0.6f, 1.15f, age / 0.15f) : Mathf.Lerp(1.15f, 1f, Mathf.Clamp01((age - 0.15f) / 0.2f));
            text.rectTransform.localScale = new Vector3(pop, pop, 1f);
            text.rectTransform.anchoredPosition = new Vector2(0f, -wallet.rect.height * 0.95f - 30f * (1f - (1f - k) * (1f - k)));
            text.alpha = k < 0.7f ? 1f : 1f - (k - 0.7f) / 0.3f;
        }
    }
}
