# Swing State: "A player can't join a co-op session" troubleshooting guide

Built from what the project actually uses: Unity Gaming Services (Authentication, Relay, Sessions, Cloud Save, Friends), Netcode for GameObjects, Web, desktop and mobile builds.

## 1. Collect these first
Ask for these before changing anything. Most cases are solved by step 3 or 4.
- Build version and platform: Web (which browser), Windows, Android, iOS.
- What the player saw: error text, a screenshot, or "nothing happened".
- Host or joiner? Join code, Quick Match or friend invite?
- Time it happened (with time zone), and whether it happens every time.
- Logs: the browser console (F12) for Web builds, `Player.log` for desktop, logcat or the Xcode console for mobile.

## 2. Is the player signed in?
Every service call needs an Authentication session.
- **Check:** look in the log for a successful sign-in before any session call.
- **Fix:** if sign-in failed, check the internet connection and the UGS project and environment ID in the build. A build pointed at the wrong environment can't see the host's sessions.

## 3. Is it a Web build? Check the transport
Browsers cannot open raw UDP sockets. Relay must use secure WebSockets (wss) in Web builds.
- **Check:** the browser console shows a transport or Relay connection error. In DevTools, open Network, filter "WS": a working session shows an open WebSocket to Relay.
- **Fix:** the Relay protocol must be WSS for WebGL. The SDK chooses WSS under `#if UNITY_WEBGL`, which is also true in the editor on the Web target. Project setup code must use the same guard, or editor tests and real builds will behave differently.
- **Expected behaviour:** the connectivity check gives up after 5 seconds and shows an error instead of hanging.

## 4. Does the session still exist?
- **Check:** the join code is typed correctly. The host is still in the lobby, not in a run or closed. The session isn't full (2 players).
- **Fix:** ask the host to create a fresh session and share the new code. Join codes from old sessions won't work.

## 5. Did someone leave the wrong way?
- **Rule:** leaving a lobby must go through `session.LeaveAsync`, never `NetworkManager.Shutdown` directly. A direct shutdown can leave the other player stuck or kicked to the menu.
- **Check:** whether the problem started right after a retry, a game over or a player leaving.

## 6. Network and firewall
- **Check:** whether the player is on a work, school or hotel network. These often block game traffic or WebSockets on unusual ports.
- **Test:** try a phone hotspot. If it works there, the player's network is the cause, not the game.
- **Desktop and mobile:** confirm the firewall allows the game. Relay avoids most NAT (router) problems, because both players connect out to Relay instead of to each other.

## 7. The editor or the build stalls in the background
- **Check:** whether the game freezes when its window or tab isn't focused.
- **Fix:** `Application.runInBackground` (Player Settings: Run In Background) must be on, or a session can time out while the window is in the background.

## 8. When to escalate, and what to send
Escalate to the service owner (Unity Gaming Services support, or the backend owner) when:
- steps 2 to 7 are clean and the failure still happens,
- it affects many players at once, or one region or platform only,
- the logs show service errors (5xx, Relay allocation failures) instead of client errors.

**Send in one message:** build version, platform, time with time zone, the join method, steps to reproduce, the log lines, and what you already ruled out (steps 2 to 7). That lets the other team start where you stopped.

## 9. After it's fixed
- Note the cause and fix here so the next person finds it faster.
- If the cause was in the game, add a test case to the multi-target test checklist.
