using UnityEngine;
using UnityEngine.SceneManagement;
using Photon.Pun;

[System.Serializable]
public class CharacterMeshSlot
{
    public CharacterPartCategory category;
    public SkinnedMeshRenderer renderer;
    public Mesh[] meshOptions;
    public int currentIndex = 0;
}

public class UniversalCharacterMeshCustomizer : MonoBehaviour
{
    public GameObject _cust1; //������ ����� ������������ (��������)
    public GameObject _cust2; //������ ����� ������������ (����)
    // �������� ��� ������� ������� �� ������ �������� � ����
    public static UniversalCharacterMeshCustomizer Instance { get; private set; }

    [Header("Gender Roots")]
    public GameObject maleRoot;
    public GameObject femaleRoot;

    [Header("Current Gender")]
    public CharacterGender currentGender = CharacterGender.Male;

    [Header("Male Parts")]
    public CharacterMeshSlot[] maleParts;

    [Header("Female Parts")]
    public CharacterMeshSlot[] femaleParts;

    [Header("Unisex Parts")]
    public CharacterMeshSlot[] unisexParts;

    [Header("Debug Keys")]
    public bool enableDebugKeys = true;

    [Header("Save Settings")]
    [SerializeField] private string saveKeyPrefix = "CharCustomizer_";
    [SerializeField] private bool autoLoadOnStart = true;

    private void Awake()
    {
        if (OnlineSession.IsOnline)
        {
            // ������: ��������� �� ������� ������, ����� �� ���������� � �� ��������� ����� �������.
            if (Instance == null) Instance = this;
            return;
        }

        // ��������� ���������, ����� �������� �� ����������� ��� �������� � ������� ���.
        // ���� �������� ��� ���������� (��������� ���� � ����� �������� ���������),
        // ����� ��������� ��������� ������. ������ ����� ��������� ��������� ��� ���� -
        // ��-�� ����� ����� �������� � ������.
        if (Instance != null && Instance != this)
        {
            UniversalCharacterMeshCustomizer old = Instance;
            Instance = null;

            if (old != null && old.gameObject != gameObject)
                Destroy(old.gameObject);
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    private void Start()
    {
        if (OnlineSession.IsOnline)
        {
            PhotonView pv = GetComponent<PhotonView>();
            if (pv != null && !pv.IsMine)
            {
                // ��������� ������ ������ �������� NetworkedPlayer �� ������� ������.
                ApplyGender(currentGender);
                ApplyAllCurrentMeshes();
                return;
            }
        }

        if (autoLoadOnStart)
        {
            LoadCharacter(); // ������������� ��������� ������������ ��������� ��� ������
        }
        else
        {
            ApplyGender(currentGender);
            ApplyAllCurrentMeshes();
        }
    }

    //private void Update()
    //{
    //    if (!enableDebugKeys) return;

    //    // --- DEBUG TEST KEYS ---
    //    if (Input.GetKeyDown(KeyCode.Alpha1)) SetMale();
    //    if (Input.GetKeyDown(KeyCode.Alpha2)) SetFemale();
    //    if (Input.GetKeyDown(KeyCode.H)) Next(CharacterPartCategory.Hair);
    //    if (Input.GetKeyDown(KeyCode.B)) Next(CharacterPartCategory.FacialHair);
    //    if (Input.GetKeyDown(KeyCode.T)) Next(CharacterPartCategory.Torso);
    //    if (Input.GetKeyDown(KeyCode.L)) Next(CharacterPartCategory.Legs);
    //    if (Input.GetKeyDown(KeyCode.G)) Next(CharacterPartCategory.Head);
    //    if (Input.GetKeyDown(KeyCode.R)) Randomize();

    //    // ������� ������� ��� �������� ����������/�������� � ���������
    //    if (Input.GetKeyDown(KeyCode.S)) SaveCharacter();
    //    if (Input.GetKeyDown(KeyCode.O)) LoadCharacter();
    //}

    // -------------------------
    // ���������� � �������� (PlayerPrefs)
    // -------------------------

    public void SaveCharacter()
    {
        // ��������� ��� (0 - Male, 1 - Female)
        PlayerPrefs.SetInt(saveKeyPrefix + "Gender", (int)currentGender);

        // ��������� ������� ������� ������
        for (int i = 0; i < maleParts.Length; i++)
        {
            PlayerPrefs.SetInt(saveKeyPrefix + "Male_" + maleParts[i].category.ToString(), maleParts[i].currentIndex);
        }

        // ��������� ������� ������� ������
        for (int i = 0; i < femaleParts.Length; i++)
        {
            PlayerPrefs.SetInt(saveKeyPrefix + "Female_" + femaleParts[i].category.ToString(), femaleParts[i].currentIndex);
        }

        // ��������� ������� ������� ������
        for (int i = 0; i < unisexParts.Length; i++)
        {
            PlayerPrefs.SetInt(saveKeyPrefix + "Unisex_" + unisexParts[i].category.ToString(), unisexParts[i].currentIndex);
        }

        PlayerPrefs.Save();
        Debug.Log("������� ��� ��������� ������� ��������!");
    }

    public void LoadCharacter()
    {
        // ���� ���������� ��� ���, ��������� ��������� ���������
        if (!PlayerPrefs.HasKey(saveKeyPrefix + "Gender"))
        {
            Debug.Log("���������� ��������� �� �������. ��������� ��������� �� ���������.");
            ApplyGender(currentGender);
            return;
        }

        // ��������� ���
        currentGender = (CharacterGender)PlayerPrefs.GetInt(saveKeyPrefix + "Gender");

        // ��������� ������� ������� ������
        for (int i = 0; i < maleParts.Length; i++)
        {
            string key = saveKeyPrefix + "Male_" + maleParts[i].category.ToString();
            if (PlayerPrefs.HasKey(key))
                maleParts[i].currentIndex = PlayerPrefs.GetInt(key);
        }

        // ��������� ������� ������� ������
        for (int i = 0; i < femaleParts.Length; i++)
        {
            string key = saveKeyPrefix + "Female_" + femaleParts[i].category.ToString();
            if (PlayerPrefs.HasKey(key))
                femaleParts[i].currentIndex = PlayerPrefs.GetInt(key);
        }

        // ��������� ������� ������� ������
        for (int i = 0; i < unisexParts.Length; i++)
        {
            string key = saveKeyPrefix + "Unisex_" + unisexParts[i].category.ToString();
            if (PlayerPrefs.HasKey(key))
                unisexParts[i].currentIndex = PlayerPrefs.GetInt(key);
        }

        // ��������� ����������� ���� �� ���������
        ApplyGender(currentGender);
        Debug.Log("������� ��� ��������� ������� ��������!");
    }

    // -------------------------
    // GENDER
    // -------------------------

    // === ������ ��������� ��� ������� ������ ���������� (GameSaveSystem) ===

    /// <summary>������� ������� �������� ��������� (�� �� ����� PlayerPrefs, ��� ����� SaveCharacter).</summary>
    public void CaptureAppearancePrefs(System.Collections.Generic.List<AppearancePrefEntry> target)
    {
        if (target == null) return;

        target.Clear();
        target.Add(new AppearancePrefEntry { key = saveKeyPrefix + "Gender", value = (int)currentGender });

        if (maleParts != null)
        {
            for (int i = 0; i < maleParts.Length; i++)
            {
                if (maleParts[i] == null) continue;
                target.Add(new AppearancePrefEntry { key = saveKeyPrefix + "Male_" + maleParts[i].category.ToString(), value = maleParts[i].currentIndex });
            }
        }

        if (femaleParts != null)
        {
            for (int i = 0; i < femaleParts.Length; i++)
            {
                if (femaleParts[i] == null) continue;
                target.Add(new AppearancePrefEntry { key = saveKeyPrefix + "Female_" + femaleParts[i].category.ToString(), value = femaleParts[i].currentIndex });
            }
        }

        if (unisexParts != null)
        {
            for (int i = 0; i < unisexParts.Length; i++)
            {
                if (unisexParts[i] == null) continue;
                target.Add(new AppearancePrefEntry { key = saveKeyPrefix + "Unisex_" + unisexParts[i].category.ToString(), value = unisexParts[i].currentIndex });
            }
        }
    }

    /// <summary>�������� �������� ��������� �� ����� � PlayerPrefs � ��������� �� � ���������.</summary>
    public void ApplyAppearancePrefs(System.Collections.Generic.List<AppearancePrefEntry> source)
    {
        if (source != null)
        {
            for (int i = 0; i < source.Count; i++)
            {
                AppearancePrefEntry e = source[i];
                if (e == null || string.IsNullOrEmpty(e.key)) continue;
                PlayerPrefs.SetInt(e.key, e.value);
            }
        }

        PlayerPrefs.Save();
        LoadCharacter();
    }

    /// <summary>��������� ��������� �� ������� �����/���� ��� ��������� PlayerPrefs.</summary>
    public void ApplyAppearanceEntries(System.Collections.Generic.List<AppearancePrefEntry> entries)
    {
        if (entries == null || entries.Count == 0)
        {
            ApplyGender(currentGender);
            ApplyAllCurrentMeshes();
            return;
        }

        for (int i = 0; i < entries.Count; i++)
        {
            AppearancePrefEntry e = entries[i];
            if (e == null || string.IsNullOrEmpty(e.key)) continue;
            if (!e.key.StartsWith(saveKeyPrefix)) continue;

            string suffix = e.key.Substring(saveKeyPrefix.Length);
            if (suffix == "Gender")
            {
                currentGender = (CharacterGender)e.value;
                continue;
            }

            bool male = suffix.StartsWith("Male_");
            bool female = suffix.StartsWith("Female_");
            bool unisex = suffix.StartsWith("Unisex_");
            if (!male && !female && !unisex) continue;

            string catName = suffix.Substring(male ? 5 : 7);
            CharacterPartCategory category;
            try { category = (CharacterPartCategory)System.Enum.Parse(typeof(CharacterPartCategory), catName); }
            catch (System.Exception) { continue; }

            CharacterMeshSlot[] arr = male ? maleParts : (female ? femaleParts : unisexParts);
            if (arr == null) continue;

            for (int j = 0; j < arr.Length; j++)
            {
                if (arr[j] != null && arr[j].category == category)
                {
                    arr[j].currentIndex = e.value;
                    break;
                }
            }
        }

        ApplyGender(currentGender);
        ApplyAllCurrentMeshes();
    }

    public void SetMale() => ApplyGender(CharacterGender.Male);
    public void SetFemale() => ApplyGender(CharacterGender.Female);

    public void ApplyGender(CharacterGender gender)
    {
        currentGender = gender;

        if (maleRoot != null) maleRoot.SetActive(gender == CharacterGender.Male);
        if (femaleRoot != null) femaleRoot.SetActive(gender == CharacterGender.Female);

        ApplyAllCurrentMeshes();
    }

    // -------------------------
    // PART SWITCHING
    // -------------------------

    public void Next(CharacterPartCategory category)
    {
        CharacterMeshSlot slot = GetSlot(category);
        if (slot == null || slot.meshOptions == null || slot.meshOptions.Length == 0) return;

        slot.currentIndex = (slot.currentIndex + 1) % slot.meshOptions.Length;
        ApplySlot(slot);
    }

    public void Previous(CharacterPartCategory category)
    {
        CharacterMeshSlot slot = GetSlot(category);
        if (slot == null || slot.meshOptions == null || slot.meshOptions.Length == 0) return;

        slot.currentIndex--;
        if (slot.currentIndex < 0) slot.currentIndex = slot.meshOptions.Length - 1;

        ApplySlot(slot);
    }

    public void SetIndex(CharacterPartCategory category, int index)
    {
        CharacterMeshSlot slot = GetSlot(category);
        if (slot == null || slot.meshOptions == null || slot.meshOptions.Length == 0) return;

        slot.currentIndex = Mathf.Clamp(index, 0, slot.meshOptions.Length - 1);
        ApplySlot(slot);
    }

    public int GetIndex(CharacterPartCategory category)
    {
        CharacterMeshSlot slot = GetSlot(category);
        return slot != null ? slot.currentIndex : 0;
    }

    // -------------------------
    // APPLY
    // -------------------------

    public void ApplyAllCurrentMeshes()
    {
        CharacterMeshSlot[] activeParts = GetActiveGenderParts();

        if (activeParts != null)
        {
            for (int i = 0; i < activeParts.Length; i++) ApplySlot(activeParts[i]);
        }

        if (unisexParts != null)
        {
            for (int i = 0; i < unisexParts.Length; i++) ApplySlot(unisexParts[i]);
        }
    }

    private void ApplySlot(CharacterMeshSlot slot)
    {
        if (slot == null || slot.renderer == null || slot.meshOptions == null || slot.meshOptions.Length == 0) return;

        if (slot.currentIndex < 0 || slot.currentIndex >= slot.meshOptions.Length) slot.currentIndex = 0;

        if (!slot.renderer.gameObject.activeSelf) slot.renderer.gameObject.SetActive(true);

        if (slot.renderer.transform.parent != null && !slot.renderer.transform.parent.gameObject.activeSelf)
            slot.renderer.transform.parent.gameObject.SetActive(true);

        slot.renderer.sharedMesh = slot.meshOptions[slot.currentIndex];
    }

    // -------------------------
    // RANDOM
    // -------------------------

    public void Randomize()
    {
        CharacterMeshSlot[] activeParts = GetActiveGenderParts();

        if (activeParts != null)
        {
            for (int i = 0; i < activeParts.Length; i++)
            {
                CharacterMeshSlot slot = activeParts[i];
                if (slot == null || slot.meshOptions == null || slot.meshOptions.Length == 0) continue;
                slot.currentIndex = Random.Range(0, slot.meshOptions.Length);
                ApplySlot(slot);
            }
        }

        if (unisexParts != null)
        {
            for (int i = 0; i < unisexParts.Length; i++)
            {
                CharacterMeshSlot slot = unisexParts[i];
                if (slot == null || slot.meshOptions == null || slot.meshOptions.Length == 0) continue;
                slot.currentIndex = Random.Range(0, slot.meshOptions.Length);
                ApplySlot(slot);
            }
        }
    }

    private CharacterMeshSlot GetSlot(CharacterPartCategory category)
    {
        CharacterMeshSlot[] activeParts = GetActiveGenderParts();

        if (activeParts != null)
        {
            for (int i = 0; i < activeParts.Length; i++)
            {
                if (activeParts[i].category == category) return activeParts[i];
            }
        }

        if (unisexParts != null)
        {
            for (int i = 0; i < unisexParts.Length; i++)
            {
                if (unisexParts[i].category == category) return unisexParts[i];
            }
        }
        return null;
    }
    public void NextCustomSetting()
    {
        _cust1.SetActive(false);
        _cust2.SetActive(true);
    }

    public void PrevCustomSettings()
    {
        _cust1.SetActive(true);
        _cust2.SetActive(false);
    }
    public void GoToGameScene()
    {
        SaveCharacter();

        // ������: ������������ � ������-���� (�����/�������� ��������� � ���� � �������),
        // � �� ��������� ������� ����� ��������.
        if (OnlineSession.CreatingNewCharacter)
        {
            ScenePortal.CompleteOnlineCharacterCreation();
            return;
        }

        // � ����� CreateCharacter ������ Camera ��������� ��������, ����� ��� ���������
        // ������ �� �������� ������� ���������. ����� ������� � ���� �������� ��� �������.
        EnableCharacterCamera();

        if (OnlineSession.IsOnline)
        {
            OnlineWorldSync.RequestSceneChange("Game", "MainSpawn");
            return;
        }

        // Новый персонаж в офлайне начинается с пустым инвентарём:
        // не подтягиваем предметы предыдущего персонажа из общего inventory.json.
        Apocrife.Inventory.PlayerInventory inv = Apocrife.Inventory.PlayerInventory.Instance;
        if (inv != null)
        {
            inv.ClearAll();
            inv.SaveToDisk();
        }

        SceneManager.LoadScene("Game");
    }

    /// <summary>
    /// �������� ������ Camera ��������� (� CreateCharacter �� ��������, ����� �� ������
    /// ��������� ������� �� ����� ��������� ���������).
    /// </summary>
    public void EnableCharacterCamera()
    {
        Muryotaisu.CameraController camCtrl = GetComponentInChildren<Muryotaisu.CameraController>(true);
        if (camCtrl != null)
        {
            camCtrl.gameObject.SetActive(true);
            return;
        }

        Transform cameraRoot = transform.Find("CameraRoot");
        if (cameraRoot != null)
        {
            Transform cameraChild = cameraRoot.Find("Camera");
            if (cameraChild != null) cameraChild.gameObject.SetActive(true);
        }
    }

    private CharacterMeshSlot[] GetActiveGenderParts() => currentGender == CharacterGender.Male ? maleParts : femaleParts;
}
