<div align="center">

<img src="tools/glupy-gm-tools/src-tauri/icons/icon.png" alt="GlupyPS" width="160" />

# GlupyPS

**PC 版 BrownDust II 私有服务器与 GlupyPS GM Tools**

[![Release](https://img.shields.io/github/v/release/jhon1466/glupy-ps?style=for-the-badge&label=release&color=d99b26)](https://github.com/jhon1466/glupy-ps/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/jhon1466/glupy-ps/total?style=for-the-badge&color=52525b)](https://github.com/jhon1466/glupy-ps/releases)
[![Last commit](https://img.shields.io/github/last-commit/jhon1466/glupy-ps?style=for-the-badge&color=a3a3a3)](https://github.com/jhon1466/glupy-ps/commits)

![.NET](https://img.shields.io/badge/.NET-8.0-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)
![C#](https://img.shields.io/badge/C%23-server-239120?style=for-the-badge)
![SQLite](https://img.shields.io/badge/SQLite-database-003B57?style=for-the-badge&logo=sqlite&logoColor=white)
![Rust](https://img.shields.io/badge/Rust-GM%20Tools-B7410E?style=for-the-badge&logo=rust&logoColor=white)
![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?style=for-the-badge)

<a href="https://discord.com/invite/sfPVdxpv98"><img src="https://img.shields.io/badge/%E5%8A%A0%E5%85%A5%20Discord-5865F2?style=for-the-badge&logo=discord&logoColor=white" alt="加入 Discord" /></a>
<a href="https://ko-fi.com/jhon1466"><img src="https://img.shields.io/badge/%E5%9C%A8%20Ko--fi%20%E6%94%AF%E6%8C%81%E6%88%91-FF5E5B?style=for-the-badge&logo=ko-fi&logoColor=white" alt="在 Ko-fi 支持我" /></a>

[Español](README.md) · [English](README.en.md) · **中文** · [日本語](README.ja.md)

</div>

> **GlupyPS 免费且非商业。** 如果有人向你出售，那就是诈骗。唯一官方下载渠道是本仓库。本项目为非营利项目，用于学习和保存。与 Neowiz 或 Gamfs 无关，**不包含任何游戏文件**：你需要自己安装官方 BrownDust II 客户端。

用于 **BrownDust II** PC 客户端 **2.40.16** 的私有服务器，使用 C#（.NET 8）和 SQLite 编写；附带 **GlupyPS GM Tools**，这是一个基于 Tauri + Rust + SolidJS 的桌面程序，用于编译、安装、更新和管理服务器。项目面向本地单人使用，多人功能会在本地用服务器中的账号和数据模拟。

---

## 推荐方式：GlupyPS GM Tools

**无需安装 .NET 或编译器。** 如果缺少 .NET 8 SDK，GM Tools 会下载一份私有副本，从源码编译服务器并安装到 `%LOCALAPPDATA%\GlupyPS\server`。它还会检查 GitHub 上的新提交，并提供更新和重新编译。

1. 从 [Releases](https://github.com/jhon1466/glupy-ps/releases) 下载 `glupy-gm-tools.exe`，并**以管理员身份运行**。
2. 在 **激活器与服务器** 中，首次点击 **编译服务器**（可能需要几分钟）。
3. 点击 **激活（hosts + 证书）**。
4. 手动点击 **启动 GlupyPS.Server** 启动服务器。打开 GM Tools 时不会自动启动。
5. 点击 **开始游戏** 打开客户端；如果自己打开客户端，在游戏中选择 **Sign in with E-mail**，首次可使用任意邮箱和 6 位 PIN。

第一次编译还会把 `server/` 中已有安装的数据（`game.db`、`design_dbs`、`cache`、`site.pfx`、`keys` 等）迁移到 AppData，因此不会丢失进度。

GM Tools 会在打开时以及之后每 10 分钟检查 `https://github.com/jhon1466/glupy-ps`。如果仓库还没有提交，界面会提示而不会报错；有提交后会出现 **更新并编译**。

### 管理员账号

GM Tools 的初始账号为：

- **用户名：** `admin`
- **密码：** `admin1234`

用该账号登录 **GM 会话**。可以在 **账号与货币 → GM 账号** 中修改密码或创建更多管理员账号。管理员账号与游戏内的玩家账号相互独立。

如果数据库是全新的且没有任何管理员，服务器启动时会自动创建 `admin` / `admin1234` 账号。

---

## GlupyPS GM Tools

| 栏目 | 功能 |
|---|---|
| **激活器与服务器** | 启用或恢复 hosts 与证书、编译和更新服务器、启动或停止服务器、显示控制台，并通过 **开始游戏** 启动 BrownDust II |
| **概览** | 服务器状态、玩家、活动、数据版本以及 `game.db` 备份 |
| **账号与货币** | `game.db` 中的玩家、货币、资源、背包以及 GM 管理员账号 |
| **角色** | 添加、删除角色并修改等级、HP 和天赋 |
| **服装与皮肤** | 添加或删除服装，启用 prestige 或特殊皮肤 |
| **操作与邮件** | 快捷操作、MaxAccount、奖励邮件和物品搜索 |
| **活动与抽卡** | 安排活动、抽卡卡池和怪物狩猎赛季 |
| **任务** | 查看和修改每个 pack 的剧情进度 |

支持**西班牙语、英语、日语和中文**。

---

## 服务器

- 本地登录，模拟 Neon 账号 API（邮箱与 PIN）。
- **2.40.16** 客户端的协议与设计数据。
- 玩家进度保存在 SQLite（`game.db`）中；设计表使用 protobuf。
- 角色、服装、装备、背包、抽卡、商店、邮件、任务、活动和怪物狩猎。
- 公会、PvP、斗技场、Total War、咖啡厅、Life、钓鱼和迷你游戏；多人功能在本地模拟。
- GM API `/api/glupy`。
- **自包含（self-contained）** 服务器：编译完成后运行不需要安装 .NET。
- 通过 GM Tools 编译并从 GitHub 检测更新。

### 数据与存档

- 当前使用的服务器位于 `%LOCALAPPDATA%\GlupyPS\server`。
- 存档位于 `%LOCALAPPDATA%\GlupyPS\server\game.db`。
- GM Tools 可以把 `game.db` 备份到 `%LOCALAPPDATA%\GlupyPS\server\backups`。
- 仓库不包含 `game.db`、`design_dbs`、`cache`、证书或密钥：这些是本地迁移或生成的运行数据。
- 若要从客户端的 `common-dbdata.bin` 包重建设计数据库：

  ```powershell
  python tools/rebuild_design_dbs.py "path\to\common-dbdata.bin" "%LOCALAPPDATA%\GlupyPS\server\design_dbs"
  ```

  该脚本需要 Python 和 `cryptography` 包。

---

## 状态

### 已实现

- [x] 登录、本地账号以及 Neon 认证模拟。
- [x] 2.40.16 客户端协议与数据加载。
- [x] 使用 SQLite 保存玩家进度，并自动迁移数据表。
- [x] 角色、服装、装备、背包、抽卡、商店、邮件、任务和活动。
- [x] 怪物狩猎、公会、PvP、斗技场、Total War、咖啡厅、Life、钓鱼和迷你游戏。
- [x] GM Tools 的编译、GitHub 更新、控制台和玩家管理工具。
- [x] 安装到 AppData，并迁移旧安装的数据。
- [x] GM Tools 支持西班牙语、英语、日语和中文。

### 开发中

- [ ] 对 2.40.16 客户端的所有模式和活动进行全面测试。

---

## 手动编译

仅开发时需要。

| 要求 | 说明 |
|---|---|
| 系统 | Windows 10/11 x64 |
| [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) | 服务器 |
| [Node.js](https://nodejs.org) 20+ 与 [Rust](https://rustup.rs) | GM Tools |
| 游戏数据 | `game.db`、`design_dbs` 等本地服务器数据 |

```powershell
# 服务器
dotnet publish src/GlupyPS.Server/GlupyPS.Server.csproj -c Release -r win-x64 --self-contained true

# GM Tools
cd tools/glupy-gm-tools
npm install
npm run tauri:build
```

### 结构

| 路径 | 内容 |
|---|---|
| `src/GlupyPS.Server` | ASP.NET Core 服务器、协议、设计数据与 GM API |
| `tools/glupy-gm-tools` | GlupyPS GM Tools（Tauri v2 + Astro + SolidJS） |
| `tools/rebuild_design_dbs.py` | 从 `common-dbdata.bin` 解密并重建 `design_dbs` |
| `tools/endpoint-tests` | 接口测试与工具 |
| `server` | 基础配置；运行数据会安装到 AppData |

---

## 声明

GlupyPS 是用于本地使用、测试和研究的个人项目。与 Neowiz 或 Gamfs 无关，也不分发客户端或游戏文件。BrownDust II 及其资源的权利归各自所有者所有。

---

## 许可证

GlupyPS 以 **PolyForm Noncommercial License 1.0.0** 发布（见 [`LICENSE`](LICENSE)）。

允许个人使用、研究、爱好者项目以及任何其他非商业用途。**任何商业用途**（出售软件、将其打包进付费产品，或作为付费服务的一部分运行）需要获得作者的书面许可。
