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
    readonly NetworkVariable<FixedString64Bytes> playerName = new NetworkVariable<FixedString64Bytes>(
        default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    TextMesh nameLabel;

    public override void OnNetworkSpawn()
    {
        colorIndex.OnValueChanged += (_, v) => CharacterColors.Apply(gameObject, v);
        playerName.OnValueChanged += (_, v) => UpdateNameLabel(v.ToString());

        gameObject.name = IsOwner ? "Player (You)" : "Player (Friend)";

        if (IsOwner)
        {
            colorIndex.Value = ProfileManager.Profile.colorIndex;
            playerName.Value = ProfileManager.Profile.playerName;
            EnableAsLocalPlayer();
        }
        else
        {
            // Remote body is driven by the synced transform, not local physics.
            var rb = GetComponent<Rigidbody>();
            if (rb != null) rb.isKinematic = true;
            var controller = GetComponent<WebShooterController>();
            if (controller != null) controller.enabled = false;
            var rules = GetComponent<DemoGameManager>();
            if (rules != null) rules.enabled = false;
        }

        CharacterColors.Apply(gameObject, colorIndex.Value);
        CreateNameLabel();
        UpdateNameLabel(playerName.Value.ToString());
    }

    // Menu inventory calls this so a color picked mid-lobby replicates.
    public void RefreshColorFromProfile()
    {
        if (IsOwner) colorIndex.Value = ProfileManager.Profile.colorIndex;
    }

    void EnableAsLocalPlayer()
    {
        // Spawn at the level's Start marker, offset by client id so the two
        // players don't overlap.
        GameObject start = GameObject.Find("Start");
        Vector3 basePos = start != null ? start.transform.position : new Vector3(0f, 1.5f, 0f);
        transform.position = basePos + Vector3.right * (OwnerClientId * 1.5f);

        var rb = GetComponent<Rigidbody>();
        if (rb != null) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }

        var controller = GetComponent<WebShooterController>();
        if (controller != null) controller.enabled = true;
        var rules = GetComponent<DemoGameManager>();
        if (rules != null) rules.enabled = true;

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
        nameLabel = labelGO.AddComponent<TextMesh>();
        nameLabel.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        labelGO.GetComponent<MeshRenderer>().material = nameLabel.font.material;
        nameLabel.fontSize = 48;
        nameLabel.characterSize = 0.055f;
        nameLabel.anchor = TextAnchor.LowerCenter;
        nameLabel.alignment = TextAlignment.Center;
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
