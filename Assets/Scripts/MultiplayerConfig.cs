// Carries the multiplayer choice from the main menu into the level scene.
// Static so it survives the scene load without a DontDestroyOnLoad object.
public static class MultiplayerConfig
{
    public enum Mode { SinglePlayer, Host, Client }

    public static Mode mode = Mode.SinglePlayer;
    public static string address = "127.0.0.1";
    public const ushort Port = 7777;

    public static void Reset()
    {
        mode = Mode.SinglePlayer;
        address = "127.0.0.1";
    }
}
