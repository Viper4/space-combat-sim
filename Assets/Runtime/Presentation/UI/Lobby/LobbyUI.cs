using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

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
    [Tooltip("Displays the invite lookup status and copyable code.")]
    [FormerlySerializedAs("inviteCodeLabel")]
    [SerializeField]
    private TextMeshProUGUI _inviteCodeLabel;
    [FormerlySerializedAs("copyInviteCodeButton")]
    [SerializeField]
    private Button _copyInviteCodeButton;
    [FormerlySerializedAs("stopHostingButton")]
    [SerializeField]
    private Button _stopHostingButton;

    [Tooltip("Optional: clamp 1-64. Leave blank or 0 for unlimited.")]
    [FormerlySerializedAs("maxPlayerCountInput")]
    [SerializeField]
    private TMP_InputField _maxPlayerCountInput;

    [Tooltip("Only the host sees this; loads the game scene for all connected clients.")]
    [FormerlySerializedAs("startGameButton")]
    [SerializeField]
    private Button _startGameButton;

    // -- Join Panel -------------------------------------------------------------

    [Header("Join Panel")]
    [Tooltip("Paste the base-64 invite code from the host here.")]
    [FormerlySerializedAs("inviteCodeInput")]
    [SerializeField]
    private TMP_InputField _inviteCodeInput;
    [FormerlySerializedAs("joinByCodeButton")]
    [SerializeField]
    private Button _joinByCodeButton;

    [Tooltip("Direct IP connection — useful for LAN play.")]
    [FormerlySerializedAs("directIPInput")]
    [SerializeField]
    private TMP_InputField _directIPInput;
    [FormerlySerializedAs("directPortInput")]
    [SerializeField]
    private TMP_InputField _directPortInput;
    [FormerlySerializedAs("joinByIPButton")]
    [SerializeField]
    private Button _joinByIPButton;
    [FormerlySerializedAs("cancelJoinButton")]
    [SerializeField]
    private Button _cancelJoinButton;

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

    private LobbyManager _lobby;
    private SceneLoader _sceneLoader;

    private void OnEnable()
    {
        _lobby = LobbyManager.Instance;
        _sceneLoader = SceneLoader.Instance;
        _lobby.OnStateChanged += HandleStateChanged;
        _lobby.OnConnectionFailed += HandleConnectionFailed;
        _lobby.OnInviteCodeReady += HandleInviteCodeReady;
        _lobby.OnPlayerCountChanged += HandlePlayerCountChanged;
        _sceneLoader.OnStartSceneLoad += HidePanels;

        _singleplayerButton.onClick.AddListener(OnClickSingleplayer);
        _connectMainServerButton.onClick.AddListener(OnClickMainServer);
        _hostPrivateLobbyButton.onClick.AddListener(OnClickHost);
        _joinPrivateLobbyButton.onClick.AddListener(ShowJoinPanel);
        _confirmHostButton.onClick.AddListener(OnClickConfirmHost);
        _cancelHostButton.onClick.AddListener(ShowMainMenu);
        _copyInviteCodeButton.onClick.AddListener(OnClickCopyCode);
        _stopHostingButton.onClick.AddListener(Disconnect);
        _startGameButton.onClick.AddListener(OnClickStartGame);
        _joinByCodeButton.onClick.AddListener(OnClickJoinByCode);
        _joinByIPButton.onClick.AddListener(OnClickJoinByIP);
        _cancelJoinButton.onClick.AddListener(ShowMainMenu);
        _cancelConnectButton.onClick.AddListener(Disconnect);
        _disconnectButton.onClick.AddListener(Disconnect);

        _maxPlayerCountInput.onValueChanged.AddListener(OnMaxPlayersChanged);
        foreach (TMP_InputField input in _usernameInputs)
        {
            input.onValueChanged.AddListener(OnUsernameChanged);
        }

        HandleStateChanged(_lobby.State);
        _lobby.UpdatePlayerCount();
    }

    private void OnDisable()
    {
        if (_lobby != null)
        {
            _lobby.OnStateChanged -= HandleStateChanged;
            _lobby.OnConnectionFailed -= HandleConnectionFailed;
            _lobby.OnInviteCodeReady -= HandleInviteCodeReady;
            _lobby.OnPlayerCountChanged -= HandlePlayerCountChanged;
        }

        if (_sceneLoader != null)
        {
            _sceneLoader.OnStartSceneLoad -= HidePanels;
        }

        _singleplayerButton.onClick.RemoveListener(OnClickSingleplayer);
        _connectMainServerButton.onClick.RemoveListener(OnClickMainServer);
        _hostPrivateLobbyButton.onClick.RemoveListener(OnClickHost);
        _joinPrivateLobbyButton.onClick.RemoveListener(ShowJoinPanel);
        _confirmHostButton.onClick.RemoveListener(OnClickConfirmHost);
        _cancelHostButton.onClick.RemoveListener(ShowMainMenu);
        _copyInviteCodeButton.onClick.RemoveListener(OnClickCopyCode);
        _stopHostingButton.onClick.RemoveListener(Disconnect);
        _startGameButton.onClick.RemoveListener(OnClickStartGame);
        _joinByCodeButton.onClick.RemoveListener(OnClickJoinByCode);
        _joinByIPButton.onClick.RemoveListener(OnClickJoinByIP);
        _cancelJoinButton.onClick.RemoveListener(ShowMainMenu);
        _cancelConnectButton.onClick.RemoveListener(Disconnect);
        _disconnectButton.onClick.RemoveListener(Disconnect);

        _maxPlayerCountInput.onValueChanged.RemoveListener(OnMaxPlayersChanged);
        foreach (TMP_InputField input in _usernameInputs)
        {
            input.onValueChanged.RemoveListener(OnUsernameChanged);
        }
    }

    private void OnClickSingleplayer()
    {
        _lobby.LoadSingleplayer();
    }

    private void OnClickMainServer()
    {
        SetStatus("Connecting to main server...");
        _lobby.ConnectToMainServer();
    }

    private void OnClickHost()
    {
        ShowPanel(_hostPortPanel);
        _hostPortInput.SetTextWithoutNotify(_lobby.GetPrivateLobbyPort().ToString());
    }

    private void OnClickConfirmHost()
    {
        if (!ushort.TryParse(_hostPortInput.text.Trim(), out ushort port) || port == 0)
        {
            SetStatus("Enter a port between 1 and 65535.");
            return;
        }

        SetStatus("Starting private lobby...");
        _lobby.SetPrivateLobbyPort(port);
        _lobby.HostPrivateLobby(ParseMaxPlayers());
    }

    private void OnClickCopyCode()
    {
        if (string.IsNullOrEmpty(_lobby.InviteCode))
        {
            return;
        }

        GUIUtility.systemCopyBuffer = _lobby.InviteCode;
        SetStatus("Invite code copied to clipboard.");
    }

    private void OnClickStartGame()
    {
        _lobby.StartHostedGame();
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
        _lobby.JoinByInviteCode(code);
    }

    private void OnClickJoinByIP()
    {
        string address = _directIPInput.text.Trim();
        if (string.IsNullOrEmpty(address))
        {
            SetStatus("Enter a server address.");
            return;
        }

        string portText = _directPortInput.text.Trim();
        ushort port = 7771;
        if (!string.IsNullOrEmpty(portText) && (!ushort.TryParse(portText, out port) || port == 0))
        {
            SetStatus("Enter a port between 1 and 65535.");
            return;
        }

        SetStatus($"Connecting to {address}:{port}...");
        _lobby.JoinByAddress(address, port);
    }

    private void Disconnect()
    {
        _lobby.IntentionallyDisconnect();
    }

    private void ShowJoinPanel()
    {
        ShowStatus(false);
        ShowPanel(_joinPanel);
    }

    private void ShowMainMenu()
    {
        ShowStatus(false);
        ShowPanel(_mainMenuPanel);
    }

    // -- Input Validation ------------------------------------------------------

    private void OnMaxPlayersChanged(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            _lobby.SetMaxPlayersAsHost(0);
            return;
        }

        if (!int.TryParse(value, out int parsed))
        {
            _maxPlayerCountInput.SetTextWithoutNotify("");
            _lobby.SetMaxPlayersAsHost(0);
            SetStatus("Max players must be a number (leave blank or 0 for unlimited).");
            return;
        }

        int clamped = Mathf.Clamp(parsed, 0, 64);
        if (clamped != parsed)
        {
            _maxPlayerCountInput.SetTextWithoutNotify(clamped.ToString());
            SetStatus(parsed < 0
                ? "Use 0 for unlimited or enter 1 to 64 players."
                : "Maximum 64 players.");
        }
        else
        {
            ShowStatus(false);
        }
        _lobby.SetMaxPlayersAsHost(clamped);
    }

    private void OnUsernameChanged(string value)
    {
        _lobby.SetPlayerUsername(value);
    }

    // -- LobbyManager Event Handlers -------------------------------------------

    private void HandleStateChanged(LobbyManager.LobbyState state)
    {
        if (_sceneLoader.IsLoading || state == LobbyManager.LobbyState.Offline)
        {
            HidePanels();
            return;
        }

        _cancelConnectButton.interactable = state == LobbyManager.LobbyState.Connecting;
        switch (state)
        {
            case LobbyManager.LobbyState.Disconnected:
                _inviteCodeLabel.text = string.Empty;
                _copyInviteCodeButton.interactable = false;
                ShowMainMenu();
                break;
            case LobbyManager.LobbyState.Connecting:
                ShowPanel(_connectingPanel);
                break;
            case LobbyManager.LobbyState.Hosting:
                ShowPanel(_hostPanel);
                HandleInviteCodeReady(_lobby.InviteCode);
                SetStatus("Hosting. Waiting for players...");
                break;
            case LobbyManager.LobbyState.Connected:
                ShowPanel(_connectedPanel);
                ShowStatus(false);
                break;
            case LobbyManager.LobbyState.Disconnecting:
                ShowPanel(_connectingPanel);
                SetStatus("Returning to the main menu...");
                break;
            case LobbyManager.LobbyState.Offline:
                break;
            default:
                break;
        }
    }

    private void HandleConnectionFailed(string reason)
    {
        SetStatus(reason);
    }

    private void HandleInviteCodeReady(string code)
    {
        _copyInviteCodeButton.interactable = !string.IsNullOrEmpty(code);
        _inviteCodeLabel.text = code ?? (_lobby.IsInviteLookupPending
            ? "Looking up your public IP..."
            : "Invite code unavailable. Players can still join by address.");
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
        for (int i = 0; i < _usernameInputs.Length; i++)
        {
            _usernameInputs[i].SetTextWithoutNotify(_lobby.GetLocalUsername());
        }
    }

    private void ShowPanel(GameObject target)
    {
        _mainMenuPanel.SetActive(target == _mainMenuPanel);
        _hostPortPanel.SetActive(target == _hostPortPanel);
        _hostPanel.SetActive(target == _hostPanel);
        _joinPanel.SetActive(target == _joinPanel);
        _connectingPanel.SetActive(target == _connectingPanel);
        _connectedPanel.SetActive(target == _connectedPanel);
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
        {
            _statusParent.SetActive(active);
        }
    }

    private void HidePanels()
    {
        _mainMenuPanel.SetActive(false);
        _hostPortPanel.SetActive(false);
        _hostPanel.SetActive(false);
        _joinPanel.SetActive(false);
        _connectingPanel.SetActive(false);
        _connectedPanel.SetActive(false);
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
        {
            return 0;
        }

        return int.TryParse(raw, out int v) ? Mathf.Clamp(v, 0, 64) : 0;
    }

    /// <summary>
    /// Formats the player-count label.
    /// max == 0 → "2 players" (unlimited)
    /// max > 0  → "2 / 8 players"
    /// </summary>
    private static string FormatPlayerCount(int current, int max) => max > 0 ? $"{current} / {max} players" : $"{current} players";
}