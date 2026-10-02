using System;
using FishNet;
using FishNet.Managing.Scened;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;
using System.Collections;

public class LobbyUI : MonoBehaviour
{
    // -- Panels -----------------------------------------------------------------

    [Header("Panels")]
[FormerlySerializedAs("mainMenuPanel")]
    [SerializeField]
    private GameObject _mainMenuPanel;
[FormerlySerializedAs("hostPortPanel")]
    [SerializeField]
    private GameObject _hostPortPanel;
[FormerlySerializedAs("hostPanel")]
    [SerializeField]
    private GameObject _hostPanel;
[FormerlySerializedAs("joinPanel")]
    [SerializeField]
    private GameObject _joinPanel;
[FormerlySerializedAs("connectingPanel")]
    [SerializeField]
    private GameObject _connectingPanel;
[FormerlySerializedAs("connectedPanel")]
    [SerializeField]
    private GameObject _connectedPanel;

    // -- Main Menu --------------------------------------------------------------

    [Header("Main Menu Buttons")]
[FormerlySerializedAs("singleplayerButton")]
    [SerializeField]
    private Button _singleplayerButton;
[FormerlySerializedAs("connectMainServerButton")]
    [SerializeField]
    private Button _connectMainServerButton;
[FormerlySerializedAs("hostPrivateLobbyButton")]
    [SerializeField]
    private Button _hostPrivateLobbyButton;
[FormerlySerializedAs("joinPrivateLobbyButton")]
    [SerializeField]
    private Button _joinPrivateLobbyButton;

    // -- Host Port Panel --------------------------------------------------------

    [Header("Host Port Panel")]
[FormerlySerializedAs("hostPortInput")]
    [SerializeField]
    private TMP_InputField _hostPortInput;
[FormerlySerializedAs("confirmHostButton")]
    [SerializeField]
    private Button _confirmHostButton;
[FormerlySerializedAs("cancelHostButton")]
    [SerializeField]
    private Button _cancelHostButton;

    // -- Host Panel -------------------------------------------------------------

    [Header("Host Panel")]
    [Tooltip("Displays the base-64 invite code once the public IP is fetched.")]
[FormerlySerializedAs("inviteCodeLabel")]
    [SerializeField]
    private TextMeshProUGUI _inviteCodeLabel;
[FormerlySerializedAs("copyInviteCodeButton")]
    [SerializeField]
    private Button          _copyInviteCodeButton;
[FormerlySerializedAs("stopHostingButton")]
    [SerializeField]
    private Button          _stopHostingButton;

    [Tooltip("Optional: clamp 1-64. Leave blank or 0 for unlimited.")]
[FormerlySerializedAs("maxPlayerCountInput")]
    [SerializeField]
    private TMP_InputField  _maxPlayerCountInput;

    [Tooltip("Only the host sees this; loads the game scene for all connected clients.")]
[FormerlySerializedAs("startGameButton")]
    [SerializeField]
    private Button          _startGameButton;

    // -- Join Panel -------------------------------------------------------------

    [Header("Join Panel")]
    [Tooltip("Paste the base-64 invite code from the host here.")]
[FormerlySerializedAs("inviteCodeInput")]
    [SerializeField]
    private TMP_InputField _inviteCodeInput;
[FormerlySerializedAs("joinByCodeButton")]
    [SerializeField]
    private Button         _joinByCodeButton;

    [Tooltip("Direct IP connection — useful for LAN play.")]
[FormerlySerializedAs("directIPInput")]
    [SerializeField]
    private TMP_InputField _directIPInput;
[FormerlySerializedAs("directPortInput")]
    [SerializeField]
    private TMP_InputField _directPortInput;
[FormerlySerializedAs("joinByIPButton")]
    [SerializeField]
    private Button         _joinByIPButton;
[FormerlySerializedAs("cancelJoinButton")]
    [SerializeField]
    private Button         _cancelJoinButton;

    // -- Connecting Panel -------------------------------------------------------

    [Header("Connecting Panel")]
[FormerlySerializedAs("cancelConnectButton")]
    [SerializeField]
    private Button _cancelConnectButton;

    // -- Connected Panel -------------------------------------------------------

    [Header("Connected Panel")]
[FormerlySerializedAs("disconnectButton")]
    [SerializeField]
    private Button _disconnectButton;

    // -- Shared -----------------------------------------------------------------

    [Header("Shared")]
    [Tooltip("Small status / error label visible on every panel.")]
[FormerlySerializedAs("statusParent")]
    [SerializeField]
    private GameObject _statusParent;
[FormerlySerializedAs("statusLabel")]
    [SerializeField]
    private TextMeshProUGUI _statusLabel;
[FormerlySerializedAs("usernameInputs")]
    [SerializeField]
    private TMP_InputField[] _usernameInputs;
    [Tooltip("Shows 'X / Y players' or 'X players' if max is 0.")]
[FormerlySerializedAs("playerCountLabels")]
    [SerializeField]
    private TextMeshProUGUI[] _playerCountLabels;

    // -- Lifecycle --------------------------------------------------------------
    private void OnEnable()
    {
        LobbyManager lm = LobbyManager.Instance;
        lm.OnStateChanged       += HandleStateChanged;
        lm.OnConnectionFailed   += HandleConnectionFailed;
        lm.OnInviteCodeReady    += HandleInviteCodeReady;
        lm.OnPlayerCountChanged += HandlePlayerCountChanged;

        _singleplayerButton     .onClick.AddListener(OnClickSingleplayer);
        _connectMainServerButton.onClick.AddListener(OnClickMainServer);
        _hostPrivateLobbyButton .onClick.AddListener(OnClickHost);
        _joinPrivateLobbyButton .onClick.AddListener(() => ShowPanel(_joinPanel));
        _confirmHostButton      .onClick.AddListener(OnClickConfirmHost);
        _cancelHostButton       .onClick.AddListener(() => ShowPanel(_mainMenuPanel));
        _copyInviteCodeButton   .onClick.AddListener(OnClickCopyCode);
        _stopHostingButton      .onClick.AddListener(OnClickStopHosting);
        _startGameButton        .onClick.AddListener(OnClickStartGame);
        _joinByCodeButton       .onClick.AddListener(OnClickJoinByCode);
        _joinByIPButton         .onClick.AddListener(OnClickJoinByIP);
        _cancelJoinButton       .onClick.AddListener(() => ShowPanel(_mainMenuPanel));
        _cancelConnectButton    .onClick.AddListener(Disconnect);
        _disconnectButton       .onClick.AddListener(Disconnect);

        _maxPlayerCountInput.onValueChanged.AddListener(OnMaxPlayersChanged);
        for(int i = 0; i < _usernameInputs.Length; i++)
        {
            _usernameInputs[i].onValueChanged.AddListener(OnUsernameChanged);
        }
        ShowPanel(_mainMenuPanel);

        SceneLoader.Instance.OnStartSceneLoad += HidePanels;
    }

    private void OnDisable()
    {
        if (LobbyManager.Instance == null)
            return;
        LobbyManager lm = LobbyManager.Instance;
        lm.OnStateChanged       -= HandleStateChanged;
        lm.OnConnectionFailed   -= HandleConnectionFailed;
        lm.OnInviteCodeReady    -= HandleInviteCodeReady;
        lm.OnPlayerCountChanged -= HandlePlayerCountChanged;

        _singleplayerButton     .onClick.RemoveListener(OnClickSingleplayer);
        _connectMainServerButton.onClick.RemoveListener(OnClickMainServer);
        _hostPrivateLobbyButton .onClick.RemoveListener(OnClickHost);
        _joinPrivateLobbyButton .onClick.RemoveAllListeners();
        _confirmHostButton      .onClick.RemoveListener(OnClickConfirmHost);
        _cancelHostButton       .onClick.RemoveAllListeners();
        _copyInviteCodeButton   .onClick.RemoveListener(OnClickCopyCode);
        _stopHostingButton      .onClick.RemoveListener(OnClickStopHosting);
        _startGameButton        .onClick.RemoveListener(OnClickStartGame);
        _joinByCodeButton       .onClick.RemoveListener(OnClickJoinByCode);
        _joinByIPButton         .onClick.RemoveListener(OnClickJoinByIP);
        _cancelJoinButton       .onClick.RemoveAllListeners();
        _cancelConnectButton    .onClick.RemoveListener(Disconnect);
        _disconnectButton       .onClick.RemoveListener(Disconnect);

        _maxPlayerCountInput.onValueChanged.RemoveListener(OnMaxPlayersChanged);
        for(int i = 0; i < _usernameInputs.Length; i++)
        {
            _usernameInputs[i].onValueChanged.RemoveListener(OnUsernameChanged);
        }
        SceneLoader.Instance.OnStartSceneLoad -= HidePanels;
    }

    // -- Button Handlers --------------------------------------------------------

    private void OnClickSingleplayer()
    {
        SetStatus("Loading singleplayer...");
        LobbyManager.Instance.LoadSingleplayer();
    }

    private void OnClickMainServer()
    {
        SetStatus("Connecting to main server...");
        ShowPanel(_connectingPanel);
        LobbyManager.Instance.ConnectToMainServer();
    }

    private void OnClickHost()
    {
        ShowPanel(_hostPortPanel);
        _hostPortInput.SetTextWithoutNotify(LobbyManager.Instance.GetPrivateLobbyPort().ToString());
    }

    private void OnClickConfirmHost()
    {
        ushort port = ushort.TryParse(_hostPortInput.text.Trim(), out ushort p) ? p : (ushort)7771;

        LobbyManager.Instance.SetPrivateLobbyPort(port);

        int maxPlayers = ParseMaxPlayers();

        _inviteCodeLabel.text = "Fetching your public IP...";
        for (int i = 0; i < _playerCountLabels.Length; i++)
        {
            _playerCountLabels[i].text = FormatPlayerCount(1, maxPlayers);
        }
        ShowPanel(_hostPanel);

        LobbyManager.Instance.HostPrivateLobby(maxPlayers);
    }

    private void OnClickCopyCode()
    {
        GUIUtility.systemCopyBuffer = _inviteCodeLabel.text;
        SetStatus("Invite code copied to clipboard.");
    }

    private void OnClickStopHosting()
    {
        LobbyManager.Instance.IntentionallyDisconnect();
        ShowPanel(_mainMenuPanel);
    }

    private void OnClickStartGame()
    {
        // Only the server/host can initiate global scene loads
        if (!InstanceFinder.IsServerStarted)
            return;

        // ReplaceScenes = All tells FishNet to unload all current global scenes
        // (StartScene) on every client as it loads MainScene — no manual unload needed.
        SceneLoadData sld = new SceneLoadData("MainScene")
        {
            ReplaceScenes = ReplaceOption.All
        };
        InstanceFinder.SceneManager.LoadGlobalScenes(sld);
    }

    private void OnClickJoinByCode()
    {
        string code = _inviteCodeInput.text.Trim();
        if (string.IsNullOrEmpty(code))
        {
            SetStatus("Paste an invite code first.");
            return;
        }
        SetStatus("Connecting...");
        ShowPanel(_connectingPanel);
        LobbyManager.Instance.JoinByInviteCode(code);
    }

    private void OnClickJoinByIP()
    {
        string ip = _directIPInput.text.Trim();
        if (string.IsNullOrEmpty(ip)) { SetStatus("Enter an IP address."); return; }
        ushort port = ushort.TryParse(_directPortInput.text.Trim(), out ushort p) ? p : (ushort)7771;
        SetStatus($"Connecting to {ip}:{port}...");
        ShowPanel(_connectingPanel);
        LobbyManager.Instance.JoinByAddress(ip, port);
    }

    private void Disconnect()
    {
        LobbyManager.Instance.IntentionallyDisconnect();
        ShowPanel(_joinPanel);
        ShowStatus(false);
    }

    // -- Input Validation ------------------------------------------------------

    private void OnMaxPlayersChanged(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            // Empty = unlimited; clear placeholder text
            _maxPlayerCountInput.text = "";
            return;
        }

        if (!int.TryParse(value, out int parsed))
        {
            // Non-numeric: reset to empty (unlimited)
            _maxPlayerCountInput.text = "";
            SetStatus("Max players must be a number (leave blank or 0 for unlimited).");
            return;
        }

        // Clamp to [1, 64]; show the corrected value so the player knows it was clamped.
        int clamped = Mathf.Clamp(parsed, 0, 64);
        if (clamped != parsed)
        {
            _maxPlayerCountInput.text = clamped.ToString();
            SetStatus(parsed < 0
                ? "Minimum 1 player (0 for unlimited)."
                : "Maximum 64 players.");
        }
        else
        {
            ShowStatus(false);
        }
        LobbyManager.Instance.SetMaxPlayersAsHost(clamped);
    }

    private void OnUsernameChanged(string value)
    {
        LobbyManager.Instance.SetPlayerUsername(value);
    }

    // -- LobbyManager Event Handlers -------------------------------------------

    private void HandleStateChanged(LobbyManager.LobbyState state)
    {
        switch (state)
        {
            case LobbyManager.LobbyState.Disconnected:
                gameObject.SetActive(true); // Re-show if kicked from an active session
                ShowPanel(_mainMenuPanel);
                break;
            case LobbyManager.LobbyState.Hosting:
                SetStatus("Hosting. Waiting for players...");
                break;
            case LobbyManager.LobbyState.Connected:
                ShowPanel(_connectedPanel);

                break;
        }
    }

    private void HandleConnectionFailed(string reason)
    {
        ShowPanel(_mainMenuPanel);
        SetStatus(reason);
    }

    private void HandleInviteCodeReady(string code)
    {
        _inviteCodeLabel.text = code;
    }

    private void HandlePlayerCountChanged(int current, int max)
    {
        for (int i = 0; i < _playerCountLabels.Length; i++)
        {
            _playerCountLabels[i].text = FormatPlayerCount(current, max);
        }
    }

    // -- Helpers ----------------------------------------------------------------

    private void UpdateUsernameFields()
    {
        for(int i = 0; i < _usernameInputs.Length; i++)
        {
            _usernameInputs[i].SetTextWithoutNotify(LobbyManager.Instance.GetLocalUsername());
        }
    }

    private void ShowPanel(GameObject target)
    {
        _mainMenuPanel  .SetActive(target == _mainMenuPanel);
        _hostPortPanel  .SetActive(target == _hostPortPanel);
        _hostPanel      .SetActive(target == _hostPanel);
        _joinPanel      .SetActive(target == _joinPanel);
        _connectingPanel.SetActive(target == _connectingPanel);
        _connectedPanel .SetActive(target == _connectedPanel);
        // ShowStatus(false);
        UpdateUsernameFields();
    }

    private void SetStatus(string msg)
    {
        if (_statusLabel != null)
        {
            _statusLabel.text = msg;
            ShowStatus(true);
        }
    }

    private void ShowStatus(bool active)
    {
        if (_statusParent.activeSelf != active)
            _statusParent.SetActive(active);
    }
    
    private void HidePanels()
    {
        _mainMenuPanel  .SetActive(false);
        _hostPortPanel  .SetActive(false);
        _hostPanel      .SetActive(false);
        _joinPanel      .SetActive(false);
        _connectingPanel.SetActive(false);
        _connectedPanel .SetActive(false);
        ShowStatus(false);
    }

    /// <summary>
    /// Reads and validates _maxPlayerCountInput.
    /// Returns 0 (unlimited) if blank, and clamps to [0, 64] otherwise.
    /// </summary>
    private int ParseMaxPlayers()
    {
        string raw = _maxPlayerCountInput.text.Trim();
        if (string.IsNullOrEmpty(raw))
            return 0;
        return int.TryParse(raw, out int v) ? Mathf.Clamp(v, 0, 64) : 0;
    }

    /// <summary>
    /// Formats the player-count label.
    /// max == 0 → "2 players" (unlimited)
    /// max > 0  → "2 / 8 players"
    /// </summary>
    private static string FormatPlayerCount(int current, int max) => max > 0 ? $"{current} / {max} players" : $"{current} players";
}