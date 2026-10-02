using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;

/// <summary>
/// Represents a single editable binding.
///
/// Examples:
///
/// Move      Up        W
///           Down      S
///           Left      A
///           Right     D
///
/// Jump                 Space
///
/// Fire                 Left Mouse
/// </summary>
public class KeybindRow : MonoBehaviour
{
    [Header("References")]
[FormerlySerializedAs("actionNameLabel")]
    [SerializeField]
    private TextMeshProUGUI _actionNameLabel;
[FormerlySerializedAs("bindingNameLabel")]
    [SerializeField]
    private TextMeshProUGUI _bindingNameLabel;
[FormerlySerializedAs("bindingLabel")]
    [SerializeField]
    private TextMeshProUGUI _bindingLabel;


[FormerlySerializedAs("rebindButton")]
    [SerializeField]
    private Button _rebindButton;
[FormerlySerializedAs("resetButton")]
    [SerializeField]
    private Button _resetButton;

    private InputAction _action;
    private int _bindingIndex;
    private PauseUI _owner;

    public void Initialize(InputAction inputAction, int inputBindingIndex, string bindingName, string actionName, PauseUI pauseUI)
    {
        _action = inputAction;
        _bindingIndex = inputBindingIndex;
        _owner = pauseUI;

        _actionNameLabel.text = actionName;
        _bindingNameLabel.text = bindingName;

        _rebindButton.onClick.RemoveAllListeners();
        _resetButton.onClick.RemoveAllListeners();

        _rebindButton.onClick.AddListener(OnRebindClicked);
        _resetButton.onClick.AddListener(OnResetClicked);

        Refresh();
    }

    public void Refresh()
    {
        _bindingLabel.text = _action.GetBindingDisplayString(_bindingIndex, InputBinding.DisplayStringOptions.DontUseShortDisplayNames);

        _resetButton.interactable = !string.IsNullOrEmpty(_action.bindings[_bindingIndex].overridePath);
    }

    private void OnRebindClicked()
    {
        _owner.StartRebind(_action, _bindingIndex, this);
    }

    public void OnResetClicked()
    {
        _owner.ResetBinding(_action, _bindingIndex, this);
    }
}