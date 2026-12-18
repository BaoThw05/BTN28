using UnityEngine;
using UnityEngine.UI;

public sealed class StoryChoiceButtonReferences : MonoBehaviour
{
    private static StoryChoiceButtonReferences activeInstance;

    [Header("Night 1 - after TakePic")]
    [SerializeField] private Button night1NewspaperButton;
    [SerializeField] private Button night1FarmOwnerButton;
    [SerializeField] private Button night1NoActionButton;

    [Header("Night 2 - final choice")]
    [SerializeField] private Button night2NewspaperButton;
    [SerializeField] private Button night2FarmOwnerButton;

    public Button Night1NewspaperButton => night1NewspaperButton;
    public Button Night1FarmOwnerButton => night1FarmOwnerButton;
    public Button Night1NoActionButton => night1NoActionButton;
    public Button Night2NewspaperButton => night2NewspaperButton;
    public Button Night2FarmOwnerButton => night2FarmOwnerButton;

    public static StoryChoiceButtonReferences FindForScene(UnityEngine.SceneManagement.Scene scene)
    {
        if (activeInstance != null && activeInstance.gameObject.scene == scene)
            return activeInstance;

        return null;
    }

    private void OnEnable()
    {
        activeInstance = this;
    }

    private void OnDisable()
    {
        if (activeInstance == this)
            activeInstance = null;
    }
}
