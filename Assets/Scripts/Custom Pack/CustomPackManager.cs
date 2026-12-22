using UnityEngine;
using UnityEngine.UI;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine.Networking;


public partial class CustomPackManager : MonoBehaviour
{
    [Header("UI Panels (Sliding Setup)")]
    [SerializeField] public RectTransform customPackPanel; 
    [SerializeField] private RectTransform deleteConfirmationPopup;

    [Header("Input Fields & Sliders")]
    [SerializeField] private TMP_InputField packNameInputField;
    [SerializeField] private Button[] slotButtons; 
    [SerializeField] private Button[] slotDeleteButtons;
    [SerializeField] private Slider sizeSlider;    
    [SerializeField] private Slider rotSpeedSlider;
    [SerializeField] private TextMeshProUGUI packTitleHeaderText; 
    [SerializeField] private Button resetButton;
    [SerializeField] private Button cancelButton;
    [SerializeField] private Button saveButton;
    [SerializeField] private Button editButton;
    [SerializeField] private Button deleteButton;

    [Header("Item Preview Slot in Panel")]
    [SerializeField] private Image panelItemPreviewImage;
    [SerializeField] private GameObject previewPlaceholderText;
    [SerializeField] private TextMeshProUGUI placeholderTextMesh;

    [Header("Sliding Animation Settings")]
    [SerializeField] private float hidePositionY = -1080f;
    [SerializeField] private float targetShowY = 0f;
    [SerializeField] private float animDuration = 0.4f;

    [Header("Connections to Other Managers")]
    [SerializeField] private ObjectPreviewManager previewManager; 

    public List<ObjectPackConfig> allLoadedPacks = new List<ObjectPackConfig>();
    public int currentPackIndex = 0;

    private ObjectPackConfig currentEditingPack = null;
    private ObjectPackConfig packToDelete = null;
    private int currentSelectedSlotIndex = -1;
    private CustomItemData[] temporarySlots = new CustomItemData[3] { null, null, null };

    private string originalPackName = "";
    private List<CustomItemData> originalSlotsBackup = new List<CustomItemData>();

    private string rootCustomPacksPath;
    private string rootDefaultPacksPath;
    private Dictionary<RectTransform, Coroutine> activePanelCoroutines = new Dictionary<RectTransform, Coroutine>();
    private float lastSaveClickTime = 0f;

    [Header("Multiplatform Build Direct Path Setup")]
    [SerializeField] private Button directLoadPathButton;         // Tombol pemicu muat gambar di versi Build

    void Start()
    {
        // Init jalur folder
        rootCustomPacksPath = Path.Combine(Application.persistentDataPath, "Object Packs");
        if (!Directory.Exists(rootCustomPacksPath)) Directory.CreateDirectory(rootCustomPacksPath);
        
        rootDefaultPacksPath = Path.Combine(Application.streamingAssetsPath, "Default Packs");
        if (!Directory.Exists(rootDefaultPacksPath)) Directory.CreateDirectory(rootDefaultPacksPath);

        if (sizeSlider != null) { sizeSlider.minValue = 0f; sizeSlider.maxValue = 1f; }
        if (rotSpeedSlider != null) { rotSpeedSlider.minValue = 0f; rotSpeedSlider.maxValue = 1f; }

        // Hubungkan fungsi tombol utama panel bawah
        if (resetButton != null) { resetButton.onClick.RemoveAllListeners(); resetButton.onClick.AddListener(ResetCustomPanelSliders); }
        if (cancelButton != null) { cancelButton.onClick.RemoveAllListeners(); cancelButton.onClick.AddListener(CancelAndRestorePack); }
        // Bersihkan paksa listener tombol save di Inspector agar tidak terpanggil ganda
        if (saveButton != null) 
        { 
            saveButton.onClick.RemoveAllListeners(); 
            saveButton.onClick.AddListener(SavePack); 
        }
        // Matikan paksa fitur auto-highlight select all bawaan TMP agar pointer bisa diletakkan bebas di mana saja
        packNameInputField.onFocusSelectAll = false;
        packNameInputField.onValueChanged.RemoveAllListeners(); 
        packNameInputField.onValueChanged.AddListener((string txt) => UpdateSaveButtonInteractivity());

        if (directLoadPathButton != null) {
        directLoadPathButton.onClick.RemoveAllListeners();
        directLoadPathButton.onClick.AddListener(() => { if(currentSelectedSlotIndex != -1) StartCoroutine(UploadImageRoutine(currentSelectedSlotIndex)); });
        }
        
        SetupSlotListeners();
        LoadAllPacksFromFolders();
        LoadAndApplySavedPackIndex();

        // Kunci indeks agar tidak melompat keluar dari rentang total kapasitas list folder yang ter-load
        currentPackIndex = PlayerPrefs.GetInt("SelectedObjectPackIndex", 0);
        if (currentPackIndex >= allLoadedPacks.Count) currentPackIndex = 0;

        if (deleteConfirmationPopup != null)
        {
            deleteConfirmationPopup.gameObject.SetActive(true);
            deleteConfirmationPopup.anchoredPosition = new Vector2(deleteConfirmationPopup.anchoredPosition.x, hidePositionY);
        }

        if (PlayerPrefs.HasKey("SelectedObjectPackIndex"))
        {
            int savedPackIndex = PlayerPrefs.GetInt("SelectedObjectPackIndex", 0);
            
            // Amankan agar indeks tidak out-of-bounds jika ada paket kustom yang terhapus sebelumnya
            currentPackIndex = Mathf.Clamp(savedPackIndex, 0, allLoadedPacks.Count - 1);
        }
        else
        {
            currentPackIndex = 0;
        }

        UpdatePackPreviewDisplay();
        
        if (sizeSlider != null) { sizeSlider.onValueChanged.RemoveAllListeners(); sizeSlider.onValueChanged.AddListener(OnSizeSliderChanged); }
        if (rotSpeedSlider != null) { rotSpeedSlider.onValueChanged.RemoveAllListeners(); rotSpeedSlider.onValueChanged.AddListener(OnRotSpeedSliderChanged); }
    }

    void SetupSlotListeners()
    {
        int safeLength = Mathf.Min(slotButtons.Length, temporarySlots.Length);
        for (int i = 0; i < safeLength; i++)
        {
            int index = i;
            slotButtons[i].onClick.RemoveAllListeners();
            slotButtons[i].onClick.AddListener(() => OnSlotButtonClicked(index));
            
            if (i < slotDeleteButtons.Length && slotDeleteButtons[i] != null)
            {
                slotDeleteButtons[i].onClick.RemoveAllListeners();
                slotDeleteButtons[i].onClick.AddListener(() => OnDeleteObjectSlotClicked(index));
            }
        }
    }

    public void LoadAllPacksFromFolders()
    {
        allLoadedPacks.Clear();

        // Muat pack default
        if (Directory.Exists(rootDefaultPacksPath))
        {
            try {
                string[] defaultDirs = Directory.GetDirectories(rootDefaultPacksPath);
                foreach (string dir in defaultDirs)
                {
                    string jsonPath = Path.Combine(dir, "pack_config.json");
                    if (File.Exists(jsonPath))
                    {
                        string jsonText = File.ReadAllText(jsonPath);
                        ObjectPackConfig pack = JsonUtility.FromJson<ObjectPackConfig>(jsonText);
                        pack.isCustom = false;
                        allLoadedPacks.Add(pack);
                    }
                }
            } catch { }
        }

        // Muat pack custom user
        // Jika folder custom pack belum ada di AppData Windows, paksa buat foldernya sekarang!
        if (!Directory.Exists(rootCustomPacksPath)) 
        {
            Directory.CreateDirectory(rootCustomPacksPath);
        }

        try {
            string[] customDirs = Directory.GetDirectories(rootCustomPacksPath);
            foreach (string dir in customDirs)
            {
                string jsonPath = Path.Combine(dir, "pack_config.json");
                if (File.Exists(jsonPath))
                {
                    string jsonText = File.ReadAllText(jsonPath);
                    ObjectPackConfig pack = JsonUtility.FromJson<ObjectPackConfig>(jsonText);
                    pack.isCustom = true;
                    allLoadedPacks.Add(pack);
                }
            }
        } catch { }


        if (allLoadedPacks.Count > 0 && currentPackIndex == -1) currentPackIndex = 0;

        if (PlayerPrefs.HasKey("SelectedObjectPackIndex"))
        {
            int savedIndex = PlayerPrefs.GetInt("SelectedObjectPackIndex", 0);
            currentPackIndex = Mathf.Clamp(savedIndex, 0, allLoadedPacks.Count - 1);
        }
        else
        {
            currentPackIndex = 0;
        }

        // Jalankan sinkronisasi pratinjau utama menu awal
        UpdatePackPreviewDisplay();
    }


    public void UpdatePackPreviewDisplay()
    {
        if (allLoadedPacks.Count == 0) return;
        
        int safeIndex = Mathf.Clamp(currentPackIndex, 0, allLoadedPacks.Count - 1);
        ObjectPackConfig activePack = allLoadedPacks[safeIndex];

        // Ganti teks judul atas secara live sesuai data .json
        if (packTitleHeaderText != null) 
        {
            packTitleHeaderText.text = activePack.packName + (activePack.isCustom ? " (Custom)" : "");
        }

        // Nyalakan/Matikan interactable murni
        if (editButton != null) editButton.interactable = activePack.isCustom;
        if (deleteButton != null) deleteButton.interactable = activePack.isCustom;

        // Simpan tipe paramater agar tahu default/custom
        PlayerPrefs.SetInt("SelectedObjectPackIndex", currentPackIndex);
        PlayerPrefs.SetInt("SelectedObjectPackIsCustom", activePack.isCustom ? 1 : 0);
        PlayerPrefs.Save();

        if (previewManager != null) {
            previewManager.LoadObjectPack(currentPackIndex);
        }

        // Jalankan Coroutine penunggu visual
        StartCoroutine(GlobalPackPreviewRefreshRoutine(activePack));
    }

    private IEnumerator GlobalPackPreviewRefreshRoutine(ObjectPackConfig activePack)
    {
        if (previewManager == null) yield break;

        // Berikan jeda mikro sebelum memuat ulang pratinjau
        yield return new WaitForSeconds(0.08f);
        yield return new WaitForEndOfFrame();

        // Cukup perintahkan previewManager untuk memuat ulang pack dari database!
        previewManager.LoadObjectPack(currentPackIndex);
        previewManager.UpdateBestTimeDisplay();

    }

    // Perbarui fungsi panah kiri/kanan agar ikut mengubah nama teks UI
    public void ChangePackSelectionIndex(int direction)
    {
        if (allLoadedPacks == null || allLoadedPacks.Count == 0) return;

        currentPackIndex += direction;

        if (currentPackIndex >= allLoadedPacks.Count) currentPackIndex = 0;
        if (currentPackIndex < 0) currentPackIndex = allLoadedPacks.Count - 1;

        // SIMPAN SETIAP KALI TOMBOL PANAH DIKLIK
        SaveCurrentPackSelection();

        UpdatePackPreviewDisplay();
        
        if (previewManager != null)
        {
            previewManager.UpdateBestTimeDisplay();
        }
    }

    void OnSlotButtonClicked(int slotIndex)
    {
        // KKlik di slot kosong -> Langsung buka upload
        if (temporarySlots[slotIndex] == null || string.IsNullOrEmpty(temporarySlots[slotIndex].imageFileName))
        {
            currentSelectedSlotIndex = slotIndex;
            temporarySlots[slotIndex] = new CustomItemData { imageFileName = "", sizeScale = 0.5f, maxRotSpeed = 0.5f };
            StartCoroutine(UploadImageRoutine(slotIndex));
            return;
        }

        // Klik di slot terisi yang saat ini belum dipilih -> Pindah fokus ke objek tersebut
        if (currentSelectedSlotIndex != slotIndex)
        {
            currentSelectedSlotIndex = slotIndex;
            ExecuteSingleClick(slotIndex);
        }
        // Klik di slot terisi yang saat ini sudah dipilih -> Buka upload untuk ganti gambar
        else
        {
            StartCoroutine(UploadImageRoutine(slotIndex));
        }
    }

    void ExecuteSingleClick(int slotIndex)
    {
        // Validasi array size
        if (slotIndex < 0 || slotIndex >= temporarySlots.Length || temporarySlots[slotIndex] == null) return;

        // Sinkron aktif slider
        if (sizeSlider != null) sizeSlider.value = temporarySlots[slotIndex].sizeScale;
        if (rotSpeedSlider != null) rotSpeedSlider.value = temporarySlots[slotIndex].maxRotSpeed;

        // Aplikasikan mini preview
        string packID = currentEditingPack == null ? "Temp" : currentEditingPack.packID;
        string path = Path.Combine(rootCustomPacksPath, "Pack_" + packID, temporarySlots[slotIndex].imageFileName);
        StartCoroutine(LoadSinglePreviewToPanel(path));

        // Bawa perintah ke preview manager utama
        if (previewManager != null)
        {
            previewManager.UpdateLiveScaleFromSlider(slotIndex, sizeSlider.value);
            previewManager.UpdateLiveRotationFromSlider(slotIndex, rotSpeedSlider.value);
            
            // Cari objek berdasarkan deteksi nama string
            SpriteRenderer[] activeRenderers = previewManager.gameObject.GetComponentsInChildren<SpriteRenderer>(true);
            for (int r = 0; r < activeRenderers.Length; r++)
            {
                SpriteRenderer sr = activeRenderers[r];
                if (sr.gameObject.name.Contains("Background") || sr.gameObject.layer == LayerMask.NameToLayer("UI")) continue;

                // Cari apakah nama objek mengandung angka index slot yang dituju (misal: "Object_0", "Slot_0", dll)
                // Atau gunakan fallback urutan jika namanya sama semua
                if (sr.gameObject.name.Contains(slotIndex.ToString()) || r == slotIndex)
                {
                    sr.gameObject.SetActive(true);
                }
            }
        }

        UpdateSlotDeleteButtonsVisibility();
        UpdateSaveButtonInteractivity();
    }


    private IEnumerator UploadImageRoutine(int slotIndex)
    {
        string selectedPath = "";
        
        #if UNITY_EDITOR
        selectedPath = UnityEditor.EditorUtility.OpenFilePanel("Select Object (PNG/JPG)", "", "png,jpg,jpeg");
        if (string.IsNullOrEmpty(selectedPath)) yield break;
        
        #elif UNITY_STANDALONE_WIN
        try
        {
            System.Diagnostics.Process process = new System.Diagnostics.Process();
            process.StartInfo.FileName = "powershell.exe";
            process.StartInfo.Arguments = "-NoProfile -Command \"Add-Type -AssemblyName System.Windows.Forms; $g = New-Object System.Windows.Forms.OpenFileDialog; $g.Filter = 'Image Files (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg'; if($g.ShowDialog() -eq [System.Windows.Forms.DialogResult]::OK){ Write-Output $g.FileName }\"";
            process.StartInfo.UseShellExecute = false;
            process.StartInfo.RedirectStandardOutput = true;
            process.StartInfo.CreateNoWindow = true;
            process.Start();
            
            string output = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit();
            
            if (!string.IsNullOrEmpty(output)) selectedPath = output;
        }
        catch { }
        if (string.IsNullOrEmpty(selectedPath)) yield break;
        #endif

        if (!File.Exists(selectedPath)) yield break;

        if (placeholderTextMesh != null) placeholderTextMesh.text = "Loading image asset...";

        string fileExtension = Path.GetExtension(selectedPath);
        string shortName = Path.GetFileNameWithoutExtension(selectedPath);
        if (shortName.Length > 8) shortName = shortName.Substring(0, 8);
        string finalFileName = "img_" + slotIndex + "_" + shortName + fileExtension;

        string packID = currentEditingPack == null ? "Temp" : currentEditingPack.packID;
        string packFolderPath = Path.Combine(rootCustomPacksPath, "Pack_" + packID);

        if (!Directory.Exists(packFolderPath)) Directory.CreateDirectory(packFolderPath);
        string targetCopyPath = Path.Combine(packFolderPath, finalFileName);

        File.Copy(selectedPath, targetCopyPath, true);

        yield return StartCoroutine(LoadTextureToSlotUI(targetCopyPath, slotIndex, finalFileName));
    }

    private IEnumerator LoadTextureToSlotUI(string path, int slotIndex, string finalFileName)
    {
        string url = "file://" + path;
        using (UnityWebRequest request = UnityWebRequestTexture.GetTexture(url))
        {
            yield return request.SendWebRequest();
            if (request.result == UnityWebRequest.Result.Success)
            {
                Texture2D texture = DownloadHandlerTexture.GetContent(request);
                texture.filterMode = FilterMode.Point;
                Sprite newSprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f));

                temporarySlots[slotIndex].imageFileName = finalFileName;
                if (slotIndex < slotButtons.Length)
                    slotButtons[slotIndex].GetComponentInChildren<TextMeshProUGUI>().text = finalFileName;

                if (previewManager != null)
                {
                    string packID = currentEditingPack == null ? "Temp" : currentEditingPack.packID;
                    string targetFolderPath = Path.Combine(rootCustomPacksPath, "Pack_" + packID);
                    
                    previewManager.ProcessObjectData(temporarySlots, targetFolderPath);
                    yield return new WaitForEndOfFrame();
                }

                TriggerMainPreviewRefresh();
                UpdateSlotDeleteButtonsVisibility();
                UpdateSlotInteractivity();
                
                sizeSlider.value = temporarySlots[slotIndex].sizeScale;
                rotSpeedSlider.value = temporarySlots[slotIndex].maxRotSpeed;
                OnSizeSliderChanged(sizeSlider.value);
                OnRotSpeedSliderChanged(rotSpeedSlider.value);
            }
        }
    }

    void OnDeleteObjectSlotClicked(int slotIndex)
    {
        int totalFilled = 0;
        foreach (var item in temporarySlots) {
            if (item != null && !string.IsNullOrEmpty(item.imageFileName)) totalFilled++;
        }

        // Jika hanya tersisa 1 objek, dilarang delete
        if (totalFilled <= 1) return;


        // Jalankan alur pergeseran slot (Shift-Up)
        for (int i = slotIndex; i < temporarySlots.Length - 1; i++)
        {
            temporarySlots[i] = temporarySlots[i + 1];
        }
        temporarySlots[temporarySlots.Length - 1] = null;

        currentSelectedSlotIndex = 0;
        
        RefreshAllSlotTextsAndVisuals();
        if (previewManager != null)
        {
            string packID = currentEditingPack == null ? "Temp" : currentEditingPack.packID;
            previewManager.ProcessObjectData(temporarySlots, Path.Combine(rootCustomPacksPath, "Pack_" + packID));
        }
        TriggerMainPreviewRefresh();
        UpdateSlotDeleteButtonsVisibility();
        UpdateSlotInteractivity();
    }

    void RefreshAllSlotTextsAndVisuals()
    {
        int safeLength = Mathf.Min(temporarySlots.Length, slotButtons.Length);
        for (int i = 0; i < safeLength; i++)
        {
            if (temporarySlots[i] != null && !string.IsNullOrEmpty(temporarySlots[i].imageFileName))
            {
                slotButtons[i].GetComponentInChildren<TextMeshProUGUI>().text = "Slot_" + i + "_Filled";

            }
            else
            {
                slotButtons[i].GetComponentInChildren<TextMeshProUGUI>().text = "Upload";
                
            }
        }
        
        if (temporarySlots[0] != null && !string.IsNullOrEmpty(temporarySlots[0].imageFileName)) {
            ExecuteSingleClick(0);
        } else {
            ClearPanelPreviewAsset();
            if (panelItemPreviewImage != null) panelItemPreviewImage.gameObject.SetActive(false);
            if (previewPlaceholderText != null) previewPlaceholderText.SetActive(true);
        }
    }

    void UpdateSlotDeleteButtonsVisibility()
    {
        int totalFilled = 0;
        foreach (var item in temporarySlots) {
            if (item != null && !string.IsNullOrEmpty(item.imageFileName)) totalFilled++;
        }

        for (int i = 0; i < slotDeleteButtons.Length; i++)
        {
            if (slotDeleteButtons[i] == null) continue;
            bool hasItem = temporarySlots[i] != null && !string.IsNullOrEmpty(temporarySlots[i].imageFileName);
            
            // Mengembalikan tombol X secara mantap jika slot terisi dan total item buatan > 1
            slotDeleteButtons[i].gameObject.SetActive(hasItem && totalFilled > 1);
        }
    }

    void OnSizeSliderChanged(float val)
    {

        if (currentSelectedSlotIndex != -1 && temporarySlots[currentSelectedSlotIndex] != null)
        {
            temporarySlots[currentSelectedSlotIndex].sizeScale = val;
            
            // Perbarui visual mini preview di panel menggunakan pemetaan interpolasi (Lerp)
            float panelVisualScale = Mathf.Lerp(0.6f, 1.2f, val);
            if (panelItemPreviewImage != null)
            {
                panelItemPreviewImage.rectTransform.localScale = new Vector3(panelVisualScale, panelVisualScale, 1f);
            }
            
            if (previewManager != null)
            {
                previewManager.UpdateLiveScaleFromSlider(currentSelectedSlotIndex, val);
            }
            UpdateSaveButtonInteractivity();
        }
    }

    void OnRotSpeedSliderChanged(float val)
    {
        if (currentSelectedSlotIndex != -1 && temporarySlots[currentSelectedSlotIndex] != null)
        {
            temporarySlots[currentSelectedSlotIndex].maxRotSpeed = val;
            if (previewManager != null) previewManager.UpdateLiveRotationFromSlider(currentSelectedSlotIndex, val);
            UpdateSaveButtonInteractivity();
        }
    }

    public void UpdateSaveButtonInteractivity()
    {
        if (saveButton == null) return;

        bool isNameFilled = !string.IsNullOrEmpty(packNameInputField.text);
        bool isSlot1Filled = temporarySlots[0] != null && !string.IsNullOrEmpty(temporarySlots[0].imageFileName);

        if (!isNameFilled || !isSlot1Filled)
        {
            saveButton.interactable = false;
            return;
        }

        // Jika list backup data original belum siap, hentikan
        if (originalSlotsBackup == null || originalSlotsBackup.Count < temporarySlots.Length) {
            saveButton.interactable = false;
            return;
        }

        bool hasChanges = false;
        if (packNameInputField.text != originalPackName) hasChanges = true;

        for (int i = 0; i < temporarySlots.Length; i++)
        {
            if (temporarySlots[i] == null && originalSlotsBackup[i] == null) continue;
            if ((temporarySlots[i] == null && originalSlotsBackup[i] != null) || (temporarySlots[i] != null && originalSlotsBackup[i] == null)) {
                hasChanges = true; 
                break;
            }
            
            // Pakai Delta absolut agar peka terhadap pergeseran slider mikro sekecil apa pun
            if (temporarySlots[i].imageFileName != originalSlotsBackup[i].imageFileName ||
                Mathf.Abs(temporarySlots[i].sizeScale - originalSlotsBackup[i].sizeScale) > 0.005f ||
                Mathf.Abs(temporarySlots[i].maxRotSpeed - originalSlotsBackup[i].maxRotSpeed) > 0.005f) 
            {
                hasChanges = true; 
                break;
            }
        }
        saveButton.interactable = hasChanges;
    }

    public void SavePack()
    {
        if (string.IsNullOrEmpty(packNameInputField.text) || temporarySlots[0] == null) return;
        if (Time.time - lastSaveClickTime < 0.5f) return;
        lastSaveClickTime = Time.time;

        if (saveButton != null) saveButton.interactable = false;

        string packID = currentEditingPack == null ? System.DateTime.Now.Ticks.ToString() : currentEditingPack.packID;
        // Racik data konfigurasi pack baru
        ObjectPackConfig newPack = new ObjectPackConfig { packID = packID, packName = packNameInputField.text, isCustom = true };
        foreach (var item in temporarySlots) {
            if (item != null && !string.IsNullOrEmpty(item.imageFileName)) newPack.items.Add(item);
        }


        // Versi PC EXE & EDITOR tetap menulis file fisik .json asli ke harddisk komputer
        string packFolderPath = Path.Combine(rootCustomPacksPath, "Pack_" + packID);
        string tempFolderPath = Path.Combine(rootCustomPacksPath, "Pack_Temp");
        if (!Directory.Exists(packFolderPath)) Directory.CreateDirectory(packFolderPath);

        if (currentEditingPack != null)
        {
            string bestTimeFilePath = Path.Combine(packFolderPath, "best_times.json");
            if (File.Exists(bestTimeFilePath)) try { File.Delete(bestTimeFilePath); } catch { }
        }

        if (currentEditingPack == null && Directory.Exists(tempFolderPath))
        {
            string[] files = Directory.GetFiles(tempFolderPath);
            foreach (string file in files)
            {
                string destFile = Path.Combine(packFolderPath, Path.GetFileName(file));
                File.Copy(file, destFile, true);
            }
        }

        string json = JsonUtility.ToJson(newPack, true);
        File.WriteAllText(Path.Combine(packFolderPath, "pack_config.json"), json);

        TriggerPanelAnimation(customPackPanel, hidePositionY);

        
        StartCoroutine(PostSaveCleanupRoutine(tempFolderPath, packID, currentEditingPack != null));
    }

    public void SaveCurrentEditingPack()
    {
        if (currentEditingPack == null) return;

        // Ambil data input nama pack dari UI kamu
        // pastikan inputFieldNamaPack disesuaikan dengan variabel komponen nama paket di skripmu
        // currentEditingPack.packName = inputFieldNamaPack.text; 

        // Untuk Versi Windows .EXE dan Editor, tetap simpan dalam bentuk file fisik asli di harddisk
        string packFolderPath = Path.Combine(rootCustomPacksPath, "Pack_" + currentEditingPack.packID);
        if (!Directory.Exists(packFolderPath)) Directory.CreateDirectory(packFolderPath);

        string jsonPath = Path.Combine(packFolderPath, "pack_config.json");
        string jsonText = JsonUtility.ToJson(currentEditingPack, true);
        File.WriteAllText(jsonPath, jsonText);
        
        if (placeholderTextMesh != null) placeholderTextMesh.text = "<color=green>Paket Sukses Disimpan di PC!</color>";

        // Segarkan ulang daftar paket agar paket yang baru disimpan langsung muncul di list menu utama
        LoadAllPacksFromFolders();
    }

    private IEnumerator PostSaveCleanupRoutine(string tempPath, string targetPackID, bool isEditMode)
    {
        ClearPanelPreviewAsset();
        if (previewManager != null) previewManager.DestroyCurrentPreviewAnchor();

        yield return new WaitForSeconds(animDuration + 0.05f);

        // Jika dalam mode EDIT, kita dilarang keras menghapus folder induk asli pack-nya 
        // agar file 'best_times.json' yang berisi seluruh rekor lamamu tetap terjaga aman di tempatnya!
        if (!isEditMode && Directory.Exists(tempPath))
        {
            try {
                string[] files = Directory.GetFiles(tempPath);
                foreach (string f in files) File.Delete(f);
                Directory.Delete(tempPath, true);
            } catch { }
        }

        yield return new WaitForEndOfFrame();
        yield return new WaitForSeconds(0.05f);

        LoadAllPacksFromFolders(); 
        currentPackIndex = allLoadedPacks.FindIndex(p => p.packID == targetPackID);
        if (currentPackIndex == -1) currentPackIndex = allLoadedPacks.Count - 1;

        UpdatePackPreviewDisplay();

        System.GC.Collect();
        Resources.UnloadUnusedAssets();

        // Pastikan pembukaan blokir dipanggil paling akhir di coroutine agar tidak tumpang tindih
        MainMenuUIManager menuUI = Object.FindAnyObjectByType<MainMenuUIManager>();
        if (menuUI != null) menuUI.SetSidebarInteractable(true, false);
    }

    private void BackupOriginalState()
    {
        originalPackName = packNameInputField.text;
        originalSlotsBackup.Clear();
        for (int i = 0; i < temporarySlots.Length; i++) {
            if (temporarySlots[i] != null) {
                originalSlotsBackup.Add(new CustomItemData { 
                    imageFileName = temporarySlots[i].imageFileName, 
                    sizeScale = temporarySlots[i].sizeScale, 
                    maxRotSpeed = temporarySlots[i].maxRotSpeed 
                });
            } else { 
                originalSlotsBackup.Add(null); 
            }
        }
    }

    private void ClearPanelPreviewAsset()
    {
        if (panelItemPreviewImage != null && panelItemPreviewImage.sprite != null)
        {
            Sprite s = panelItemPreviewImage.sprite;
            Texture2D t = s.texture;
            panelItemPreviewImage.sprite = null;
            if (t != null) Destroy(t);
            if (s != null) Destroy(s);
        }
    }

    public void OpenAddPackPanel()
    {
        currentEditingPack = null; 
        packNameInputField.text = "";
        currentSelectedSlotIndex = -1;

        // Paksa nilai slider mereset tegak lurus ke nilai tengah default (0.5f) murni bebas sisa edit lama
        if (sizeSlider != null) sizeSlider.value = 0.5f;
        if (rotSpeedSlider != null) rotSpeedSlider.value = 0.5f;

        if (placeholderTextMesh != null) placeholderTextMesh.text = "No images selected!";

        // Paksa pengosongan total memori array slot rakitan baru
        System.Array.Clear(temporarySlots, 0, temporarySlots.Length);

        // Lakukan backup dummification di awal untukAdd Pack agar event listener tidak Null
        BackupOriginalState();

        RefreshAllSlotTextsAndVisuals();
        UpdateSlotDeleteButtonsVisibility();
        TriggerPanelAnimation(customPackPanel, targetShowY);
        UpdateSlotInteractivity();
        
        UpdateSaveButtonInteractivity();
        // Blokir Sidebar kecuali panah Speed
        MainMenuUIManager menuUI = Object.FindAnyObjectByType<MainMenuUIManager>();
        if (menuUI != null) menuUI.SetSidebarInteractable(false, true);
        
    }

    public void OpenEditPackPanel()
    {
        if (allLoadedPacks.Count == 0) return;
        int safeIndex = Mathf.Clamp(currentPackIndex, 0, allLoadedPacks.Count - 1);
        ObjectPackConfig activePack = allLoadedPacks[safeIndex];
        if (!activePack.isCustom) return;
        
        currentEditingPack = activePack;
        currentSelectedSlotIndex = 0;

        System.Array.Clear(temporarySlots, 0, temporarySlots.Length);
        string packFolderPath = Path.Combine(rootCustomPacksPath, "Pack_" + activePack.packID);

        // Pengaman ukuran isi list items agar tidak meledak melebihi slot maksimal 3
        int safeItemCount = Mathf.Min(activePack.items.Count, 3);
        for (int i = 0; i < safeItemCount; i++) {
            temporarySlots[i] = new CustomItemData { 
                imageFileName = activePack.items[i].imageFileName, 
                sizeScale = activePack.items[i].sizeScale, 
                maxRotSpeed = activePack.items[i].maxRotSpeed 
            };
        }

        // Paksa nilai slider mengikuti memori objek indeks pertama (Slot 1) dari pack yang di-edit
        if (temporarySlots[0] != null)
        {
            if (sizeSlider != null) sizeSlider.value = temporarySlots[0].sizeScale;
            if (rotSpeedSlider != null) rotSpeedSlider.value = temporarySlots[0].maxRotSpeed;
        }
        else
        {
            if (sizeSlider != null) sizeSlider.value = 0.5f;
            if (rotSpeedSlider != null) rotSpeedSlider.value = 0.5f;
        }

        // Tembak nilai teks dan buat backup SEBELUM UI Refresh dijalankan
        packNameInputField.text = activePack.packName;
        BackupOriginalState();

        RefreshAllSlotTextsAndVisuals(); 
        // Pemicu ulang status visibilitas tombol X tepat saat mode edit baru terbuka pertama kali
        UpdateSlotDeleteButtonsVisibility();

        if (temporarySlots[0] != null && !string.IsNullOrEmpty(temporarySlots[0].imageFileName)) {
            StartCoroutine(LoadSinglePreviewToPanel(Path.Combine(packFolderPath, temporarySlots[0].imageFileName)));
        }

        TriggerPanelAnimation(customPackPanel, targetShowY);
        UpdateSlotInteractivity();
        UpdateSaveButtonInteractivity();
        // Blokir Sidebar kecuali panah Speed
        MainMenuUIManager menuUI = Object.FindAnyObjectByType<MainMenuUIManager>();
        if (menuUI != null) menuUI.SetSidebarInteractable(false, true);
    }


    public void CancelAndRestorePack()
    {
        ClearPanelPreviewAsset();
        string tempPath = Path.Combine(rootCustomPacksPath, "Pack_Temp");
        try { if (Directory.Exists(tempPath)) Directory.Delete(tempPath, true); } catch {}

        // Tutup panel perakit bawah dengan animasi geser keluar layar
        TriggerPanelAnimation(customPackPanel, hidePositionY);
        MainMenuUIManager menuUI = Object.FindAnyObjectByType<MainMenuUIManager>();
        if (menuUI != null) menuUI.SetSidebarInteractable(true, false);

        // Reset status pelacakan indeks perakit
        currentSelectedSlotIndex = -1;
        currentEditingPack = null;

        // Paksa ObjectPreviewManager mematikan objek kustom rakitan dan menampilkan kembali paket global utama
        if (previewManager != null)
        {
            previewManager.ReloadCurrentActivePackFromGlobalIndex();
        }
    }

    public void TriggerMainPreviewRefresh()
    {
        // Alihkan logika utama ke dalam Coroutine agar aman dari masalah delay spawn objek
        StartCoroutine(TriggerMainPreviewRefreshRoutine());
    }

    private IEnumerator TriggerMainPreviewRefreshRoutine()
    {
        // Tunggu hingga akhir frame agar Unity selesai men-spawn objek preview 3D/2D di layar
        yield return new WaitForEndOfFrame();

        int slotIndex = currentSelectedSlotIndex; 
        if (slotIndex == -1) yield break;

        Sprite spriteToRender = null;

        // JALUR PC EXE & EDITOR: Cari berkas fisik gambar secara berlapis
        string tempFolderPath = Path.Combine(rootCustomPacksPath, "Pack_Temp");
        string packID = currentEditingPack == null ? "Temp" : currentEditingPack.packID;
        string backupFolderPath = Path.Combine(rootCustomPacksPath, "Pack_" + packID);

        string targetImagePath = Path.Combine(tempFolderPath, temporarySlots[slotIndex].imageFileName);
        
        if (!File.Exists(targetImagePath))
        {
            targetImagePath = Path.Combine(backupFolderPath, temporarySlots[slotIndex].imageFileName);
        }

        if (File.Exists(targetImagePath))
        {
            byte[] bytes = File.ReadAllBytes(targetImagePath);
            Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (texture.LoadImage(bytes))
            {
                texture.filterMode = FilterMode.Point;
                spriteToRender = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f));
            }
        }

        if (spriteToRender != null)
        {
            if (placeholderTextMesh != null) 
            {
                placeholderTextMesh.text = "<color=green>Image Loaded Successfully!</color>";
            }

            if (panelItemPreviewImage != null)
            {
                panelItemPreviewImage.gameObject.SetActive(true);
                panelItemPreviewImage.sprite = spriteToRender;
                panelItemPreviewImage.preserveAspect = true;
                if (previewPlaceholderText != null) previewPlaceholderText.SetActive(false);
            }

            // AMANKAN SUNTIKAN SPRITE PREVIEW TENGAH (WEB & EDITOR)
            if (previewManager != null)
            {
                // Berikan jeda mikro tambahan agar komponen internal prefab preview siap
                yield return new Vector2(0f, 0f); 

                SpriteRenderer[] activeRenderers = previewManager.gameObject.GetComponentsInChildren<SpriteRenderer>(true);
                
                // Cek jika struktur objek anak terdeteksi
                if (activeRenderers.Length > 0)
                {
                    foreach (SpriteRenderer sr in activeRenderers)
                    {
                        if (!sr.gameObject.name.Contains("Background")) 
                        {
                            sr.sprite = spriteToRender;
                            sr.gameObject.SetActive(true);
                        }
                    }
                }
                previewManager.UpdateBestTimeDisplay();
            }
        }
    }

    void UpdateSlotInteractivity()
    {
        slotButtons[0].interactable = true;
        slotButtons[1].interactable = (temporarySlots[0] != null && !string.IsNullOrEmpty(temporarySlots[0].imageFileName));
        slotButtons[2].interactable = (temporarySlots[1] != null && !string.IsNullOrEmpty(temporarySlots[1].imageFileName));
        UpdateSaveButtonInteractivity();
    }

    public void ResetCustomPanelSliders()
    {
        if (currentSelectedSlotIndex == -1 || temporarySlots[currentSelectedSlotIndex] == null) return;

        // Kembalikan teks input nama ke kondisi cadangan original awal
        packNameInputField.text = originalPackName;

        // Kembalikan data internal ke nilai tengah default
        temporarySlots[currentSelectedSlotIndex].sizeScale = 0.5f;
        temporarySlots[currentSelectedSlotIndex].maxRotSpeed = 0.5f;

        // Setel posisi handle UI Slider ke tengah
        sizeSlider.value = 0.5f;
        rotSpeedSlider.value = 0.5f;

        // Paksa mini preview kembali ke skala default
        float panelVisualScale = Mathf.Lerp(0.6f, 1.2f, 0.5f);
        if (panelItemPreviewImage != null)
        {
            panelItemPreviewImage.rectTransform.localScale = new Vector3(panelVisualScale, panelVisualScale, 1f);
        }

        // Paksa Main Preview Atas me-reset rotasi visual objek ke 0 derajat (Quaternion.identity)
        if (previewManager != null)
        {
            previewManager.ResetSingleObjectPhysicsAndRotation(currentSelectedSlotIndex);
        }

        UpdateSaveButtonInteractivity();
    }

    public void TriggerDeleteConfirmation()
    {
        if (allLoadedPacks.Count == 0) return;
        ObjectPackConfig activePack = allLoadedPacks[currentPackIndex];
        if (!activePack.isCustom) return; 

        packToDelete = activePack;
        // Pemicu animasi sliding naik untuk jendela pop-up delete
        TriggerPanelAnimation(deleteConfirmationPopup, targetShowY);

        MainMenuUIManager menuUI = Object.FindAnyObjectByType<MainMenuUIManager>();
        if (menuUI != null) menuUI.SetSidebarInteractable(false, false);
    }

    public void ConfirmDeleteYes()
    {
        if (packToDelete != null)
        {
            // VERSI PC EXE & EDITOR (Bawaan Asli Anda)
            string packFolderPath = Path.Combine(rootCustomPacksPath, "Pack_" + packToDelete.packID);
            if (Directory.Exists(packFolderPath)) Directory.Delete(packFolderPath, true);

            allLoadedPacks.Remove(packToDelete);
            packToDelete = null;

            currentPackIndex = Mathf.Clamp(currentPackIndex - 1, 0, allLoadedPacks.Count - 1);
            
            TriggerPanelAnimation(deleteConfirmationPopup, hidePositionY);
            TriggerPanelAnimation(customPackPanel, hidePositionY);

            MainMenuUIManager menuUI = Object.FindAnyObjectByType<MainMenuUIManager>();
            if (menuUI != null) menuUI.SetSidebarInteractable(true, false);

            UpdatePackPreviewDisplay();
        }
    }

    public void ConfirmDeleteNo()
    {
        packToDelete = null;
        TriggerPanelAnimation(deleteConfirmationPopup, hidePositionY);
        MainMenuUIManager menuUI = Object.FindAnyObjectByType<MainMenuUIManager>();
        if (menuUI != null) menuUI.SetSidebarInteractable(true, false);
    }

    private void TriggerPanelAnimation(RectTransform panel, float targetY)
    {
        if (panel == null) return;
        if (activePanelCoroutines.ContainsKey(panel) && activePanelCoroutines[panel] != null)
        {
            StopCoroutine(activePanelCoroutines[panel]);
        }
        activePanelCoroutines[panel] = StartCoroutine(SlidePanelRoutine(panel, targetY));
    }

    System.Collections.IEnumerator SlidePanelRoutine(RectTransform panel, float targetY)
    {
        float elapsed = 0f;
        Vector2 startPos = panel.anchoredPosition;
        Vector2 targetPos = new Vector2(startPos.x, targetY);

        if (targetY == targetShowY) panel.gameObject.SetActive(true);

        while (elapsed < animDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, elapsed / animDuration);
            panel.anchoredPosition = Vector2.Lerp(startPos, targetPos, t);
            yield return null;
        }

        panel.anchoredPosition = targetPos;
        if (targetY == hidePositionY) panel.gameObject.SetActive(false);
    }

    private IEnumerator LoadSinglePreviewToPanel(string path)
    {
        if (!File.Exists(path)) yield break;
        string url = "file://" + path;
        using (UnityWebRequest request = UnityWebRequestTexture.GetTexture(url))
        {
            yield return request.SendWebRequest();
            if (request.result == UnityWebRequest.Result.Success)
            {
                Texture2D texture = DownloadHandlerTexture.GetContent(request);
                texture.filterMode = FilterMode.Point;
                if (panelItemPreviewImage != null)
                {
                    panelItemPreviewImage.gameObject.SetActive(true);
                    panelItemPreviewImage.sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f));
                    panelItemPreviewImage.preserveAspect = true;
                }
                if (previewPlaceholderText != null) previewPlaceholderText.SetActive(false);
                float val = temporarySlots[currentSelectedSlotIndex].sizeScale;
                float panelVisualScale = Mathf.Lerp(0.6f, 1.2f, val);
                panelItemPreviewImage.rectTransform.localScale = new Vector3(panelVisualScale, panelVisualScale, 1f);
            }
        }
    }
    
    public bool IsCurrentPackCustom()
    {
        if (allLoadedPacks.Count == 0) return false;
        return allLoadedPacks[currentPackIndex].isCustom;
    }


    public ObjectPackConfig GetActivePackConfig()
    {
        if (allLoadedPacks.Count == 0) return null;
        return allLoadedPacks[currentPackIndex];
    }

    public void SelectSlot(int slotIndex)
    {
        currentSelectedSlotIndex = slotIndex;
        if (temporarySlots[slotIndex] == null)
        {
            temporarySlots[slotIndex] = new CustomItemData { imageFileName = "", sizeScale = 1.0f, maxRotSpeed = 250f };
        }

        sizeSlider.value = temporarySlots[slotIndex].sizeScale;
        rotSpeedSlider.value = temporarySlots[slotIndex].maxRotSpeed;
        StartCoroutine(UploadImageRoutine(slotIndex));
    }

    // Mengubah skala ukuran gambar preview kecil di panel secara real-time saat slider digeser
    void UpdatePreviewScaleVisual()
    {
        if (currentSelectedSlotIndex != -1 && panelItemPreviewImage != null && temporarySlots[currentSelectedSlotIndex] != null)
        {
            float scaleFactor = temporarySlots[currentSelectedSlotIndex].sizeScale;
            // Skala gambar preview kecil di panel akan ikut membesar/mengecil secara proporsional
            panelItemPreviewImage.rectTransform.localScale = new Vector3(scaleFactor, scaleFactor, 1f);
        }
    }

    void UploadImageForSlot(int slotIndex)
    {
        string folderPath = OpenFilePanelSimulated(); 

        if (string.IsNullOrEmpty(folderPath) || !File.Exists(folderPath))
        {
            Debug.LogWarning("Upload dibatalkan atau file tidak valid.");
            return;
        }

        // Ambil nama file asli
        string fileName = Path.GetFileName(folderPath);

        // Tentukan folder tujuan paket kustom saat ini
        string packID = currentEditingPack == null ? System.DateTime.Now.Ticks.ToString() : currentEditingPack.packID;
        string packFolderPath = Path.Combine(rootCustomPacksPath, "Pack_" + packID);

        // Buat foldernya terlebih dahulu jika belum ada (mode rakit baru)
        if (!Directory.Exists(packFolderPath)) Directory.CreateDirectory(packFolderPath);

        // Tentukan jalur absolut file di dalam folder Object Packs
        string targetCopyPath = Path.Combine(packFolderPath, fileName);

        try
        {
            // Salin file gambar asli kiriman pemain ke dalam folder Object Packs game secara permanen
            File.Copy(folderPath, targetCopyPath, true);
            Debug.Log($"[Upload Sukses] Gambar berhasil disimpan ke: {targetCopyPath}");

            // Catat nama file ke dalam data temporary slots
            temporarySlots[slotIndex].imageFileName = fileName;
            
            // Perbarui teks tombol di UI agar menampilkan nama file gambar yang sukses diunggah
            slotButtons[slotIndex].GetComponentInChildren<TextMeshProUGUI>().text = fileName;
            
            // Perintahkan ObjectPreviewManager untuk langsung me-load gambar baru ini ke dalam kotak preview menu
            if (previewManager != null)
            {
                previewManager.ProcessObjectData(temporarySlots, packFolderPath);
            }

            UpdateSlotInteractivity();
        }
        catch (System.Exception e)
        {
            Debug.LogError($"Gagal menyalin file gambar: {e.Message}");
        }
    }

    // Fungsi Pembantu Simulasi: Kamu bisa mengganti return string ini dengan hasil path absolut dari plugin File Browser pilihanmu
    private string OpenFilePanelSimulated()
    {
        // Jika kamu build di PC/Windows, kamu bisa menggunakan fungsi bawaan Unity Editor untuk testing:
        #if UNITY_EDITOR
        return UnityEditor.EditorUtility.OpenFilePanel("Pilih Gambar Objek (PNG/JPG)", "", "png,jpg,jpeg");
        #else
        // Untuk versi build (.exe / Android), silakan ganti dengan return path dari plugin Native Gallery / File Browser kamu
        return ""; 
        #endif
    }

    public void LoadAndApplySavedPackIndex()
    {
        if (allLoadedPacks == null || allLoadedPacks.Count == 0) return;

        // Baca index yang tersimpan
        int savedIndex = PlayerPrefs.GetInt("SelectedObjectPackIndex", 0);

        // Amankan jika nilai index tidak valid
        if (savedIndex < 0 || savedIndex >= allLoadedPacks.Count)
        {
            savedIndex = 0;
        }

        currentPackIndex = savedIndex;

        // Kunci registrasi ke PlayerPrefs
        SaveCurrentPackSelection();

        // Refresh visual pratinjau utama
        UpdatePackPreviewDisplay();
    }

    public void SaveCurrentPackSelection()
    {
        if (allLoadedPacks == null || allLoadedPacks.Count == 0) return;

        int safeIndex = Mathf.Clamp(currentPackIndex, 0, allLoadedPacks.Count - 1);
        ObjectPackConfig activePack = allLoadedPacks[safeIndex];

        if (activePack != null)
        {
            PlayerPrefs.SetInt("SelectedObjectPackIndex", safeIndex);
            PlayerPrefs.SetString("SelectedObjectPackID", activePack.packID);
            PlayerPrefs.SetInt("SelectedObjectPackIsCustom", activePack.isCustom ? 1 : 0);
            PlayerPrefs.Save(); // Paksa simpan ke disk
        }
    }
}

