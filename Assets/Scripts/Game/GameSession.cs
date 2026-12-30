using System;
using System.Collections;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Networking.Transport.Relay;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Management;

namespace QuietHands
{
    /// <summary>
    /// Starts the headset, and moves between solo play and private rooms.
    /// Every change of game reloads the facility, so nothing is left over from the last one.
    /// </summary>
    public class GameSession : MonoBehaviour
    {
        public static GameSession Instance { get; private set; }
        /// <summary>Set by the test robot, which plays without a headset.</summary>
        public static bool SkipHeadset;

        public const int MaxPlayers = 8;
        /// <summary>Smaller in tests only.</summary>
        public static int Limit = MaxPlayers;

        /// <summary>The code friends type to join, or empty when playing solo.</summary>
        public string RoomCode { get; private set; } = "";
        public string Status { get; private set; } = "";
        public bool Busy { get; private set; }
        public event Action Changed;

        NetworkManager net;
        UnityTransport transport;
        bool leaving;

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            net = GetComponent<NetworkManager>();
            transport = GetComponent<UnityTransport>();
            DontDestroyOnLoad(gameObject);
            Application.runInBackground = true;
            net.NetworkConfig.ConnectionApproval = true;
            // Raise this whenever what players send each other changes, so that different versions do not mix.
            net.NetworkConfig.ProtocolVersion = 10;
            net.ConnectionApprovalCallback = Approve;
            net.OnClientDisconnectCallback += Dropped;
        }

        void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            response.Approved = net.ConnectedClientsIds.Count < Limit;
            response.CreatePlayerObject = response.Approved;
            if (!response.Approved) response.Reason = "That room is full.";
        }

        IEnumerator Start()
        {
            var xr = XRGeneralSettings.Instance != null ? XRGeneralSettings.Instance.Manager : null;
            if (!SkipHeadset && xr != null && xr.activeLoader == null)
            {
                yield return xr.InitializeLoader();
                if (xr.activeLoader != null) xr.StartSubsystems();
                else Debug.LogWarning("[QH] No headset found");
            }
            yield return null;
            if (!SkipAutoStart && !net.IsListening) Solo();
        }

        /// <summary>Set by tests that choose for themselves how to start.</summary>
        public static bool SkipAutoStart;

        void Say(string text)
        {
            Status = text;
            Changed?.Invoke();
        }

        void Solo()
        {
            RoomCode = "";
            transport.SetConnectionData("127.0.0.1", 0, "127.0.0.1");
            if (!net.StartHost()) Say("Could not start the game. Please restart it.");
            else Say("");
        }

        public void PlaySolo() { if (!Busy) StartCoroutine(Switch(() => { Solo(); return Task.CompletedTask; })); }

        public void HostRoom() { if (!Busy) StartCoroutine(Switch(async () =>
        {
            await SignIn();
            var room = await RelayService.Instance.CreateAllocationAsync(MaxPlayers - 1);
            var code = await RelayService.Instance.GetJoinCodeAsync(room.AllocationId);
            transport.SetRelayServerData(new RelayServerData(room, "dtls"));
            if (!net.StartHost()) throw new InvalidOperationException("The room could not start.");
            RoomCode = code;
            Say("Room " + code + " is open.");
        })); }

        public void JoinRoom(string code)
        {
            code = (code ?? "").Trim().ToUpperInvariant();
            if (Busy) return;
            if (code.Length < 6) { Say("Room codes have 6 letters or numbers."); return; }
            StartCoroutine(Switch(async () =>
            {
                await SignIn();
                var room = await RelayService.Instance.JoinAllocationAsync(code);
                transport.SetRelayServerData(new RelayServerData(room, "dtls"));
                if (!net.StartClient()) throw new InvalidOperationException("Could not join that room.");
                RoomCode = code;
                Say("Joining " + code + "...");
            }));
        }

        /// <summary>Plays over a home network or on one PC, without any online service.</summary>
        public void HostDirect(ushort port) => StartCoroutine(Switch(() =>
        {
            transport.SetConnectionData("127.0.0.1", port, "0.0.0.0");
            if (!net.StartHost()) throw new InvalidOperationException("Port " + port + " is not available.");
            return Task.CompletedTask;
        }));

        public void JoinDirect(string address, ushort port) => StartCoroutine(Switch(() =>
        {
            transport.SetConnectionData(address, port);
            if (!net.StartClient()) throw new InvalidOperationException("Could not connect.");
            return Task.CompletedTask;
        }));

        /// <summary>Set by tests, so that two copies on one PC count as two players.</summary>
        public static string Profile;

        static async Task SignIn()
        {
            if (UnityServices.State != ServicesInitializationState.Initialized) await UnityServices.InitializeAsync(string.IsNullOrEmpty(Profile) ? new InitializationOptions() : new InitializationOptions().SetProfile(Profile));
            // An anonymous ID made by the service. No name, email or account is sent.
            if (!AuthenticationService.Instance.IsSignedIn) await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }

        IEnumerator Switch(Func<Task> start)
        {
            Busy = true;
            leaving = true;
            Say("Connecting...");
            if (PlayerView.Instance != null) PlayerView.Instance.FadeTo(1, .3f);
            yield return new WaitForSecondsRealtime(.35f);
            if (net.IsListening) net.Shutdown();
            while (net.ShutdownInProgress || net.IsListening) yield return null;
            yield return SceneManager.LoadSceneAsync(SceneManager.GetActiveScene().name);
            yield return null;
            leaving = false;

            var task = start();
            while (!task.IsCompleted) yield return null;
            if (task.IsFaulted)
            {
                var cause = task.Exception.GetBaseException();
                Debug.LogWarning("[QH] Could not connect: " + cause);
                if (net.IsListening) { net.Shutdown(); while (net.ShutdownInProgress) yield return null; }
                Solo();
                Say(Explain(cause));
            }
            else if (net.IsClient && !net.IsHost)
            {
                // Joining is not done until the host lets us in.
                for (var end = Time.realtimeSinceStartup + 15; net.IsListening && !net.IsConnectedClient && Time.realtimeSinceStartup < end;) yield return null;
                if (net.IsConnectedClient) Say(RoomCode == "" ? "" : "You are in room " + RoomCode + ".");
                else
                {
                    var why = string.IsNullOrEmpty(net.DisconnectReason) ? "Could not reach that room. You can still play solo." : net.DisconnectReason;
                    leaving = true;
                    if (net.IsListening) net.Shutdown();
                    while (net.ShutdownInProgress || net.IsListening) yield return null;
                    // A half-finished join can leave the map in a mixed state, so start from a clean one.
                    yield return SceneManager.LoadSceneAsync(SceneManager.GetActiveScene().name);
                    yield return null;
                    leaving = false;
                    Solo();
                    Say(why);
                }
            }
            Busy = false;
            Changed?.Invoke();
        }

        static string Explain(Exception e)
        {
            if (Application.internetReachability == NetworkReachability.NotReachable) return "No internet connection. You can still play solo.";
            if (e is RelayServiceException r && (r.Reason == RelayExceptionReason.JoinCodeNotFound || r.Reason == RelayExceptionReason.InvalidRequest)) return "No room has that code. Check it and try again.";
            if (string.IsNullOrEmpty(Application.cloudProjectId)) return "Online rooms are not set up in this build. You can still play solo.";
            return "Could not connect to online rooms. You can still play solo.";
        }

        void Dropped(ulong id)
        {
            if (leaving || net.IsHost || Busy) return;
            var why = string.IsNullOrEmpty(net.DisconnectReason) ? "The host left, so the room closed." : net.DisconnectReason;
            StartCoroutine(Switch(() => { Solo(); Say(why); return Task.CompletedTask; }));
        }

        void OnDestroy()
        {
            if (Instance != this) return;
            Instance = null;
            if (net != null) net.OnClientDisconnectCallback -= Dropped;
        }

        void OnApplicationQuit()
        {
            var xr = XRGeneralSettings.Instance != null ? XRGeneralSettings.Instance.Manager : null;
            if (xr == null || xr.activeLoader == null) return;
            xr.StopSubsystems();
            xr.DeinitializeLoader();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear() { SkipHeadset = false; SkipAutoStart = false; Profile = null; Instance = null; }
    }
}
