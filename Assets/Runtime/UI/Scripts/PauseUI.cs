using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;
using FishNet;
using UnityEngine.SceneManagement;

/// <summary>
/// Pause menu activated by the UI/Pause input action.
/// Panels: Root → Main | Settings → KeybindList
///
/// Setup:
///   1. Attach to a persistent canvas (or a canvas that lives in your game scene).
///   2. Wire every serialised reference in the Inspector.
///   3. Ensure GameManager.Instance.inputActions is a generated C# InputActionAsset.
///
/// Keybind rebinding:
///   - SettingsPanel contains a ScrollRect whose Content is populated at runtime
///     with one KeybindRow prefab per action in the rebindable action maps.
///   - Rebinding uses InputAction.PerformInteractiveRebinding() and persists
///     overrides to PlayerPrefs via SaveBindingOverrides / LoadBindingOverrides.
///
/// Leave button visibility:
///   - Shown only when LobbyManager.Instance.State is Connected or Hosting.
///   - Pressing it calls LobbyManager.Instance.Disconnect() then hides the pause menu.
/// </summary>
public class PauseUI : MonoBehaviour
{
    public static PauseUI Instance { get; private set; }

    // ── Inspector ──────────────────────────────────────────────────────────────

    [Header("Root Canvas / Panel")]
    [Tooltip("The top-level GameObject that wraps the entire pause menu. Toggled on/off.")]
[FormerlySerializedAs("pauseRoot")]
    [SerializeField]
    private GameObject _pauseRoot;

    [Header("Panels")]
[FormerlySerializedAs("mainPanel")]
    [SerializeField]
    private GameObject _mainPanel;
[FormerlySerializedAs("settingsPanel")]
    [SerializeField]
    private GameObject _settingsPanel;

    [Header("Main Panel Buttons")]
[FormerlySerializedAs("resumeButton")]
    [SerializeField]
    private Button _resumeButton;
[FormerlySerializedAs("settingsButton")]
    [SerializeField]
    private Button _settingsButton;
[FormerlySerializedAs("leaveButton")]
    [SerializeField]
    private Button _leaveButton;         // Hidden when not in a lobby
[FormerlySerializedAs("exitDesktopButton")]
    [SerializeField]
    private Button _exitDesktopButton;

    [Header("Settings Panel")]
[FormerlySerializedAs("settingsBackButton")]
    [SerializeField]
    private Button _settingsBackButton;
    [Tooltip("RectTransform that is the Content child of the ScrollRect in the settings panel.")]
[FormerlySerializedAs("keybindListContent")]
    [SerializeField]
    private RectTransform _keybindListContent;
[FormerlySerializedAs("rangedSettingRowPrefab")]
    [SerializeField]
    private RangedSettingRow _rangedSettingRowPrefab;
    [Tooltip("Prefab with: action-name label (TMP), binding label (TMP), rebind button, reset button.")]
[FormerlySerializedAs("keybindRowPrefab")]
    [SerializeField]
    private KeybindRow _keybindRowPrefab;
[FormerlySerializedAs("resetAllButton")]
    [SerializeField]
    private Button _resetAllButton;
    
    [Header("Rebinding")]
    [Tooltip("Action-map names whose actions will appear in the rebind list. Order is preserved.")]
[FormerlySerializedAs("rebindableMapNames")]
    [SerializeField]
    private string[] _rebindableMapNames = { "Player", "UI" };
    [Tooltip("Actions to skip even if they are in a rebindable map (e.g. internal composites).")]
[FormerlySerializedAs("excludedActionNames")]
    [SerializeField]
    private string[] _excludedActionNames = { "Point", "ScrollWheel", "Click", "MiddleClick", "RightClick", "TrackedDeviceOrientation", "TrackedDevicePosition" };

    [Header("Overlay")]
    [Tooltip("Semi-transparent panel shown while waiting for a key press during rebinding.")]
[FormerlySerializedAs("rebindOverlay")]
    [SerializeField]
    private GameObject _rebindOverlay;
[FormerlySerializedAs("rebindOverlayLabel")]
    [SerializeField]
    private TextMeshProUGUI _rebindOverlayLabel;

    // ── Private ────────────────────────────────────────────────────────────────

    private InputActionRebindingExtensions.RebindingOperation _currentRebind;
    private readonly List<GameObject> _spawnedRows = new();

    private CursorLockMode _originalLockState;
    private bool _originalCursorVisibility;

    // ── Lifecycle ──────────────────────────────────────────────────────────────

    private void Awake()
    {
        _pauseRoot.SetActive(false);
        _rebindOverlay.SetActive(false);

        _resumeButton     .onClick.AddListener(Resume);
        _settingsButton   .onClick.AddListener(OpenSettings);
        _leaveButton      .onClick.AddListener(Leave);
        _exitDesktopButton.onClick.AddListener(ExitDesktop);
        _settingsBackButton.onClick.AddListener(CloseSettings);
    }

    private void OnDestroy()
    {
        _currentRebind?.Dispose();
    }

    private void Update()
    {
        // Guard: only poll after GameManager is ready.
        if (GameManager.Instance == null) return;

        if (GameManager.Instance.inputActions.UI.Pause.WasPressedThisFrame())
            TogglePause();
    }

    // ── Public API ─────────────────────────────────────────────────────────────

    public void TogglePause()
    {
        if (GameManager.Instance.IsPaused)
            Resume();
        else
            Pause();
    }

    public void Pause()
    {
        if (GameManager.Instance.IsPaused)
            return;
        GameManager.Instance.IsPaused = true;

        _originalLockState = Cursor.lockState;
        _originalCursorVisibility = Cursor.visible;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        RefreshLeaveButtonVisibility();
        ShowPanel(_mainPanel);
        _pauseRoot.SetActive(true);

        if (InstanceFinder.NetworkManager.IsOffline)
            Time.timeScale = 0f;
    }

    public void Resume()
    {
        if (!GameManager.Instance.IsPaused)
            return;
        GameManager.Instance.IsPaused = false;
        if (SceneManager.GetActiveScene().buildIndex == 0)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        else
        {
            Cursor.lockState = _originalLockState;
            Cursor.visible = _originalCursorVisibility;
        }

        // Cancel any in-progress rebind so we don't leave listeners dangling.
        CancelCurrentRebind();

        _pauseRoot.SetActive(false);
        GameManager.Instance.SaveSettings();

        if (InstanceFinder.NetworkManager.IsOffline)
            Time.timeScale = 1f;
    }

    // ── Button Handlers ────────────────────────────────────────────────────────

    private void OpenSettings()
    {
        BuildKeybindList();
        ShowPanel(_settingsPanel);
    }

    private void CloseSettings()
    {
        GameManager.Instance.SaveSettings();
        CancelCurrentRebind();
        ShowPanel(_mainPanel);
    }

    private void Leave()
    {
        Resume();
        if (LobbyManager.Instance.State == LobbyManager.LobbyState.Disconnected)
        {
            SceneLoader.Instance.BeginOfflineLoad("StartScene");
        }
        else
        {
            LobbyManager.Instance.IntentionallyDisconnect();
        }
    }

    private void ExitDesktop()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
    
    // ── Leave Button ───────────────────────────────────────────────────────────

    private void RefreshLeaveButtonVisibility()
    {
        _leaveButton.gameObject.SetActive(SceneManager.GetActiveScene().buildIndex != 0);
    }

    // ── Panel Helpers ──────────────────────────────────────────────────────────

    private void ShowPanel(GameObject target)
    {
        _mainPanel    .SetActive(target == _mainPanel);
        _settingsPanel.SetActive(target == _settingsPanel);
    }

    // ── Keybind List ───────────────────────────────────────────────────────────

    private string GetBindingName(InputBinding binding)
    {
        // Composite parts have names like Up, Down, Left...
        if (!string.IsNullOrEmpty(binding.name))
            return binding.name;

        if (!string.IsNullOrEmpty(binding.groups))
        {
            return string.Join("/", binding.groups.Split(';', System.StringSplitOptions.RemoveEmptyEntries));
        }

        return "";
    }

    private void BuildKeybindList()
    {
        // Destroy stale rows from a previous open.
        _resetAllButton.onClick.RemoveAllListeners();
        foreach (var row in _spawnedRows)
            Destroy(row);
        _spawnedRows.Clear();

        InputActionAsset asset = GameManager.Instance.inputActions.asset;
        var excluded = new HashSet<string>(_excludedActionNames);

        foreach (RangedSetting setting in GameManager.Instance.gameSettings.rangedSettings)
        {
            RangedSettingRow row = Instantiate(_rangedSettingRowPrefab, _keybindListContent);
            row.Initialize(setting.name);
            _resetAllButton.onClick.AddListener(row.OnResetClicked);
            _spawnedRows.Add(row.gameObject);
        }

        foreach (string mapName in _rebindableMapNames)
        {
            InputActionMap map = asset.FindActionMap(mapName, throwIfNotFound: false);
            if (map == null)
                continue;

            foreach (InputAction action in map.actions)
            {
                if (excluded.Contains(action.name))
                    continue;

                bool firstBinding = true;

                for (int i = 0; i < action.bindings.Count; i++)
                {
                    InputBinding binding = action.bindings[i];

                    // Skip the composite header itself ("2D Vector")
                    if (binding.isComposite)
                        continue;
                    
                    string bindingName = GetBindingName(binding);

                    KeybindRow row = Instantiate(_keybindRowPrefab, _keybindListContent);
                    string label = firstBinding ? action.name : "";
                    row.Initialize(action, i, bindingName, label, this);

                    _resetAllButton.onClick.AddListener(row.OnResetClicked);

                    firstBinding = false;
                    _spawnedRows.Add(row.gameObject);
                }
            }
        }
    }

    // ── Rebinding ──────────────────────────────────────────────────────────────

    /// <summary>
    /// Called by a KeybindRow when the player clicks its Rebind button.
    /// </summary>
    public void StartRebind(InputAction action, int bindingIndex, KeybindRow row)
    {
        CancelCurrentRebind();

        // Disable the action map so the action itself doesn't fire during rebind.
        action.actionMap.Disable();

        ShowRebindOverlay(action.name);

        _currentRebind = action
            .PerformInteractiveRebinding(bindingIndex)
            .WithCancelingThrough("<Keyboard>/escape")
            .OnMatchWaitForAnother(0.1f)
            .OnComplete(op  => FinishRebind(op, action, row, cancelled: false))
            .OnCancel (op  => FinishRebind(op, action, row, cancelled: true))
            .Start();
    }

    private void FinishRebind(InputActionRebindingExtensions.RebindingOperation op, InputAction action, KeybindRow row, bool cancelled)
    {
        op.Dispose();
        _currentRebind = null;

        action.actionMap.Enable();
        HideRebindOverlay();

        row.Refresh();
    }

    /// <summary>Reset a single binding to its default and save.</summary>
    public void ResetBinding(InputAction action, int bindingIndex, KeybindRow row)
    {
        CancelCurrentRebind();
        action.RemoveBindingOverride(bindingIndex);
        row.Refresh();
    }

    private void CancelCurrentRebind()
    {
        if (_currentRebind == null)
            return;
        _currentRebind.Cancel();   // fires OnCancel → FinishRebind
        // FinishRebind disposes and nulls _currentRebind.
    }

    private void ShowRebindOverlay(string actionName)
    {
        _rebindOverlay.SetActive(true);
        if (_rebindOverlayLabel != null)
            _rebindOverlayLabel.text = $"Press a key to bind\n<b>{actionName}</b>\n\n<size=70%>Escape to cancel</size>";
    }

    private void HideRebindOverlay() => _rebindOverlay.SetActive(false);
}