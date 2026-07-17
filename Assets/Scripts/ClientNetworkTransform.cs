using Unity.Netcode.Components;

// Owner-authoritative NetworkTransform: each client simulates and broadcasts
// its own player's physics instead of the server owning all movement.
// Acceptable for a friendly co-op demo; revisit for competitive play.
public class ClientNetworkTransform : NetworkTransform
{
    protected override bool OnIsServerAuthoritative()
    {
        return false;
    }
}
