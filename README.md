# Airstrike & Fire Support Designators / 空袭与场外火力呼叫器

![Airstrike Caller preview](workshop_preview.png)

[Download the latest release](https://github.com/xsc20040301/phantom-brigade-airstrike-caller/releases/latest) · [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3765832330)

## 中文

为《Phantom Brigade》的背包槽加入六种火力支援呼叫器：

- 12 发机炮扫射
- 12 发线列导弹空袭
- 6 发广域导弹空袭
- 8 发高空导弹空袭
- 10 发宽线场外炮击
- 10 发密集场外炮击

操作方式：第一点确定打击中心，第二点确定进场方向。

这些装备目前仅供玩家部队使用，敌方单位不会装备；可作为稀有背包奖励获得，也可在解锁后制作。

### 安装

1. 从 [Releases](https://github.com/xsc20040301/phantom-brigade-airstrike-caller/releases) 下载 `AirstrikeCaller-0.5.9.zip`，不要下载 GitHub 自动生成的 Source code 压缩包。
2. 退出游戏并解压文件。
3. 将压缩包中的 `airstrike-caller` 文件夹复制到 `%LOCALAPPDATA%\PhantomBrigade\Mods`。
4. 确认最终路径为 `%LOCALAPPDATA%\PhantomBrigade\Mods\airstrike-caller\metadata.yaml`，再启动游戏。

当前版本针对 Phantom Brigade 2.2.2 制作。

## English

Adds six fire-support designators to Phantom Brigade's back equipment slot:

- 12-round cannon strafe
- 12-missile line strike
- 6-missile wide strike
- 8-missile high-altitude strike
- 10-round wide off-map barrage
- 10-round tight off-map barrage

Usage: the first point sets the strike center, and the second point sets the approach direction.

These items are currently exclusive to the player's brigade and are not equipped by enemies. They can appear as rare back-slot rewards and can be manufactured after unlocking them.

### Installation

1. Download `AirstrikeCaller-0.5.9.zip` from [Releases](https://github.com/xsc20040301/phantom-brigade-airstrike-caller/releases). Do not use GitHub's automatically generated Source code archives.
2. Exit the game and extract the archive.
3. Copy the enclosed `airstrike-caller` folder to `%LOCALAPPDATA%\PhantomBrigade\Mods`.
4. Confirm that `%LOCALAPPDATA%\PhantomBrigade\Mods\airstrike-caller\metadata.yaml` exists, then launch the game.

The current release targets Phantom Brigade 2.2.2.

## Source and building / 源码与构建

The repository keeps the mod configuration at its root and the C# library source in `source/`. Game assemblies are not redistributed.

本仓库在根目录保存模组配置，在 `source/` 保存 C# 运行库源码，不包含游戏程序集。

Building requires a .NET SDK and an installed copy of Phantom Brigade:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\source\build.ps1 `
  -ManagedPath "D:\path\to\Phantom Brigade\PhantomBrigade_Data\Managed"
```

The compiled library is written to `build/AirstrikeCaller.dll`.

## License

Original source code and original mod content in this repository are released under the [MIT License](LICENSE). Phantom Brigade, its trademarks, and its game assets belong to their respective owners and are not covered by this license. See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

本仓库的原创源码与原创模组内容采用 [MIT 许可证](LICENSE)。Phantom Brigade、相关商标及游戏素材归其各自权利人所有，不属于本许可证授权范围。详见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。

