using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

// Makes NGO usable from a browser build.
//
// Browsers cannot open raw UDP sockets, so Relay must run over secure
// WebSockets. The Multiplayer SDK already handles its half: RelayProtocol.Default
// resolves to WSS on WebGL, so the allocation it hands the transport is
// WebSocket data. But UnityTransport has its own "Use WebSockets" flag, and the
// scene has it off (correctly — desktop uses DTLS/UDP, which is faster).
//
// With wss Relay data and that flag off, UnityTransport hits this and refuses to
// connect:
//   "Relay server data indicates usage of WebSockets, but "Use WebSockets"
//    checkbox isn't checked under "Unity Transport" component."
//
// Rather than ticking the box in the scene — which would force WebSockets on the
// desktop build too — flip it at runtime only where it is required.
//
// Runs before PlayerSpawner (-9000) and after DuplicateNetworkManagerGuard
// (-10000), so it configures the transport that actually survives.
[DefaultExecutionOrder(-9500)]
public class WebGLNetworkSetup : MonoBehaviour
{
    void Awake()
    {
        // UNITY_WEBGL alone, NOT "&& !UNITY_EDITOR": the SDK picks WSS with a
        // plain "#if UNITY_WEBGL" (RelayProtocol.Default), which is also true
        // inside the editor once the build target is switched to Web. Excluding
        // the editor here left it with WSS relay data and the flag off, so
        // hosting or joining from the editor failed right after a platform
        // switch. The transport's WebSocket client works in the editor too.
#if UNITY_WEBGL
        var nm = GetComponent<NetworkManager>();
        if (nm == null) nm = NetworkManager.Singleton;
        if (nm == null)
        {
            Debug.LogWarning("WebGLNetworkSetup: no NetworkManager found.");
            return;
        }

        var transport = nm.NetworkConfig != null
            ? nm.NetworkConfig.NetworkTransport as UnityTransport
            : null;

        if (transport == null)
        {
            Debug.LogWarning("WebGLNetworkSetup: NetworkTransport is not a UnityTransport.");
            return;
        }

        transport.UseWebSockets = true;
        Debug.Log("WebGLNetworkSetup: UseWebSockets enabled (Web build target).");
#endif
    }
}
