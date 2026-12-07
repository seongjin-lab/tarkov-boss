# Tarkov Boss Monitor

[한국어](README.ko.md) · [English](README.en.md) · **简体中文**

用于确认《逃离塔科夫》官方 PvE 在本机运行的战局中首领刷新的 Windows x64 应用。

## 适用场景

- **立交桥刷 Killa**：确认 Killa 是否计划刷新以及是否已实际激活；确认刷新后，可根据初始区域缩小搜索范围。
- **夜间工厂刷邪教徒**：如果邪教祭司未刷新，可以避免反复搜索整张地图。

`计划刷新`表示游戏日志已选择该首领进行生成，`已确认刷新`表示检测到了首领的实际激活记录。初始区域和坐标并非当前位置。

## 主要功能

- 从战局日志中自动检测当前地图
- 等待下一场战局时，如果 Windows 已启用动画效果，监控状态圆点会闪烁，雷达图标内的扫描线会旋转。
- 在顶部切换深色、浅色和跟随系统主题。默认跟随 Windows 应用模式，卡片以像素画区分角色。
- 显示游荡者和掠夺者的实际激活数、推测存活数与确认死亡数
- 显示普通 Scav 的推测存活数、确认死亡数和首次激活时间，持续监测追加刷新；实验室不显示
- 万圣节活动期间监控普通感染者（`infectedScreamer`），显示与 Scav 相同的统计信息；实验室不显示
- 在首领下方的活动区为普通感染者和感染版塔吉拉分别显示万圣节主题卡片，并显示感染版塔吉拉的刷新概率、刷新判定及实际激活后的存活/死亡统计
- 在一张 AI PMC 卡片中显示 BEAR 和 USEC 的推测存活总人数与确认死亡总人数
- 将 `Impossible` 难度 AI PMC 计入推测存活总人数，有存活时突出显示人数，人数为 0 时使用小字显示
- 检测到首领死亡时显示死亡坐标；多个首领个体分别显示
- 为每张地图选择要监控的首领
- 根据日志信号持续推测森林 BTR 当前停靠点和行驶区间
- 支持在游戏运行时安装
- 通过 Windows 计划任务安全清理旧游戏日志

## 下载

[下载最新版本](https://github.com/seongjin-lab/tarkov-boss/releases/latest)

安装文件未进行代码签名，Windows SmartScreen 可能显示警告。

安装程序和应用的 **设置 → 游戏连接** 会自动查找 BSG Launcher 版和 Steam 版的安装路径。如果 Steam 版游戏的可执行文件位于 `build` 子文件夹中，则会找到该文件夹。如果同时安装了两个版本，请从列表中选择要监控的文件夹。

## 界面

<img src="./screenshot_2.zh-CN.png" alt="Tarkov Boss Monitor 首领、活动与 AI 监控界面" width="600">

## 启动器修复警告

为了获取详细的 AI 刷新日志，Tarkov Boss Monitor 会修改 `Logging.config` 中的 `aiData` 日志级别。因此，BSG Launcher 可能会将此文件识别为已修改，并显示**需要修复游戏文件**的警告。

如果出现该警告，请先让启动器完成修复。修复、游戏更新或文件完整性检查重置日志设置后，请按照监视器中的 **请启用 AI 详细日志** 提示操作。完全退出塔科夫，在监视器中选择 **设置 → 自动应用日志设置**，应用完成后重新启动塔科夫。

## 监视器渲染错误

监视器使用软件渲染，以减少与游戏同时运行时出现的画面卡死。如果监视器因渲染错误退出，错误日志将保存到 `%LOCALAPPDATA%\TarkovBossMonitor\render-error.txt`。

## 卸载

请先完全退出《逃离塔科夫》，然后从开始菜单运行 **卸载 Tarkov Boss Monitor**，或在 **Windows 设置 → 应用 → 已安装的应用** 中卸载 Tarkov Boss Monitor。

卸载程序会删除日志清理计划任务，并将本程序修改过的 `Logging.config` 日志级别自动恢复为安装前的值。如果游戏仍在运行，或安装后日志配置已被更改，为确保安全将跳过自动恢复，并在卸载结果中显示备份位置。

## 支持范围

- 支持：在本机运行并记录详细 AI 日志的官方 PvE 战局
- 不支持：PvP、在线 PvE，以及不支持本地运行的地图
- Streets of Tarkov（塔科夫街区）等无法在本地游玩的地图不受支持
- 不保证首领当前位置和生存状态；森林 BTR 位置是根据发车准备信号和路线时间推测的结果
- Scav 统计基于 `assault` 的实际激活记录；普通感染者统计仅包括 `infectedScreamer`，感染版塔吉拉（`infectedTagilla`）单独统计，感染版 Scav 或 PMC 不在统计范围内
- PMC 难度按日志中的实际生成信息与角色档案关联；无法可靠识别难度的个体不计入 `impossible` 数量，因此显示值可能偏低

## 从源代码构建

需要 Windows 10 或更高版本、.NET 8 SDK 和 Inno Setup 6。

```powershell
.\build.ps1
```

安装文件将生成在 `outputs/installer` 中。

运行 `.\test.ps1` 即可执行回归测试，无需安装游戏。测试数据说明及原始日志存档的验证方法见[测试指南](tests/README.md)。

## 参与贡献

提交 PR 前，请阅读[贡献指南与编码规范](CONTRIBUTING.md)（韩文）。AI 编程工具的说明位于 [AGENTS.md](AGENTS.md) 和 [CLAUDE.md](CLAUDE.md)。

## 请开发者喝杯咖啡

[请开发者喝杯咖啡](https://buymeacoffee.com/wjdtjdwls9p)

## 许可证

本项目采用 [MIT 许可证](LICENSE)。

本工具为非官方工具，与 Battlestate Games 或 Escape from Tarkov 无关。
