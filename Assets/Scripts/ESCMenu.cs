using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using Muryotaisu;

public class ESCMenu : MonoBehaviour
{
    [SerializeField] private GameObject _menu;
    [SerializeField] private string _menuSceneName = "MainMenu";

    private bool _isOpen = false;
    private CameraController _cameraController;
    private MuryotaisuController _playerController;

    // Статический флаг: окно ESC может быть открыто, и пока оно открыто,
    // взаимодействие по прицелу (прицел, подбор по E) должно быть отключено.
    private static bool _anyOpen;

    /// <summary>Открыто ли меню паузы прямо сейчас.</summary>
    public static bool AnyOpen
    {
        get { return _anyOpen; }
    }

    void Start()
    {
        // ищем камеру и контроллер персонажа
        _cameraController = FindObjectOfType<CameraController>();
        _playerController = FindObjectOfType<MuryotaisuController>();

        // сразу прячем меню паузы
        if (_menu != null)
            _menu.SetActive(false);

        // при старте сцены курсор должен быть заблокирован
        LockCursor();
    }

    void OnDisable()
    {
        // сцена перезагрузилась вместе с открытым меню - сбрасываем флаг
        _anyOpen = false;
    }

    private void Update()
    {
        // Пока открыт инвентарь или окно крафта, Escape закрывает именно их,
        // поэтому ESC-меню не перехватывает клавишу.
        if (Apocrife.Inventory.InventoryUI.AnyOpen)
            return;

        if (Apocrife.Crafting.CraftingUI.AnyOpen)
            return;

        // окно крафта или инвентаря только что закрылось на ESC -
        // в этом же кадре меню открываться не должно, иначе кажется,
        // что ESC не закрыл окно
        if (Apocrife.Crafting.CraftingUI.LastCloseFrame == Time.frameCount)
            return;

        if (Apocrife.Inventory.InventoryUI.LastCloseFrame == Time.frameCount)
            return;

        if (Input.GetKeyDown(KeyCode.Escape))
        {
            ToggleMenu();
        }
    }

    private void ToggleMenu()
    {
        _isOpen = !_isOpen;
        _anyOpen = _isOpen;

        if (_menu != null)
            _menu.SetActive(_isOpen);

        if (_isOpen)
        {
            // меню открыто - останавливаем время и освобождаем курсор
            Time.timeScale = 0f;
            UnlockCursor();

            // отключаем управление камерой и персонажем
            DisableControls();
        }
        else
        {
            // меню закрыто - возвращаем время и блокируем курсор
            Time.timeScale = 1f;
            LockCursor();

            // включаем управление камерой и персонажем
            EnableControls();
        }
    }

    private void DisableControls()
    {
        // отключаем управление камерой
        if (_cameraController != null)
        {
            _cameraController.enabled = false;
        }
        else
        {
            // если камера ещё не найдена - ищем её прямо сейчас
            _cameraController = FindObjectOfType<CameraController>();
            if (_cameraController != null)
                _cameraController.enabled = false;
        }

        // отключаем управление персонажем
        if (_playerController != null)
        {
            _playerController.enabled = false;
        }
        else
        {
            _playerController = FindObjectOfType<MuryotaisuController>();
            if (_playerController != null)
                _playerController.enabled = false;
        }
    }

    private void EnableControls()
    {
        // включаем управление камерой
        if (_cameraController != null)
        {
            _cameraController.enabled = true;
        }

        // включаем управление персонажем
        if (_playerController != null)
        {
            _playerController.enabled = true;
        }
    }

    public void BackToMenu()
    {
        ReturnToMenu();
    }

    public void ReturnToMenu()
    {
        Debug.Log("Возвращаемся в главное меню...");

        // восстанавливаем время и управление
        Time.timeScale = 1f;
        EnableControls();

        // загружаем главное меню
        SceneManager.LoadScene(_menuSceneName);
    }

    public void ResumeGame()
    {
        ToggleMenu();
    }

    public void QuitGame()
    {
        Debug.Log("Выход из игры");

        // восстанавливаем время
        Time.timeScale = 1f;

#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // блокируем курсор в игровых сценах
    private void LockCursor()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    // освобождаем курсор для меню
    private void UnlockCursor()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    // при выходе из игры курсор нужно вернуть в нормальное состояние
    void OnApplicationQuit()
    {
        UnlockCursor();
    }
}
