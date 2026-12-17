using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;

public class GameOverButtons : MonoBehaviour
{
    [Header("Kéo đối tượng chứa Playable Director (Canvas) vào đây")]
    public PlayableDirector timelineDirector;

    [Header("Tên Scene menu sẽ quay về")]
    public string menuSceneName = "Start";

    private bool isLoading = false;

    void Start()
    {
        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (timelineDirector != null)
        {
            // Lắng nghe khi Timeline chạy xong hết 375 frame thì tự quay về Menu
            timelineDirector.stopped += OnTimelineFinished;
            timelineDirector.Play();
        }
    }

    private void OnTimelineFinished(PlayableDirector director)
    {
        if (isLoading) return;
        isLoading = true;

        timelineDirector.stopped -= OnTimelineFinished;
        SceneManager.LoadScene(menuSceneName);
    }
}