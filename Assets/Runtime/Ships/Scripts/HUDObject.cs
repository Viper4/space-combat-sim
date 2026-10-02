using SpaceStuff;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

public class HUDObject : MonoBehaviour
{
    private uint _id;
    private HUDSystem _HUDSystem;


[FormerlySerializedAs("canvasRectangle")]
    [SerializeField]
    private RectTransform _canvasRectangle;
[FormerlySerializedAs("bottomLeftCorner")]
    [SerializeField]
    private RectTransform _bottomLeftCorner;
[FormerlySerializedAs("topLeftCorner")]
    [SerializeField]
    private RectTransform _topLeftCorner;
[FormerlySerializedAs("topRightCorner")]
    [SerializeField]
    private RectTransform _topRightCorner;
[FormerlySerializedAs("bottomRightCorner")]
    [SerializeField]
    private RectTransform _bottomRightCorner;
[FormerlySerializedAs("centerOfMass")]
    [SerializeField]
    private RectTransform _centerOfMass;
[FormerlySerializedAs("predictedCenter")]
    [SerializeField]
    private RectTransform _predictedCenter;
[FormerlySerializedAs("predictedLineRenderer")]
    [SerializeField]
    private LineRenderer _predictedLineRenderer;


[FormerlySerializedAs("detailsText")]
    [SerializeField]
    private TextMeshProUGUI _detailsText;
[FormerlySerializedAs("targetText")]
    [SerializeField]
    private TextMeshProUGUI _targetText;

    private Image _bottomLeftImage;
    private Image _topLeftImage;
    private Image _topRightImage;
    private Image _bottomRightImage;
    private Image _centerOfMassImage;
    private Image _predictedCenterImage;

[FormerlySerializedAs("killTime")]
    [SerializeField]
    private float _killTime = 0.5f;
    private float _killTimer;
    private float _originalSize;

    public float sqrDistanceToCenter;

    private void Start()
    {
        
    }

    private void Update()
    {
        _killTimer -= Time.deltaTime;
        if (_killTimer <= 0)
        {
            _HUDSystem.Remove(_id);
            Destroy(gameObject);
        }
    }

    public void Init(HUDSystem _HUDSystem, Vector3 position, uint _id, string details, bool detailsActive, Vector3 predictedPosition)
    {
        this._HUDSystem = _HUDSystem;
        this._id = _id;
        _HUDSystem.Add(_id, this);
        _bottomLeftImage = _bottomLeftCorner.GetChild(0).GetComponent<Image>();
        _topLeftImage = _topLeftCorner.GetChild(0).GetComponent<Image>();
        _topRightImage = _topRightCorner.GetChild(0).GetComponent<Image>();
        _bottomRightImage = _bottomRightCorner.GetChild(0).GetComponent<Image>();
        _centerOfMassImage = _centerOfMass.GetChild(0).GetComponent<Image>();
        _predictedCenterImage = _predictedCenter.GetChild(0).GetComponent<Image>();
        _originalSize = _bottomLeftCorner.sizeDelta.x;
        UpdateObject(position, details, detailsActive, predictedPosition);
    }

    public Color GetColor()
    {
        return _predictedCenterImage.color;
    }

    public void SetColor(Color color)
    {
        color.a = 0.8f;
        _bottomLeftImage.color = color;
        _topLeftImage.color = color;
        _topRightImage.color = color;
        _bottomRightImage.color = color;
        _centerOfMassImage.color = color;
        _predictedCenterImage.color = color;
        _predictedLineRenderer.startColor = color;
        _predictedLineRenderer.endColor = color;
        _detailsText.color = color;
        _targetText.color = color;
    }

    public void UpdateObject(Vector3 position, string details, bool detailsActive, Vector3 predictedPosition)
    {
        if (!_centerOfMass.gameObject.activeSelf)
        {
            _centerOfMass.gameObject.SetActive(true);
        }

        if (_bottomLeftCorner.gameObject.activeSelf)
        {
            _bottomLeftCorner.gameObject.SetActive(false);
            _topLeftCorner.gameObject.SetActive(false);
            _topRightCorner.gameObject.SetActive(false);
            _bottomRightCorner.gameObject.SetActive(false);
        }

        if (detailsActive)
        {
            if (!_detailsText.gameObject.activeSelf)
                _detailsText.gameObject.SetActive(true);
            if (_detailsText != null)
            {
                _detailsText.text = details;
            }
            if (!_predictedCenter.gameObject.activeSelf)
                _predictedCenter.gameObject.SetActive(true);
        }
        else
        {
            if (_detailsText.gameObject.activeSelf)
                _detailsText.gameObject.SetActive(false);
            if (_predictedCenter.gameObject.activeSelf)
                _predictedCenter.gameObject.SetActive(false);
        }

        _killTimer = _killTime;
        Vector3 lookVector = transform.position - Camera.main.transform.position;
        if (lookVector.sqrMagnitude < 0.0001)
        {
            lookVector = Camera.main.transform.forward;
        }
        transform.SetPositionAndRotation(position, Quaternion.LookRotation(lookVector, Camera.main.transform.up));

        _centerOfMass.position = position;
        // _predictedCenter.position = predictedPosition;
        _predictedCenter.SetPositionAndRotation(predictedPosition, Quaternion.LookRotation(predictedPosition - Camera.main.transform.position, Camera.main.transform.up));
        _predictedLineRenderer.SetPosition(0, position);
        _predictedLineRenderer.SetPosition(1, predictedPosition);
    }

    public void UpdateObject(Vector3 position, Quadrilateral quad, string details, bool detailsActive, Vector3 predictedPosition)
    {
        if (SpaceGeometry.QuadrilateralIsZero(quad))
        {
            if (_bottomLeftCorner.gameObject.activeSelf)
            {
                _bottomLeftCorner.gameObject.SetActive(false);
                _topLeftCorner.gameObject.SetActive(false);
                _topRightCorner.gameObject.SetActive(false);
                _bottomRightCorner.gameObject.SetActive(false);
                _centerOfMass.gameObject.SetActive(false);
            }
            return;
        }

        if (!_bottomLeftCorner.gameObject.activeSelf)
        {
            _bottomLeftCorner.gameObject.SetActive(true);
            _topLeftCorner.gameObject.SetActive(true);
            _topRightCorner.gameObject.SetActive(true);
            _bottomRightCorner.gameObject.SetActive(true);
            _centerOfMass.gameObject.SetActive(true);
        }

        if (detailsActive)
        {
            if (!_detailsText.gameObject.activeSelf)
                _detailsText.gameObject.SetActive(true);
            if (_detailsText != null)
            {
                _detailsText.text = details;
            }
            if (!_predictedCenter.gameObject.activeSelf)
                _predictedCenter.gameObject.SetActive(true);
        }
        else
        {
            if (_detailsText.gameObject.activeSelf)
                _detailsText.gameObject.SetActive(false);
            if (_predictedCenter.gameObject.activeSelf)
                _predictedCenter.gameObject.SetActive(false);
        }

        _killTimer = _killTime;
        transform.SetPositionAndRotation(position, Quaternion.LookRotation(transform.position - Camera.main.transform.position, Camera.main.transform.up));

        bool bottomLeftVisible = RectTransformUtility.ScreenPointToWorldPointInRectangle(_canvasRectangle, quad.p1, Camera.main, out Vector3 bottomLeftPos);
        bool topLeftVisible = RectTransformUtility.ScreenPointToWorldPointInRectangle(_canvasRectangle, quad.p2, Camera.main, out Vector3 topLeftPos);
        bool topRightVisible = RectTransformUtility.ScreenPointToWorldPointInRectangle(_canvasRectangle, quad.p3, Camera.main, out Vector3 topRightPos);
        bool bottomRightVisible = RectTransformUtility.ScreenPointToWorldPointInRectangle(_canvasRectangle, quad.p4, Camera.main, out Vector3 bottomRightPos);

        if (!bottomLeftVisible && !topLeftVisible && !topRightVisible && !bottomRightVisible)
            return;

        _bottomLeftCorner.position = bottomLeftPos;
        _topLeftCorner.position = topLeftPos;
        _topRightCorner.position = topRightPos;
        _bottomRightCorner.position = bottomRightPos;
        _centerOfMass.position = position;
        _predictedCenter.SetPositionAndRotation(predictedPosition, Quaternion.LookRotation(predictedPosition - Camera.main.transform.position, Camera.main.transform.up));
        _predictedLineRenderer.SetPosition(0, position);
        _predictedLineRenderer.SetPosition(1, predictedPosition);

        // If corners are too close together, scale them down
        float dx = Mathf.Abs(_bottomLeftCorner.localPosition.x - _bottomRightCorner.localPosition.x);
        float dy = Mathf.Abs(_bottomLeftCorner.localPosition.y - _topLeftCorner.localPosition.y);
        float minSize = Mathf.Min(_originalSize, dx);
        minSize = Mathf.Min(minSize, dy);

        Vector2 newSizeVector = new Vector2(minSize, minSize);

        _bottomLeftCorner.sizeDelta = newSizeVector;
        _bottomRightCorner.sizeDelta = newSizeVector;
        _topLeftCorner.sizeDelta = newSizeVector;
        _topRightCorner.sizeDelta = newSizeVector;
    }

    public void SetTargetText(int turretsTargeting)
    {
        if (_targetText == null)
            return;

        if (turretsTargeting <= 0)
        {
            _targetText.text = "";
        }
        else
        {
            _targetText.text = turretsTargeting.ToString();
        }
    }
}