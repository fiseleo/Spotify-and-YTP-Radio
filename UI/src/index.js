import React from "react";
import { bindValue, trigger, useValue } from "cs2/api";
import { Portal } from "cs2/ui";

const GROUP = "syr";
const payload$ = bindValue(GROUP, "payload", "{}");
const visible$ = bindValue(GROUP, "visible", false);
const EMPTY_DATA = Object.freeze({ ui: {}, track: {}, spotify: { playlists: [], devices: [] }, youtube: { presets: [] } });

function tr(ui, key, fallback) {
  const v = ui && ui[key];
  return typeof v === "string" && v.length > 0 ? v : fallback;
}

function safeTrigger(name, ...args) {
  try {
    trigger(GROUP, name, ...args);
    return true;
  } catch (_e) {
    return false;
  }
}

function safeParse(text) {
  try {
    return text && typeof text === "string" ? JSON.parse(text) : {};
  } catch (_e) {
    return {};
  }
}

function formatMs(ms) {
  const totalSec = Math.max(0, Math.floor((Number(ms) || 0) / 1000));
  const m = Math.floor(totalSec / 60);
  const s = totalSec % 60;
  return `${m}:${s < 10 ? "0" : ""}${s}`;
}

const styles = {
  shell: {
    position: "absolute",
    top: "50%",
    left: "50%",
    transform: "translate(-50%, -50%)",
    width: "520rem",
    height: "480rem",
    background: "linear-gradient(165deg, rgba(16,24,34,0.97), rgba(10,14,22,0.97))",
    border: "1rem solid rgba(110,165,205,0.45)",
    borderRadius: "14rem",
    boxShadow: "0 18rem 44rem rgba(0,0,0,0.62)",
    color: "#ecf4ff",
    pointerEvents: "auto",
    overflow: "hidden"
  },
  header: {
    display: "flex",
    alignItems: "center",
    justifyContent: "space-between",
    padding: "12rem 16rem",
    borderBottom: "1rem solid rgba(120,165,200,0.28)"
  },
  title: { fontSize: "16rem", fontWeight: 700 },
  meta: { fontSize: "10rem", color: "#9eb8d2" },
  tabs: { display: "flex", gap: "8rem", padding: "10rem 14rem" },
  tab: {
    border: "1rem solid rgba(120,160,196,0.45)",
    borderRadius: "8rem",
    background: "rgba(38,60,84,0.5)",
    color: "#dce9f8",
    padding: "5rem 12rem",
    fontSize: "12rem",
    cursor: "pointer"
  },
  tabActive: {
    border: "1rem solid rgba(145,200,240,0.9)",
    background: "rgba(62,108,154,0.7)",
    color: "#ffffff"
  },
  content: { height: "380rem", overflowY: "auto", padding: "4rem 14rem 14rem 14rem" },
  card: {
    background: "rgba(26,40,56,0.68)",
    border: "1rem solid rgba(110,150,185,0.34)",
    borderRadius: "10rem",
    padding: "10rem 12rem",
    marginBottom: "10rem"
  },
  row: { display: "flex", alignItems: "center", justifyContent: "space-between", gap: "8rem" },
  btn: {
    border: "1rem solid rgba(130,175,215,0.65)",
    borderRadius: "8rem",
    background: "rgba(56,96,136,0.65)",
    color: "#eff7ff",
    fontSize: "11rem",
    padding: "5rem 10rem",
    cursor: "pointer"
  },
  btnSpotify: {
    border: "1rem solid rgba(29,185,84,0.85)",
    background: "rgba(29,185,84,0.32)",
    color: "#d9ffea"
  },
  btnYouTube: {
    border: "1rem solid rgba(255,0,51,0.85)",
    background: "rgba(255,0,51,0.28)",
    color: "#ffe0e6"
  },
  muted: { fontSize: "11rem", color: "#9eb8d2" },
  pill: {
    borderRadius: "999rem",
    padding: "2rem 8rem",
    fontSize: "10rem",
    border: "1rem solid rgba(120,165,200,0.45)",
    background: "rgba(38,60,84,0.65)"
  }
};

function TabButton({ label, active, onClick }) {
  return React.createElement("button", { type: "button", style: active ? { ...styles.tab, ...styles.tabActive } : styles.tab, onClick }, label);
}

function NowPlayingTab({ data, ui }) {
  const track = data.track || {};
  const provider = data.provider || "none";
  const progressPct = Number(track.durationMs) > 0
    ? Math.min(100, Math.max(0, (Number(track.progressMs || 0) * 100) / Number(track.durationMs)))
    : 0;

  return React.createElement(
    React.Fragment,
    null,
    React.createElement(
      "div",
      { style: styles.card },
      React.createElement(
        "div",
        { style: { display: "flex", gap: "8rem", flexWrap: "wrap" } },
        React.createElement("button", {
          type: "button",
          style: { ...styles.btn, ...(provider === "spotify" ? styles.btnSpotify : null) },
          onClick: () => safeTrigger("selectProvider", "spotify")
        }, tr(ui, "provider_spotify", "Spotify")),
        React.createElement("button", {
          type: "button",
          style: { ...styles.btn, ...(provider === "youtubepremium" ? styles.btnYouTube : null) },
          onClick: () => safeTrigger("selectProvider", "ytp")
        }, tr(ui, "provider_ytp", "YT Premium")),
        React.createElement("button", {
          type: "button",
          style: styles.btn,
          onClick: () => safeTrigger("selectProvider", "off")
        }, tr(ui, "provider_off", "Off"))
      )
    ),
    React.createElement(
      "div",
      { style: styles.card },
      React.createElement(
        "div",
        { style: { display: "flex", gap: "12rem", alignItems: "center" } },
        track.artUrl
          ? React.createElement("img", { src: track.artUrl, alt: "art", style: { width: "74rem", height: "74rem", borderRadius: "8rem", border: "1rem solid rgba(255,255,255,0.2)" } })
          : React.createElement("div", {
              style: {
                width: "74rem",
                height: "74rem",
                borderRadius: "8rem",
                background: provider === "spotify" ? "rgba(29,185,84,0.25)" : provider === "youtubepremium" ? "rgba(255,0,51,0.25)" : "rgba(70,95,120,0.35)",
                display: "flex",
                alignItems: "center",
                justifyContent: "center",
                fontSize: "24rem",
                fontWeight: 700
              }
            }, provider === "spotify" ? "S" : provider === "youtubepremium" ? "Y" : "♪"),
        React.createElement(
          "div",
          { style: { flex: "1 1 auto", minWidth: 0 } },
          React.createElement("div", { style: { fontSize: "15rem", fontWeight: 700, whiteSpace: "nowrap", overflow: "hidden", textOverflow: "ellipsis" } }, track.title || tr(ui, "nothing_playing", "Nothing playing")),
          React.createElement("div", { style: { fontSize: "12rem", color: "#c2d8ef", marginTop: "3rem" } }, track.artist || tr(ui, "select_source_hint", "Pick Spotify or YouTube Premium.")),
          track.album ? React.createElement("div", { style: { ...styles.muted, marginTop: "2rem" } }, track.album) : null,
          track.source ? React.createElement("span", { style: { ...styles.pill, display: "inline-block", marginTop: "5rem" } }, track.source) : null
        )
      ),
      Number(track.durationMs) > 0
        ? React.createElement(
            "div",
            { style: { marginTop: "10rem" } },
            React.createElement("div", { style: { height: "5rem", borderRadius: "4rem", background: "rgba(255,255,255,0.14)", overflow: "hidden" } },
              React.createElement("div", { style: { width: `${progressPct}%`, height: "100%", background: provider === "spotify" ? "#1DB954" : "#FF0033" } })
            ),
            React.createElement("div", { style: { ...styles.row, marginTop: "3rem", fontSize: "10rem", color: "#9eb8d2" } },
              React.createElement("span", null, formatMs(track.progressMs)),
              React.createElement("span", null, formatMs(track.durationMs))
            )
          )
        : null,
      React.createElement(
        "div",
        { style: { display: "flex", gap: "8rem", marginTop: "12rem", flexWrap: "wrap", alignItems: "center" } },
        React.createElement("button", { type: "button", style: styles.btn, onClick: () => safeTrigger("prevTrack") }, tr(ui, "prev", "Prev")),
        React.createElement("button", { type: "button", style: styles.btn, onClick: () => safeTrigger("playPause") }, track.playing ? tr(ui, "pause", "Pause") : tr(ui, "play", "Play")),
        React.createElement("button", { type: "button", style: styles.btn, onClick: () => safeTrigger("nextTrack") }, tr(ui, "next", "Next")),
        React.createElement("button", { type: "button", style: styles.btn, onClick: () => safeTrigger("toggleMute") }, data.muted ? tr(ui, "unmute", "Unmute") : tr(ui, "mute", "Mute")),
        React.createElement("span", { style: { ...styles.muted, marginLeft: "auto" } }, `${tr(ui, "volume", "Volume")}: ${Number(data.volume || 0)}%`)
      ),
      React.createElement("input", {
        type: "range",
        min: 0,
        max: 100,
        step: 2,
        value: Number(data.volume || 0),
        onChange: (e) => safeTrigger("setVolume", Number(e.target.value || 0) / 100),
        style: { width: "100%", marginTop: "6rem" }
      })
    )
  );
}

function SpotifyTab({ data, ui }) {
  const sp = data.spotify || {};
  const playlists = Array.isArray(sp.playlists) ? sp.playlists : [];
  const devices = Array.isArray(sp.devices) ? sp.devices : [];

  return React.createElement(
    React.Fragment,
    null,
    React.createElement(
      "div",
      { style: styles.card },
      React.createElement("div", { style: styles.row },
        React.createElement("strong", null, "Spotify Web API (OAuth PKCE)"),
        React.createElement("span", { style: { ...styles.pill, ...(sp.authenticated ? styles.btnSpotify : null) } }, sp.authenticated ? "Connected" : (sp.localActive ? "Desktop App Active" : "Not Connected"))
      ),
      !sp.hasClientId && !sp.authenticated
        ? React.createElement("div", { style: { ...styles.muted, marginTop: "6rem" } }, tr(ui, "sp_client_id_hint", "Set Spotify Client ID in Options."))
        : null,
      sp.status ? React.createElement("div", { style: { fontSize: "10rem", color: "#ffe3a8", marginTop: "4rem" } }, sp.status) : null,
      React.createElement(
        "div",
        { style: { display: "flex", gap: "8rem", marginTop: "8rem", flexWrap: "wrap" } },
        sp.authenticated
          ? React.createElement("button", { type: "button", style: styles.btn, onClick: () => safeTrigger("refreshPlaylists") }, tr(ui, "sp_refresh", "Refresh Playlists"))
          : React.createElement("button", { type: "button", style: { ...styles.btn, ...styles.btnSpotify }, onClick: () => safeTrigger("spotifyLogin"), disabled: !!sp.loggingIn }, tr(ui, "sp_login", "Connect Spotify Web API")),
        sp.authenticated
          ? React.createElement("button", { type: "button", style: styles.btn, onClick: () => safeTrigger("spotifyLogout") }, tr(ui, "sp_logout", "Disconnect"))
          : null,
        React.createElement("button", { type: "button", style: styles.btn, onClick: () => safeTrigger("openExternalUrl", sp.defaultUri || "https://open.spotify.com/") }, tr(ui, "sp_open_default", "Open Default Playlist"))
      )
    ),
    devices.length > 0
      ? React.createElement(
          "div",
          { style: styles.card },
          React.createElement("div", { style: { fontWeight: 700, fontSize: "12rem", marginBottom: "6rem" } }, tr(ui, "sp_devices", "Playback Devices")),
          React.createElement(
            "div",
            { style: { display: "flex", gap: "6rem", flexWrap: "wrap" } },
            devices.map((d, i) =>
              React.createElement("button", {
                key: `dev-${i}`,
                type: "button",
                style: { ...styles.btn, ...(d.id === sp.selectedDeviceId ? styles.btnSpotify : null) },
                onClick: () => safeTrigger("selectSpotifyDevice", d.id)
              }, `${d.name || d.type}`)
            )
          )
        )
      : null,
    React.createElement(
      "div",
      { style: styles.card },
      React.createElement("div", { style: { fontWeight: 700, fontSize: "12rem", marginBottom: "6rem" } }, `${tr(ui, "sp_playlists", "Your Playlists")} (${playlists.length})`),
      playlists.length === 0
        ? React.createElement("div", { style: styles.muted }, tr(ui, "sp_no_playlists", "No playlists loaded yet."))
        : playlists.map((p, i) =>
            React.createElement(
              "div",
              { key: `pl-${i}`, style: { ...styles.row, padding: "5rem 0", borderBottom: "1rem solid rgba(255,255,255,0.08)" } },
              React.createElement("div", { style: { minWidth: 0 } },
                React.createElement("div", { style: { fontSize: "12rem", whiteSpace: "nowrap", overflow: "hidden", textOverflow: "ellipsis" } }, p.name || "Playlist"),
                React.createElement("div", { style: styles.muted }, `${Number(p.count || 0)} tracks`)
              ),
              React.createElement("button", { type: "button", style: { ...styles.btn, ...styles.btnSpotify }, onClick: () => safeTrigger("playSpotifyPlaylist", p.uri) }, tr(ui, "play", "Play"))
            )
          )
    )
  );
}

function YouTubeTab({ data, ui }) {
  const yt = data.youtube || {};
  const presets = Array.isArray(yt.presets) ? yt.presets : [];

  return React.createElement(
    React.Fragment,
    null,
    React.createElement(
      "div",
      { style: styles.card },
      React.createElement("div", { style: styles.row },
        React.createElement("strong", null, tr(ui, "yt_presets", "YouTube Premium Presets")),
        React.createElement("span", { style: { ...styles.pill, ...(yt.active ? styles.btnYouTube : null) } }, yt.active ? tr(ui, "yt_status_active", "Browser media detected") : "Idle")
      ),
      !yt.active ? React.createElement("div", { style: { ...styles.muted, marginTop: "6rem" } }, tr(ui, "yt_status_idle", "No active browser session.")) : null
    ),
    presets.map((p, i) =>
      React.createElement(
        "div",
        { key: `yt-${i}`, style: { ...styles.card, ...styles.row } },
        React.createElement("div", { style: { minWidth: 0 } },
          React.createElement("div", { style: { fontSize: "13rem", fontWeight: 600 } }, p.name || `Preset ${p.index}`),
          React.createElement("div", { style: { ...styles.muted, whiteSpace: "nowrap", overflow: "hidden", textOverflow: "ellipsis", maxWidth: "330rem" } }, p.url || "")
        ),
        React.createElement("button", { type: "button", style: { ...styles.btn, ...styles.btnYouTube }, onClick: () => safeTrigger("openYouTubePreset", Number(p.index || (i + 1))) }, tr(ui, "yt_switch_open", "Switch & Open"))
      )
    )
  );
}

function RadioPanel() {
  const visible = useValue(visible$);
  const payloadText = useValue(payload$);
  const [tab, setTab] = React.useState("now");
  const data = React.useMemo(() => (visible ? safeParse(payloadText) : EMPTY_DATA), [visible, payloadText]);
  const ui = data.ui || {};

  let content = React.createElement(NowPlayingTab, { data, ui });
  if (tab === "spotify") content = React.createElement(SpotifyTab, { data, ui });
  if (tab === "ytp") content = React.createElement(YouTubeTab, { data, ui });

  return React.createElement(
    Portal,
    null,
    React.createElement(
      "div",
      {
        style: {
          ...styles.shell,
          opacity: visible ? 1 : 0,
          visibility: visible ? "visible" : "hidden",
          pointerEvents: visible ? "auto" : "none"
        }
      },
      React.createElement(
        "div",
        { style: styles.header },
        React.createElement("div", null,
          React.createElement("div", { style: styles.title }, tr(ui, "title", "Spotify & YTP Radio")),
          React.createElement("div", { style: { ...styles.meta, color: data.extConnected ? "#8ef0b8" : "#ffe3a8" } }, data.extConnected ? tr(ui, "ext_ready", "ExtendedRadio connected") : tr(ui, "ext_missing", "ExtendedRadio (75862) not detected."))
        ),
        React.createElement("button", { type: "button", style: styles.btn, onClick: () => safeTrigger("toggleVisible") }, tr(ui, "close", "Close"))
      ),
      React.createElement(
        "div",
        { style: styles.tabs },
        React.createElement(TabButton, { label: tr(ui, "tab_now", "Now Playing"), active: tab === "now", onClick: () => setTab("now") }),
        React.createElement(TabButton, { label: tr(ui, "tab_spotify", "Spotify"), active: tab === "spotify", onClick: () => setTab("spotify") }),
        React.createElement(TabButton, { label: tr(ui, "tab_ytp", "YT Premium"), active: tab === "ytp", onClick: () => setTab("ytp") })
      ),
      data.toast ? React.createElement("div", { style: { padding: "0 14rem 6rem 14rem", fontSize: "11rem", color: "#ffe3a8" } }, data.toast) : null,
      React.createElement("div", { style: styles.content }, content)
    )
  );
}

function LauncherButton() {
  const visible = useValue(visible$);
  return React.createElement(
    Portal,
    null,
    React.createElement(
      "div",
      { style: { position: "absolute", top: "68rem", right: "86rem", pointerEvents: "auto", zIndex: 50 } },
      React.createElement(
        "button",
        {
          type: "button",
          onClick: () => safeTrigger("toggleVisible"),
          style: {
            border: "1rem solid rgba(110,210,160,0.8)",
            borderRadius: "10rem",
            background: visible ? "rgba(29,185,84,0.9)" : "rgba(28,54,48,0.9)",
            color: "#eef7ff",
            padding: "7rem 12rem",
            fontSize: "12rem",
            fontWeight: 700,
            cursor: "pointer",
            boxShadow: "0 6rem 16rem rgba(0,0,0,0.35)"
          }
        },
        "SYR"
      )
    )
  );
}

const register = (moduleRegistry) => {
  moduleRegistry.append("GameTopRight", LauncherButton);
  moduleRegistry.append("Game", RadioPanel);
};

export const hasCSS = false;
export default register;
