using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Offers the story-triggered camera purchase and creates a fallback panel when needed.</summary>
public sealed class CameraPurchaseUI : MonoBehaviour
{
    private const string HasCameraPlayerPrefsKey = "HasCamera";

    public static CameraPurchaseUI Instance { get; private set; }
    public static bool HasCamera => PlayerPrefs.GetInt(HasCameraPlayerPrefsKey, 0) == 1;
    private static Image cameraHudImage;

    [SerializeField] private GameObject panel;
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text priceText;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private Button buyButton;
    [SerializeField] private Button skipButton;
    [SerializeField, Min(0)] private int cameraPrice = 160;

    private int currentMoney;
    private Func<int, bool> spendMoney;
    private Action<bool> decisionCallback;
    private float timeScaleBeforePrompt;
    private bool promptOpen;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;

        if (panel == null && gameObject.name == "CameraChoicePanel")
            panel = gameObject;
        if (panel == null)
        {
            Transform existing = FindNamedTransform("CameraChoicePanel");
            if (existing != null)
                panel = existing.gameObject;
        }
        if (panel == null)
            CreateFallbackPanel();

        ResolveReferences();
        if (buyButton != null)
        {
            buyButton.onClick.RemoveListener(BuyCamera);
            buyButton.onClick.AddListener(BuyCamera);
        }
        if (skipButton != null)
        {
            skipButton.onClick.RemoveListener(SkipCamera);
            skipButton.onClick.AddListener(SkipCamera);
        }
        if (panel != null)
            panel.SetActive(false);
    }

    private void OnDestroy()
    {
        if (buyButton != null) buyButton.onClick.RemoveListener(BuyCamera);
        if (skipButton != null) skipButton.onClick.RemoveListener(SkipCamera);
        if (promptOpen)
            Time.timeScale = timeScaleBeforePrompt;
        CursorUIState.ReleaseFreeCursor(this);
        if (Instance == this) Instance = null;
    }

    public void Show(int playerMoney, Func<int, bool> spend, Action<bool> onFinished)
    {
        ResolveReferences();
        currentMoney = Mathf.Max(0, playerMoney);
        spendMoney = spend;
        decisionCallback = onFinished;

        bool ownsCamera = HasCamera;
        bool canAfford = currentMoney >= cameraPrice && !ownsCamera;
        if (titleText != null)
            titleText.text = "B\u1EA1n c\u00F3 mu\u1ED1n mua M\u00E1y \u1EA2nh?";
        if (priceText != null)
            priceText.text = $"Gi\u00E1: {cameraPrice} | B\u1EA1n c\u00F3: {currentMoney}";
        if (statusText != null)
            statusText.text = ownsCamera ? "B\u1EA1n \u0111\u00E3 c\u00F3 m\u00E1y \u1EA3nh." :
                canAfford ? string.Empty : "Ch\u01B0a \u0111\u1EE7 ti\u1EC1n \u0111\u1EC3 mua m\u00E1y \u1EA3nh.";
        if (buyButton != null)
            buyButton.interactable = canAfford;

        timeScaleBeforePrompt = Time.timeScale;
        promptOpen = true;
        Time.timeScale = 0f;
        panel.SetActive(true);
        CursorUIState.RequestFreeCursor(this);
    }

    private void BuyCamera()
    {
        if (currentMoney < cameraPrice || spendMoney == null || !spendMoney(cameraPrice))
        {
            currentMoney = PlayerEconomy.Instance != null ? PlayerEconomy.Instance.Money : currentMoney;
            if (statusText != null)
                statusText.text = "Ch\u01B0a \u0111\u1EE7 ti\u1EC1n \u0111\u1EC3 mua m\u00E1y \u1EA3nh.";
            if (priceText != null)
                priceText.text = $"Gi\u00E1: {cameraPrice} | B\u1EA1n c\u00F3: {currentMoney}";
            if (buyButton != null)
                buyButton.interactable = currentMoney >= cameraPrice;
            return;
        }

        PlayerPrefs.SetInt(HasCameraPlayerPrefsKey, 1);
        PlayerPrefs.Save();
        SetCameraOwnedIconVisible(true);
        CloseAndFinish(true);
    }

    private void SkipCamera()
    {
        CloseAndFinish(false);
    }

    private void CloseAndFinish(bool boughtCamera)
    {
        if (panel != null) panel.SetActive(false);
        if (promptOpen)
        {
            promptOpen = false;
            Time.timeScale = timeScaleBeforePrompt;
        }
        CursorUIState.ReleaseFreeCursor(this);
        Action<bool> callback = decisionCallback;
        decisionCallback = null;
        spendMoney = null;
        callback?.Invoke(boughtCamera);
    }

    private void ResolveReferences()
    {
        if (panel == null) return;
        TMP_Text[] texts = panel.GetComponentsInChildren<TMP_Text>(true);
        foreach (TMP_Text text in texts)
        {
            switch (text.gameObject.name)
            {
                case "TitleText": titleText = text; break;
                case "PriceText": priceText = text; break;
                case "StatusText": statusText = text; break;
            }
        }
        Button[] buttons = panel.GetComponentsInChildren<Button>(true);
        foreach (Button button in buttons)
        {
            if (button.gameObject.name == "BuyButton") buyButton = button;
            else if (button.gameObject.name == "SkipButton") skipButton = button;
        }
    }

    private static Transform FindNamedTransform(string objectName)
    {
        Transform[] transforms = FindObjectsOfType<Transform>(true);
        foreach (Transform candidate in transforms)
            if (candidate.name == objectName)
                return candidate;
        return null;
    }

    public static void ConfigureCameraOwnedIcon(Sprite iconSprite)
    {
        if (iconSprite == null)
            return;

        if (cameraHudImage == null)
        {
            Transform canvasTransform = FindNamedTransform("Canvas");
            Canvas canvas = canvasTransform != null ? canvasTransform.GetComponent<Canvas>() : null;
            if (canvas == null)
                canvas = FindObjectOfType<Canvas>();
            if (canvas == null)
                return;

            Transform existing = canvas.transform.Find("CameraOwnedIcon");
            if (existing != null)
                cameraHudImage = existing.GetComponent<Image>();
            if (cameraHudImage == null)
            {
                GameObject iconObject = new GameObject("CameraOwnedIcon", typeof(RectTransform),
                    typeof(CanvasRenderer), typeof(Image));
                iconObject.transform.SetParent(canvas.transform, false);
                RectTransform rect = iconObject.GetComponent<RectTransform>();
                rect.anchorMin = rect.anchorMax = new Vector2(1f, 1f);
                rect.pivot = new Vector2(1f, 1f);
                rect.anchoredPosition = new Vector2(-305f, -28f);
                rect.sizeDelta = new Vector2(82f, 62f);
                cameraHudImage = iconObject.GetComponent<Image>();
                cameraHudImage.preserveAspect = true;
                cameraHudImage.raycastTarget = false;
            }
        }

        cameraHudImage.sprite = iconSprite;
        cameraHudImage.preserveAspect = true;
        SetCameraOwnedIconVisible(HasCamera);
    }

    private static void SetCameraOwnedIconVisible(bool visible)
    {
        if (cameraHudImage != null)
            cameraHudImage.gameObject.SetActive(visible);
    }

    private void CreateFallbackPanel()
    {
        GameObject canvasObject = new GameObject("CameraChoiceCanvas", typeof(RectTransform),
            typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 300;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);

        panel = new GameObject("CameraChoicePanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        panel.transform.SetParent(canvasObject.transform, false);
        RectTransform panelRect = panel.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0.5f, 0.5f);
        panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.sizeDelta = new Vector2(900f, 430f);
        panel.GetComponent<Image>().color = new Color(0.93f, 0.88f, 0.76f, 0.98f);

        titleText = CreateText("TitleText", "B\u1EA1n c\u00F3 mu\u1ED1n mua M\u00E1y \u1EA2nh?", 38f,
            new Vector2(0f, 130f), new Vector2(800f, 70f));
        priceText = CreateText("PriceText", string.Empty, 30f,
            new Vector2(0f, 45f), new Vector2(800f, 65f));
        statusText = CreateText("StatusText", string.Empty, 25f,
            new Vector2(0f, -25f), new Vector2(800f, 60f));
        buyButton = CreateButton("BuyButton", "Mua", new Vector2(-180f, -115f));
        skipButton = CreateButton("SkipButton", "B\u1ECF qua", new Vector2(180f, -115f));
    }

    private TMP_Text CreateText(string objectName, string value, float size, Vector2 position, Vector2 dimensions)
    {
        GameObject textObject = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer),
            typeof(TextMeshProUGUI));
        textObject.transform.SetParent(panel.transform, false);
        RectTransform rect = textObject.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = dimensions;
        TMP_Text text = textObject.GetComponent<TMP_Text>();
        text.text = value;
        text.fontSize = size;
        text.alignment = TextAlignmentOptions.Center;
        text.color = new Color(0.26f, 0.18f, 0.12f, 1f);
        text.enableWordWrapping = true;
        TMP_FontAsset vietnameseFont = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
        if (vietnameseFont != null) text.font = vietnameseFont;
        return text;
    }

    private Button CreateButton(string objectName, string label, Vector2 position)
    {
        GameObject buttonObject = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer),
            typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(panel.transform, false);
        RectTransform rect = buttonObject.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(230f, 76f);
        buttonObject.GetComponent<Image>().color = new Color(0.86f, 0.66f, 0.52f, 1f);
        CreateTextChild(buttonObject.transform, label);
        return buttonObject.GetComponent<Button>();
    }

    private static void CreateTextChild(Transform parent, string value)
    {
        GameObject textObject = new GameObject("Text (TMP)", typeof(RectTransform), typeof(CanvasRenderer),
            typeof(TextMeshProUGUI));
        textObject.transform.SetParent(parent, false);
        RectTransform rect = textObject.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        TMP_Text text = textObject.GetComponent<TMP_Text>();
        text.text = value;
        text.fontSize = 30f;
        text.alignment = TextAlignmentOptions.Center;
        text.color = new Color(0.26f, 0.18f, 0.12f, 1f);
        text.raycastTarget = false;
        TMP_FontAsset vietnameseFont = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
        if (vietnameseFont != null) text.font = vietnameseFont;
    }
}
