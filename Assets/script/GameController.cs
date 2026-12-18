using UnityEngine;
using UnityEngine.UI;

/// <summary>Bật/tắt một giao diện được gán trong Inspector bằng phím Escape.</summary>
public class GameController : MonoBehaviour
{
    [SerializeField] private GameObject escObject;
    [SerializeField] private bool hideOnStart = true;
    private bool isOpen;
    private bool cursorToggleOpen;
    private float timeScaleBeforePause = 1f;
    private Button[] pauseCancelButtons = System.Array.Empty<Button>();

    private void Start()
    {
        if (escObject == null)
        {
            Debug.LogWarning("GameController chưa được gán GameObject cần hiện khi bấm Esc.", this);
            return;
        }

        if (hideOnStart) escObject.SetActive(false);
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
        {
            timeScaleBeforePause = Time.timeScale;
            Time.timeScale = 0f;
            CursorUIState.RequestFreeCursor(this);
        }
    }

    private void Update()
    {
        // ShopUI cũng có thể bật/tắt OP. Đồng bộ biến nội bộ với trạng thái
        // thật của GameObject để lần nhấn Esc kế tiếp không bị lệch.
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
                ResumeGame();
        }

        if (Input.GetKeyDown(KeyCode.Escape)) ToggleEscObject();
    }

    private void OnDestroy()
    {
        foreach (Button button in pauseCancelButtons)
            if (button != null)
                button.onClick.RemoveListener(CloseEscObject);
        CursorUIState.ReleaseFreeCursor(this);
    }

    private void PauseGame()
    {
        timeScaleBeforePause = Time.timeScale;
        Time.timeScale = 0f;
        CursorUIState.RequestFreeCursor(this);
    }

    private void ResumeGame()
    {
        Time.timeScale = timeScaleBeforePause;
        CursorUIState.ReleaseFreeCursor(this);
    }

    public void ToggleEscObject()
    {
        if (escObject == null) return;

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
        if (escObject != null) escObject.SetActive(false);
        SetOptionExitVisible(false);
        isOpen = false;
        ResumeGame();
    }

    private void SetOptionExitVisible(bool visible)
    {
        if (ShopUI.Instance != null) ShopUI.Instance.SetOptionExitVisible(visible);
    }
}
