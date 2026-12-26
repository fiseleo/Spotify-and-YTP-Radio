# Spotify and YTP Radio

An **ExtendedRadio** add-on mod for **Cities: Skylines II 1.7** that lets you choose **Spotify** or **YouTube Premium / YouTube Music** as your in-game radio station.

### Features (v1.0.1)
- **ExtendedRadio Integration**: registers a custom **Spotify and YT Premium** radio network with two dedicated channels (**Spotify Radio** and **YouTube Premium Radio**), syncing play/pause, next, previous, volume, and live track titles directly with the in-game radio bar
- **Spotify Web API (OAuth 2.0 PKCE)**: optional Client ID login via `http://127.0.0.1:27915/callback` to browse your personal playlists, view album cover art, pick playback devices, and control playback remotely
- **Local Desktop and Browser Control (Zero Config)**: automatically controls the local **Spotify Desktop** app and **YouTube Premium / YouTube Music** browser tab via Windows Media Transport Controls (GSMTC) even without API keys
- **Per-App Volume Sync**: ties the in-game Radio volume slider directly to Spotify or your browser using Windows Core Audio (WASAPI) and restores original volume when you switch away
- **Preset Playlists and Auto-Launch**: save your default Spotify playlist URI and 3 YouTube Music presets to launch with one click
- **Compact In-Game HUD (`F9` or `SYR` button)**: Now Playing view with album art and progress bar, Spotify playlist browser, and YouTube Premium presets
- **Bilingual Localization**: English (`en-US`) and Traditional Chinese (`zh-HANT`)

### Requirements
- **ExtendedRadio** (Paradox Mods ID: `75862`)
