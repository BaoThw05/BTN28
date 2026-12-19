using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;

public sealed class SoundSettings
{
    const string MusicKey = "Audio.Music";
    const string EffectsKey = "Audio.Effects";
    private static readonly HashSet<AudioSource> musicSources = new HashSet<AudioSource>();
    public static float Music => Mathf.Clamp01(PlayerPrefs.GetFloat(MusicKey, .3f));
    public static float Effects => Mathf.Clamp01(PlayerPrefs.GetFloat(EffectsKey, 1f));

    public static void SetMusicVolume(float volume)
    {
        PlayerPrefs.SetFloat(MusicKey, Mathf.Clamp01(volume));
        ApplyMusicVolumes();
        ApplyPlayerVolumes();
    }

    public static void SetEffectsVolume(float volume)
    {
        PlayerPrefs.SetFloat(EffectsKey, Mathf.Clamp01(volume));
        ApplyPlayerVolumes();
    }

    private static void ApplyPlayerVolumes()
    {
        PlayerOrderInteraction player = Object.FindFirstObjectByType<PlayerOrderInteraction>();
        if (player != null)
            player.ApplySoundSettings();
    }

    public static void RegisterMusicSource(AudioSource source)
    {
        if (source == null) return;
        musicSources.Add(source);
        source.volume = Music;
    }

    public static void UnregisterMusicSource(AudioSource source)
    {
        if (source != null)
            musicSources.Remove(source);
    }

    private static void ApplyMusicVolumes()
    {
        musicSources.RemoveWhere(source => source == null);
        foreach (AudioSource source in musicSources)
            source.volume = Music;
    }

    readonly MonoBehaviour owner;
    readonly Texture2D paper;
    readonly AudioSource menuMusic;
    PlayerOrderInteraction player;
    readonly Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    readonly Color ink = new Color32(26, 60, 78, 255);
    readonly Color cream = new Color32(255, 248, 224, 255);
    readonly Color gold = new Color32(255, 202, 100, 255);
    GameObject overlay;
    float previousScale;
    public bool IsOpen => overlay != null && overlay.activeSelf;
    public static bool BlocksInput { get; private set; }

    public SoundSettings(MonoBehaviour owner, Texture2D paper, AudioSource menuMusic = null)
    {
        this.owner = owner;
        this.paper = paper;
        this.menuMusic = menuMusic;
        if (menuMusic != null) menuMusic.volume = Music;
    }

    public void Open()
    {
        if (IsOpen) return;
        if (overlay == null) Build();
        previousScale = Time.timeScale;
        Time.timeScale = 0f;
        BlocksInput = true;
        CursorUIState.RequestFreeCursor(overlay);
        overlay.SetActive(true);
    }

    public void Close()
    {
        if (!IsOpen) return;
        overlay.SetActive(false);
        PlayerPrefs.Save();
        Time.timeScale = previousScale;
        BlocksInput = false;
        CursorUIState.ReleaseFreeCursor(overlay);
    }

    void Build()
    {
        overlay = new GameObject("Audio settings", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster));
        overlay.transform.SetParent(owner.transform, false);
        Canvas canvas = overlay.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32000;
        CanvasScaler scaler = overlay.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(900, 720);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        Image shade = Box(canvas.transform, "Dim", 0, 0, 0, 0, new Color(0.03f, .08f, .12f, .62f));
        shade.rectTransform.anchorMin = Vector2.zero;
        shade.rectTransform.anchorMax = Vector2.one;
        RectTransform sheet = Rect(shade.transform, "Note", 0, 0, 780, 700);
        sheet.gameObject.AddComponent<RawImage>().texture = paper;
        Label(sheet, "ÂM THANH", 0, 151, 460, 38, cream, TextAnchor.MiddleCenter);
        AddRow(sheet, "Nhạc nền", MusicKey, Music, 68);
        AddRow(sheet, "Hiệu ứng", EffectsKey, Effects, -49);
        Image done = Box(sheet, "Done", 0, -183, 192, 54, gold);
        Button button = done.gameObject.AddComponent<Button>();
        button.targetGraphic = done;
        button.onClick.AddListener(Close);
        Label(done.transform, "Xong", 0, 0, 180, 25, ink, TextAnchor.MiddleCenter);
    }

    void AddRow(Transform parent, string title, string key, float value, float y)
    {
        Label(parent, title, -105, y, 230, 25, cream, TextAnchor.MiddleLeft);
        Text percent = Label(parent, "", 165, y, 110, 24, cream, TextAnchor.MiddleRight);
        RectTransform row = Rect(parent, title, 0, y - 42, 460, 44);
        row.gameObject.AddComponent<Image>().color = Color.clear;
        Slider slider = row.gameObject.AddComponent<Slider>();
        Image track = Box(row, "Track", 0, 0, 440, 12, ink);
        Image fill = Box(track.transform, "Level", 0, 0, 0, 0, gold);
        RectTransform handleArea = Rect(row, "Travel", 0, 0, 440, 32);
        Image handle = Box(handleArea, "Thumb", 0, 0, 20, 0, cream);
        slider.fillRect = fill.rectTransform;
        slider.handleRect = handle.rectTransform;
        slider.targetGraphic = handle;
        slider.SetValueWithoutNotify(value);
        percent.text = Mathf.RoundToInt(value * 100) + "%";
        slider.onValueChanged.AddListener(level =>
        {
            PlayerPrefs.SetFloat(key, level);
            percent.text = Mathf.RoundToInt(level * 100) + "%";
            if (menuMusic != null) menuMusic.volume = Music;
            else
            {
                if (player == null) player = Object.FindFirstObjectByType<PlayerOrderInteraction>();
                if (player != null) player.ApplySoundSettings();
            }
        });
    }

    static RectTransform Rect(Transform parent, string name, float x, float y, float w, float h)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.sizeDelta = new Vector2(w, h);
        rect.anchoredPosition = new Vector2(x, y);
        return rect;
    }

    static Image Box(Transform parent, string name, float x, float y, float w, float h, Color color)
    {
        Image image = Rect(parent, name, x, y, w, h).gameObject.AddComponent<Image>();
        image.color = color;
        return image;
    }

    Text Label(Transform parent, string title, float x, float y, float width, int size, Color color, TextAnchor align)
    {
        Text label = Rect(parent, title, x, y, width, 54).gameObject.AddComponent<Text>();
        label.font = font;
        label.fontSize = size;
        label.fontStyle = FontStyle.Bold;
        label.alignment = align;
        label.color = color;
        label.text = title;
        label.raycastTarget = false;
        return label;
    }
}
