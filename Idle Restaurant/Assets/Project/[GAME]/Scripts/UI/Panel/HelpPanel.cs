using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// The Help screen. Any tap that is not on one of its buttons closes it (back to the kitchen), and "Show me again"
// closes it too as it starts the lesson - it used to start the lesson behind the still-open, paused Help screen.
public class HelpPanel : Panel, IPointerClickHandler
{
    private void Awake()
    {
        var again = transform.Find("HelpCard/TeachMeBTN");
        if (again != null && again.TryGetComponent<Button>(out var button)) button.onClick.AddListener(Close);
        Credit();
    }

    // The live weather's source, as its licence asks (CafeWeather: MET Norway, CC BY 4.0): a small line under the card,
    // in a copy of the tip's own text.
    private void Credit()
    {
        var card = transform.Find("HelpCard") as RectTransform;
        var tip = transform.Find("HelpCard/Tip/Label");
        if (card == null || tip == null || card.Find("Credit") != null) return;
        var line = Instantiate(tip.gameObject, card);
        line.name = "Credit";
        var text = line.GetComponent<TMPro.TMP_Text>();
        text.text = "Weather data: MET Norway (CC BY 4.0)";
        text.fontSize = Mathf.Max(12f, text.fontSize * 0.6f);
        text.alignment = TMPro.TextAlignmentOptions.Center;
        text.color = UITokens.WithAlpha(UITokens.Colors.Ink, 0.45f);
        text.raycastTarget = false;
        var r = (RectTransform)line.transform;
        r.anchorMin = new Vector2(0f, 0f);
        r.anchorMax = new Vector2(1f, 0f);
        r.pivot = new Vector2(0.5f, 1f);
        r.sizeDelta = new Vector2(0f, 26f);
        r.anchoredPosition = new Vector2(0f, -6f);
    }

    // Buttons take their own clicks; everything else (the dimmed backdrop, the card's empty space, its text) ends up here.
    public void OnPointerClick(PointerEventData eventData) => Close();

    private void Close()
    {
        EventManager.OnClick.Invoke();
        EventManager.OnLevelContine.Invoke();
    }
}
