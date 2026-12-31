using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.InputSystem;

public class HoverInteractor : MonoBehaviour
{
    [SerializeField]
    private LayerMask _hoverLayerMask;
    [SerializeField]
    private float _maxDistance = 10f;

    private HoverInteractable _currentHovered;

    private void FixedUpdate()
    {
        Camera camera = Camera.main;
        Mouse mouse = Mouse.current;
        if (Cursor.lockState != CursorLockMode.Locked && camera != null && mouse != null)
        {
            Ray ray = camera.ScreenPointToRay(mouse.position.ReadValue());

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
