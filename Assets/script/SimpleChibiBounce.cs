using UnityEngine;
using UnityEngine.AI;

public class SimpleChibiBounce : MonoBehaviour
{
    [Header("Hiệu ứng đi bộ lạch bạch")]
    [SerializeField] private float bounceHeight = 0.08f; // Độ nảy lên xuống
    [SerializeField] private float tiltAngle = 8f;       // Độ lắc trái/phải (độ)
    [SerializeField] private float bounceSpeed = 10f;    // Tốc độ nhún

    private NavMeshAgent agent;
    private Vector3 baseLocalPos;
    private Quaternion baseLocalRot;
    private float timer;

    private void Start()
    {
        agent = GetComponentInParent<NavMeshAgent>();
        baseLocalPos = transform.localPosition;
        baseLocalRot = transform.localRotation;
    }

    private void Update()
    {
        bool isMoving = agent != null && agent.enabled && agent.velocity.sqrMagnitude > 0.01f;

        if (isMoving)
        {
            timer += Time.deltaTime * bounceSpeed;
            float yOffset = Mathf.Abs(Mathf.Sin(timer)) * bounceHeight;
            float zTilt = Mathf.Sin(timer) * tiltAngle;

            transform.localPosition = baseLocalPos + Vector3.up * yOffset;
            transform.localRotation = baseLocalRot * Quaternion.Euler(0f, 0f, zTilt);
        }
        else
        {
            // Đứng yên: trả về dáng thẳng mượt mà
            timer = 0f;
            transform.localPosition = Vector3.Lerp(transform.localPosition, baseLocalPos, Time.deltaTime * 10f);
            transform.localRotation = Quaternion.Lerp(transform.localRotation, baseLocalRot, Time.deltaTime * 10f);
        }
    }
}