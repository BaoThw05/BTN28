using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Điều khiển pause và tạo bảng âm thanh trong các scene gameplay.</summary>
public class GameController : MonoBehaviour
{
    [SerializeField] private GameObject escObject;
    [SerializeField] private bool hideOnStart = true;
    [SerializeField] private GameObject audioPaperObject;
    [SerializeField] private AudioClip clickSfx;
    [SerializeField] private Slider musicSlider;
    [SerializeField] private Slider soundSlider;

    private bool isOpen;
    private bool cursorToggleOpen;
    private float timeScaleBeforePause = 1f;
    private Button[] pauseCancelButtons = System.Array.Empty<Button>();
    private void Start()
    {
        BindAudioSliders();
        UIAudioManager.Ensure(clickSfx);

        if (escObject == null)
        {
            Debug.LogWarning("GameController chưa được gán GameObject pause.", this);
            return;
        }

        if (hideOnStart)
            escObject.SetActive(false);

        isOpen = escObject.activeSelf;
        pauseCancelButtons = escObject.GetComponentsInChildren<Button>(true);
        foreach (Button button in pauseCancelButtons)
        {
            if (button.gameObject.name.Equals("cancel", System.StringComparison.OrdinalIgnoreCase))
            {
                button.onClick.RemoveListener(CloseEscObject);
                button.onClick.AddListener(CloseEscObject);
            }
        }

        SetOptionExitVisible(isOpen);
        if (isOpen)
            PauseGame();
    }

    private void Update()
    {
        bool shopSessionActive = ShopUI.Instance != null && ShopUI.Instance.HasActiveSession;
        if (shopSessionActive)
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                ShopUI.Instance.CloseAll();
                isOpen = false;
                CursorUIState.ForceLockCursor();
            }
            return;
        }

        if (cursorToggleOpen)
        {
            if (Input.GetKeyDown(KeyCode.I))
            {
                cursorToggleOpen = false;
                CursorUIState.ReleaseFreeCursor(this);
            }
            return;
        }

        if (Input.GetKeyDown(KeyCode.I))
        {
            if (FridgeUI.IsOpen || TutorialManager.IsDialogueOpen || CursorUIState.IsUIOpen)
                return;

            cursorToggleOpen = true;
            CursorUIState.RequestFreeCursor(this);
            return;
        }

        if (escObject != null && isOpen != escObject.activeSelf)
        {
            isOpen = escObject.activeSelf;
            SetOptionExitVisible(isOpen);
            if (isOpen)
                PauseGame();
            else
            {
                ResumeGame();
            }
        }

        if (!isOpen && (DayTransitionScreen.IsTransitioning || Time.timeScale <= 0f))
            return;

        if (!Input.GetKeyDown(KeyCode.Escape))
            return;

        if (escObject != null)
            ToggleEscObject();
    }

    private void OnDisable()
    {
        if (isOpen)
            ResumeGame();
        PlayerPrefs.Save();
    }

    private void OnDestroy()
    {
        foreach (Button button in pauseCancelButtons)
            if (button != null)
                button.onClick.RemoveListener(CloseEscObject);
        CursorUIState.ReleaseFreeCursor(this);
    }

    private void BindAudioSliders()
    {
        Transform settingsPage = FindExactChild(escObject != null ? escObject.transform : transform, "setting");
        if (settingsPage == null)
        {
            settingsPage = escObject != null ? escObject.transform : transform;
        }
        Transform pauseRoot = escObject != null ? escObject.transform : settingsPage;

        // Page and paper images fill a large rect and otherwise intercept clicks
        // intended for sibling tabs (Inventory/Setting/Exit).
        Image pageBackground = settingsPage.GetComponent<Image>();
        if (pageBackground != null)
            pageBackground.raycastTarget = false;
        foreach (TMP_Text label in settingsPage.GetComponentsInChildren<TMP_Text>(true))
            label.raycastTarget = false;
        if (audioPaperObject != null)
        {
            Image paperBackground = audioPaperObject.GetComponent<Image>();
            if (paperBackground != null)
                paperBackground.raycastTarget = false;
        }

        if (musicSlider == null)
            musicSlider = FindSlider(settingsPage, "Music Volume Slider", "MusicSlider", "musicSlider");
        if (soundSlider == null)
            soundSlider = FindSlider(settingsPage, "Sound Volume Slider", "SoundSlider", "soundSlider");
        if (musicSlider == null)
            musicSlider = FindSlider(pauseRoot, "Music Volume Slider", "MusicSlider", "musicSlider");
        if (soundSlider == null)
            soundSlider = FindSlider(pauseRoot, "Sound Volume Slider", "SoundSlider", "soundSlider");

        // Support existing sliders even if they still have Unity's default "Slider" name.
        Slider[] existingSliders = pauseRoot.GetComponentsInChildren<Slider>(true);
        if (musicSlider == null && existingSliders.Length > 0)
            musicSlider = existingSliders[0];
        if (soundSlider == null && existingSliders.Length > 1 && existingSliders[1] != musicSlider)
            soundSlider = existingSliders[1];

        TMP_Text musicLabel = FindLabel(settingsPage, "music");
        TMP_Text soundLabel = FindLabel(settingsPage, "sound");
        RectTransform sliderParent = audioPaperObject != null
            ? audioPaperObject.transform as RectTransform
            : settingsPage as RectTransform;
        bool kitchenLayout = string.Equals(gameObject.scene.name, "Kitchen",
            System.StringComparison.OrdinalIgnoreCase);
        if (sliderParent != null && musicSlider == null && musicLabel != null)
            musicSlider = CreateFallbackSlider(sliderParent, "Music Volume Slider", musicLabel.rectTransform,
                kitchenLayout, SoundSettings.Music);
        if (sliderParent != null && soundSlider == null && soundLabel != null)
            soundSlider = CreateFallbackSlider(sliderParent, "Sound Volume Slider", soundLabel.rectTransform,
                kitchenLayout, SoundSettings.Effects);

        BindSlider(musicSlider, SoundSettings.Music, SoundSettings.SetMusicVolume, "Music");
        BindSlider(soundSlider, SoundSettings.Effects, SoundSettings.SetEffectsVolume, "Sound");
    }

    private static Slider FindSlider(Transform root, params string[] acceptedNames)
    {
        foreach (Slider candidate in root.GetComponentsInChildren<Slider>(true))
        {
            foreach (string acceptedName in acceptedNames)
                if (string.Equals(candidate.gameObject.name, acceptedName,
                        System.StringComparison.OrdinalIgnoreCase))
                    return candidate;
        }
        return null;
    }

    private static TMP_Text FindLabel(Transform root, string label)
    {
        foreach (TMP_Text text in root.GetComponentsInChildren<TMP_Text>(true))
            if (string.Equals(text.text.Trim(), label, System.StringComparison.OrdinalIgnoreCase))
                return text;
        return null;
    }

    private static Transform FindExactChild(Transform root, string objectName)
    {
        if (root.name == objectName)
            return root;
        foreach (Transform child in root)
        {
            Transform match = FindExactChild(child, objectName);
            if (match != null)
                return match;
        }
        return null;
    }

    private static void BindSlider(Slider slider, float value,
        UnityEngine.Events.UnityAction<float> onChanged, string label)
    {
        if (slider == null)
        {
            Debug.LogWarning($"Không tìm thấy slider {label} trong UI Setting.");
            return;
        }

        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.SetValueWithoutNotify(Mathf.Clamp01(value));
        slider.onValueChanged.RemoveListener(onChanged);
        slider.onValueChanged.AddListener(onChanged);
    }

    private static Slider CreateFallbackSlider(RectTransform parent, string objectName,
        RectTransform label, bool besideLabel, float initialValue)
    {
        Vector3 labelCenterLocal = parent.InverseTransformPoint(label.TransformPoint(label.rect.center));
        float width = Mathf.Clamp(parent.rect.width * 0.3f, 210f, 300f);
        float x = besideLabel ? 90f : labelCenterLocal.x;
        float y = besideLabel ? labelCenterLocal.y : labelCenterLocal.y - 62f;
        RectTransform root = CreateRect(parent, objectName, x, y, width, 34f);
        root.gameObject.AddComponent<Image>().color = new Color(1f, 1f, 1f, 0.01f);
        Slider slider = root.gameObject.AddComponent<Slider>();

        Image track = CreateImage(root, "Track", width, 12f, new Color32(24, 56, 73, 255));
        Image fill = CreateImage(track.transform, "Fill", 0f, 0f, new Color32(255, 202, 100, 255));
        fill.rectTransform.anchorMin = Vector2.zero;
        fill.rectTransform.anchorMax = Vector2.one;
        fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;
        RectTransform handleArea = CreateRect(root, "Handle Area", 0f, 0f, width, 34f);
        Image handle = CreateImage(handleArea, "Handle", 22f, 26f, new Color32(255, 248, 224, 255));

        slider.fillRect = fill.rectTransform;
        slider.handleRect = handle.rectTransform;
        slider.targetGraphic = handle;
        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.SetValueWithoutNotify(Mathf.Clamp01(initialValue));
        return slider;
    }

    private static RectTransform CreateRect(Transform parent, string objectName,
        float x, float y, float width, float height)
    {
        RectTransform rect = new GameObject(objectName, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(width, height);
        rect.anchoredPosition = new Vector2(x, y);
        return rect;
    }

    private static Image CreateImage(Transform parent, string objectName,
        float width, float height, Color color)
    {
        Image image = CreateRect(parent, objectName, 0f, 0f, width, height).gameObject.AddComponent<Image>();
        image.color = color;
        return image;
    }

    private void PauseGame()
    {
        timeScaleBeforePause = Time.timeScale;
        Time.timeScale = 0f;
        CursorUIState.RequestFreeCursor(this);
    }

    private void ResumeGame()
    {
        Time.timeScale = timeScaleBeforePause > 0f ? timeScaleBeforePause : 1f;
        CursorUIState.ReleaseFreeCursor(this);
    }

    public void ToggleEscObject()
    {
        if (escObject == null)
            return;

        if (!isOpen)
        {
            escObject.SetActive(true);
            SetOptionExitVisible(true);
            PauseGame();
            isOpen = true;
        }
        else
        {
            CloseEscObject();
        }
    }

    public void CloseEscObject()
    {
        if (escObject != null)
            escObject.SetActive(false);
        SetOptionExitVisible(false);
        PlayerPrefs.Save();
        isOpen = false;
        ResumeGame();
    }

    private void SetOptionExitVisible(bool visible)
    {
        if (ShopUI.Instance != null)
            ShopUI.Instance.SetOptionExitVisible(visible);
    }

}
