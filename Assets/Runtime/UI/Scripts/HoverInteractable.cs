using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.Events;
using UnityEngine.InputSystem;

public class HoverInteractable : MonoBehaviour
{
[FormerlySerializedAs("meshTransform")]
    [SerializeField]
    private Transform _meshTransform;

[FormerlySerializedAs("clickable")]
    [SerializeField]
    private bool _clickable = true;
    private bool _hovered = false;
[FormerlySerializedAs("maxState")]
    [SerializeField]
    [Tooltip("0-_maxState states inclusive")]
    private int _maxState = 1;
[FormerlySerializedAs("state")]
    [SerializeField]
    private int _state = 0;
[FormerlySerializedAs("wrapState")]
    [SerializeField]
    [Tooltip("State wraps around to the opposite end once it goes over either end.")]
    private bool _wrapState;
[FormerlySerializedAs("decrement")]
    [SerializeField]
    [Tooltip("Whether _state will _decrement on the next toggle.")]
    private bool _decrement = false;
[FormerlySerializedAs("statePositions")]
    [SerializeField]
    private Vector3[] _statePositions;
[FormerlySerializedAs("stateEulerAngles")]
    [SerializeField]
    private Vector3[] _stateEulerAngles;


[FormerlySerializedAs("interactAction")]
    [SerializeField]
    private InputActionReference _interactAction;


[FormerlySerializedAs("onHoverEnter")]
    [SerializeField]
    private UnityEvent _onHoverEnter;
[FormerlySerializedAs("onHoverExit")]
    [SerializeField]
    private UnityEvent _onHoverExit;
[FormerlySerializedAs("onInteract")]
    [SerializeField]
    private UnityEvent<int> _onInteract;

    private void OnEnable()
    {
        if (_interactAction != null)
        {
            _interactAction.action.performed += Interact;
            _interactAction.action.Enable();
        }
    }

    private void OnDisable()
    {
        if (_interactAction != null)
        {
            _interactAction.action.performed -= Interact;
        }
    }

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        if (_meshTransform == null)
        {
            _meshTransform = transform;
        }

        if (_statePositions.Length == 0)
        {
            _statePositions = new Vector3[_maxState + 1];
            for (int i = 0; i <= _maxState; i++)
            {
                _statePositions[i] = _meshTransform.localPosition;
            }
        }
        if (_stateEulerAngles.Length == 0)
        {
            _stateEulerAngles = new Vector3[_maxState + 1];
            for (int i = 0; i <= _maxState; i++)
            {
                _stateEulerAngles[i] = _meshTransform.localEulerAngles;
            }
        }

        if (_statePositions.Length != _maxState + 1)
        {
            Debug.LogWarning($"{transform.name} HoverInteractable: number of _state positions ({_statePositions.Length}) does not match max _state ({_maxState})");
        }
        if (_stateEulerAngles.Length != _maxState + 1)
        {
            Debug.LogWarning($"{transform.name} HoverInteractable: number of _state positions ({_stateEulerAngles.Length}) does not match max _state ({_maxState})");
        }

        OnInteract(true); // Update with current initialized _state
    }

    // Update is called once per frame
    void Update()
    {
        if (GameManager.Instance.IsPaused || !_clickable || !_hovered)
            return;
        if (GameManager.Instance.inputActions.UI.Click.WasPressedThisFrame())
        {
            IncrementState(1);
        }
        if (GameManager.Instance.inputActions.UI.RightClick.WasPressedThisFrame())
        {
            IncrementState(-1);
        }
    }
    
    private void OnInteract(bool silent)
    {
        _meshTransform.localPosition = _statePositions[_state];
        _meshTransform.localEulerAngles = _stateEulerAngles[_state];
        if (!silent)
            _onInteract?.Invoke(_state);
    }

    private void IncrementState(int add)
    {
        _state += add;
        if (_wrapState)
        {
            if (_state < 0)
            {
                _state = _maxState;
            }
            else if (_state > _maxState)
            {
                _state = 0;
            }
            OnInteract(false);
        }
        else if (_state < 0 || _state > _maxState)
        {
            _state -= add;
        }
        else
        {
            OnInteract(false);
        }
    }

    private void Interact(InputAction.CallbackContext context)
    {
        if (GameManager.Instance.IsPaused)
            return;
        if (_state == _maxState)
            _decrement = true;
        else if (_state == 0)
            _decrement = false;
        IncrementState(_decrement ? -1 : 1);
    }

    public void OnHoverEnter()
    {
        _hovered = true;
        _onHoverEnter?.Invoke();
    }

    public void OnHoverExit()
    {
        _hovered = false;
        _onHoverExit?.Invoke();
    }

    public void ToggleGameObjectActive(GameObject target)
    {
        target.SetActive(!target.activeSelf);
    }

    public void SetState(int newState)
    {
        if (newState < 0 || newState > _maxState)
            return;
        _state = newState;
        OnInteract(false);
    }

    public void SetDecrement(bool value)
    {
        _decrement = value;
    }
}