using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class GameOverButtons : MonoBehaviour
{
    [Header("Kéo đối tượng chứa Playable Director (Canvas) vào đây")]
    public PlayableDirector timelineDirector;

    [Header("Tên Scene menu sẽ quay về")]
    public string menuSceneName = "Start";

    private bool isLoading = false;
    private Button chooseAgainButton;
    private Button tryAgainButton;

    private void Start()
    {
        Time.timeScale = 1f;
        CursorUIState.RequestFreeCursor(this);

        chooseAgainButton = FindButton("chooseAgain");
        tryAgainButton = FindButton("tryAgain");
        if (chooseAgainButton == null)
            Debug.LogError("Could not find the 'chooseAgain' button in the game-over scene.", this);
        else
        {
            chooseAgainButton.onClick.RemoveListener(OnChooseAgain);
            chooseAgainButton.onClick.AddListener(OnChooseAgain);
        }

        if (tryAgainButton == null)
            Debug.LogError("Could not find the 'tryAgain' button in the game-over scene.", this);
        else
        {
            tryAgainButton.onClick.RemoveListener(OnTryAgain);
            tryAgainButton.onClick.AddListener(OnTryAgain);
        }

        if (timelineDirector != null)
        {
            timelineDirector.stopped += OnTimelineFinished;
            timelineDirector.Play();
        }
    }

    private void OnDestroy()
    {
        if (timelineDirector != null)
            timelineDirector.stopped -= OnTimelineFinished;
        if (chooseAgainButton != null)
            chooseAgainButton.onClick.RemoveListener(OnChooseAgain);
        if (tryAgainButton != null)
            tryAgainButton.onClick.RemoveListener(OnTryAgain);
        CursorUIState.ReleaseFreeCursor(this);
    }

    private void OnTimelineFinished(PlayableDirector director)
    {
        timelineDirector.stopped -= OnTimelineFinished;
    }

    private void OnTryAgain()
    {
        if (isLoading)
            return;

        isLoading = true;
        Time.timeScale = 1f;
        CursorUIState.ReleaseFreeCursor(this);
        SceneManager.LoadScene(menuSceneName);
    }

    private void OnChooseAgain()
    {
        if (isLoading)
            return;

        isLoading = true;
        if (!StoryProgressionController.TryReopenTakePicChoicesFromGameOver())
            isLoading = false;
    }

    private static Button FindButton(string buttonName)
    {
        foreach (Button button in FindObjectsByType<Button>(
                     FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (button.gameObject.name == buttonName)
                return button;

        return null;
    }
}