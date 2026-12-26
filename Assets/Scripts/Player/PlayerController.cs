using UnityEngine;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(CharacterController))]
public class PlayerController : MonoBehaviour
{
    [Header("��������� ��������")]
    public float walkSpeed = 5f;
    public float runSpeed = 10f;
    public float jumpHeight = 1.5f;
    public float gravity = -9.81f;

    [Header("�������")]
    [Tooltip("���� ��������, �������� ������ ������� ����� ����, ���� ���������� ������")]
    public bool faceCameraDirection = true;
    public float rotationSpeed = 10f;

    [Header("����� ��������")]
    public bool useCameraRelative = true;

    private CharacterController controller;
    private Transform cameraTransform;
    private Vector3 velocity;
    private bool isGrounded;

    // -------- ����������� ������ ��� �������� --------
    public float InputX { get; private set; }
    public float InputY { get; private set; }
    public bool IsGrounded { get; private set; }
    public bool JumpTriggered { get; private set; }
    public bool IsRunning { get; private set; }
    public Vector3 MoveDirection { get; private set; }

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
        FindCamera();
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void Start()
    {
        FindCamera();
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        FindCamera();
    }

    private void FindCamera()
    {
        if (!useCameraRelative)
        {
            cameraTransform = null;
            return;
        }

        // Берём камеру СВОЕГО персонажа (дочерний объект Camera), а не Camera.main:
        // в сцене может быть чужая или сценовая MainCamera.
        Muryotaisu.CameraController camCtrl = GetComponentInChildren<Muryotaisu.CameraController>(true);
        if (camCtrl != null)
        {
            cameraTransform = camCtrl.transform;
            return;
        }

        Camera ownCamera = GetComponentInChildren<Camera>(true);
        if (ownCamera != null)
        {
            cameraTransform = ownCamera.transform;
            return;
        }

        cameraTransform = Camera.main != null ? Camera.main.transform : null;
    }

    /// <summary>Перечитать камеру персонажа (например, после включения камеры/игрока).</summary>
    public void RefreshCamera()
    {
        FindCamera();
    }

    private void Update()
    {
        if (controller == null || !controller.enabled)
        {
            isGrounded = true;
            IsGrounded = true;
            InputX = 0f;
            InputY = 0f;
            return;
        }

        // Пока открыт сундук или финальное окно, движение и прыжок заблокированы.
        if (Apocrife.Inventory.ChestUI.AnyOpen || Apocrife.Interaction.DungeonExitUI.AnyOpen)
        {
            isGrounded = controller.isGrounded;
            IsGrounded = isGrounded;
            InputX = 0f;
            InputY = 0f;
            IsRunning = false;
            JumpTriggered = false;
            MoveDirection = Vector3.zero;
            return;
        }

        HandleGroundCheck();
        HandleMovementAndGravity();
        HandleJump();
        UpdateAnimationData();
    }

    private void HandleGroundCheck()
    {
        // ������� �������� �� ����������� �����������
        isGrounded = controller.isGrounded;

        // �������������� �������� ����� (���� ���������� �������� ������� �����)
        if (!isGrounded)
        {
            // ������� ��� �� ������ ��������� (���� ���� ��� ���) ������ ����
            Vector3 rayStart = transform.position + Vector3.up * 0.2f;
            // ����� ����: 0.2f (������ ������) + 0.2f (����� ����) = 0.4f
            float rayDistance = 0.4f;

            // ���� ��� ��������� �� ����� ���������, ������ ����� ��� ���� ����!
            if (Physics.Raycast(rayStart, Vector3.down, rayDistance))
            {
                isGrounded = true;
            }
        }

        IsGrounded = isGrounded;

        if (isGrounded && velocity.y < 0f)
        {
            velocity.y = -2f;
        }
    }

    private void HandleMovementAndGravity()
    {
        float horizontal = Input.GetAxis("Horizontal"); // A / D
        float vertical = Input.GetAxis("Vertical");     // W / S

        Vector3 moveDirection = Vector3.zero;

        if (useCameraRelative && cameraTransform != null)
        {
            Vector3 forward = cameraTransform.forward;
            Vector3 right = cameraTransform.right;

            forward.y = 0f;
            right.y = 0f;

            forward.Normalize();
            right.Normalize();

            moveDirection = (forward * vertical + right * horizontal).normalized;
        }
        else
        {
            moveDirection = new Vector3(horizontal, 0f, vertical).normalized;
        }

        MoveDirection = moveDirection;

        IsRunning = Input.GetKey(KeyCode.LeftShift) && moveDirection.magnitude > 0.1f;
        float currentSpeed = IsRunning ? runSpeed : walkSpeed;

        // --- ������ �������� ��������� ---
        if (faceCameraDirection && cameraTransform != null)
        {
            // �������� ������ ������ �������������� ����� � ������� ����������� ������
            Vector3 cameraForwardFlat = cameraTransform.forward;
            cameraForwardFlat.y = 0f;
            cameraForwardFlat.Normalize();

            if (cameraForwardFlat != Vector3.zero)
            {
                Quaternion targetRotation = Quaternion.LookRotation(cameraForwardFlat);
                transform.rotation = Quaternion.Slerp(
                    transform.rotation,
                    targetRotation,
                    rotationSpeed * Time.deltaTime
                );
            }
        }
        else if (moveDirection.magnitude > 0.1f)
        {
            // ������ ������� (������� �� ����������� ����), ���� faceCameraDirection ��������
            Quaternion targetRotation = Quaternion.LookRotation(moveDirection);
            transform.rotation = Quaternion.Slerp(
                transform.rotation,
                targetRotation,
                rotationSpeed * Time.deltaTime
            );
        }

        velocity.y += gravity * Time.deltaTime;

        Vector3 finalMove = moveDirection * currentSpeed;
        finalMove.y = velocity.y;

        controller.Move(finalMove * Time.deltaTime);
    }

    private void HandleJump()
    {
        if (Input.GetButtonDown("Jump") && isGrounded)
        {
            velocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);
            JumpTriggered = true;
        }
        else
        {
            JumpTriggered = false;
        }
    }

    private void UpdateAnimationData()
    {
        // ���� �������� ������� �������� � ���������� ����
        if (controller.velocity.magnitude > 0.1f)
        {
            // �������� ������ ���� ������
            float rawX = Input.GetAxis("Horizontal");
            float rawY = Input.GetAxis("Vertical");

            // ������������ ���������: 1.0 ��� ���� �� Shift, 0.5 ��� ������� ������
            float speedModifier = IsRunning ? 1.0f : 0.5f;

            // ��������� ������� ���������, ����� �������� �� ������������� ��������� � �������
            InputX = Mathf.MoveTowards(InputX, rawX * speedModifier, Time.deltaTime * 8f);
            InputY = Mathf.MoveTowards(InputY, rawY * speedModifier, Time.deltaTime * 8f);
        }
        else
        {
            // ���� �������� �����������, ������ ���������� ������ �������� � ����� (Idle)
            InputX = Mathf.MoveTowards(InputX, 0f, Time.deltaTime * 8f);
            InputY = Mathf.MoveTowards(InputY, 0f, Time.deltaTime * 8f);
        }
    }

    public void ResetJumpTrigger()
    {
        JumpTriggered = false;
    }
}
