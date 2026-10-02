using UnityEngine;
using UnityEngine.Serialization;
using System.Collections.Generic;
using UnityEngine.UI;
using TMPro;
using System.Linq;

public class SliderIndicator : MonoBehaviour
{
[FormerlySerializedAs("sliders")]
    [SerializeField]
    private List<Slider> _sliders = new List<Slider>();
    private List<Image> _fillImages = new List<Image>();
[FormerlySerializedAs("texts")]
    [SerializeField]
    private List<TextMeshProUGUI> _texts = new List<TextMeshProUGUI>();
    
    private enum TextType
    {
        Raw,
        Percent,
        Decimal,
        Division
    }
[FormerlySerializedAs("textType")]
    [SerializeField]
    private TextType _textType = TextType.Raw;
[FormerlySerializedAs("textFormat")]
    [SerializeField]
    private string _textFormat = "F2";

[FormerlySerializedAs("progressGradient")]
    [SerializeField]
    private Gradient _progressGradient;

    private void Awake()
    {
        GetFillImages();
    }

    private void GetFillImages()
    {
        _fillImages.Clear();
        foreach (Slider slider in _sliders)
        {
            _fillImages.Add(slider.fillRect.GetComponent<Image>());
        }
    }

    public void UpdateUI(float numerator, float denominator)
    {
        if (_sliders.Count != _fillImages.Count)
        {
            GetFillImages();
        }
        float percent = numerator / denominator;
        Color color = _progressGradient.Evaluate(percent);
        if (_sliders.Count > 0)
        {
            for (int i = 0; i < _sliders.Count; i++)
            {
                _sliders[i].value = percent;
                if (color != Color.clear)
                {
                    _fillImages[i].color = color;
                }
            }
        }
        if (_texts.Count > 0)
        {
            for (int i = 0; i < _texts.Count; i++)
            {
                switch(_textType)
                {
                    case TextType.Raw:
                        _texts[i].text = numerator.ToString(_textFormat);
                        break;
                    case TextType.Percent:
                        _texts[i].text = (percent * 100f).ToString(_textFormat) + "%";
                        break;
                    case TextType.Decimal:
                        _texts[i].text = percent.ToString(_textFormat);
                        break;
                    case TextType.Division:
                        _texts[i].text = numerator.ToString(_textFormat) + " / " + denominator.ToString(_textFormat);
                        break;
                }
                if (color != Color.clear)
                {
                    _texts[i].color = color;
                }
            }
        }
    }

    public void AddSlider(Slider slider)
    {
        _sliders.Add(slider);
        _fillImages.Add(slider.fillRect.GetComponent<Image>());
    }

    public void AddText(TextMeshProUGUI text)
    {
        _texts.Add(text);
    }
}