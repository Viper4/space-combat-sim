using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;

public class ShipGUI : MonoBehaviour
{
    private static readonly int _OpenHash = Animator.StringToHash("OpenGUI");
    private static readonly int _CloseHash = Animator.StringToHash("CloseGUI");
[FormerlySerializedAs("ship")]
    [SerializeField]
    private Ship _ship;
[FormerlySerializedAs("animator")]
    [SerializeField]
    private Animator _animator;
[FormerlySerializedAs("canvas")]
    [SerializeField]
    private GameObject _canvas;
[FormerlySerializedAs("startupText")]
    [SerializeField]
    private TextMeshProUGUI _startupText;

    private bool _open;

    private Coroutine _animationRoutine;

    private void OnEnable()
    {
        _canvas.SetActive(_open);
    }

    private void Update()
    {
        if (GameManager.Instance.IsPaused)
            return;
        if (GameManager.Instance.inputActions.Player.GUIToggle.WasPressedThisFrame())
        {
            _open = !_open;
            if (_animationRoutine != null)
                StopCoroutine(_animationRoutine);
            _animationRoutine = StartCoroutine(GUIAnimation());
        }
    }

    private IEnumerator GUIAnimation()
    {
        yield return new WaitUntil(() => _ship.isStarted);
        if (_open)
        {
            _canvas.SetActive(true);
            _animator.SetTrigger(_OpenHash);
            _startupText.text = "LOADING...";
        }
        else
        {
            _animator.SetTrigger(_CloseHash);
            _startupText.text = "EXITING...";

            yield return new WaitUntil(() =>
            {
                AnimatorStateInfo state = _animator.GetCurrentAnimatorStateInfo(0);

                return state.IsName("CloseGUI") && state.normalizedTime >= 1.0f;
            });

            _canvas.SetActive(false);
        }
        _animationRoutine = null;
    }
}