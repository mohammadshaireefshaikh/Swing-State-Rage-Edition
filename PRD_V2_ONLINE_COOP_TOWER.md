# Swing State: Rage Edition — PRD v2: Online Co-op Tower

Dec 7, 2026 · Mohammad

Live copy (edit and comment there): https://claude.ai/artifact/46jVtqtrFLNzMJc5kVWqDn
This file is a snapshot of that document taken on 7 Dec 2026.

Swing State becomes an online two-player tower climb that runs on phone, laptop and browser, built by changing the existing game, not starting a new one. This document replaces the October PRD, which targeted local co-op on Steam.

## What changes from the October PRD

Most October decisions change; the swing physics, the single config asset, the debug overlay and the shared camera stay. All changes are made inside the existing project. The October PRD stays as a record.

| Topic | October PRD | This PRD |
| --- | --- | --- |
| First target | Local 2-player on one PC, online later | Online co-op first |
| Platform | Steam PC | Phone, laptop and browser, playing together |
| Touch and mobile (D3) | Parked | In scope |
| Lobby, accounts, browser fixes (D5) | Frozen | Core of the game |
| Webs per player (D1) | One web | One hand, left or right chosen in Settings |
| Reeling (D2) | Removed from default controls | W/S reel stays on by default with a Settings switch to turn it off (harder); Q/E off by default with a switch to turn it on (easier) |
| Random quick match (D4) | Remove | Wanted again. It was removed in commit 1959d2f, so it must be restored from history |
| Run end (D7) | Both players fall below the screen | Also when a brick cuts the rope between the players |
| Partner leaves | Both players leave together | The remaining player continues solo |
| Score (D8) | One shared score | Co-op score if finished together, solo score if finished alone |
| Hazard (D11) | Birds from section 6 | Falling bricks |
| Solo (D12) | Test mode only | A real mode with its own score |
| Level layout | Floating rocks plus moving, breaking and slippery objects | Two walls, an endless tower, start on the ground. No floating rocks |
| Rope | Slack to 12 units, hard cap 18 | About one player height |
| Progression | Not covered | Coins, levels 1 to 1000, an end-of-run chest, painted skins |
| Sign-in | Username and password, to be replaced by Steam | Username and password plus Google and Apple |

## Session flow and screens

Two players join once and stay together until one of them chooses to leave; dying and retrying never breaks the pair.

```
Home ──> Lobby ──> Both READY ──> Co-op run ──> Game over
(invite   (both in   (countdown)   (tied by      (score and
 or code)  frame)        ^          the rope)      chest)
                         |             |              |  ^
                         |             v              |  |
                         |       Partner leaves ──────┼──┘  solo score
                         |       (run goes on solo)   |
                         └──── RETRY: same pair, ─────┘
                               both press READY again
```

RETRY loops back to the ready-up with the same partner. A partner leaving mid-run does not end the run for the other player.

| Screen or moment | What happens | Today in the build |
| --- | --- | --- |
| Home | START plays solo. FRIENDS, JOIN BY CODE and RANDOM MATCH lead to a lobby | Solo and join by code exist. Random match was removed |
| Friend invite | Each friend in the list has an INVITE button. The friend sees a pop-up with ACCEPT and DECLINE. ACCEPT puts them in the lobby with no code typed | The friends list can add, accept, decline and remove. No invite |
| Lobby | The camera pulls back a little and the friend slides into frame. Both players are centred, and both machines show the same view | The second stage appears, but the friend's camera stays aimed at the wrong stage |
| Ready | START becomes READY, then WAITING, then STARTING with a countdown | Built; first seen working in the 7 Dec test |
| Run start | The camera zooms out, the rope shoots across, and controls stay locked until both finish | Built. The friend appeared on top of the host in the 7 Dec test; not yet confirmed fixed |
| Game over | Score, best score, the chest, then RETRY and MENU | RETRY closes the session and sends both players to the menu |
| RETRY | Both players stay connected and ready up again | Not built |
| MENU | Proposal: back to the lobby with the pair still together; a separate LEAVE button ends the pairing | Leaves and closes the session |
| Partner leaves mid-run | The rope disappears, a short banner says the partner left, and the run continues as a solo run with a solo score | The run ends for both |
| Host leaves mid-run | The friend's game switches to offline play at once, same position and speed | Not built. This is the hardest item in milestone 1 |

### Camera rule

One rule in the lobby and in the run: aim at the midpoint between the two players and pull back until both fit. With one player, aim at that player.

### Motion

The lobby move uses the same easing and the same two speeds already used by the menu zoom: a short one for buttons and labels, a long one for the camera. With reduced motion on, the friend appears in place and the camera cuts instead of sliding.

## Tower level

Two players start on the ground between two tall walls and climb an endless tower by webbing onto the walls, tied together by a rope about one player height long.

| Part | Rule | Decided by |
| --- | --- | --- |
| Walls | Two walls, left and right, with no top. Webs attach to the walls only | Owner |
| Floating rocks | Removed | Owner |
| Start | On the ground, with two big blocks at the sides | Owner |
| Rope | About one player height. The exact value lives in the config asset and is tuned by playtest | Owner (length), proposal (tuning) |
| Bricks | Fall from the top. More bricks as the players climb | Owner (bricks), proposal (ramp) |
| Brick hits the rope | Game over for both players | Owner |
| Brick hits a web | That web breaks; the player may shoot again | Owner |
| Brick hits a player | Not decided. See Open questions | Open |
| Both players fall below the screen | Game over for both | October PRD, unchanged |
| Birds | Switched off in the tower | Proposal |

### Making both screens agree

Both players must see every brick in the same place, or one sees a cut the other does not.

- **Walls:** built from the host's seed on both machines, the way platforms are built today.
- **Bricks:** the host announces each brick (number, column, start time). Each machine moves it straight down at a fixed speed. Bricks do not tumble or bounce, because free physics would drift apart between machines.
- **Rope cut:** the host is the only judge. It tells both machines, and both show the game over screen.
- **Web cut:** each player judges their own web.

### What is reused

The platform spawner's seeding and pooling carry over to wall sections and bricks. The fall-below-screen rule and the game over screen stay. The lobby stages must stand closer than the rope length, or the rope starts the run already stretched.

## Network model

Recommendation: each player keeps simulating their own body, and the rope becomes a soft pull toward a smoothed copy of the partner. This is a judgement from the sources below, not a verdict any of them states; no published write-up covers a rope between two online players.

| Option | How it works | Feel | Work | Fits this game |
| --- | --- | --- | --- | --- |
| 1. Each player simulates their own body (today's design, improved) | Each machine moves its own player and pulls it toward where the partner appears to be | No delay on your own swing. The two machines disagree slightly about rope tension, which shows as jitter when the rope is tight | Low | Recommended |
| 2. The host simulates both bodies and the rope | The friend sends button presses and receives positions | One true rope. The friend's swing reacts late by a full round trip, which hurts timing | Medium | Fallback |
| 3. Prediction with rewind, or lockstep | Both machines replay history to stay identical | Best | Very high; the networking library and physics engine in this project do not support it | No |

### Why option 1

- Unity's own networking guide says its library does not offer full prediction with correction, and that joints between networked bodies are the complicated case.
- Glenn Fiedler's networked physics articles describe every machine simulating locally with the host settling disputes, and call it best for co-operative games.
- The makers of LEGO Voyagers, a two-player co-op game on the same Unity tools, let each machine simulate locally and nudge objects toward network updates.
- Heave Ho 2 took the other road and gave one machine the whole simulation. That is option 2, and the source does not discuss the delay the second player feels.
- Cheating does not matter between two friends.

### What changes in the build

- The rope pull is computed against the partner's smoothed position, with the partner's speed used to look slightly ahead.
- The pull is a soft spring with a capped force, not a hard limit.
- Smoothing is applied to what is drawn, not to the physics.
- The short rope makes any disagreement more visible, so the rope is tuned with a simulated bad connection (100 to 200 ms) before milestone 2 is called done.
- If tight-rope jitter is still unacceptable after tuning, move to option 2 and accept the friend's delay.

### Mixed devices

Browser players can only use the web socket connection type. The safe setting is to use that type on every platform, so a phone, a laptop and a browser can share one session. No Unity page opened confirms that mixed connection types work inside one session.

## Accounts and player data

Player data is stored in Unity Cloud Save, one record per signed-in player, with a copy on the device. Unity Cloud Save is the database; the project has no other.

### Where data lives today

| Where | What | When |
| --- | --- | --- |
| On the device | The whole profile as one text record: a file on desktop, browser storage in a web build | Written on every change |
| Unity Cloud Save, under the player's account | The same profile under one key named `profile` | Uploaded after every local save while signed in. Downloaded at sign-in, replacing the device copy |

The profile holds the player name, level and XP, the colour choice, best score, best score with each partner, settings and achievements. It does not hold coins or a painted skin yet.

### What this PRD adds to the profile

- Coin balance.
- Total score across all runs, if the level uses it (open question 6).
- Separate best scores for solo and co-op.
- The painted skin.
- The web hand and the two reel switches.

### Known limits

- **Cheating:** the game on the player's device writes the record, so a determined player can edit coins and level. Acceptable now. It needs server-side checks before coins are ever sold or a public leaderboard exists.
- **Two devices at once:** the last save wins. Coins earned on one device can be overwritten by an older copy on another.
- **Painted skin size:** the storage limit per record has not been checked. It must be checked before free painting is promised.

### Google and Apple sign-in

Google and Apple sign-in are supported in the phone apps, each with its own setup and device test, but not in the browser build with Unity's ready-made tools, so username and password stays as the sign-in that works everywhere.

| Platform | Username and password | Google | Apple |
| --- | --- | --- | --- |
| Android app | Yes | Yes | No |
| iPhone app | Yes | Yes | Yes |
| Desktop app | Yes | Unity's documents disagree; to be tested | Mac only |
| Browser | Yes | No, per Unity staff in June 2025. Possible only with a custom-built sign-in page | No |

- **One account on every device:** a player links Google or Apple to their existing account and keeps the same player record. An account already linked elsewhere cannot be merged.
- **Apple's rule:** an iPhone app that offers Google sign-in must also offer a privacy-friendly option such as Sign in with Apple (App Store guideline 4.8).
- **Owner actions:** an Apple Developer account, a Google Cloud project for sign-in, and both providers switched on in the Unity dashboard. These cannot be done from the code.

### Friend invites

Unity's Friends service has messaging intended for lobby invites. The invite carries the lobby's join code, and ACCEPT joins with that code, the same path as typing it. Messages reach only friends who are online at that moment, so the INVITE button is shown only for online friends.

## Controls and settings

Each player shoots with one hand, chosen in Settings, and the reel keys become difficulty switches. Settings are saved in the player profile, so they follow the account to every device.

| Setting | Default | Effect | Today in the build |
| --- | --- | --- | --- |
| Web hand | Right | Which hand shoots: left or right | Two hands at once: left mouse button and right mouse button |
| Reel with W/S | On | Pull in and let out the web. Turning it off makes the game harder | Always on; reels the left hand |
| Q/E | Off | Turning it on makes the game easier. Its job with one hand is not decided. See Open questions | Always on; reels the right hand, which no longer exists with one hand |
| Swing keys A/D | On | Push sideways while hanging | Exists as a setting |
| Touch controls | Auto | On for phones, off for desktop, can be forced on | Exists, never tested on a device |

### Phones

A phone has no W, S, Q or E. Proposal: hold a finger on the screen to shoot at that point and lift to release, with two small reel buttons shown only when the reel setting is on. The current touch layout (a joystick and two hand buttons) was built for two hands and needs rework. Nothing here counts as working until it is tested on a real phone.

## Progression and rewards

Every run ends with one chest that opens on the game over screen, and scores raise a player level that runs from 1 to 1000.

| Item | Rule | Today in the build |
| --- | --- | --- |
| Coins | A real balance saved with the player | No coin value exists. The menu shows the fixed text "1,230" |
| Level | Level 1 above 1,000 score, level 2 above 2,000, one level per 1,000, capped at level 1000 | A separate XP system that starts at level 1; it is replaced |
| Chest | One per run, shown as a pop-up on the game over screen next to the score and best score | None |
| Numbers | Proposal: the score and the coin total count up on the game over screen instead of appearing at once | Score appears at once |

Three things are not decided and are listed under Open questions: what the chest holds, how else coins are earned and what they buy, and whether the level uses the best single run or the total of all runs.

### The chest moment

The chest is built inside the project, not bought. The sequence is the owner's seven steps; the times are proposals to tune by eye. The whole moment runs about 2.5 seconds, and a tap skips to the open chest.

| Step | What the player sees | Proposed time |
| --- | --- | --- |
| 1. Wobble and squash | The chest shakes faster and faster, then squashes down | 0.9 s |
| 2. Stretch | It springs up tall and bounces back | 0.25 s |
| 3. Slam | The lid slams open, the picture freezes for a few frames, the camera shakes | 0.15 s plus 4 frozen frames |
| 4. Light | The gold glows from inside with slowly turning rays | Starts on the slam, keeps going |
| 5. Shockwave | A ring of light rushes outward on the slam | 0.4 s |
| 6. Stars | Big stars shoot out and pop like bubbles | 0.8 s |
| 7. Magic dust | Tiny sparks keep floating up | Loops until the screen closes |

- **Order on screen:** score first, then the chest, then the coins counting up, then the buttons. The player reads the result before the reward plays.
- **Reduced motion:** a setting shows the open chest and the coin total at once, with no shake, freeze or flashing.
- **Co-op:** each player sees their own chest on their own screen.
- **Phones:** the rays, ring and particles must be checked on a phone and in a browser before they count as done.

## Character skins

Players colour their own character with a brush, and the result is saved with their account. Today the game has only ten fixed colours and no brush.

**Current state.** Ten preset colours (pink, red, orange, yellow, green, cyan, blue, purple, white, black). The player picks one in Inventory. The choice is saved in the profile as one number and sent to the partner at run start. The project log holds no earlier brush request, so the brush is recorded here for the first time.

**Two ways to build the brush.**

|  | Paint by body part | Free painting |
| --- | --- | --- |
| What the player does | Picks any colour and brushes it onto the head, body, each arm and each leg | Draws anything, anywhere on the character |
| Saved as | A handful of colours | A small picture |
| Reaching the partner's screen | Easy: a few numbers | Harder: the picture must be sent at run start |
| Work | Small | Large: the character needs a paintable surface and the paint screen needs undo and brush sizes |
| Risk | Low | Players can draw offensive pictures that a stranger sees if random matching returns |

Proposal: ship paint by body part first and add free painting later if players want it. The owner chooses; see Open questions.

The preset colours stay as quick picks inside the paint screen.

## Build order

Six milestones, built in this order inside the existing project, starting with the bugs found in the two-browser test on 7 Dec 2026. Each milestone gets its own step-by-step plan before any code, and each ends with a test by two real players on two devices.

| # | Milestone | Contains | Done when |
| --- | --- | --- | --- |
| 1 | Playing together works | Lobby camera frames both players; no spawn overlap; retry keeps the pair; a leaver turns the run solo; solo and co-op scores kept apart | Two browsers play three runs in a row with retry, and one player leaving does not end the other's run |
| 2 | Tower | Two walls, one hand, reel settings, short rope, falling bricks, rope cut ends the run | Two players climb the tower, and both screens show the same brick cutting the rope |
| 3 | Rewards | Coin balance, levels to 1000, chest with the seven steps, counting numbers | A run pays coins through the chest, and the balance and level are still there after signing in on a second device |
| 4 | Friends and sign-in | Invite a friend from the friends list; Google and Apple sign-in; random match restored | A friend accepts an invite and lands in the lobby without typing a code |
| 5 | Phones | Touch controls, screen sizes, speed on a mid-range phone | A phone player and a laptop player finish a run together |
| 6 | Paint | Brush skins saved to the account and shown to the partner | A painted character looks the same on both screens and after signing in again |

Milestone 1 comes first because nothing else can be tested with two players until it holds. The tower comes second because the short rope decides how hard the network work is. The order of 3 to 6 is a proposal and can change.

## Open questions

Nine answers are needed from the owner. Each has a proposed default so work on milestone 1 can start without them; none of the defaults is decided.

| # | Question | Proposed default | Needed by |
| --- | --- | --- | --- |
| 1 | Which build was used in the 7 Dec two-browser test: the upload named 0.2.0-coop, or an older one? | None. It decides whether the spawn-overlap bug is already fixed | Milestone 1 |
| 2 | After game over, does MENU keep the pair together in the lobby? | Yes, with a separate LEAVE button | Milestone 1 |
| 3 | If a partner leaves, does the whole run count as solo, or only the height climbed after they left? | The whole run counts as solo | Milestone 1 |
| 4 | What happens when a brick hits a player? | The player is knocked loose from their web but does not die | Milestone 2 |
| 5 | With one hand, what does turning on Q/E do? | It adds the second hand back, reeled with Q/E | Milestone 2 |
| 6 | Is the level based on the best single run or on the total of all runs? | Total of all runs. Level 1000 by best run needs one run of 1,000,000 | Milestone 3 |
| 7 | What is inside the chest, and how else are coins earned and spent? | The chest holds coins, more for a higher score. Coins buy paint colours | Milestone 3 |
| 8 | Brush: paint by body part, or free painting? | Paint by body part first | Milestone 6 |
| 9 | Random match pairs strangers. Restore it as it was? | Yes, after friend invites work | Milestone 4 |

## Sources

Pages opened on 7 Dec 2026. No write-up was found for Chained Together, Human Fall Flat, Gang Beasts, PICO PARK, Unrailed or Bread & Fred.

- [Unity Netcode: physics](https://docs.unity3d.com/Packages/com.unity.netcode.gameobjects@2.7/manual/advanced-topics/physics.html)
- [Unity Netcode: client anticipation](https://docs.unity3d.com/Packages/com.unity.netcode.gameobjects@2.7/manual/advanced-topics/client-anticipation.html)
- [Unity Netcode: distributed authority](https://docs.unity3d.com/Packages/com.unity.netcode.gameobjects@2.7/manual/terms-concepts/distributed-authority.html)
- [Glenn Fiedler: Networked Physics in Virtual Reality](https://gafferongames.com/post/networked_physics_in_virtual_reality/)
- [Glenn Fiedler: State Synchronization](https://gafferongames.com/post/state_synchronization/)
- [Unity blog: Light Brick Studio on LEGO Voyagers](https://unity.com/blog/light-brick-studio-lego-voyagers)
- [coherence: Heave Ho 2 case study](https://coherence.io/blog/developer-interviews/heave-ho-2-case-study)
- [Game Developer: Online multiplayer the hard way (KungFu Kickball)](https://www.gamedeveloper.com/game-platforms/online-multiplayer-the-hard-way)
- [Roblox developer forum: rope between two players without input delay](https://devforum.roblox.com/t/connecting-two-players-by-a-rope-constraint-without-input-delay/687473)
- [Unity Authentication: approaches](https://docs.unity.com/en-us/authentication/approaches-to-authentication)
- [Unity Player Accounts](https://docs.unity.com/en-us/authentication/unity-player-accounts)
- [Unity Discussions: Player Accounts not compatible with WebGL](https://discussions.unity.com/t/player-accounts-not-compatible-with-webgl/1520575)
- [Unity Authentication: Google](https://docs.unity.com/en-us/authentication/platform-signin/google)
- [Unity Authentication: Apple](https://docs.unity.com/en-us/authentication/platform-signin/apple)
- [Unity Authentication: username and password](https://docs.unity.com/en-us/authentication/platform-signin/username-password)
- [Apple App Store Review Guidelines](https://developer.apple.com/app-store/review/guidelines/)
- [Unity Relay with Netcode](https://docs.unity.com/en-us/relay/relay-and-ngo)
- [Unity Transport: WebSockets](https://docs.unity3d.com/Packages/com.unity.transport@2.5/manual/websockets.html)
- [Unity Friends: messaging](https://docs.unity.com/en-us/friends/concepts/message)
- [Unity Multiplayer Services: join a session](https://docs.unity.com/en-us/mps-sdk/join-session)
