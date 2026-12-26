using UnityEngine;
using TMPro;

public class ScenePortal : MonoBehaviour
{
    [Header("�������")]
    public string targetScene;
    public string targetSpawnID;

    [Header("��������������")]
    public KeyCode interactKey = KeyCode.E;
    public string playerTag = "Player";

    [Header("��������� UI")]
    [Tooltip("�����-���������, ��������: '������� E, ����� �����'")]
    public GameObject promptUI;

    private bool playerInside = false;

    private void Start()
    {
        if (promptUI != null)
            promptUI.SetActive(false);
    }

    private void Update()
    {
        if (!playerInside) return;

        if (Input.GetKeyDown(interactKey))
        {
            Teleport();
        }
    }

    public void Teleport()
    {
        // Онлайн: персонажа создают в CreateCharacter перед входом в комнату.
        if (OnlineSession.CreatingNewCharacter)
        {
            CompleteOnlineCharacterCreation();
            return;
        }

        // Онлайн: переход между сценами выполняет хост.
        if (OnlineSession.IsOnline)
        {
            OnlineWorldSync.RequestSceneChange(targetScene, targetSpawnID);
            return;
        }

        if (PersistentObject.Instance == null)
        {
            Debug.LogError("[ScenePortal] PersistentObject not found.");
            return;
        }

        // Сохраняем внешность, чтобы персонаж остался таким же после перехода
        // в игру и после повторного захода в сцену создания персонажа.
        UniversalCharacterMeshCustomizer customizer = UniversalCharacterMeshCustomizer.Instance;
        if (customizer != null)
        {
            customizer.SaveCharacter();
            customizer.EnableCharacterCamera();
        }

        PersistentObject.Instance.LoadScene(targetScene, targetSpawnID);
    }

    /// <summary>
    /// Завершение создания нового персонажа для онлайн-игры: сохраняем внешность в первый пустой слот
    /// (или предлагаем выбрать слот для замены, если все заняты) и возвращаемся в главное меню к онлайн-панели.
    /// </summary>
    public static void CompleteOnlineCharacterCreation()
    {
        UniversalCharacterMeshCustomizer customizer = UniversalCharacterMeshCustomizer.Instance;
        if (customizer != null) customizer.SaveCharacter();

        System.Collections.Generic.List<AppearancePrefEntry> appearance = new System.Collections.Generic.List<AppearancePrefEntry>();
        if (customizer != null) customizer.CaptureAppearancePrefs(appearance);

        OnlineSession.CreatingNewCharacter = false;
        OnlineSession.OpenOnlineMenuOnSceneLoad = true;

        int slot = GameSaveSystem.FindFirstEmptySlot();
        if (slot > 0)
        {
            GameSaveSystem.CreateCharacterSlot(slot, appearance);
            OnlineSession.ClearPendingCharacterCreation();
            OnlineSession.SelectCharacter(slot);
        }
        else
        {
            // Все 4 слота заняты: в главном меню игрок выберет, какой слот заменить новым персонажем.
            OnlineSession.SetPendingCharacterCreation(appearance);
        }

        UnityEngine.SceneManagement.SceneManager.LoadScene("MainMenu");
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag(playerTag)) return;

        playerInside = true;

        if (promptUI != null)
            promptUI.SetActive(true);
    }

    private void OnTriggerExit(Collider other)
    {
        if (!other.CompareTag(playerTag)) return;

        playerInside = false;

        if (promptUI != null)
            promptUI.SetActive(false);
    }
}