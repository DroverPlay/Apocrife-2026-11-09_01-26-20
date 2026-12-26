using UnityEngine;
using UnityEngine.SceneManagement;
using System.Collections;

public class PersistentObject : MonoBehaviour
{
    [Header("������� �������� (��� ������ UI, ���� �����)")]
    public string targetScene;
    public string targetSpawnID;

    private static PersistentObject instance;
    private static string pendingSpawnID = "";

    // Позиция из слота сохранения (GameSaveSystem): имеет приоритет над точкой спавна.
    private static Vector3 pendingPosition;
    private static Vector3 pendingRotation;
    private static bool hasPendingPosition;

    public static PersistentObject Instance => instance;

    private CharacterController characterController;
    private PlayerAnimationController playerAnimationController;
    //private PlayerController playerController;

    private void Awake()
    {
        if (OnlineSession.IsOnline)
        {
            // В онлайне персонажем управляет NetworkedPlayer (PhotonNetwork.Instantiate).
            enabled = false;
            return;
        }

        Application.targetFrameRate = 60;
        // ����� ��������� ��������� ��������� ������: ����� ����� ��������
        // ��������� �� ��� ���� � ����� �������� �� � ������.
        if (instance != null && instance != this)
        {
            PersistentObject old = instance;
            instance = null;

            if (old != null && old.gameObject != gameObject)
                Destroy(old.gameObject);
        }

        instance = this;
        DontDestroyOnLoad(gameObject);

        characterController = GetComponent<CharacterController>();
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // � ������� ���� ����� �� �����: ��������� ��������� � ������� ���������,
        // ����� ��������� ���� � CreateCharacter ������ ������ �������� ������.
        if (scene.name == "MainMenu")
        {
            LeaveForMenu();
            return;
        }

        StartCoroutine(SetSpawnAfterLoad());
    }

    private void LeaveForMenu()
    {
        UniversalCharacterMeshCustomizer customizer = UniversalCharacterMeshCustomizer.Instance;
        if (customizer != null)
            customizer.SaveCharacter();

        pendingSpawnID = "";
        hasPendingPosition = false;

        Destroy(gameObject);
    }

    private void OnDestroy()
    {
        if (instance == this)
            instance = null;
    }

    private IEnumerator SetSpawnAfterLoad()
    {
        yield return new WaitForEndOfFrame();

        // Позиция из слота сохранения имеет приоритет над точкой спавна.
        if (hasPendingPosition)
        {
            hasPendingPosition = false;

            if (characterController == null)
                characterController = GetComponent<CharacterController>();

            if (characterController != null)
                characterController.enabled = false;

            transform.SetPositionAndRotation(pendingPosition, Quaternion.Euler(pendingRotation));

            if (characterController != null)
                characterController.enabled = true;

            Debug.Log($"[PersistentObject] Restored saved position in scene '{SceneManager.GetActiveScene().name}'");
            yield break;
        }

        if (string.IsNullOrWhiteSpace(pendingSpawnID))
        {
            yield break;
        }

        SpawnPoint[] spawnPoints = FindObjectsOfType<SpawnPoint>(true);
        SpawnPoint targetSpawn = null;

        foreach (var sp in spawnPoints)
        {
            if (sp.spawnID == pendingSpawnID)
            {
                targetSpawn = sp;
                break;
            }
        }

        if (targetSpawn != null)
        {
            if (characterController == null)
                characterController = GetComponent<CharacterController>();

            if (characterController != null)
                characterController.enabled = false;

            transform.SetPositionAndRotation(
                targetSpawn.transform.position,
                targetSpawn.transform.rotation
            );

            if (characterController != null)
            {
                characterController.enabled = true;
                //playerController.canControl = true;
            }

            if (playerAnimationController == null)
                playerAnimationController = GetComponent<PlayerAnimationController>();

            if (playerAnimationController != null)
                playerAnimationController.enabled = true;

            Debug.Log($"[PersistentObject] Spawned at '{pendingSpawnID}' in scene '{SceneManager.GetActiveScene().name}'");
        }
        else
        {
            Debug.LogWarning($"[PersistentObject] SpawnPoint '{pendingSpawnID}' not found in scene '{SceneManager.GetActiveScene().name}'");
        }

        pendingSpawnID = "";
    }

    public void LoadScene(string sceneName, string spawnID)
    {
        if (string.IsNullOrWhiteSpace(sceneName))
        {
            Debug.LogError("[PersistentObject] Scene name is empty.");
            return;
        }

        if (!IsSceneInBuild(sceneName))
        {
            Debug.LogError($"[PersistentObject] Scene '{sceneName}' is not in Build Settings.");
            return;
        }

        hasPendingPosition = false;
        pendingSpawnID = spawnID;
        SceneManager.LoadScene(sceneName);
    }

    /// <summary>
    /// Загрузить сцену и после её загрузки поставить персонажа в сохранённую позицию
    /// (используется системой слотов сохранения GameSaveSystem).
    /// </summary>
    public void LoadSceneAt(string sceneName, Vector3 position, Vector3 rotationEuler)
    {
        if (string.IsNullOrWhiteSpace(sceneName))
        {
            Debug.LogError("[PersistentObject] Scene name is empty.");
            return;
        }

        if (!IsSceneInBuild(sceneName))
        {
            Debug.LogError($"[PersistentObject] Scene '{sceneName}' is not in Build Settings.");
            return;
        }

        pendingSpawnID = "";
        pendingPosition = position;
        pendingRotation = rotationEuler;
        hasPendingPosition = true;
        SceneManager.LoadScene(sceneName);
    }

    public void LoadAssignedScene()
    {
        LoadScene(targetScene, targetSpawnID);
    }

    private bool IsSceneInBuild(string sceneName)
    {
        for (int i = 0; i < SceneManager.sceneCountInBuildSettings; i++)
        {
            string scenePath = SceneUtility.GetScenePathByBuildIndex(i);
            string name = System.IO.Path.GetFileNameWithoutExtension(scenePath);

            if (name == sceneName)
                return true;
        }

        return false;
    }
}