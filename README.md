# Remote Camera Fix - RDP and Sunshine · 1.5.1

<img src="cover.jpg" alt="Remote Camera Fix - RDP and Sunshine" width="360">

Restore middle-button camera rotation when playing over Windows Remote Desktop or streaming from a Windows PC with Sunshine and Moonlight.

### Start with Automatic
Hold the middle mouse button and drag. The mod detects RDP. For Sunshine it checks for a host process in the same Windows session and falls back to cursor movement when the game stops receiving mouse deltas. Working native input takes priority.

Options include sensitivity, recentering, hiding the pointer during rotation, restoring its starting position and an optional F8 shortcut. Force compatibility mode for other remote tools or choose original input. Settings last for the current session.

### First Person Camera v2 (optional)
Both cameras default to the classic middle-button speed (0.025 axis units per pixel). Enable Fast rotation for v1.5 speed (0.1 units per pixel). The sensitivity slider applies to either speed.

With FPS2's default controls, move the mouse to look around while the pointer is hidden. Hold Left Ctrl to show the pointer. The middle button resets the view. FPS2 retains its own sensitivity, axis inversion and zoom. Remote Camera Fix applies its sensitivity multiplier to remote movement before FPS2 processes it. The FPS2 input hooks were tested offline with FPSCamera 2.2.0.2271.

Windows only. Uses local Windows cursor and session APIs. No network service. Sunshine detection has been tested with simulated input. Real streaming setups may vary.

Cities: Skylines 1 · English and Simplified Chinese · Enable in Content Manager and restart. Use one copy only.
Requires [Harmony](https://steamcommunity.com/sharedfiles/filedetails/?id=2040656402).
[Source code on GitHub](https://github.com/xxxxxdfg/CS1-RemoteCamera)

---
## 简体中文
通过 Windows 远程桌面或 Sunshine 与 Moonlight 串流游玩时，如果按住中键拖动无法正常旋转镜头，可以使用本模组。

### 建议先用自动模式
按住中键并移动鼠标。模组自动识别 RDP，串流时检查同一 Windows 会话内是否运行 Sunshine。当游戏持续收不到鼠标位移时，才使用指针位置计算旋转。原生输入正常时优先保留。

设置包含灵敏度、自动回中、旋转时隐藏鼠标、松开后恢复指针位置和可选 F8 快捷键。其他远程工具可尝试强制兼容模式，也可以切回游戏原版输入。选项仅在本次游戏中生效。

### 第一人称相机 FPS2（可选）
普通中键和 FPS2 默认使用原有中键速度，每像素 0.025 个鼠标轴单位。勾选“快速旋转”可切换到 1.5 版速度，每像素 0.1 个单位。两档都能用倍率滑块微调。

按 FPS2 默认设置，光标隐藏时直接移动鼠标转头，按住左 Ctrl 显示光标，中键重置视角。远程旋转速度倍率会和 FPS2 自身的灵敏度叠加。反向设置和滚轮缩放仍由 FPS2 控制。已用 FPSCamera 2.2.0.2271 做离线兼容测试。

仅支持 Windows。使用本地 Windows 指针和会话接口，无需网络服务。Sunshine 识别已通过模拟输入测试，实际串流效果可能因环境而异。

适用于《都市：天际线》一代，界面跟随游戏语言显示英文或简体中文。在内容管理器启用后重启游戏。请勿同时安装多个版本。
需要订阅并启用 [Harmony](https://steamcommunity.com/sharedfiles/filedetails/?id=2040656402)。
[GitHub 源代码](https://github.com/xxxxxdfg/CS1-RemoteCamera)

## Build

Run the following in PowerShell on Windows with the .NET Framework 4 compiler. Point Managed at the unmodified game assemblies. Use the Harmony Workshop library and the CitiesHarmony.API helper from the CitiesHarmony.API package. The build writes the mod to `dist/`. Game assemblies and third-party binaries are excluded from this repository.

```powershell
.\build.ps1 -Managed "PATH_TO_GAME\Cities_Data\Managed" -Harmony "PATH_TO_HARMONY\CitiesHarmony.Harmony.dll" -HarmonyApi "PATH_TO_API\CitiesHarmony.API.dll"
```

`Check.cs` is an offline test entry point. Compile it as `CheckMono.exe` with the built mod and game references and use a separate game Mono fixture. Include matching copies of FPSCamera.dll and CSkyL.dll in the test directory. Do not put the test executable in a live Mods directory.
