using System;
using System.Collections;
using FishNet.Managing.Scened;
using UnityEngine;
using UnityEngine.Serialization;
using UnitySceneManager = UnityEngine.SceneManagement.SceneManager;

public class SceneLoader : DefaultSceneProcessor
{
    public static SceneLoader Instance { get; private set; }

    [FormerlySerializedAs("loadingPanel")]
    [SerializeField]
    private GameObject _loadingPanel;
    [FormerlySerializedAs("progressIndicator")]
    [SerializeField]
    private SliderIndicator _progressIndicator;

    private AsyncOperation _offlineLoad;
    private LoadQueueData _networkLoad;

    public bool IsLoading => _offlineLoad != null || _networkLoad != null;

    public event Action OnStartSceneLoad;
    public event Action OnEndSceneLoad;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    public override void Initialize(FishNet.Managing.Scened.SceneManager manager)
    {
        if (SceneManager != null)
        {
            SceneManager.OnLoadEnd -= HandleNetworkLoadEnd;
        }

        base.Initialize(manager);
        manager.OnLoadEnd += HandleNetworkLoadEnd;
    }

    private void OnDestroy()
    {
        if (SceneManager != null)
        {
            SceneManager.OnLoadEnd -= HandleNetworkLoadEnd;
        }

        if (Instance == this)
        {
            Instance = null;
        }
    }

    public bool TryBeginOfflineLoad(string sceneName)
    {
        if (IsLoading || !isActiveAndEnabled)
        {
            return false;
        }

        try
        {
            _offlineLoad = UnitySceneManager.LoadSceneAsync(sceneName);
        }
        catch (ArgumentException exception)
        {
            Debug.LogException(exception, this);
            return false;
        }
        catch (InvalidOperationException exception)
        {
            Debug.LogException(exception, this);
            return false;
        }

        if (_offlineLoad == null)
        {
            return false;
        }

        StartDisplayingProgress();
        StartCoroutine(WaitForOfflineLoad());
        return true;
    }

    private IEnumerator WaitForOfflineLoad()
    {
        while (!_offlineLoad.isDone)
        {
            ShowProgress(_offlineLoad.progress);
            yield return null;
        }

        _offlineLoad = null;
        StopDisplayingProgress();
    }

    public override void LoadStart(LoadQueueData queueData)
    {
        base.LoadStart(queueData);
        _networkLoad = queueData;
        StartDisplayingProgress();
    }

    private void HandleNetworkLoadEnd(SceneLoadEndEventArgs args)
    {
        if (_networkLoad != args.QueueData)
        {
            return;
        }

        _networkLoad = null;
        StopDisplayingProgress();
    }

    public override bool IsPercentComplete()
    {
        return GetPercentComplete() >= 1f;
    }

    public override float GetPercentComplete()
    {
        float progress = CurrentAsyncOperation == null ? 1f : Mathf.Clamp01(CurrentAsyncOperation.progress / 0.9f);
        _progressIndicator.UpdateUI(progress * 100f, 100f);
        return progress;
    }

    private void StartDisplayingProgress()
    {
        ShowProgress(0f);
        _loadingPanel.SetActive(true);
        OnStartSceneLoad?.Invoke();
    }

    private void StopDisplayingProgress()
    {
        _loadingPanel.SetActive(false);
        OnEndSceneLoad?.Invoke();
    }

    private void ShowProgress(float rawProgress)
    {
        _progressIndicator.UpdateUI(Mathf.Clamp01(rawProgress / 0.9f) * 100f, 100f);
    }
}
