> 🚀 **免费在线使用**：👉 **[德州扑克全下计算器（点击直接打开网页版）](https://planeboom.github.io/holdem-preflop-calc/)**

# ♠ 德州扑克全下计算器 (Texas Hold'em Pre-Flop All-In Calculator)

支持 **在线免费网页版（[planeboom.github.io/holdem-preflop-calc](https://planeboom.github.io/holdem-preflop-calc/)）** 与 **Windows 独立桌面版（`HoldemCalculator.exe`）** 的德州扑克翻前全下胜率计算器。

## ✨ 核心特性

- **100% 精确穷举**：遍历全部 $\binom{48}{5} = 1,712,304$ 种公共牌面（非蒙特卡洛估算），毫秒级返回精确胜率与平局率。
- **直观展示“几几开”**：同时给出精确比例（如 `8.2 : 1.8 开`）、中文牌桌俗称（如 `八二开`、`五五开跑马`）、胜率分布条与制胜牌型统计。
- **灵活输入**：
  - 点击 52 张四色扑克牌面直接选牌
  - 支持输入具体花色：`AsKh`、`10s9s`、`A♠K♥`、`黑桃A红桃K`
  - 支持牌型缩写：`AA`、`AKs`（同花）、`AKo`（杂色）、`QQ`、`JTs`、`72o`（自动通过花色同构归约计算全部有效组合精确均值）
- **完全免费、纯本地计算**：网页版通过浏览器 Web Worker 在本地运行，无需后端服务器；桌面版为 46 KB 单文件 `.exe`，无需安装任何运行环境。

## 🖥️ Windows 桌面版

直接下载仓库中的 `HoldemCalculator.exe` 双击运行即可，或运行 `build.bat` 重新编译。

## 📄 开源文件

- `index.html` / `poker-engine.js`：纯静态网页版与 Web Worker 精确计算引擎
- `PokerEngine.cs` / `MainForm.cs` / `Program.cs`：Windows 桌面版源码
- `HoldemCalculator.exe`：已编译好的 Windows 64 位独立可执行程序
