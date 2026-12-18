using System;
using System.Collections.Generic;
using UnityEngine;
using TMPro;
using UnityEngine.Events;

/// <summary>Nguồn thời gian duy nhất cho đồng hồ, ánh sáng ngày đêm và skybox.</summary>
public class TimeController : MonoBehaviour
{
    public static TimeController Instance { get; private set; }
    public event Action<int> NightEnded;

    [Header("Thời gian trong game")]
    [SerializeField, Min(1f)] private float dayDurationSeconds = 600f;
    [SerializeField, Range(0f, 24f)] private float startHour = 6f;
    [SerializeField] private TMP_Text timeText;
    [SerializeField] private TMP_Text nightText;
    [SerializeField, Min(1)] private int thirdNightEventNumber = 3;
    [SerializeField] private UnityEvent onNightEnded;
    [SerializeField] private UnityEvent onThirdNightEnded;

    [Header("Mốc bình minh và hoàng hôn")]
    [SerializeField, Range(0f, 24f)] private float sunriseHour = 6f;
    [SerializeField, Range(0f, 24f)] private float sunsetHour = 18f;

    [Header("4 Skybox theo thời điểm")]
    [SerializeField] private Material midnightSkybox;
    [SerializeField] private Material dawnSkybox;
    [SerializeField] private Material daySkybox;
    [SerializeField] private Material sunsetSkybox;
    [SerializeField, Range(0f, 24f)] private float dawnSkyStartHour = 5f;
    [SerializeField, Range(0f, 24f)] private float daySkyStartHour = 8f;
    [SerializeField, Range(0f, 24f)] private float sunsetSkyStartHour = 17f;
    [SerializeField, Range(0f, 24f)] private float midnightSkyStartHour = 21f;
    [SerializeField] private Color midnightSkyTint = new Color(.55f, .62f, .85f, 1f);
    [SerializeField] private Color dawnSkyTint = new Color(1f, .72f, .55f, 1f);
    [SerializeField] private Color daySkyTint = Color.white;
    [SerializeField] private Color sunsetSkyTint = new Color(1f, .62f, .42f, 1f);

    [Header("Ánh sáng")]
    [SerializeField] private Light sunLight;
    [SerializeField] private Light moonLight;
    [SerializeField] private DayNightController dayNightController;
    [SerializeField] private Color dayAmbientLight = new Color(.65f, .65f, .65f, 1f);
    [SerializeField] private Color nightAmbientLight = new Color(.08f, .10f, .2f, 1f);
    [SerializeField, Min(0f)] private float maxSunLightIntensity = 1f;
    [SerializeField, Min(0f)] private float maxMoonLightIntensity = .2f;

    public float CurrentHour { get; private set; }
    public float NormalizedDay => CurrentHour / 24f;
    public float SunRotationAngle { get; private set; }
    public int NightNumber { get; private set; } = 1;
    public int ServedToday { get; private set; }
    public int CustomerQuotaToday => GetCustomerQuotaForDay(NightNumber);
    public int ThirdNightEventNumber => thirdNightEventNumber;

    private const string NightPlayerPrefsKey = "BurgerNightNumber";
    private const string NightElapsedPlayerPrefsKey = "BurgerNightElapsedSeconds";
    private const string NightStartHourPlayerPrefsKey = "BurgerNightStartHour";
    private float elapsedNightSeconds;
    private float activeStartHour;
    private float previousTimeScale = 1f;
    private bool nightEndPending;
    private bool suppressNightEndScreen;
    private CustomerAI customerWaitingForNextDay;
    private readonly List<CustomerAI> inactiveSceneCustomers = new List<CustomerAI>();
    private int nextInactiveCustomerIndex;

    public static int GetCustomerQuotaForDay(int day)
    {
        if (day <= 1)
            return 3;
        if (day == 2)
            return 5;
        return 5;
    }

    public bool NotifyCustomerFinished(CustomerAI customer, bool countTowardQuota)
    {
        if (customer == null)
            return false;

        if (nightEndPending)
        {
            customerWaitingForNextDay = customer;
            customer.PauseForNextDay();
            return true;
        }

        if (countTowardQuota)
        {
            ServedToday++;
            if (ServedToday >= CustomerQuotaToday)
            {
                customerWaitingForNextDay = customer;
                customer.PauseForNextDay();
                EndNight();
                return true;
            }
        }

        if (!ActivateNextSceneCustomer(customer, ServedToday))
            customer.StartNextGuest(ServedToday);
        return true;
    }

    private bool ActivateNextSceneCustomer(CustomerAI currentCustomer, int guestIndex)
    {
        while (nextInactiveCustomerIndex < inactiveSceneCustomers.Count)
        {
            CustomerAI nextCustomer = inactiveSceneCustomers[nextInactiveCustomerIndex++];
            if (nextCustomer == null || nextCustomer == currentCustomer)
                continue;

            currentCustomer.PauseForNextDay();
            currentCustomer.gameObject.SetActive(false);
            nextCustomer.PrepareAsNextGuest(guestIndex);
            nextCustomer.gameObject.SetActive(true);
            return true;
        }

        return false;
    }

    private Material activeSkyboxAsset;
    private Material activeSkyboxInstance;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        NightNumber = Mathf.Max(1, PlayerPrefs.GetInt(NightPlayerPrefsKey, 1));
        elapsedNightSeconds = Mathf.Clamp(PlayerPrefs.GetFloat(NightElapsedPlayerPrefsKey, 0f),
            0f, Mathf.Max(1f, dayDurationSeconds));
        activeStartHour = Mathf.Repeat(PlayerPrefs.GetFloat(NightStartHourPlayerPrefsKey, startHour), 24f);
        float resumedProgress = elapsedNightSeconds / Mathf.Max(1f, dayDurationSeconds);
        CurrentHour = Mathf.Repeat(activeStartHour + resumedProgress * 24f, 24f);
        FindReferences();
        ConnectDayNightController();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            if (!nightEndPending)
                PlayerPrefs.SetFloat(NightElapsedPlayerPrefsKey, elapsedNightSeconds);
            PlayerPrefs.Save();
            Instance = null;
        }
        if (activeSkyboxInstance != null)
        {
            if (RenderSettings.skybox == activeSkyboxInstance)
                RenderSettings.skybox = activeSkyboxAsset;
            Destroy(activeSkyboxInstance);
        }
        if (nightEndPending)
        {
            Time.timeScale = previousTimeScale;
            CursorUIState.ReleaseFreeCursor(this);
        }
    }

    private void Start()
    {
        CacheInactiveSceneCustomers();
        UpdateClockText();
        UpdateNightText();
        UpdateDayNight();
        UpdateSkybox();
        StoryProgressionController.EnsureFor(this);
        if (elapsedNightSeconds >= dayDurationSeconds)
            EndNight();
    }

    private void CacheInactiveSceneCustomers()
    {
        inactiveSceneCustomers.Clear();
        nextInactiveCustomerIndex = 0;
        CustomerAI[] loadedCustomers = Resources.FindObjectsOfTypeAll<CustomerAI>();
        List<CustomerAI> sceneCustomers = new List<CustomerAI>();
        foreach (CustomerAI candidate in loadedCustomers)
        {
            if (candidate != null && candidate.gameObject.scene.IsValid() &&
                candidate.gameObject.scene == gameObject.scene)
                sceneCustomers.Add(candidate);
        }
        // Keep guest order predictable: the next scene instance follows the
        // order of customer objects in the Hierarchy (sibling order).
        sceneCustomers.Sort((a, b) => a.transform.GetSiblingIndex().CompareTo(b.transform.GetSiblingIndex()));
        CustomerAI[] customers = sceneCustomers.ToArray();
        CustomerAI firstCustomer = null;
        foreach (CustomerAI customer in customers)
        {
            if (customer == null || !customer.gameObject.activeInHierarchy)
                continue;

            if (IsPreferredFirstCustomer(customer))
            {
                firstCustomer = customer;
                break;
            }
            if (firstCustomer == null)
                firstCustomer = customer;
        }

        if (firstCustomer == null)
        {
            foreach (CustomerAI customer in customers)
            {
                if (customer == null)
                    continue;
                if (IsPreferredFirstCustomer(customer))
                {
                    firstCustomer = customer;
                    break;
                }
                if (firstCustomer == null)
                    firstCustomer = customer;
            }
        }

        if (firstCustomer != null)
        {
            Transform parent = firstCustomer.transform;
            while (parent != null)
            {
                if (!parent.gameObject.activeSelf)
                    parent.gameObject.SetActive(true);
                parent = parent.parent;
            }
            Debug.Log("Activated first customer: " + firstCustomer.name, firstCustomer);
        }
        else
        {
            Debug.LogWarning("No CustomerAI scene instances were found; no customer can be activated.", this);
        }

        foreach (CustomerAI customer in customers)
        {
            if (customer == null || customer == firstCustomer)
                continue;

            if (customer.gameObject.activeInHierarchy)
            {
                customer.PauseForNextDay();
                customer.gameObject.SetActive(false);
            }
            inactiveSceneCustomers.Add(customer);
        }
    }

    private static bool IsPreferredFirstCustomer(CustomerAI customer)
    {
        return customer != null && (customer.gameObject.name == "VIASS_Dman" ||
                                    customer.gameObject.name.StartsWith("VIASS_Dman ("));
    }

    private void Update()
    {
        if (!nightEndPending && !TutorialManager.IsTutorialActive && dayDurationSeconds > 0f)
        {
            elapsedNightSeconds += Time.deltaTime;
            PlayerPrefs.SetFloat(NightElapsedPlayerPrefsKey, elapsedNightSeconds);
            float progress = Mathf.Clamp01(elapsedNightSeconds / dayDurationSeconds);
            CurrentHour = Mathf.Repeat(activeStartHour + progress * 24f, 24f);
            if (elapsedNightSeconds >= dayDurationSeconds)
                EndNight();
        }

        UpdateClockText();
        UpdateNightText();
        UpdateDayNight();
        UpdateSkybox();
    }

    private void EndNight()
    {
        if (nightEndPending)
            return;

        nightEndPending = true;
        previousTimeScale = Time.timeScale;
        CursorUIState.RequestFreeCursor(this);
        Time.timeScale = 0f;
        onNightEnded?.Invoke();
        if (NightNumber == thirdNightEventNumber)
            onThirdNightEnded?.Invoke();
        NightEnded?.Invoke(NightNumber);
    }

    private void BeginNextNight()
    {
        BeginNextNight(startHour);
    }

    public bool BeginNextNightForStory(bool startAtSunrise)
    {
        if (!nightEndPending)
        {
            Debug.LogError("Cannot advance to the next day because the current day has not ended.", this);
            return false;
        }

        BeginNextNight(startAtSunrise ? sunriseHour : startHour);
        return true;
    }

    public void SuppressNightEndScreen()
    {
        suppressNightEndScreen = true;
    }

    private void BeginNextNight(float nextStartHour)
    {
        if (!nightEndPending)
            return;

        NightNumber++;
        PlayerPrefs.SetInt(NightPlayerPrefsKey, NightNumber);
        PlayerPrefs.Save();
        elapsedNightSeconds = 0f;
        ServedToday = 0;
        PlayerPrefs.SetFloat(NightElapsedPlayerPrefsKey, 0f);
        PlayerPrefs.Save();
        activeStartHour = Mathf.Repeat(nextStartHour, 24f);
        PlayerPrefs.SetFloat(NightStartHourPlayerPrefsKey, activeStartHour);
        CurrentHour = activeStartHour;
        nightEndPending = false;
        suppressNightEndScreen = false;
        Time.timeScale = previousTimeScale;
        CursorUIState.ReleaseFreeCursor(this);
        UpdateClockText();
        UpdateNightText();
        UpdateDayNight();
        UpdateSkybox();
        if (customerWaitingForNextDay != null)
        {
            customerWaitingForNextDay.StartNextGuest(ServedToday);
            customerWaitingForNextDay = null;
        }
    }

    private void OnGUI()
    {
        if (nightText == null)
        {
            GUIStyle nightLabel = new GUIStyle(GUI.skin.box)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 18,
                fontStyle = FontStyle.Bold
            };
            GUI.Label(new Rect(18f, 18f, 120f, 34f), "Đêm " + NightNumber, nightLabel);
        }

        if (!nightEndPending || suppressNightEndScreen)
            return;

        float width = Mathf.Min(520f, Screen.width - 40f);
        float height = 220f;
        Rect panel = new Rect((Screen.width - width) * 0.5f, (Screen.height - height) * 0.5f, width, height);
        GUI.Box(panel, GUIContent.none);
        GUIStyle titleStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = 26,
            fontStyle = FontStyle.Bold
        };
        GUI.Label(new Rect(panel.x + 20f, panel.y + 24f, panel.width - 40f, 42f),
            "Kết thúc đêm " + NightNumber, titleStyle);

        GUIStyle messageStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            wordWrap = true,
            fontSize = 17
        };
        string message = NightNumber == thirdNightEventNumber
            ? "Chủ nông trại có tin khẩn: có vật thể lạ đang xuất hiện gần trang trại!"
            : "Ca làm đã kết thúc. Nghỉ ngơi rồi chuẩn bị cho đêm tiếp theo.";
        GUI.Label(new Rect(panel.x + 28f, panel.y + 78f, panel.width - 56f, 70f), message, messageStyle);

        if (GUI.Button(new Rect(panel.x + 100f, panel.y + 164f, panel.width - 200f, 38f), "Bắt đầu đêm tiếp theo"))
            BeginNextNight();
    }

    private void FindReferences()
    {
        if (timeText == null)
        {
            foreach (TMP_Text text in FindObjectsOfType<TMP_Text>(true))
                if (string.Equals(text.gameObject.name, "TimeText", System.StringComparison.OrdinalIgnoreCase))
                {
                    timeText = text;
                    break;
                }
        }

        if (nightText == null)
        {
            foreach (TMP_Text text in FindObjectsOfType<TMP_Text>(true))
                if (string.Equals(text.gameObject.name, "NightText", System.StringComparison.OrdinalIgnoreCase))
                {
                    nightText = text;
                    break;
                }
        }

        if (sunLight == null)
        {
            foreach (Light lightSource in FindObjectsOfType<Light>())
                if (lightSource.type == LightType.Directional)
                {
                    sunLight = lightSource;
                    break;
                }
        }
    }

    private void ConnectDayNightController()
    {
        if (dayNightController == null && sunLight != null)
            dayNightController = sunLight.GetComponent<DayNightController>();
        if (dayNightController == null)
            dayNightController = FindObjectOfType<DayNightController>();
        if (dayNightController == null && sunLight != null)
            dayNightController = sunLight.gameObject.AddComponent<DayNightController>();

        if (dayNightController != null)
            dayNightController.SetTimeController(this);
    }

    private void UpdateClockText()
    {
        if (timeText == null) return;
        int totalMinutes = Mathf.FloorToInt(CurrentHour * 60f);
        int hour = (totalMinutes / 60) % 24;
        int minute = totalMinutes % 60;
        timeText.text = hour.ToString("00") + ":" + minute.ToString("00");
    }

    private void UpdateNightText()
    {
        if (nightText != null)
            nightText.text = "Đêm " + NightNumber;
    }

    private void UpdateDayNight()
    {
        float dayLength = Mathf.Max(.01f, sunsetHour - sunriseHour);
        float nightLength = Mathf.Max(.01f, 24f - dayLength);
        float daylight;

        if (CurrentHour >= sunriseHour && CurrentHour < sunsetHour)
        {
            float dayProgress = (CurrentHour - sunriseHour) / dayLength;
            daylight = Mathf.Sin(dayProgress * Mathf.PI);
            SunRotationAngle = Mathf.Lerp(0f, 180f, dayProgress);
        }
        else
        {
            float nightProgress = CurrentHour >= sunsetHour
                ? (CurrentHour - sunsetHour) / nightLength
                : (CurrentHour + 24f - sunsetHour) / nightLength;
            daylight = 0f;
            SunRotationAngle = Mathf.Lerp(180f, 360f, nightProgress);
        }

        daylight = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(daylight));
        if (sunLight != null) sunLight.intensity = maxSunLightIntensity * daylight;
        if (moonLight != null) moonLight.intensity = maxMoonLightIntensity * (1f - daylight);
        RenderSettings.ambientLight = Color.Lerp(nightAmbientLight, dayAmbientLight, daylight);
    }

    private void UpdateSkybox()
    {
        Material desiredSkybox;
        if (CurrentHour >= midnightSkyStartHour || CurrentHour < dawnSkyStartHour)
            desiredSkybox = midnightSkybox;
        else if (CurrentHour < daySkyStartHour)
            desiredSkybox = dawnSkybox;
        else if (CurrentHour < sunsetSkyStartHour)
            desiredSkybox = daySkybox;
        else if (CurrentHour < midnightSkyStartHour)
            desiredSkybox = sunsetSkybox;
        else
            desiredSkybox = midnightSkybox;

        if (desiredSkybox != null && desiredSkybox != activeSkyboxAsset)
        {
            if (activeSkyboxInstance != null) Destroy(activeSkyboxInstance);
            activeSkyboxAsset = desiredSkybox;
            activeSkyboxInstance = new Material(desiredSkybox);
            RenderSettings.skybox = activeSkyboxInstance;
            DynamicGI.UpdateEnvironment();
        }

        // Giữ nguyên asset gốc; chỉ đổi tint trên bản runtime nếu shader có hỗ trợ _Tint.
        if (activeSkyboxInstance != null && activeSkyboxInstance.HasProperty("_Tint"))
            activeSkyboxInstance.SetColor("_Tint", EvaluateSkyTint());
    }

    private Color EvaluateSkyTint()
    {
        if (CurrentHour >= midnightSkyStartHour || CurrentHour < dawnSkyStartHour)
        {
            float duration = Mathf.Max(.01f, 24f - midnightSkyStartHour + dawnSkyStartHour);
            float elapsed = CurrentHour >= midnightSkyStartHour
                ? CurrentHour - midnightSkyStartHour
                : CurrentHour + 24f - midnightSkyStartHour;
            return Color.Lerp(midnightSkyTint, dawnSkyTint, Mathf.SmoothStep(0f, 1f, elapsed / duration));
        }
        if (CurrentHour < daySkyStartHour)
        {
            float t = Mathf.InverseLerp(dawnSkyStartHour, daySkyStartHour, CurrentHour);
            return Color.Lerp(dawnSkyTint, daySkyTint, Mathf.SmoothStep(0f, 1f, t));
        }
        if (CurrentHour < sunsetSkyStartHour)
        {
            float t = Mathf.InverseLerp(daySkyStartHour, sunsetSkyStartHour, CurrentHour);
            return Color.Lerp(daySkyTint, sunsetSkyTint, Mathf.SmoothStep(0f, 1f, t));
        }

        float sunsetT = Mathf.InverseLerp(sunsetSkyStartHour, midnightSkyStartHour, CurrentHour);
        return Color.Lerp(sunsetSkyTint, midnightSkyTint, Mathf.SmoothStep(0f, 1f, sunsetT));
    }
}
