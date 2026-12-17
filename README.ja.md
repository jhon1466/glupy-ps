<div align="center">

<img src="tools/glupy-gm-tools/src-tauri/icons/icon.png" alt="GlupyPS" width="160" />

# GlupyPS

**PC 版 BrownDust II 用プライベートサーバーと GlupyPS GM Tools**

[![Release](https://img.shields.io/github/v/release/jhon1466/glupy-ps?style=for-the-badge&label=release&color=d99b26)](https://github.com/jhon1466/glupy-ps/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/jhon1466/glupy-ps/total?style=for-the-badge&color=52525b)](https://github.com/jhon1466/glupy-ps/releases)
[![Last commit](https://img.shields.io/github/last-commit/jhon1466/glupy-ps?style=for-the-badge&color=a3a3a3)](https://github.com/jhon1466/glupy-ps/commits)

![.NET](https://img.shields.io/badge/.NET-8.0-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)
![C#](https://img.shields.io/badge/C%23-server-239120?style=for-the-badge)
![SQLite](https://img.shields.io/badge/SQLite-database-003B57?style=for-the-badge&logo=sqlite&logoColor=white)
![Rust](https://img.shields.io/badge/Rust-GM%20Tools-B7410E?style=for-the-badge&logo=rust&logoColor=white)
![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?style=for-the-badge)

<a href="https://discord.com/invite/sfPVdxpv98"><img src="https://img.shields.io/badge/Discord%20%E3%81%AB%E5%8F%82%E5%8A%A0-5865F2?style=for-the-badge&logo=discord&logoColor=white" alt="Discord に参加" /></a>
<a href="https://ko-fi.com/jhon1466"><img src="https://img.shields.io/badge/Ko--fi%20%E3%81%A7%E6%94%AF%E6%8F%B4-FF5E5B?style=for-the-badge&logo=ko-fi&logoColor=white" alt="Ko-fi で支援" /></a>

[Español](README.md) · [English](README.en.md) · [中文](README.zh.md) · **日本語**

</div>

> **GlupyPS は無料・非商用です。** 誰かから購入した場合は詐欺です。公式の配布先はこのリポジトリだけです。教育および保存を目的とした非営利プロジェクトです。Neowiz および Gamfs とは関係ありません。**ゲームファイルは含まれていません**。ご自身で公式の BrownDust II クライアントを用意してください。

**BrownDust II** の PC クライアント **2.40.16** 向けプライベートサーバーです。サーバーは C#（.NET 8）と SQLite で書かれています。**GlupyPS GM Tools** は Tauri + Rust + SolidJS 製のデスクトップアプリで、サーバーのビルド、インストール、更新、管理を行います。ローカルで 1 人が遊ぶための構成で、マルチプレイ機能はサーバー内のアカウントとデータを使ってローカルに模擬されます。

---

## 推奨: GlupyPS GM Tools

**.NET のインストールやコンパイラは不要です。** .NET 8 SDK が見つからない場合、GM Tools が専用のコピーをダウンロードし、ソースからサーバーをビルドして `%LOCALAPPDATA%\GlupyPS\server` にインストールします。GitHub の新しいコミットも確認し、更新と再ビルドを提示します。

1. [Releases](https://github.com/jhon1466/glupy-ps/releases) から `glupy-gm-tools.exe` をダウンロードし、**管理者として実行**します。
2. **アクティベーターとサーバー** で、初回は **サーバーをビルド** を押します（数分かかる場合があります）。
3. **有効化（hosts + 証明書）** を押します。
4. **GlupyPS.Server を開始** を押して、手動でサーバーを起動します。GM Tools を開いただけでは起動しません。
5. **プレイ** を押してクライアントを起動します。自分で起動する場合は、ゲーム内で **Sign in with E-mail** を選びます。初回は任意のメールアドレスと 6 桁の PIN で入れます。

初回のビルドでは、`server/` にある既存のインストール（`game.db`、`design_dbs`、`cache`、`site.pfx`、`keys` など）のデータも AppData に移行するため、進行データは失われません。

GM Tools は開いたときと 10 分ごとに `https://github.com/jhon1466/glupy-ps` を確認します。まだコミットがない場合はエラーにせず、その旨を表示します。コミットがあると **更新してビルド** が使えるようになります。

### 管理者アカウント

GM Tools の初期アカウントは次のとおりです。

- **ユーザー名:** `admin`
- **パスワード:** `admin1234`

このアカウントで **GM セッション** にログインします。パスワードの変更や、追加の管理者アカウントの作成は **Cuentas y Monedas → Cuentas GM**（アカウントと通貨 → GM アカウント）から行えます。ゲーム内のプレイヤーアカウントとは別のアカウントです。

データベースが新規で管理者が一人もいない場合、起動時にサーバーが自動で `admin` / `admin1234` アカウントを作成します。

---

## GlupyPS GM Tools

| セクション | できること |
|---|---|
| **アクティベーターとサーバー** | hosts と証明書の有効化・復元、サーバーのビルドと更新、起動と停止、コンソール表示、**プレイ** で BrownDust II を起動 |
| **概要** | サーバー状態、プレイヤー、アクティビティ、データバージョン、`game.db` のバックアップ |
| **アカウントと通貨** | `game.db` のプレイヤー、通貨、資源、インベントリ、GM 管理者アカウント |
| **キャラクター** | キャラクターの追加・削除、レベル、HP、才能の編集 |
| **衣装とスキン** | 衣装の追加・削除、プレステージおよび特別スキンの有効化 |
| **操作とメール** | クイック操作、MaxAccount、報酬メール、アイテム検索 |
| **イベントとガチャ** | イベント、ガチャバナー、モンスターハントのシーズン設定 |
| **クエスト** | パックごとのストーリー進行状況の確認と変更 |

**スペイン語、英語、日本語、中国語**に対応しています。

---

## サーバー

- Neon のアカウント API を模擬したローカルログイン（メールアドレスと PIN）。
- **2.40.16** クライアントのプロトコルとデザインデータ。
- SQLite の `game.db` にプレイヤーの進行を保存。デザインテーブルは protobuf。
- キャラクター、衣装、装備、インベントリ、ガチャ、ショップ、メール、クエスト、イベント、モンスターハント。
- ギルド、PvP、コロシアム、Total War、カフェテリア、Life、釣り、ミニゲーム。マルチプレイ機能はローカルで模擬。
- GM API `/api/glupy`。
- **自己完結型（self-contained）** のサーバー。ビルド後は実行に .NET のインストールを必要としません。
- GM Tools によるビルドと GitHub からの更新確認。

### データと保存先

- 使用中のサーバーは `%LOCALAPPDATA%\GlupyPS\server` にあります。
- セーブデータは `%LOCALAPPDATA%\GlupyPS\server\game.db` です。
- GM Tools は `game.db` を `%LOCALAPPDATA%\GlupyPS\server\backups` にバックアップできます。
- リポジトリには `game.db`、`design_dbs`、`cache`、証明書、鍵は含まれません。これらはローカルで移行または生成されるデータです。
- クライアントの `common-dbdata.bin` パッケージからデザインデータベースを再構築するには：

  ```powershell
  python tools/rebuild_design_dbs.py "path\to\common-dbdata.bin" "%LOCALAPPDATA%\GlupyPS\server\design_dbs"
  ```

  このスクリプトには Python と `cryptography` パッケージが必要です。

---

## 状態

### 動作する機能

- [x] ログイン、ローカルアカウント、Neon 認証の模擬。
- [x] 2.40.16 クライアントのプロトコルとデータ読み込み。
- [x] SQLite でのプレイヤー進行とテーブルの自動移行。
- [x] キャラクター、衣装、装備、インベントリ、ガチャ、ショップ、メール、クエスト、イベント。
- [x] モンスターハント、ギルド、PvP、コロシアム、Total War、カフェテリア、Life、釣り、ミニゲーム。
- [x] GM Tools によるビルド、GitHub 更新、コンソール、プレイヤー管理ツール。
- [x] AppData へのインストールと旧インストールからのデータ移行。
- [x] GM Tools のスペイン語・英語・日本語・中国語表示。

### 開発中

- [ ] 2.40.16 クライアントのすべてのモードとイベントの網羅的なテスト。

---

## 手動ビルド

開発時のみ必要です。

| 要件 | 内容 |
|---|---|
| OS | Windows 10/11 x64 |
| [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) | サーバー |
| [Node.js](https://nodejs.org) 20+ および [Rust](https://rustup.rs) | GM Tools |
| ゲームデータ | `game.db`、`design_dbs` などのローカルサーバーデータ |

```powershell
# サーバー
dotnet publish src/GlupyPS.Server/GlupyPS.Server.csproj -c Release -r win-x64 --self-contained true

# GM Tools
cd tools/glupy-gm-tools
npm install
npm run tauri:build
```

### 構成

| パス | 内容 |
|---|---|
| `src/GlupyPS.Server` | ASP.NET Core サーバー、プロトコル、デザインデータ、GM API |
| `tools/glupy-gm-tools` | GlupyPS GM Tools（Tauri v2 + Astro + SolidJS） |
| `tools/rebuild_design_dbs.py` | `common-dbdata.bin` から `design_dbs` を復号・再構築 |
| `tools/endpoint-tests` | エンドポイントのテストとユーティリティ |
| `server` | 基本設定。実行データは AppData にインストールされます |

---

## 注意

GlupyPS はローカル利用、テスト、調査のための個人プロジェクトです。Neowiz および Gamfs とは関係なく、クライアントやゲームファイルを配布しません。BrownDust II とそのリソースの権利は各権利者に帰属します。

---

## ライセンス

GlupyPS は **PolyForm Noncommercial License 1.0.0** の下で公開されています（[`LICENSE`](LICENSE) を参照）。

個人利用、研究、ホビープロジェクト、その他あらゆる非商用目的が許可されています。**商用利用**（ソフトウェアの販売、有料製品への組み込み、有料サービスでの利用など）には、作者からの書面によるライセンスが必要です。
