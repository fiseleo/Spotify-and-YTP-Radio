<p align="center">
  <img src="Properties/Thumbnail.png" alt="Spotify and YTP Radio" width="220" />
</p>

# Spotify-and-YTP-Radio (v1.0.0 · CS2 1.7)

- **Paradox Mods**: [Spotify and YTP Radio (ID: 174302)](https://mods.paradoxplaza.com/mods/174302/Windows)

一個以 **ExtendedRadio (`75862`)** 為前置的 **Cities: Skylines II 1.7** 模組，讓玩家直接選擇 **Spotify**（Web API OAuth 登入或桌面版）或 **YouTube Premium / YouTube Music** 作為遊戲內電台。

An **ExtendedRadio (`75862`)** add-on mod for **Cities: Skylines II 1.7** that lets you choose **Spotify** (Web API OAuth PKCE or Desktop App) or **YouTube Premium / YouTube Music** as your in-game radio station.

---

## 前置需求 / Requirements
- **Cities: Skylines II 1.7.***
- **ExtendedRadio**（Paradox Mods ID: [`75862`](https://mods.paradoxplaza.com/mods/75862/Windows)）
- Windows 10 / 11（Windows GSMTC 媒體控制與 WASAPI 應用程式音量同步）

---

## 功能亮點 / Features
- **ExtendedRadio 原生電台整合**：自動註冊 **Spotify & YT Premium** 電台網路，內含兩個頻道：
  - **Spotify Radio**（綠色圖示）
  - **YouTube Premium Radio**（紅色圖示）
  - 遊戲內電台的暫停／播放、上一首／下一首、音量與目前曲目標題會即時同步！
- **Spotify Web API（OAuth 2.0 PKCE）**：
  - 支援瀏覽歌單、選擇播放裝置、顯示專輯封面與播放進度條。
  - **免 API Key 也能用**：未設定 Client ID 時會自動退回控制本機 **Spotify 桌面版**。
- **YouTube Premium / YouTube Music**：
  - 自動控制瀏覽器（Edge / Chrome / Brave / Firefox / Opera / Vivaldi）媒體播放。
  - 內建 3 組自訂預設歌單，一鍵 **切換並開啟**。
- **獨立音量同步（WASAPI）**：遊戲電台音量拉桿會直接控制 Spotify 或瀏覽器音量，切回一般遊戲電台時自動還原。
- **遊戲內面板（`F9` 或右上角 `SYR` 按鈕）**：不與 `MS2` 按鈕重疊，支援 **繁體中文 (`zh-HANT`)** 與 **English (`en-US`)**。

---

## Spotify Web API 設定教學（選填）
1. 前往 [Spotify Developer Dashboard](https://developer.spotify.com/dashboard) 建立一個 App。
2. 在 **Redirect URIs** 加入：
   ```text
   http://127.0.0.1:27915/callback
   ```
3. 複製 **Client ID**，填入遊戲 **設定 → Spotify 與 YT Premium 電台 → Spotify Client ID**。
4. 進入遊戲按 **`F9`**（或右上角 **`SYR`**）→ **Spotify** 分頁 → 點擊 **登入 Spotify Web API**。

> 未設定 Client ID 時仍可直接使用 **Spotify 桌面版** 與 **YouTube Premium 瀏覽器控制**。

---

## 建置與測試 / Build & Test
```powershell
dotnet test tests\SpotifyAndYTPRadio.Tests\SpotifyAndYTPRadio.Tests.csproj -nologo
npm install --prefix UI
npm test --prefix UI
dotnet build SpotifyAndYTPRadio.csproj -c Release -nologo
```

### 發布至 Paradox Mods / Publish
建立新模組前，先確認 `Properties/PublishConfiguration.xml` 已包含 `<Dependency Id="75862" />`，再執行：
```powershell
dotnet publish SpotifyAndYTPRadio.csproj -c Release -p:PublishProfile=PublishNewMod -nologo
```
