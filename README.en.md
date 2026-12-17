<div align="center">

<img src="tools/glupy-gm-tools/src-tauri/icons/icon.png" alt="GlupyPS" width="160" />

# GlupyPS

**Private BrownDust II server for PC with GlupyPS GM Tools**

[![Release](https://img.shields.io/github/v/release/jhon1466/glupy-ps?style=for-the-badge&label=release&color=d99b26)](https://github.com/jhon1466/glupy-ps/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/jhon1466/glupy-ps/total?style=for-the-badge&color=52525b)](https://github.com/jhon1466/glupy-ps/releases)
[![Last commit](https://img.shields.io/github/last-commit/jhon1466/glupy-ps?style=for-the-badge&color=a3a3a3)](https://github.com/jhon1466/glupy-ps/commits)

![.NET](https://img.shields.io/badge/.NET-8.0-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)
![C#](https://img.shields.io/badge/C%23-server-239120?style=for-the-badge)
![SQLite](https://img.shields.io/badge/SQLite-database-003B57?style=for-the-badge&logo=sqlite&logoColor=white)
![Rust](https://img.shields.io/badge/Rust-GM%20Tools-B7410E?style=for-the-badge&logo=rust&logoColor=white)
![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?style=for-the-badge)

<a href="https://discord.com/invite/sfPVdxpv98"><img src="https://img.shields.io/badge/Join%20Discord-5865F2?style=for-the-badge&logo=discord&logoColor=white" alt="Join Discord" /></a>
<a href="https://ko-fi.com/jhon1466"><img src="https://img.shields.io/badge/Support%20me%20on%20Ko--fi-FF5E5B?style=for-the-badge&logo=ko-fi&logoColor=white" alt="Support me on Ko-fi" /></a>

[Español](README.md) · **English** · [中文](README.zh.md) · [日本語](README.ja.md)

</div>

> **GlupyPS is free and noncommercial.** If someone sold it to you, you were scammed. The only official download is this repository. Nonprofit project made for educational and preservation purposes. It is not affiliated with Neowiz or Gamfs and **does not include any game files**: you need your own official BrownDust II client.

A private **BrownDust II** server for the PC client **2.40.16**, written in C# (.NET 8) with SQLite, plus **GlupyPS GM Tools**, a desktop app (Tauri + Rust + SolidJS) that builds, installs, updates and manages the server. It is designed for local, single-player use; multiplayer features are simulated locally with the server's accounts and data.

---

## Recommended: GlupyPS GM Tools

**No .NET installation or compiler is required.** If the .NET 8 SDK is missing, GM Tools downloads a private copy, builds the server from source and installs it into `%LOCALAPPDATA%\GlupyPS\server`. It also checks GitHub for new commits and offers to update and rebuild.

1. Download `glupy-gm-tools.exe` from [Releases](https://github.com/jhon1466/glupy-ps/releases) and run it **as administrator**.
2. In **Activator & Server**, click **Build server** the first time (it may take a few minutes).
3. Click **Activate (hosts + certificate)**.
4. Start the server manually with **Start GlupyPS.Server**. It does not start by itself when GM Tools opens.
5. Click **Play** to launch the client. If you launch it yourself, sign in to the game with **Sign in with E-mail**; the first time you can use any email and a 6-digit PIN.

The first build also migrates data from an existing installation in `server/` (`game.db`, `design_dbs`, `cache`, `site.pfx`, `keys`, etc.) into AppData, so your progress is preserved.

GM Tools checks `https://github.com/jhon1466/glupy-ps` when it opens and every 10 minutes. If the repository has no commits yet, the interface indicates that without an error; once there is one, **Update & build** becomes available.

### Administrator account

The initial GM Tools account is:

- **Username:** `admin`
- **Password:** `admin1234`

Use it to sign in to **GM Session**. You can change the password and create more administrator accounts from **Accounts & Currency → GM Accounts**. That account is independent of the game's player accounts.

If the database is new and has no administrator, the server automatically creates the `admin` / `admin1234` account on startup.

---

## GlupyPS GM Tools

| Section | What it does |
|---|---|
| **Activator & Server** | Activates or deactivates hosts and certificate, builds and updates the server, starts or stops it, shows the console and launches BrownDust II with **Play** |
| **Overview** | Server status, players, activity, data versions and `game.db` backup |
| **Accounts & Currency** | Players in `game.db`, currencies, resources, inventory and GM administrator accounts |
| **Characters** | Add, remove and edit character level, HP and talent |
| **Costumes & Skins** | Add or remove costumes and enable prestige or special skins |
| **Operations & Mail** | Quick actions, MaxAccount, reward mail and item search |
| **Events & Gacha** | Schedule events, gacha banners and monster hunt seasons |
| **Quests** | View and change story progress per pack |

Available in **Spanish, English, Japanese and Chinese**.

---

## Server

- Local sign-in with an emulation of the Neon accounts API (email and PIN).
- Protocol and design data for the **2.40.16** client.
- Player progress in SQLite (`game.db`); design tables in protobuf.
- Characters, costumes, equipment, inventory, gacha, shop, mail, quests, events and monster hunt.
- Guilds, PvP, colosseum, Total War, cafeteria, Life, fishing and minigames, with multiplayer features simulated locally.
- GM API `/api/glupy`.
- **Self-contained** server: once built it does not need .NET installed to run.
- Compilation and update detection from GitHub through GM Tools.

### Data and saves

- The active server lives in `%LOCALAPPDATA%\GlupyPS\server`.
- The save database is `%LOCALAPPDATA%\GlupyPS\server\game.db`.
- GM Tools can copy `game.db` into `%LOCALAPPDATA%\GlupyPS\server\backups`.
- The repository does not include `game.db`, `design_dbs`, `cache`, certificates or keys: these are local data that are migrated or generated on your machine.
- To rebuild the design databases from the client's `common-dbdata.bin` package:

  ```powershell
  python tools/rebuild_design_dbs.py "path\to\common-dbdata.bin" "%LOCALAPPDATA%\GlupyPS\server\design_dbs"
  ```

  The script requires Python and the `cryptography` package.

---

## Status

### Working

- [x] Login, local accounts and Neon authentication emulation.
- [x] 2.40.16 client protocol and data loading.
- [x] Player progress in SQLite with automatic table migration.
- [x] Characters, costumes, equipment, inventory, gacha, shop, mail, quests and events.
- [x] Monster hunt, guilds, PvP, colosseum, Total War, cafeteria, Life, fishing and minigames.
- [x] GM Tools with building, GitHub updates, console and player management tools.
- [x] Installation into AppData and migration of data from a previous installation.
- [x] GM Tools interface in Spanish, English, Japanese and Chinese.

### In development

- [ ] Exhaustive testing of every mode and event in the 2.40.16 client.

---

## Building manually

Only needed for development.

| Requirement | Details |
|---|---|
| System | Windows 10/11 x64 |
| [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) | server |
| [Node.js](https://nodejs.org) 20+ and [Rust](https://rustup.rs) | GM Tools |
| Game data | `game.db`, `design_dbs` and the rest of the local server data |

```powershell
# Server
dotnet publish src/GlupyPS.Server/GlupyPS.Server.csproj -c Release -r win-x64 --self-contained true

# GM Tools
cd tools/glupy-gm-tools
npm install
npm run tauri:build
```

### Layout

| Path | Contents |
|---|---|
| `src/GlupyPS.Server` | ASP.NET Core server, protocol, design data and GM API |
| `tools/glupy-gm-tools` | GlupyPS GM Tools (Tauri v2 + Astro + SolidJS) |
| `tools/rebuild_design_dbs.py` | Decrypts and rebuilds `design_dbs` from `common-dbdata.bin` |
| `tools/endpoint-tests` | Endpoint tests and utilities |
| `server` | Base configuration; runtime data is installed into AppData |

---

## Notice

GlupyPS is a personal project for local use, testing and research. It is not affiliated with Neowiz or Gamfs, and it does not distribute the client or game files. BrownDust II and its assets belong to their respective owners.

---

## License

GlupyPS is released under the **PolyForm Noncommercial License 1.0.0** (see [`LICENSE`](LICENSE)).

Personal use, research, hobby projects and any other noncommercial purpose are allowed. **Any commercial use** (selling the software, bundling it into a paid product or running it as part of a paid service) requires a written license from the author.
