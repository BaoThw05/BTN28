using UnityEngine;
public class CowMovement : MonoBehaviour
{
    [SerializeField] private float walkSpeed = 1f;
    [SerializeField] private string walkStatePath = "Base Layer.root_Walk";
    private Animator cowAnimator;
    private void Start()
    {
        cowAnimator = GetComponentInChildren<Animator>();
        if (cowAnimator == null)
        {
            Debug.LogWarning("CowMovement needs an Animator on this cow or one of its children.", this);
            return;
        }

        cowAnimator.applyRootMotion = false;
        PlayState(walkStatePath);
    }
    private void Update()
    {
        transform.position += transform.forward * (walkSpeed * Time.deltaTime);
    }
    private void PlayState(string statePath)
    {
        if (cowAnimator == null)
            return;

        int stateHash = Animator.StringToHash(statePath);
        if (!cowAnimator.HasState(0, stateHash))
        {
            Debug.LogWarning($"Cow Animator does not contain state '{statePath}'.", cowAnimator);
            return;
        }

        cowAnimator.CrossFadeInFixedTime(stateHash, 0.15f);
    }
}
