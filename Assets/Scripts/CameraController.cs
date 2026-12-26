using System.Collections;
using UnityEngine;

namespace Muryotaisu
{
    public class CameraController : MonoBehaviour
    {
        [Header("Игрок и точки")]
        public Transform player;
        public Transform firstPersonCameraPos;
        public Transform thirdPersonCameraPos;

        [Header("Настройки камеры")]
        public float mouseSensitivity = 2f;
        public float cameraSmoothness = 5f;
        public float minVerticalAngle = -80f;
        public float maxVerticalAngle = 80f;

        [Header("Параметры третьего лица")]
        public float thirdPersonDistance = 3f;
        public float thirdPersonHeight = 1.5f;

        [Header("Режим камеры")]
        public bool firstPersonMode = false;
        public KeyCode toggleCameraKey = KeyCode.V;

        private Camera cam;
        private float currentXRotation = 0f;
        private float currentYRotation = 0f;
        private Vector3 currentVelocity;

        // Для плавного переключения
        private bool isTransitioning = false;
        private float transitionProgress = 0f;
        private Vector3 transitionStartPos;
        private Quaternion transitionStartRot;

        // Сглаживание камеры от третьего лица
        private Vector3 smoothVelocity = Vector3.zero;
        private Quaternion smoothCameraRotation;
        private bool isCameraInitialized = false;

        private bool _isPaused = false;

        void Start()
        {
            cam = GetComponent<Camera>();
            if (cam == null)
                cam = Camera.main;

            // В третьем лице камера смотрит из-за спины персонажа.
            if (!firstPersonMode)
                AlignThirdPersonAnglesBehindPlayer();

            if (firstPersonMode)
                transform.SetParent(firstPersonCameraPos);
            else
                transform.SetParent(thirdPersonCameraPos);

            smoothCameraRotation = Quaternion.Euler(currentXRotation, currentYRotation, 0);
            isCameraInitialized = true;

            ResetCameraPosition();
        }

        private void OnPauseStateChanged(bool isPaused)
        {
            _isPaused = isPaused;
            Debug.Log("CameraController: режим паузы = " + isPaused);
        }

        void Update()
        {
            if (_isPaused) return;

            // Пока открыт сундук или финальное окно, камеру не вращаем и не переключаем.
            if (Apocrife.Inventory.ChestUI.AnyOpen || Apocrife.Interaction.DungeonExitUI.AnyOpen) return;

            if (Input.GetKeyDown(toggleCameraKey) && !isTransitioning && CanSwitchCamera())
            {
                StartCoroutine(SwitchCameraMode());
            }

            if (!isTransitioning)
            {
                HandleMouseLook();
            }
        }

        void LateUpdate()
        {
            if (!isTransitioning)
            {
                if (firstPersonMode)
                {
                    UpdateFirstPersonCamera();
                }
                else
                {
                    UpdateThirdPersonCamera();
                }
            }
        }

        void HandleMouseLook()
        {
            float mouseX = Input.GetAxis("Mouse X") * mouseSensitivity;
            float mouseY = Input.GetAxis("Mouse Y") * mouseSensitivity;

            if (firstPersonMode)
            {
                // Вращаем тело
                player.Rotate(Vector3.up * mouseX);

                currentXRotation -= mouseY;
                currentXRotation = Mathf.Clamp(currentXRotation, minVerticalAngle, maxVerticalAngle);
                transform.localRotation = Quaternion.Euler(currentXRotation, 0, 0);
            }
            else
            {
                // Вращаем камеру вокруг персонажа
                if (Mathf.Abs(mouseX) > 0.01f || Mathf.Abs(mouseY) > 0.01f)
                {
                    currentYRotation += mouseX;
                    currentXRotation -= mouseY;
                    currentXRotation = Mathf.Clamp(currentXRotation, minVerticalAngle, maxVerticalAngle);

                    Quaternion targetRotation = Quaternion.Euler(currentXRotation, currentYRotation, 0);
                    smoothCameraRotation = targetRotation;
                }
                else
                {
                    Quaternion targetRotation = Quaternion.Euler(currentXRotation, currentYRotation, 0);
                    smoothCameraRotation = Quaternion.Slerp(smoothCameraRotation, targetRotation, cameraSmoothness * Time.deltaTime);
                }
            }
        }

        void UpdateFirstPersonCamera()
        {
            if (firstPersonCameraPos != null)
            {
                transform.position = Vector3.SmoothDamp(transform.position, firstPersonCameraPos.position, ref currentVelocity, 0.1f);
            }
        }

        void UpdateThirdPersonCamera()
        {
            if (player != null && isCameraInitialized)
            {
                Vector3 direction = smoothCameraRotation * Vector3.back;
                Vector3 desiredPosition = player.position + direction * thirdPersonDistance + Vector3.up * thirdPersonHeight;

                RaycastHit hit;
                Vector3 actualPosition = desiredPosition;
                if (Physics.Linecast(player.position + Vector3.up * 1.5f, desiredPosition, out hit))
                {
                    actualPosition = hit.point - direction * 0.3f;
                }

                transform.position = Vector3.SmoothDamp(transform.position, actualPosition, ref smoothVelocity, 0.1f);

                Vector3 lookTarget = player.position + Vector3.up * 1.5f;
                Quaternion targetLookRotation = Quaternion.LookRotation(lookTarget - transform.position);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetLookRotation, cameraSmoothness * Time.deltaTime);
            }
        }

        /// <summary>
        /// Поставить углы камеры от третьего лица строго за спиной персонажа
        /// (горизонтально — по повороту персонажа, вертикальный наклон сброшен).
        /// </summary>
        private void AlignThirdPersonAnglesBehindPlayer()
        {
            if (player != null)
                currentYRotation = player.eulerAngles.y;
            currentXRotation = 0f;
            smoothCameraRotation = Quaternion.Euler(currentXRotation, currentYRotation, 0);
            smoothVelocity = Vector3.zero;
            currentVelocity = Vector3.zero;
        }

        private bool CanSwitchCamera()
        {
            return player != null && firstPersonCameraPos != null;
        }

        IEnumerator SwitchCameraMode()
        {
            isTransitioning = true;
            transitionProgress = 0f;

            transitionStartPos = transform.position;
            transitionStartRot = transform.rotation;

            firstPersonMode = !firstPersonMode;

            if (firstPersonMode)
            {
                if (firstPersonCameraPos != null)
                    transform.SetParent(firstPersonCameraPos);

                // В первом лице наклон камеры хранится в currentXRotation —
                // подхватываем текущий вертикальный угол, чтобы не было рывка.
                currentXRotation = Mathf.Clamp(currentXRotation, minVerticalAngle, maxVerticalAngle);
            }
            else
            {
                // Камера должна оставаться дочерним объектом ThirdPersonView (и персонажа),
                // иначе после выхода в меню/загрузки сохранения она «отрывается» и остаётся
                // висеть отдельной камерой в DontDestroyOnLoad.
                Transform thirdParent = thirdPersonCameraPos != null
                    ? thirdPersonCameraPos
                    : (player != null ? player : transform.parent);
                transform.SetParent(thirdParent);

                // При возврате в третье лицо камера всегда встаёт за спиной персонажа,
                // а не в последней позиции, где её оставили в прошлый раз.
                AlignThirdPersonAnglesBehindPlayer();
            }

            while (transitionProgress < 1f)
            {
                transitionProgress += Time.deltaTime * 3f;

                if (firstPersonMode)
                {
                    transform.position = Vector3.Lerp(transitionStartPos, firstPersonCameraPos.position, transitionProgress);
                    transform.rotation = Quaternion.Lerp(transitionStartRot, firstPersonCameraPos.rotation, transitionProgress);
                }
                else
                {
                    Vector3 direction = smoothCameraRotation * Vector3.back;
                    Vector3 targetPos = player.position + direction * thirdPersonDistance + Vector3.up * thirdPersonHeight;
                    transform.position = Vector3.Lerp(transitionStartPos, targetPos, transitionProgress);

                    Vector3 lookTarget = player.position + Vector3.up * 1.5f;
                    transform.LookAt(lookTarget);
                }

                yield return null;
            }

            ResetCameraPosition();
            isTransitioning = false;
        }

        void ResetCameraPosition()
        {
            if (firstPersonMode && firstPersonCameraPos != null)
            {
                transform.position = firstPersonCameraPos.position;
                transform.rotation = firstPersonCameraPos.rotation;
            }
            else
            {
                UpdateThirdPersonCamera();
            }
        }

        // Для внешнего обновления поворота камеры (например, из другого скрипта)
        public void UpdateCameraRotation(float yaw, float pitch)
        {
            currentYRotation = yaw;
            currentXRotation = Mathf.Clamp(pitch, minVerticalAngle, maxVerticalAngle);
            smoothCameraRotation = Quaternion.Euler(currentXRotation, currentYRotation, 0);
        }

        public void ToggleCursorLock()
        {
            if (GameNetworkManager.Instance != null)
            {
                if (Cursor.lockState == CursorLockMode.Locked)
                {
                    GameNetworkManager.Instance.UnlockCursor();
                }
                else
                {
                    GameNetworkManager.Instance.LockCursor();
                }
            }
            else
            {
                // Запасной вариант, если GameNetworkManager не существует
                if (Cursor.lockState == CursorLockMode.Locked)
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
                else
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }
            }
        }
    }
}
