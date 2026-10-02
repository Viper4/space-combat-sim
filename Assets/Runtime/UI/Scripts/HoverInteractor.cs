using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.InputSystem;

public class HoverInteractor : MonoBehaviour
{
[FormerlySerializedAs("hoverLayerMask")]
    [SerializeField]
    private LayerMask _hoverLayerMask;
[FormerlySerializedAs("maxDistance")]
    [SerializeField]
    private float _maxDistance = 10f;

    private HoverInteractable _currentHovered;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }

    // Update is called once per frame
    void FixedUpdate()
    {
        if (Cursor.lockState != CursorLockMode.Locked)
        {
            Ray ray = Camera.main.ScreenPointToRay(Mouse.current.position.ReadValue());

            if (Physics.Raycast(ray, out RaycastHit hit, _maxDistance, _hoverLayerMask, QueryTriggerInteraction.Ignore) 
                && hit.collider.CompareTag("PointerInteractable") 
                && hit.collider.TryGetComponent(out HoverInteractable interactable))
            {
                if (_currentHovered != interactable)
                {
                    interactable.OnHoverEnter();
                    if (_currentHovered != null)
                    {
                        _currentHovered.OnHoverExit();
                    }
                }
                _currentHovered = interactable;
            }
            else
            {
                if (_currentHovered != null)
                {
                    _currentHovered.OnHoverExit();
                    _currentHovered = null;
                }
            }
        }
    }
}