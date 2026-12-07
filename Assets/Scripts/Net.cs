using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;

// Tiny wrapper over NGO named messages for a two-player session: Send goes to
// "the other machine" (host -> every client, client -> host). Handlers are
// static and registered again every time the network starts, because NGO
// builds a fresh CustomMessagingManager on each start.
public static class Net
{
    static readonly Dictionary<string, CustomMessagingManager.HandleNamedMessageDelegate> handlers =
        new Dictionary<string, CustomMessagingManager.HandleNamedMessageDelegate>();
    static NetworkManager hooked;

    public static bool Listening => NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
    public static bool IsServer => Listening && NetworkManager.Singleton.IsServer;
    // True when this machine decides shared things: offline, or the host.
    public static bool Authority => !Listening || NetworkManager.Singleton.IsServer;
    // One clock both machines agree on while connected.
    public static double Clock => Listening ? NetworkManager.Singleton.ServerTime.Time : UnityEngine.Time.timeAsDouble;

    // Payloads are a short list of numbers: enough for every message here.
    public static void On(string name, Action<double[]> handler)
    {
        handlers[name] = (ulong _, FastBufferReader r) =>
        {
            r.ReadValueSafe(out int n);
            var v = new double[Math.Clamp(n, 0, 16)]; // count comes from the other machine
            for (int i = 0; i < v.Length; i++) r.ReadValueSafe(out v[i]);
            handler(v);
        };
        Hook();
        if (Listening) RegisterAll();
    }

    public static void Hook()
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || nm == hooked) return;
        hooked = nm;
        nm.OnServerStarted += RegisterAll;
        nm.OnClientStarted += RegisterAll;
    }

    static void RegisterAll()
    {
        var cmm = NetworkManager.Singleton != null ? NetworkManager.Singleton.CustomMessagingManager : null;
        if (cmm == null) return;
        foreach (var kv in handlers) cmm.RegisterNamedMessageHandler(kv.Key, kv.Value);
    }

    public static void Send(string name, params double[] v)
    {
        if (!Listening) return;
        var nm = NetworkManager.Singleton;
        using (var w = new FastBufferWriter(4 + 8 * v.Length, Allocator.Temp))
        {
            w.WriteValueSafe(v.Length);
            foreach (double d in v) w.WriteValueSafe(d);
            if (!nm.IsServer)
                nm.CustomMessagingManager.SendNamedMessage(name, NetworkManager.ServerClientId, w, NetworkDelivery.Reliable);
            else
                foreach (ulong id in nm.ConnectedClientsIds)
                    if (id != nm.LocalClientId)
                        nm.CustomMessagingManager.SendNamedMessage(name, id, w, NetworkDelivery.Reliable);
        }
    }
}
