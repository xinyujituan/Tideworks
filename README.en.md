# Tideworks · 潮界工事

> Free and open-source real-time strategy game for Windows and Android, with a 20-mission campaign, skirmishes and multiplayer rooms.

## Start here

- **Play now**: [Windows x64 ZIP](https://github.com/xinyujituan/Tideworks/releases/download/v0.21.0/Tideworks-Win64-0.21.0.zip) · [Android ARM64 APK](https://github.com/xinyujituan/Tideworks/releases/download/v0.21.0/Tideworks-Android-arm64-0.21.0-2101.apk)
- **Host or modify it**: [full source repository](https://github.com/xinyujituan/Tideworks) · [release notes and checksums](https://github.com/xinyujituan/Tideworks/releases/tag/v0.21.0)
- **See it in action**: [campaign trailer](Showcase/Tideworks-Trailer.mp4) · [urban combat video](Showcase/Tideworks-Gameplay.mp4)
- **Community feedback**: QQ group 336787216

[中文手册](README.md) · [Assets and credits](ASSETS.md)


[中文手册](README.md) · [Assets and credits](ASSETS.md) · **QQ group 336787216**

**[Windows x64 · ZIP · 433.7 MiB](https://github.com/xinyujituan/Tideworks/releases/download/v0.21.0/Tideworks-Win64-0.21.0.zip)** · **[Android ARM64 · APK · 415.8 MiB](https://github.com/xinyujituan/Tideworks/releases/download/v0.21.0/Tideworks-Android-arm64-0.21.0-2101.apk)** · [0.21.0 release notes and checksums](https://github.com/xinyujituan/Tideworks/releases/tag/v0.21.0)

Play for free on the official servers without installing Unity. Extract the entire Windows ZIP and run **Tideworks.exe**, or install the APK on an ARM64 device running Android 8.0 or later. Sign in or register online at first launch. The game UI is mainly in Chinese. For self-hosting and development, see the [community setup guide](#play-from-source-on-windows-x64).

Start with a power plant, keep the harvesters moving, then push through town with infantry, armor and air support. Tideworks is a real-time strategy game with a 20-mission campaign across four chapters, skirmishes and multiplayer rooms for up to eight players.

## Gameplay videos

| [▶ Blackout Coast campaign trailer · 00:36](Showcase/Tideworks-Trailer.mp4) | [▶ Urban combat with the full interface · 00:18](Showcase/Tideworks-Gameplay.mp4) |
|:---|:---|
| [![Blackout Coast campaign trailer](Showcase/preview.gif)](Showcase/Tideworks-Trailer.mp4) | [![Urban combat with the full interface](Showcase/images/orders.webp)](Showcase/Tideworks-Gameplay.mp4) |

Select either image to open the MP4. After extraction, open **Showcase/index.html** to watch both videos offline, switch languages and enlarge all eight screenshots. Campaign footage was recorded on Windows 0.20.2 and urban combat on 0.19.0. The interface and rules may differ from this release.

## Battlefield gallery

| Breaking through | Echo strike |
|:---|:---|
| [![Breaking through](Showcase/images/breakout.webp)](Showcase/images/breakout.webp) | [![Echo strike](Showcase/images/echo.webp)](Showcase/images/echo.webp) |

| Harbor opening | Snipers in the snow |
|:---|:---|
| [![Harbor opening](Showcase/images/harbor.webp)](Showcase/images/harbor.webp) | [![Snipers in the snow](Showcase/images/snipers.webp)](Showcase/images/snipers.webp) |

<details>
<summary>View four more screenshots</summary>

| On the flight line | Twenty-four seconds |
|:---|:---|
| [![On the flight line](Showcase/images/airfield.webp)](Showcase/images/airfield.webp) | [![Twenty-four seconds](Showcase/images/spy.webp)](Showcase/images/spy.webp) |

| Blackout | Armor on the move |
|:---|:---|
| [![Blackout](Showcase/images/blackout.webp)](Showcase/images/blackout.webp) | [![Armor on the move](Showcase/images/orders.webp)](Showcase/images/orders.webp) |

</details>

This source distribution includes the Unity client and runtime assets, shared simulation, .NET lobby and match server, database migrations, Vue admin console and simulation tests. **The game interface is primarily in Chinese.** The community edition runs on your own computer with separate local data. It includes no prebuilt player, hosted account or hosted service.

## Restore game assets

Download the entire repository. Models, textures, fonts and audio ship in the [Media](Media) archives. **Play.cmd verifies and extracts them automatically** using the [SHA-256 manifest](Media/SHA256.json). To open the project directly in Unity Hub, run the following command in PowerShell 7 from the repository root before Unity imports the project.

~~~powershell
pwsh -NoProfile -File .\Deploy\Expand-Media.ps1
~~~

The script restores missing files only. Back up edits and extract new versions in a fresh folder. Restored files are ignored by Git.

## Play from source on Windows x64

### Install once

| Requirement | Purpose |
| --- | --- |
| [PowerShell 7.4+](https://github.com/PowerShell/PowerShell/releases) | Provides `pwsh.exe` for the launcher |
| [.NET SDK 10](https://dotnet.microsoft.com/download/dotnet/10.0) | Builds the servers and simulation tests |
| [Node.js 22.12+](https://nodejs.org/en/download) with npm | Builds the admin console |
| [Unity Hub](https://unity.com/download) and Unity 6000.7.0f1 | Runs the game. Activate Unity in Hub first. Skip for server-only mode. |

Windows must provide `curl.exe` and `tar.exe`. Allow space for the Unity import cache and database. The first run needs internet access for dependencies.

1. Choose **Code → Download ZIP** on GitHub and extract the entire archive, or clone the repository. Use a short, writable path. Keep `HongJing` beside `Shared`.
2. Close any Unity editor already using this copy. Double-click **Play.cmd**. The launcher checks prerequisites and ports, builds the admin UI, downloads and verifies PostgreSQL 18.7, initializes the local database with randomly generated credentials, and starts a lobby and one match node. After both health checks pass, it opens Unity and requests Play mode. The first import takes time.
3. If the editor stays idle, wait for compilation to finish, open `Assets/Scenes/Starport.unity`, then press ▶. Import TMP Essentials if prompted. Start from Starport for the login flow.
4. Select **注册账号** (register). Choose a 3–32 character account name using English letters, digits or underscores, a display name and a unique password of at least eight characters. After login, choose **剧情战役** (campaign) or **遭遇战设置** (skirmish setup).
5. Finish the match, leave Play mode, then double-click **Stop.cmd** to stop this copy's match node, lobby and idle database. Your account and progress stay on disk. Closing Unity alone leaves the services running.

If the launcher cannot locate Unity, run these commands in PowerShell 7 from the repository root, substituting your actual editor path.

~~~powershell
$env:TIDE_UNITY_EDITOR = 'D:\Unity\6000.7.0f1\Editor\Unity.exe'
.\Play.cmd
~~~

### Your first match

- **Campaign** — The first mission gives you four infantry units. Practice movement and focus fire. Click the objective bar to locate the next target. Select **通关示范** on the mission screen to watch a walkthrough.
- **Skirmish** — Build a power plant, refinery, barracks and vehicle factory. Keep the route between ore and refinery clear. Click the resource balance to cycle through harvesters. Occupy empty buildings before moving armor through a street.
- **Controls** — Pan with WASD, left-click or drag to select, and right-click to issue an order. Double-click a group number to center the camera. Adjust controls under **设置**. On touch devices, tap to select and move, and pinch to zoom.
- **Local multiplayer** — Use two separate clients of the same version with distinct accounts. One can be your own Windows build. Connect both to the same lobby. The host creates a room, the other player enters its number, both ready up and the host starts. Run only one set of services.

## Local deployment and administration

Run the desired command from the repository root in PowerShell 7.

| Command | Effect |
| --- | --- |
| `.\Play.cmd -Check` | Checks dependencies, files and ports without launching anything |
| `.\Play.cmd -ServerOnly -Check` | Checks the server prerequisites without Unity |
| `.\Play.cmd -ServerOnly` | Deploys the local database, admin UI, lobby and one match node |
| `.\Stop.cmd` | Stops this copy's services after play |

Check the [lobby](http://127.0.0.1:47210/health) and [match node](http://127.0.0.1:47211/health) health endpoints. PostgreSQL listens locally on port 55468. The launcher serves the built UI without a separate Vite server.

Players can skip administrator setup. To manage your own instance, open the [local admin console](http://127.0.0.1:47210/admin/). Use the bootstrap credential in `Deploy/.local/community/admin.secret.bootstrap` locally, set up an independent administrator password and enroll an authenticator. Keep bootstrap credentials, QR codes and one-time codes private.

**Save your data.** After a clean shutdown, back up `Deploy/.local` privately. It contains the database, credentials and logs. Preserve it when updating the source. Never upload it to GitHub or a chat. The launcher binds to loopback. Other devices need a trusted HTTPS lobby and reachable match endpoint of your own. Keep the admin UI and database private.

## Troubleshooting and development

| Symptom | Next step |
| --- | --- |
| Missing command or blocked script | Install the prerequisites and reopen the terminal. Review downloaded scripts and follow your machine's execution policy. |
| Port in use | If this copy is already running, return to Unity. Otherwise identify what owns the port before acting. |
| Download or checksum error | Check access to npm, NuGet, the Unity package registry and the PostgreSQL download site. Retry with verification enabled. |
| Login fails | Check both health endpoints, the address in **连接设置** and local logs in `Deploy/.local/community`. If setup stopped halfway, check this instance before using Stop.cmd. |
| Missing package or scene | Open `HongJing` in Hub and check for the adjacent `Shared/package.json`. Enable Starport then Tideworks in the scene list. Leave `TIDE_PUBLIC` undefined. |

Start in [Shared/Runtime](Shared/Runtime) for maps, AI and combat. [Starport](HongJing/Assets/Starport) handles sign-in, and [Tide](HongJing/Assets/Tide) runs the battle view. [Server](Server) contains accounts, matchmaking, authoritative simulation and database migrations. [AdminWeb](AdminWeb) is the operations UI.

Run a simulation and replay check without Unity or PostgreSQL.

~~~powershell
dotnet run -c Release --project Tests/Simulation -- smoke 900
~~~

For a standalone build, install the target module and use Unity Build Profiles. Check scene order and diagnostic settings, choose a separate output folder and provide your own mobile application ID and signing credentials. Full first-run deployment on a clean Windows machine, Unity import and cross-device multiplayer remain unverified for this source distribution.

Original code and documentation use [MIT](LICENSE). Original assets use [CC BY 4.0](ASSETS.md). Third-party terms remain in force. Report issues with version details and redacted errors. **QQ group 336787216**.
