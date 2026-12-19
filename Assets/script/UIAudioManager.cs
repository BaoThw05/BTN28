using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class UIAudioManager : MonoBehaviour
{
    private static UIAudioManager instance;

    [SerializeField] private AudioClip clickClip;

    private AudioSource source;
    private float nextButtonScanTime;

    public static void Ensure(AudioClip clip)
    {
        if (instance == null)
        {
            GameObject managerObject = new GameObject("UI Audio Manager");
            instance = managerObject.AddComponent<UIAudioManager>();
        }

        if (instance.clickClip == null)
            instance.clickClip = clip;
        instance.ScanButtons();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);
        source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = false;
        source.spatialBlend = 0f;
        source.dopplerLevel = 0f;

        SceneManager.sceneLoaded += OnSceneLoaded;
        ScanButtons();
    }

    private void OnDestroy()
    {
        if (instance != this)
            return;

        SceneManager.sceneLoaded -= OnSceneLoaded;
        instance = null;
    }

    private void Update()
    {
        if (Time.unscaledTime < nextButtonScanTime)
            return;

        nextButtonScanTime = Time.unscaledTime + 0.5f;
        ScanButtons();
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        ScanButtons();
    }

    private void ScanButtons()
    {
        foreach (Button button in Object.FindObjectsByType<Button>(FindObjectsInactive.Include,
                     FindObjectsSortMode.None))
        {
            if (button == null || !button.gameObject.scene.IsValid())
                continue;

            UIButtonClickSound clickSound = button.GetComponent<UIButtonClickSound>();
            if (clickSound == null)
                clickSound = button.gameObject.AddComponent<UIButtonClickSound>();
            clickSound.Initialize(this);
        }
    }

    public void PlayClick()
    {
        if (source != null && clickClip != null)
            source.PlayOneShot(clickClip, SoundSettings.Effects);
    }
}
