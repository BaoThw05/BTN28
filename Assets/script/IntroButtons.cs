using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;

public class IntroButtons : MonoBehaviour
{
    [Header("Kéo Canvas (chứa Playable Director) vào đây")]
    public PlayableDirector timelineDirector;

    [Header("Tên Scene màn chơi sẽ chuyển tới")]
    public string nextSceneName = "Kitchen";

    private bool isLoading = false;

    void Start()
    {
        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (timelineDirector != null)
        {
            timelineDirector.stopped += OnTimelineFinished;
            timelineDirector.Play();
        }
    }

    private void OnTimelineFinished(PlayableDirector director)
    {
        LoadNextScene();
    }

    public void OnClickSkip()
    {
        LoadNextScene();
    }

    private void LoadNextScene()
    {
        if (isLoading) return;
        isLoading = true;

        if (timelineDirector != null)
            timelineDirector.stopped -= OnTimelineFinished;

        SceneManager.LoadScene(nextSceneName);
    }
}