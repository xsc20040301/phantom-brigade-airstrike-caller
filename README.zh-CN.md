# 空袭与场外火力呼叫器

![封面](workshop_preview.png)

[English](README.md) · [下载](https://github.com/xsc20040301/phantom-brigade-airstrike-caller/releases/latest) · [Steam 创意工坊](https://steamcommunity.com/sharedfiles/filedetails/?id=3765832330)

## 简介

为《Phantom Brigade》的背包槽加入六种火力支援呼叫器：

- 12 发机炮扫射
- 12 发线列导弹空袭
- 6 发广域导弹空袭
- 8 发高空导弹空袭
- 10 发宽线场外炮击
- 10 发密集场外炮击

第一点确定打击中心，第二点确定进场方向。

呼叫器目前仅供玩家使用，可作为稀有背包奖励获得，也可在解锁后制作。

兼容 Phantom Brigade 2.2.2。

## 安装

下载最新 Release，将 `airstrike-caller` 解压到 `%LOCALAPPDATA%\PhantomBrigade\Mods`。

## 构建

需要 .NET SDK，以及已安装游戏的托管程序集：

```powershell
powershell -ExecutionPolicy Bypass -File .\source\build.ps1 -ManagedPath "<游戏目录>\PhantomBrigade_Data\Managed"
```

输出：`build/AirstrikeCaller.dll`

## 许可证

[MIT](LICENSE)
