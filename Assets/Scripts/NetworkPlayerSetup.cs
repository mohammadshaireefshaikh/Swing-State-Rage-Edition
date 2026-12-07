using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

// Per-player network setup. Players are only ever spawned in GameScene
// (see PlayerSpawner), so this just wires up the owning player's input,
// camera, and spawn position, and replicates color + name to everyone.
public class NetworkPlayerSetup : NetworkBehaviour
{
    readonly NetworkVariable<int> colorIndex = new NetworkVariable<int>(
        0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    // Painted body parts (Paint.cs): 36 characters, so it fits a 64-byte string.
    readonly NetworkVariable<FixedString64Bytes> paint = new NetworkVariable<FixedString64Bytes>(
        default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    readonly NetworkVariable<FixedString64Bytes> playerName = new NetworkVariable<FixedString64Bytes>(
        default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    // Unity Authentication PlayerId. Replicated because it is the only stable
    // key for a person: NGO client ids are recycled per session and display
    // names are not unique, so pair high scores must key off this.
    readonly NetworkVariable<FixedString64Bytes> authId = new NetworkVariable<FixedString64Bytes>(
        default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    // Web state, so the partner sees this player's webs and arm aim. Bit 0 =
    // left web out, bit 1 = right web out.
    readonly NetworkVariable<byte> webFlags = new NetworkVariable<byte>(
        0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    readonly NetworkVariable<Vector3> leftAnchor = new NetworkVariable<Vector3>(
        default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    readonly NetworkVariable<Vector3> rightAnchor = new NetworkVariable<Vector3>(
        default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    // Shared fate: one player dying ends the run for both.
    readonly NetworkVariable<bool> dead = new NetworkVariable<bool>(
        false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    // Written by the host's player only. Both clients build the platforms from
    // this seed, so they see the same rocks in the same places.
    readonly NetworkVariable<int> runSeed = new NetworkVariable<int>(
        0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    // 0 = not known yet. PlatformSpawner waits for it in a networked run.
    public static int RunSeed;

    WebShooterController web;

    // Cached identity of the REMOTE player, kept as statics so CoopRunGuard can
    // still bank a pair score after the remote object has been destroyed.
    public static string PartnerAuthId { get; private set; } = "";
    public static string PartnerName { get; private set; } = "";

    public static void ClearPartner() { PartnerAuthId = ""; PartnerName = ""; }

    // The partner's body on this machine, null when playing alone. The
    // camera, the rope judge and the co-op score all key off this.
    public static Transform Remote { get; private set; }

    TMPro.TextMeshPro nameLabel;

    public override void OnNetworkSpawn()
    {
        colorIndex.OnValueChanged += (_, v) => ApplyLook();
        paint.OnValueChanged += (_, v) => ApplyLook();
        playerName.OnValueChanged += (_, v) =>
        {
            UpdateNameLabel(v.ToString());
            if (!IsOwner) PartnerName = v.ToString();
        };
        authId.OnValueChanged += (_, v) => { if (!IsOwner) PartnerAuthId = v.ToString(); };

        gameObject.name = IsOwner ? "Player (You)" : "Player (Friend)";
        web = GetComponent<WebShooterController>();

        if (OwnerClientId == NetworkManager.ServerClientId)
        {
            if (IsOwner) runSeed.Value = Random.Range(1, int.MaxValue);
            runSeed.OnValueChanged += (_, v) => RunSeed = v;
            RunSeed = runSeed.Value;
        }

        if (IsOwner) DemoGameManager.GameOver += OnLocalGameOver;
        else
        {
            dead.OnValueChanged += (_, v) => { if (v) KillLocalPlayer(); };
            if (dead.Value) KillLocalPlayer();
        }

        if (IsOwner)
        {
            colorIndex.Value = ProfileManager.Profile.colorIndex;
            paint.Value = SafePaint();
            playerName.Value = ProfileManager.Profile.playerName;
            if (AuthManager.Instance != null && !string.IsNullOrEmpty(AuthManager.Instance.PlayerId))
                authId.Value = AuthManager.Instance.PlayerId;
            EnableAsLocalPlayer();
        }
        else
        {
            Remote = transform;
            // Remote body is driven by the synced transform, not local physics.
            var rb = GetComponent<Rigidbody>();
            if (rb != null) rb.isKinematic = true;
            var controller = GetComponent<WebShooterController>();
            if (controller != null) controller.enabled = false;
            var rules = GetComponent<DemoGameManager>();
            if (rules != null) rules.enabled = false;
        }

        ApplyLook();
        CreateNameLabel();
        UpdateNameLabel(playerName.Value.ToString());

        // Values that arrived before we subscribed still need capturing.
        if (!IsOwner)
        {
            PartnerName = playerName.Value.ToString();
            PartnerAuthId = authId.Value.ToString();
        }
    }

    public override void OnNetworkDespawn()
    {
        DemoGameManager.GameOver -= OnLocalGameOver;
        if (Remote == transform) Remote = null;
        // The seed dies with the host's player, so the next run cannot build
        // its platforms from this run's value before the new one arrives.
        if (OwnerClientId == NetworkManager.ServerClientId) RunSeed = 0;
    }

    void OnLocalGameOver(int score, int high, bool newHigh)
    {
        if (IsSpawned && IsOwner) dead.Value = true;
    }

    // The partner died: end our own run too (Kill is safe to call twice).
    void KillLocalPlayer()
    {
        var nm = NetworkManager.Singleton;
        var mine = nm != null && nm.LocalClient != null ? nm.LocalClient.PlayerObject : null;
        if (mine == null) return;
        var rules = mine.GetComponent<DemoGameManager>();
        if (rules != null && rules.enabled) rules.Kill();
    }

    void Update()
    {
        if (!IsSpawned || web == null) return;
        if (IsOwner)
        {
            // NetworkVariables only send when the value actually changes.
            webFlags.Value = (byte)((web.LeftAttached ? 1 : 0) | (web.RightAttached ? 2 : 0));
            if (web.LeftAttached) leftAnchor.Value = web.LeftAnchor;
            if (web.RightAttached) rightAnchor.Value = web.RightAnchor;
        }
        else
        {
            web.SetRemoteWebs((webFlags.Value & 1) != 0, leftAnchor.Value,
                              (webFlags.Value & 2) != 0, rightAnchor.Value);
        }
    }

    // Menu inventory calls this so a color picked mid-lobby replicates.
    public void RefreshColorFromProfile()
    {
        if (!IsOwner) return;
        colorIndex.Value = ProfileManager.Profile.colorIndex;
        paint.Value = SafePaint();
    }

    void ApplyLook() { Paint.Apply(gameObject, colorIndex.Value, paint.Value.ToString()); }

    // Anything that is not a well-formed paint string travels as "not painted".
    static string SafePaint()
    {
        string p = ProfileManager.Profile.paint;
        return Paint.Valid(p) ? p : "";
    }

    void EnableAsLocalPlayer()
    {
        // Spawn at the level's Start marker, offset by client id so the two
        // players don't overlap.
        // Menu-scene run: stand on our stage (host centre, friend left) with
        // input locked; GameFlow unlocks it when the intro is over.
        bool menuWorld = GameFlow.Instance != null;
        if (menuWorld)
        {
            transform.position = GameFlow.Instance.StagePos(OwnerClientId == NetworkManager.ServerClientId);
        }
        else
        {
            GameObject start = GameObject.Find("Start");
            Vector3 basePos = start != null ? start.transform.position : new Vector3(0f, 1.5f, 0f);
            transform.position = basePos + Vector3.right * (OwnerClientId * 1.5f);
        }

        var rb = GetComponent<Rigidbody>();
        if (rb != null) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }

        var controller = GetComponent<WebShooterController>();
        if (controller != null) controller.enabled = !menuWorld;
        var rules = GetComponent<DemoGameManager>();
        if (rules != null) rules.enabled = !menuWorld;
        if (menuWorld) return; // GameFlow owns the camera there

        Camera cam = Camera.main;
        if (cam != null)
        {
            CameraFollow follow = cam.GetComponent<CameraFollow>();
            if (follow != null) follow.target = transform;
        }
    }

    void CreateNameLabel()
    {
        GameObject labelGO = new GameObject("NameLabel");
        labelGO.transform.SetParent(transform, false);
        labelGO.transform.localPosition = new Vector3(0f, 2.6f, 0f);
        nameLabel = labelGO.AddComponent<TMPro.TextMeshPro>();
        nameLabel.fontSize = 2.6f;
        nameLabel.alignment = TMPro.TextAlignmentOptions.Bottom;
        nameLabel.rectTransform.sizeDelta = new Vector2(6f, 1f);
        nameLabel.rectTransform.pivot = new Vector2(0.5f, 0f);
        nameLabel.color = IsOwner ? new Color(1f, 0.85f, 0.4f) : Color.white;
    }

    void UpdateNameLabel(string value)
    {
        if (nameLabel != null)
            nameLabel.text = string.IsNullOrEmpty(value) ? "PLAYER" : value;
    }

    void LateUpdate()
    {
        // Billboard the name toward the camera.
        if (nameLabel != null && Camera.main != null)
            nameLabel.transform.rotation = Quaternion.LookRotation(
                nameLabel.transform.position - Camera.main.transform.position);
    }
}
