using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

public class Fader : MonoBehaviour
{
    public static Fader instance;


[FormerlySerializedAs("fadeImage")]
    [SerializeField]
    private Image _fadeImage;
    public bool isFading = false;
    private Coroutine _fadeCoroutine;

    private void Start()
    {
        if(instance == null)
        {
            instance = this;
            StartFade(1f, 0f, 1f);
        }
        else
        {
            Destroy(gameObject);
        }
    }

    public void StartFade(float startAlpha, float endAlpha, float duration)
    {
        if (_fadeCoroutine != null)
            StopCoroutine(_fadeCoroutine);
        _fadeCoroutine = StartCoroutine(Fade(startAlpha, endAlpha, duration));
    }

    private IEnumerator Fade(float startAlpha, float endAlpha, float duration)
    {
        isFading = true;
        float timer = 0;
        while (timer < duration)
        {
            _fadeImage.color = new Color(_fadeImage.color.r, _fadeImage.color.g, _fadeImage.color.b, Mathf.Lerp(startAlpha, endAlpha, timer / duration));
            timer += Time.deltaTime;
            yield return new WaitForEndOfFrame();
        }
        _fadeImage.color = new Color(_fadeImage.color.r, _fadeImage.color.g, _fadeImage.color.b, endAlpha);

        isFading = false;
    }
}