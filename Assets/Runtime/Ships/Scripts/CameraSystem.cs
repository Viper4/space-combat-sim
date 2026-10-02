using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;
using TMPro;

public class CameraSystem : MonoBehaviour
{
[FormerlySerializedAs("targetingSystem")]
    [SerializeField]
    private TargetingSystem _targetingSystem;
[FormerlySerializedAs("cameraPoints")]
    [SerializeField]
    private Transform[] _cameraPoints;
[FormerlySerializedAs("rotateSpeed")]
    [SerializeField]
    private float _rotateSpeed = 10f;
[FormerlySerializedAs("fovRange")]
    [SerializeField]
    private Vector2 _fovRange = new Vector2(60f, 15f);
    private Camera[] _cameras;


[FormerlySerializedAs("buttonParent")]
    [SerializeField]
    private Transform _buttonParent;
[FormerlySerializedAs("cameraFeedPanel")]
    [SerializeField]
    private GameObject _cameraFeedPanel;


[FormerlySerializedAs("buttonPrefab")]
    [SerializeField]
    private GameObject _buttonPrefab;
[FormerlySerializedAs("setTrackOnButton")]
    [SerializeField]
    private Button _setTrackOnButton;
[FormerlySerializedAs("setTrackOffButton")]
    [SerializeField]
    private Button _setTrackOffButton;

    private int _rotationAxisHeld = -1;
    private float _zoom;
    private int _selectedCamera;
    private bool _tracking = false;

    private void AddButtonListener(Button button, int index)
    {
        button.onClick.AddListener(() => SelectCamera(index));
    }

    private void Start()
    {
        _cameras = new Camera[_cameraPoints.Length];
        for (int i = 0; i < _cameraPoints.Length; i++)
        {
            _cameras[i] = _cameraPoints[i].GetChild(0).GetComponent<Camera>();
            GameObject cameraButton = Instantiate(_buttonPrefab, _buttonParent);
            cameraButton.name = "Camera Button " + i;
            AddButtonListener(cameraButton.GetComponent<Button>(), i); // Do this so the event doesn't just reference int i and instead creates a new integer
            cameraButton.transform.Find("Button Front").Find("Text").GetComponent<TextMeshProUGUI>().text = "CAM" + (i + 1);
            _cameras[i].gameObject.SetActive(false);
        }
        _setTrackOnButton.onClick.AddListener(SetTrackOn);
        _setTrackOffButton.onClick.AddListener(SetTrackOff);
    }

    private void Update()
    {
        if (_tracking && _targetingSystem.LockedTarget != null)
        {
            
        }

        float pitchInput = 0;
        float yawInput = 0;

        switch (_rotationAxisHeld)
        {
            case 0:
                pitchInput = -1;
                break;
            case 1:
                pitchInput = 1;
                break;
            case 2:
                yawInput = -1;
                break;
            case 3:
                yawInput = 1;
                break;
        }

        if (_selectedCamera != -1)
        {
            Transform cam = _cameraPoints[_selectedCamera];

            cam.Rotate(Vector3.right, pitchInput * _rotateSpeed * Time.deltaTime, Space.Self);
            cam.Rotate(Vector3.up, yawInput * _rotateSpeed * Time.deltaTime, Space.Self);
            cam.localRotation = Quaternion.Euler(Mathf.Clamp(cam.localEulerAngles.x, -89f, 89f), cam.localEulerAngles.y, cam.localEulerAngles.z);
        }
    }

    public void SelectCamera(int i)
    {
        if (_selectedCamera == i)
        {
            _cameraFeedPanel.SetActive(false);
            DisableCameras();
            return;
        }
        DisableCameras();
        _selectedCamera = i;
        _cameras[i].gameObject.SetActive(true);
        _cameras[i].fieldOfView = Mathf.Lerp(_fovRange.x, _fovRange.y, _zoom);
        _cameraFeedPanel.SetActive(true);
    }

    public void DisableCameras()
    {
        _selectedCamera = -1;
        for (int j = 0; j < _cameras.Length; j++)
        {
            _cameras[j].gameObject.SetActive(false);
        }
    }

    public void OnRotateButtonDown(int axis)
    {
        _rotationAxisHeld = axis;
    }

    public void OnRotateButtonUp(int axis)
    {
        _rotationAxisHeld = -1;
    }

    public void OnZoomChanged(float value)
    {
        _zoom = value;
        if (_selectedCamera != -1)
            _cameras[_selectedCamera].fieldOfView = Mathf.Lerp(_fovRange.x, _fovRange.y, _zoom);
    }

    private void SetTrackOn()
    {
        _tracking = true;
        _setTrackOnButton.gameObject.SetActive(false);
        _setTrackOffButton.gameObject.SetActive(true);
    }

    private void SetTrackOff()
    {
        _tracking = false;
        _setTrackOnButton.gameObject.SetActive(true);
        _setTrackOffButton.gameObject.SetActive(false);
    }
}