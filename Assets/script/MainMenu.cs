using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class MainMenu : MonoBehaviour
{
    [SerializeField] private AudioSource menuMusic;
    [SerializeField] private AudioClip clickSfx;
    [SerializeField] private Slider musicSlider;
    [SerializeField] private Slider soundSlider;

    private const string MusicKey = "Audio.Music";
    private const string EffectsKey = "Audio.Effects";

    private void Awake()
    {
        if (menuMusic == null)
        {
            GameObject menuMusicObject = FindSceneObject("BGM_Menu");
            if (menuMusicObject != null)
                menuMusic = menuMusicObject.GetComponent<AudioSource>();
        }

        Transform settings = FindSceneObject("setting")?.transform;
        TMP_Text musicLabel = FindVolumeLabel(settings, "music");
        TMP_Text soundLabel = FindVolumeLabel(settings, "sound");

        if (musicSlider == null && musicLabel != null)
            musicSlider = CreateSliderBesideLabel("MusicVolumeSlider", musicLabel);
        if (soundSlider == null && soundLabel != null)
            soundSlider = CreateSliderBesideLabel("SoundVolumeSlider", soundLabel);

        ConfigureSlider(musicSlider, MusicKey, SoundSettings.Music, ApplyMusicVolume);
        ConfigureSlider(soundSlider, EffectsKey, SoundSettings.Effects, ApplyEffectsVolume);

        SoundSettings.RegisterMusicSource(menuMusic);

        UIAudioManager.Ensure(clickSfx);
    }

    private void OnEnable()
    {
        CursorUIState.RequestFreeCursor(this);
    }

    private void OnDisable()
    {
        PlayerPrefs.Save();
        CursorUIState.ReleaseFreeCursor(this);
    }

    private void OnDestroy()
    {
        SoundSettings.UnregisterMusicSource(menuMusic);
    }

    private static GameObject FindSceneObject(string objectName)
    {
        foreach (Transform item in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include,
                     FindObjectsSortMode.None))
            if (item.gameObject.scene.IsValid() && item.gameObject.name == objectName)
                return item.gameObject;
        return null;
    }

    private static TMP_Text FindVolumeLabel(Transform settings, string label)
    {
        if (settings == null)
            return null;

        foreach (TMP_Text text in settings.GetComponentsInChildren<TMP_Text>(true))
            if (string.Equals(text.text.Trim(), label, System.StringComparison.OrdinalIgnoreCase))
                return text;
        return null;
    }

    private static Slider CreateSliderBesideLabel(string objectName, TMP_Text label)
    {
        RectTransform labelRect = label.rectTransform;
        RectTransform parentRect = labelRect.parent as RectTransform;
        if (parentRect == null)
            return null;

        float width = Mathf.Clamp(parentRect.rect.width * 0.30f, 210f, 300f);
        const float x = 90f;

        RectTransform sliderRect = CreateRect(parentRect, objectName, x,
            labelRect.anchoredPosition.y, width, 34f);
        Image background = sliderRect.gameObject.AddComponent<Image>();
        background.color = new Color(1f, 1f, 1f, 0.01f);

        Slider slider = sliderRect.gameObject.AddComponent<Slider>();
        Image track = CreateImage(sliderRect, "Track", width, 11f,
            new Color32(24, 56, 73, 255));
        Image fill = CreateImage(track.transform, "Fill", 0f, 0f,
            new Color32(255, 202, 100, 255));
        RectTransform handleArea = CreateRect(sliderRect, "Handle Area", 0f, 0f, width, 34f);
        Image handle = CreateImage(handleArea, "Handle", 22f, 26f,
            new Color32(255, 248, 224, 255));

        slider.fillRect = fill.rectTransform;
        slider.handleRect = handle.rectTransform;
        slider.targetGraphic = handle;
        slider.minValue = 0f;
        slider.maxValue = 1f;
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
        RectTransform rect = CreateRect(parent, objectName, 0f, 0f, width, height);
        Image image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        return image;
    }

    private void ConfigureSlider(Slider slider, string key, float defaultValue,
        UnityEngine.Events.UnityAction<float> onChanged)
    {
        if (slider == null)
            return;

        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.SetValueWithoutNotify(Mathf.Clamp01(PlayerPrefs.GetFloat(key, defaultValue)));
        slider.onValueChanged.RemoveListener(onChanged);
        slider.onValueChanged.AddListener(onChanged);
    }

    private void ApplyMusicVolume(float volume)
    {
        SoundSettings.SetMusicVolume(volume);
    }

    private void ApplyEffectsVolume(float volume)
    {
        PlayerPrefs.SetFloat(EffectsKey, volume);
        PlayerOrderInteraction player = Object.FindFirstObjectByType<PlayerOrderInteraction>();
        if (player != null)
            player.ApplySoundSettings();
    }

    public void PlayGame()
    {
        CursorUIState.ForceLockCursor();
        PlayerEconomy.ResetSessionMoney();
        TimeController.ResetSessionProgress();
        PlayerPrefs.DeleteKey("HasCamera");
        PlayerPrefs.DeleteKey("FarmShopTutorialPending");
        PlayerPrefs.DeleteKey("FarmShopTutorialStage");
        PlayerPrefs.Save();
        SceneManager.LoadScene("Intro");
    }
}
