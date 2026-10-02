using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;

/// <summary>
/// A single row in the keybind settings list.
/// 
/// Prefab layout (all children of this GameObject):
///   ┌─────────────────────────────────────────────────────┐
///   │  [ActionNameLabel]  [BindingLabel]  [Rebind] [Reset]│
///   └─────────────────────────────────────────────────────┘
///
/// Setup:
///   1. Create a prefab with this script on the root.
///   2. Add a horizontal layout group and wire the four references below.
///   3. Assign to PauseUI.keybindRowPrefab.
///
/// The row is initialized by PauseUI.BuildKeybindList() and talks back to
/// PauseUI when the player clicks Rebind or Reset.
/// </summary>
public class RangedSettingRow : MonoBehaviour
{
    [Header("References")]
[FormerlySerializedAs("nameLabel")]
    [SerializeField]
    private TextMeshProUGUI _nameLabel;
[FormerlySerializedAs("inputField")]
    [SerializeField]
    private TMP_InputField _inputField;
[FormerlySerializedAs("slider")]
    [SerializeField]
    private Slider _slider;
[FormerlySerializedAs("resetButton")]
    [SerializeField]
    private Button _resetButton;

    // ── State ──────────────────────────────────────────────────────────────────

    private string _settingName;
    private bool _hasOverride;

    // ── Initialization ─────────────────────────────────────────────────────────

    /// <summary>
    /// Called once by PauseUI after instantiation.
    /// </summary>
    public void Initialize(string _settingName)
    {
        this._settingName = _settingName;
        int index = GameManager.Instance.GetRangedSettingIndex(_settingName);
        if (index < 0)
        {
            Debug.LogError($"Failed to initialize RangedSettingRow with key: '{_settingName}'");
            return;
        }
        RangedSetting setting = GameManager.Instance.gameSettings.rangedSettings[index];

        _slider.minValue = setting.min;
        _slider.maxValue = setting.max;
        _slider.value = setting.value;
        _hasOverride = setting.value != SaveSystem.defaultGameSettings.rangedSettings[index].value;

        if (setting.integer)
        {
            _inputField.contentType = TMP_InputField.ContentType.IntegerNumber;
            _slider.wholeNumbers = true;
        }
        else
        {
            _inputField.contentType = TMP_InputField.ContentType.DecimalNumber;
            _slider.wholeNumbers = false;
        }

        _inputField.onEndEdit.AddListener(OnEndEdit);
        _slider.onValueChanged.AddListener(OnSliderChanged);
        _resetButton.onClick.AddListener(OnResetClicked);

        Refresh();
    }

    // ── Public ─────────────────────────────────────────────────────────────────

    /// <summary>
    /// Re-reads the current effective binding path and updates the label.
    /// Called by PauseUI after a rebind or reset completes.
    /// </summary>
    public void Refresh()
    {
        int index = GameManager.Instance.GetRangedSettingIndex(_settingName);
        if (index < 0)
            return;
        RangedSetting setting = GameManager.Instance.gameSettings.rangedSettings[index];
        _nameLabel.text = setting.name;
        if (setting.integer)
            _inputField.SetTextWithoutNotify(setting.value.ToString("F0"));
        else
            _inputField.SetTextWithoutNotify(setting.value.ToString("F2"));
        _slider.SetValueWithoutNotify(setting.value);

        GameManager.Instance.InvokeRangedSettingAction(_settingName);

        // Dim the reset button if there is no override to undo.
        _resetButton.interactable = _hasOverride;
    }

    // ── Private ────────────────────────────────────────────────────────────────
    
    private void OnEndEdit(string value)
    {
        int index = GameManager.Instance.GetRangedSettingIndex(_settingName);
        if (index < 0)
            return;
        RangedSetting setting = GameManager.Instance.gameSettings.rangedSettings[index];
        if (float.TryParse(value, out float result))
        {
            float clamped = Mathf.Clamp(result, setting.min, setting.max);
            setting.value = clamped;
            GameManager.Instance.gameSettings.rangedSettings[index] = setting;
        }
        _hasOverride = true;
        Refresh();
    }

    private void OnSliderChanged(float value)
    {
        int index = GameManager.Instance.GetRangedSettingIndex(_settingName);
        if (index < 0)
            return;
        RangedSetting setting = GameManager.Instance.gameSettings.rangedSettings[index];
        setting.value = value;
        GameManager.Instance.gameSettings.rangedSettings[index] = setting;
        _hasOverride = true;
        Refresh();
    }

    public void OnResetClicked()
    {
        int index = GameManager.Instance.GetRangedSettingIndex(_settingName);
        if (index < 0)
            return;
        RangedSetting setting = GameManager.Instance.gameSettings.rangedSettings[index];
        setting.value = SaveSystem.defaultGameSettings.rangedSettings[index].value;
        GameManager.Instance.gameSettings.rangedSettings[index] = setting;
        _hasOverride = false;
        Refresh();
    }
}