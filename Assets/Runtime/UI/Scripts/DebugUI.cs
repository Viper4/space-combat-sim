using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using FishNet;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

public class DebugUI : MonoBehaviour
{
    [Header("UI")]
[FormerlySerializedAs("panel")]
    [SerializeField]
    private GameObject _panel;
[FormerlySerializedAs("logText")]
    [SerializeField]
    private TextMeshProUGUI _logText;
[FormerlySerializedAs("detailsText")]
    [SerializeField]
    private TextMeshProUGUI _detailsText;
[FormerlySerializedAs("pollingTime")]
    [SerializeField]
    [Tooltip("How often to update the details text.")]
    private float _pollingTime = 0.5f;

    [Header("Settings")]
[FormerlySerializedAs("maxUniqueLogs")]
    [SerializeField]
    private int _maxUniqueLogs = 200;

    private StringBuilder _logStringBuilder = new(4096);

    private readonly Dictionary<string, LogData> logs = new();

    private static readonly Regex _ColonRegex = new(@"].*:", RegexOptions.Compiled);
    private static readonly Regex _NumberRegex = new(@"\d+(\.\d+)?", RegexOptions.Compiled);

    private float _time;
    private int _frameCount;

    private class LogData
    {
        public string LatestMessage;
        public int Count;
        public LogType Type;
    }

    private void OnEnable()
    {
        Application.logMessageReceived += HandleLog;

        if (GameManager.Instance != null)
            GameManager.Instance.inputActions.UI.Debug.performed += TogglePanel;
    }

    private void OnDisable()
    {
        Application.logMessageReceived -= HandleLog;

        if (GameManager.Instance != null)
            GameManager.Instance.inputActions.UI.Debug.performed -= TogglePanel;
    }

    private void Update()
    {
        _time += Time.unscaledDeltaTime;
        _frameCount++;

        if (_time >= _pollingTime)
        {
            int frameRate = Mathf.RoundToInt(_frameCount / _time);
            _detailsText.text = $"{frameRate} FPS";
            if (InstanceFinder.IsOffline)
            {
                _detailsText.text += "\nOffline";
            }
            else
            {
                if (LobbyManager.Instance.IsHosting)
                {
                    _detailsText.text += "\nHosting";
                }
                else
                {
                    _detailsText.text += "\nConnected";
                }
            }
            _detailsText.text += $"\nScene: {SceneManager.GetActiveScene().name}";

            _time -= _pollingTime;
            _frameCount = 0;
        }
    }

    private void TogglePanel(InputAction.CallbackContext context)
    {
        _panel.SetActive(!_panel.activeSelf);
    }

    private void HandleLog(string condition, string stackTrace, LogType type)
    {
        string key = GenerateTemplateKey(condition);

        if (logs.TryGetValue(key, out LogData existing))
        {
            existing.LatestMessage = condition;
            existing.Count++;
        }
        else
        {
            if (logs.Count >= _maxUniqueLogs)
                return;

            logs[key] = new LogData
            {
                LatestMessage = condition,
                Count = 1,
                Type = type
            };
        }

        RefreshLog();
    }

    private string GenerateTemplateKey(string message)
    {
        Match colonMatch = _ColonRegex.Match(message);
        if (colonMatch.Success)
        {
            return colonMatch.Value;
        }
        return message;
    }

    private void RefreshLog()
    {
        _logStringBuilder.Clear();

        foreach (var pair in logs)
        {
            LogData log = pair.Value;

            string color = log.Type switch
            {
                LogType.Warning => "#FFD700",
                LogType.Error => "#FF5555",
                LogType.Exception => "#FF3333",
                LogType.Assert => "#FF8800",
                _ => "#FFFFFF"
            };

            string logMessage = $"<color={color}>{log.LatestMessage}</color>";

            if (log.Count > 1)
                logMessage += $" <color=#88FF88>(x{log.Count})</color>";

            _logStringBuilder.Append(logMessage + "\n");
        }
        _logText.text = _logStringBuilder.ToString();
    }

    public void ClearLogs()
    {
        logs.Clear();
        _logText.text = string.Empty;
    }
}