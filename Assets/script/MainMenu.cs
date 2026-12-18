using UnityEngine;
using UnityEngine.SceneManagement;
public class MainMenu : MonoBehaviour
{
    [SerializeField] private Texture2D audioPaper;
    [SerializeField] private AudioSource menuMusic;
    [SerializeField] private UnityEngine.UI.Button[] audioButtons;
    private SoundSettings sound;

    private void Awake()
    {
        sound = new SoundSettings(this, audioPaper, menuMusic);
        foreach (var button in audioButtons)
            button.onClick.AddListener(sound.Open);
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.Escape)) sound.Close();
    }

    private void OnEnable()
    {
        // Menu cần con trỏ để người chơi chọn nút sau khi quay lại từ scene khác.
        CursorUIState.RequestFreeCursor(this);
    }

    private void OnDisable()
    {
        sound?.Close();
        CursorUIState.ReleaseFreeCursor(this);
    }

    public void PlayGame()
    {
        // Scene gameplay sẽ khóa chuột để điều khiển camera.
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
