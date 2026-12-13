# Positional Helper

给 FF14 近战用的身位可视化插件。绕当前目标画出三段扇形，告诉你自己站在哪。

![zones](https://img.shields.io/badge/zones-front%20%7C%20flank%20%7C%20rear-blue)

## 效果

- **侧面**（青）：`45° ~ 135°` 与 `225° ~ 315°`
- **背面**（橙）：`135° ~ 225°`
- **正面**（灰）：`±45°` 内，不需要身位

你当前所在的区域会自动加亮，目标上方还会显示「正面 / 侧面 / 背面」文字。

支持带身位要求的近战职业：**武僧、龙骑士、忍者、武士、钐镰客、蝰蛇剑士**（坦克与远程自动不显示）。

## 安装

在卫月（Dalamud）的「自定义插件仓库」里添加：

```
https://cdn.jsdelivr.net/gh/narcissu31/FFXIV-PositionalHelper@main/repo.json
```

如果这个地址加载不出来，换成：

```
https://raw.githubusercontent.com/narcissu31/FFXIV-PositionalHelper/main/repo.json
```

然后到插件列表搜 `Positional Helper` 安装即可。

## 使用

- 游戏内输入 `/posh` 打开设置
- 也可以点插件列表里的齿轮图标
- 设置项：启用开关、显示半径、填充不透明度、区域文字、分界线、是否只在近战职业显示

## 判定口径

角度按游戏客户端的 ±45° 扇形计算，与技能实际生效范围一致：

```
相对角 rel = atan2(player - target 的 X/Z) - target.Rotation，归一化到 [-π, π]

|rel| <= 45°              → 正面
|rel| >= 135°             → 背面
45° < |rel| < 135°        → 侧面（正值为右，负值为左）
```

## 构建

需要 .NET 10 SDK 与国服 XIVLauncherCN 的 Dalamud dev 目录（默认读 `%APPDATA%\XIVLauncherCN\addon\Hooks\dev\`）。

```bat
cd src\PositionalHelper
dotnet build -c Release
```

若 dev 目录不在默认位置，用 `-p:DalamudLibPath="D:\path\to\dev\"` 覆盖。

## 免责

第三方插件，使用风险自负。仅做屏幕绘制，不读游戏内存、不发送任何操作。

## License

MIT
