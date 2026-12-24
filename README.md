# 潮界工事 · Tideworks

> 免费开源即时战略游戏，支持 Windows、Android、20 关战役、遭遇战和多人房间。

## 先从这里开始

- **直接游玩**：[Windows x64 解压即玩](https://github.com/xinyujituan/Tideworks/releases/download/v0.21.0/Tideworks-Win64-0.21.0.zip) · [Android ARM64 安装包](https://github.com/xinyujituan/Tideworks/releases/download/v0.21.0/Tideworks-Android-arm64-0.21.0-2101.apk)
- **想自建或改规则**：[完整源码仓库](https://github.com/xinyujituan/Tideworks) · [发布页与校验文件](https://github.com/xinyujituan/Tideworks/releases/tag/v0.21.0)
- **先看实机**：[战役预告](Showcase/Tideworks-Trailer.mp4) · [街区操作录像](Showcase/Tideworks-Gameplay.mp4)
- **交流反馈**：QQ 群 336787216

[English guide](README.en.md) · [中文手册](#从源码开局) · [素材与许可](ASSETS.md)


[English guide](README.en.md) · [中文手册](#从源码开局) · [素材与许可](ASSETS.md) · **QQ 群 336787216**

**[下载 Windows x64 · ZIP · 433.7 MiB](https://github.com/xinyujituan/Tideworks/releases/download/v0.21.0/Tideworks-Win64-0.21.0.zip)**　｜　**[下载 Android ARM64 · APK · 415.8 MiB](https://github.com/xinyujituan/Tideworks/releases/download/v0.21.0/Tideworks-Android-arm64-0.21.0-2101.apk)**　｜　[0.21.0 版本说明与校验](https://github.com/xinyujituan/Tideworks/releases/tag/v0.21.0)

官服版免费游玩，无需安装 Unity。Windows 请完整解压后运行 **Tideworks.exe**，Android 8.0 及以上的 ARM64 设备请安装 APK。首次启动请联网注册或登录。想自己搭建服务器或修改游戏，请看[社区版源码手册](#从源码开局)。

从一座发电站起步，守住矿车的回程，派步兵抢占街区，再用装甲和空中火力突破防线。《潮界工事》是一款支持剧情战役、遭遇战和多人房间的即时战略游戏。你可以在四章共 20 关的「熄灯海岸」中学习小队指挥，也可以在最多八个席位的地图上自选阵营和盟友。

## 实机预告与操作录像

| [▶ 《熄灯海岸》战役预告 · 00:36](Showcase/Tideworks-Trailer.mp4) | [▶ 街区突围 · 完整操作界面 · 00:18](Showcase/Tideworks-Gameplay.mp4) |
|:---|:---|
| [![《熄灯海岸》战役预告](Showcase/preview.gif)](Showcase/Tideworks-Trailer.mp4) | [![街区突围 · 完整操作界面](Showcase/images/orders.webp)](Showcase/Tideworks-Gameplay.mp4) |

点击画面打开 MP4。解压后双击 **Showcase/index.html**，可离线观看视频、切换中英文、放大八张实机图。战役画面录自 Windows 0.20.2，街区战斗录自 0.19.0，界面和规则可能与本版略有差异。

## 战场图集

| 街区突围 | 回声突击 |
|:---|:---|
| [![街区突围](Showcase/images/breakout.webp)](Showcase/images/breakout.webp) | [![回声突击](Showcase/images/echo.webp)](Showcase/images/echo.webp) |

| 盐港开局 | 雪地狙击 |
|:---|:---|
| [![盐港开局](Showcase/images/harbor.webp)](Showcase/images/harbor.webp) | [![雪地狙击](Showcase/images/snipers.webp)](Showcase/images/snipers.webp) |

<details>
<summary>再看四张实机图</summary>

| 机场整备 | 二十四秒 |
|:---|:---|
| [![机场整备](Showcase/images/airfield.webp)](Showcase/images/airfield.webp) | [![二十四秒](Showcase/images/spy.webp)](Showcase/images/spy.webp) |

| 全城熄灯 | 坦克集结 |
|:---|:---|
| [![全城熄灯](Showcase/images/blackout.webp)](Showcase/images/blackout.webp) | [![坦克集结](Showcase/images/orders.webp)](Showcase/images/orders.webp) |

</details>

本仓库提供 Unity 客户端、运行所需素材、共享战斗模拟、.NET 大厅与对局节点、数据库结构、Vue 管理后台和模拟测试。**这是一份源码发行版，游戏界面以中文为主。** 不含安装包、现成账号或托管服务。社区版使用独立的本地数据目录，默认只连接你的电脑。

## 素材与完整性

请下载整个仓库。模型、贴图、字体和音频分包放在 [Media](Media) 中。**双击 Play.cmd 会自动校验并还原素材**。各包的 SHA-256 保存在 [清单](Media/SHA256.json)。无需逐个解压。若想直接从 Unity Hub 打开工程，先在仓库根目录用 PowerShell 7 运行一次下面的命令，等它完成后再打开 Unity，以免导入时丢失资源引用。

~~~powershell
pwsh -NoProfile -File .\Deploy\Expand-Media.ps1
~~~

脚本只补齐缺失文件。修改过素材或切换版本时，请备份你的修改并在新目录解压新版。还原出的文件在 Git 中默认忽略。

## 从源码开局

### 首次准备

使用 Windows x64，先安装下列工具。系统需能运行 `curl.exe` 和 `tar.exe`。首次启动需要联网下载依赖，并给 Unity 导入缓存和数据库留出磁盘空间。

| 软件 | 用途 |
| --- | --- |
| [PowerShell 7.4 或更高版本](https://github.com/PowerShell/PowerShell/releases) | 提供 `pwsh.exe`，负责启动和停止 |
| [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) | 编译大厅、对局节点和模拟测试 |
| [Node.js 22.12 或更高版本](https://nodejs.org/en/download) 和 npm | 构建管理后台 |
| [Unity Hub](https://unity.com/download) 与 Unity 6000.7.0f1 | 运行客户端，只部署服务端可跳过。请先在 Hub 完成许可激活 |

1. 在 GitHub 点 **Code → Download ZIP** 后完整解压，或克隆本仓库。将 `HongJing`、`Shared` 和其他目录保持在同一级。选择自己可写的目录，建议使用短路径。
2. 关闭这个副本已打开的 Unity 编辑器，双击根目录的 **Play.cmd**。它会检查依赖和端口，构建后台，下载并校验 PostgreSQL 18.7，初始化本机数据库和随机凭据，启动大厅与一个对局节点。两个健康检查都通过后，脚本会打开 Unity 并请求播放登录场景。首次导入会慢一些。
3. 如果 Unity 停在编辑器，等待导入和编译完成，打开 `Assets/Scenes/Starport.unity`，按顶部 ▶。如果提示导入 TMP Essentials，按提示导入。请从登录场景开始。
4. 选择「注册账号」，输入 3–32 位英文字母、数字或下划线组成的账号、昵称和至少 8 位密码。使用独立密码。首次登录后进入「剧情战役」，也可以返回主菜单选择「遭遇战设置」。
5. 结束对局后先退出播放，再双击 **Stop.cmd**。它会停止本副本的节点、大厅和空闲数据库，保留账号及进度。只关闭 Unity 不会停止服务。

若 Unity 安装在其他位置，请在仓库根目录打开 PowerShell 7，按实际路径运行下列命令。

~~~powershell
$env:TIDE_UNITY_EDITOR = 'D:\Unity\6000.7.0f1\Editor\Unity.exe'
.\Play.cmd
~~~

### 第一局怎么打

- **战役**　第一关先带四名步兵熟悉移动和集火。点任务条定位目标，遇到困难可在选关界面看「通关示范」。
- **遭遇战**　开局建电站、精炼厂、兵营和战车工厂。留出矿车通道，电力不足时优先补电。点击潮晶余额可以轮选矿车。让步兵抢占空楼，再让装甲部队推进。
- **操作**　WASD 平移视角，左键选择或框选，右键下令。双击队号定位小队。在「设置」里调整拖动、镜头速度和键位。触屏可点选单位，再点空地移动，用双指缩放。
- **同机联机**　使用两个独立客户端和不同账号，连接同一大厅。房主建房，另一人用房号加入，各自准备后由房主开始。第二个客户端可用自己构建的同版本 Windows 客户端。请勿重复启动同一组服务。

## 服务端与管理

在仓库根目录打开 PowerShell 7。下列命令按需单独运行。

| 命令 | 作用 |
| --- | --- |
| `.\Play.cmd -Check` | 只检查环境、关键文件和端口，不启动服务 |
| `.\Play.cmd -Check -ServerOnly` | 跳过 Unity 检查 |
| `.\Play.cmd -ServerOnly` | 一键部署本机数据库、后台、大厅和一个对局节点 |
| `.\Stop.cmd` | 对局结束后关闭本副本服务 |

大厅在 `http://127.0.0.1:47210`，节点在 `http://127.0.0.1:47211`，可分别访问 `/health` 检查状态。数据库监听本机 55468 端口。运行一键脚本时不需要另外启动 Vite。

管理后台位于 [本机运营中心](http://127.0.0.1:47210/admin/)。普通玩家无需开通管理员。首次管理时在自己电脑上读取 `Deploy/.local/community/admin.secret.bootstrap`，在本机页面设置独立管理员和密码，绑定验证器。请勿分享初始化凭据、二维码或一次性验证码。

**保护数据**　`Deploy/.local` 包含数据库、凭据和日志。退出对局并正常停服后，再将此目录备份到私有位置。更新源码时保留原数据和密钥，不要把它们上传到 GitHub 或 QQ 群。移动端和其他电脑无法通过本机回环地址加入。本脚本只用于单机部署。跨设备需要自行配置可信的 HTTPS 大厅和客户端可达的对局节点，管理入口和数据库应保持私有。

## 排查与开发

| 现象 | 处理 |
| --- | --- |
| 双击提示缺少命令或不允许执行脚本 | 安装上表中的工具并重新打开终端。若下载文件被系统标记，先审核脚本，再按本机管理策略处理。 |
| 端口已占用 | 如果这个副本已启动，直接回 Unity。否则确认占用来源，不要结束未知进程。 |
| 下载失败或哈希不符 | 检查 npm、NuGet、Unity 包源与 PostgreSQL 下载站的连接。确认网络恢复后重试，保留校验。 |
| 登录失败 | 检查两个健康地址、连接设置和 `Deploy/.local/community` 下的日志。部分启动失败时先检查本副本状态，再运行 Stop.cmd。 |
| 找不到共享包或场景 | 在 Hub 中打开 `HongJing`。确认相邻的 `Shared/package.json` 存在，并在构建场景中按顺序启用 Starport、Tideworks。保持默认社区编译设置，勿启用 `TIDE_PUBLIC`。 |

修改地图、AI 和战斗规则从 [Shared/Runtime](Shared/Runtime) 开始。登录和战斗界面分别位于 [Starport](HongJing/Assets/Starport) 与 [Tide](HongJing/Assets/Tide)。[Server](Server) 包含账号、房间调度、对局判定和迁移文件。[AdminWeb](AdminWeb) 是管理后台。无需 Unity 或数据库即可运行下列模拟与回放检查。

~~~powershell
dotnet run -c Release --project Tests/Simulation -- smoke 900
~~~

如需自行构建，在 Unity 的 Build Profiles 中选择目标平台，安装对应模块，检查场景顺序和诊断数据设置，输出到工程目录外。移动端使用自己的应用标识与签名。尚未在干净的 Windows 电脑上完整验证本社区版的一键启动、Unity 导入和跨设备联机。

原创代码与文档按 [MIT](LICENSE) 发布，原创素材按 [CC BY 4.0](ASSETS.md) 发布。第三方资源保留原条款。欢迎通过 Issues 反馈可复现的问题，附上版本和脱敏后的报错即可。**玩家与开发者 QQ 群 336787216**。
