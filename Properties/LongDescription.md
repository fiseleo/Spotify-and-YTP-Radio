# Spotify and YTP Radio

An **ExtendedRadio** add-on mod for **Cities: Skylines II 1.7** that lets you choose **Spotify** or **YouTube Premium / YouTube Music** as your in-game radio station.

### Features (v1.1.1)
- **Native In-Game Radio Panel Integration**: embeds directly inside CS2's Radio Panel (`StationDetail`) when selecting **Spotify and YT Premium**, with no floating buttons or popup windows
- **Live Album Cover Art**: extracts real album artwork from Windows GSMTC for both **Spotify Desktop** and **Chrome / Edge YouTube Premium** (160x160 JPEG cached per track, zero API key required)
- **Pure-ASCII Unicode Escaping**: prevents garbled CJK, Japanese, Korean, and emoji song titles on non-UTF-8 Windows locales
- **ExtendedRadio Integration**: registers a custom **Spotify and YT Premium** radio network with two dedicated channels (**Spotify Radio** and **YouTube Premium Radio**), syncing play/pause, next, previous, volume, and live track titles directly with the in-game radio bar
- **Spotify Web API (OAuth 2.0 PKCE)**: optional Client ID login via `http://127.0.0.1:27915/callback` to browse your personal playlists, pick playback devices, and control playback remotely
- **Local Desktop and Browser Control (Zero Config)**: automatically controls the local **Spotify Desktop** app and **YouTube Premium / YouTube Music** browser tab via Windows Media Transport Controls (GSMTC)
- **Per-App Volume Sync**: ties a custom Coherent-safe volume slider and the CS2 Radio slider directly to Spotify or your browser via Windows Core Audio (WASAPI)
- **Preset Playlists and Auto-Launch**: save your default Spotify playlist URI and 3 YouTube Music presets to launch with one click
- **Bilingual Localization**: English (`en-US`) and Traditional Chinese (`zh-HANT`)

### Requirements
- **ExtendedRadio** (Paradox Mods ID: `75862`)