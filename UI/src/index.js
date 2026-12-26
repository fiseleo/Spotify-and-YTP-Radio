import React from "react";
import { bindValue, trigger, useValue } from "cs2/api";
import { radio } from "cs2/bindings";
import { getModule } from "cs2/modding";
import { Scrollable } from "cs2/ui";

const GROUP = "syr";
const payload$ = bindValue(GROUP, "payload", "{}");
const artUrl$ = bindValue(GROUP, "artUrl", "");
const STATION_DETAIL_MODULE = "game-ui/game/components/radio/radio-panel/station-detail/station-detail.tsx";
let cachedStationDetailClass = null;

function getStationDetailClass() {
  if (cachedStationDetailClass !== null) return cachedStationDetailClass;
  try {
    const classes = getModule(
      "game-ui/game/components/radio/radio-panel/station-detail/station-detail.module.scss",
      "classes"
    );
    cachedStationDetailClass = (classes && classes.stationDetail) || "";
  } catch (_e) {
    cachedStationDetailClass = "";
  }
  return cachedStationDetailClass;
}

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
  panel: {
    width: "385rem",
    height: "100%",
    display: "flex",
    flexDirection: "column",
    padding: "12rem 14rem",
    boxSizing: "border-box",
    color: "#ecf4ff",
    background: "linear-gradient(180deg, rgba(20,28,38,0.92), rgba(14,19,28,0.95))",
    overflow: "hidden"
  },
  header: {
    display: "flex",
    alignItems: "center",
    justifyContent: "space-between",
    marginBottom: "8rem",
    flexShrink: 0
  },
  headerTitle: {
    fontSize: "14rem",
    fontWeight: 700,
    color: "#f4f8ff",
    whiteSpace: "nowrap",
    overflow: "hidden",
    textOverflow: "ellipsis"
  },
  statusDot: {
    width: "8rem",
    height: "8rem",
    borderRadius: "999rem",
    marginRight: "6rem",
    flexShrink: 0
  },
  tabs: {
    display: "flex",
    gap: "6rem",
    marginBottom: "10rem",
    flexShrink: 0
  },
  tab: {
    border: "1rem solid rgba(130,175,215,0.4)",
    borderRadius: "7rem",
    background: "rgba(38,56,78,0.55)",
    color: "#d4e4f7",
    padding: "4rem 10rem",
    fontSize: "11rem",
    cursor: "pointer"
  },
  tabActive: {
    border: "1rem solid rgba(145,205,250,0.9)",
    background: "rgba(62,112,162,0.78)",
    color: "#ffffff",
    fontWeight: 700
  },
  scrollArea: {
    flex: "1 1 auto",
    minHeight: 0,
    overflowY: "auto"
  },
  card: {
    background: "rgba(28,42,58,0.72)",
    border: "1rem solid rgba(110,150,185,0.32)",
    borderRadius: "10rem",
    padding: "10rem",
    marginBottom: "8rem"
  },
  row: {
    display: "flex",
    alignItems: "center",
    justifyContent: "space-between",
    gap: "8rem"
  },
  btn: {
    border: "1rem solid rgba(130,175,215,0.6)",
    borderRadius: "7rem",
    background: "rgba(52,88,124,0.7)",
    color: "#eff7ff",
    fontSize: "11rem",
    padding: "4rem 9rem",
    cursor: "pointer"
  },
  btnSmall: {
    border: "1rem solid rgba(130,175,215,0.55)",
    borderRadius: "6rem",
    background: "rgba(44,74,104,0.75)",
    color: "#eff7ff",
    fontSize: "11rem",
    fontWeight: 700,
    padding: "2rem 8rem",
    cursor: "pointer",
    minWidth: "24rem",
    textAlign: "center"
  },
  btnSpotify: {
    border: "1rem solid rgba(29,185,84,0.88)",
    background: "rgba(29,185,84,0.32)",
    color: "#dbffea"
  },
  btnYouTube: {
    border: "1rem solid rgba(255,0,51,0.88)",
    background: "rgba(255,0,51,0.28)",
    color: "#ffe1e7"
  },
  muted: {
    fontSize: "10rem",
    color: "#9eb8d2"
  },
  pill: {
    borderRadius: "999rem",
    padding: "2rem 7rem",
    fontSize: "9rem",
    border: "1rem solid rgba(120,165,200,0.45)",
    background: "rgba(38,60,84,0.7)",
    color: "#d4e6f8"
  },
  cover: {
    width: "116rem",
    height: "116rem",
    borderRadius: "10rem",
    border: "1rem solid rgba(255,255,255,0.22)",
    boxShadow: "0 8rem 20rem rgba(0,0,0,0.45)",
    flexShrink: 0,
    objectFit: "cover"
  },
  coverFallback: {
    width: "116rem",
    height: "116rem",
    borderRadius: "10rem",
    border: "1rem solid rgba(255,255,255,0.16)",
    display: "flex",
    alignItems: "center",
    justifyContent: "center",
    fontSize: "38rem",
    fontWeight: 700,
    flexShrink: 0
  }
};

function TabButton({ label, active, onClick }) {
  return React.createElement(
    "button",
    {
      type: "button",
      style: active ? { ...styles.tab, ...styles.tabActive } : styles.tab,
      onClick
    },
    label
  );
}

const VOLUME_SEGMENTS = [5, 10, 15, 20, 25, 30, 35, 40, 45, 50, 55, 60, 65, 70, 75, 80, 85, 90, 95, 100];

function VolumeBar({ volume, muted, accent, ui }) {
  const pct = Math.max(0, Math.min(100, Number(volume) || 0));
  const setPct = (nextPct) => {
    const clamped = Math.max(0, Math.min(100, Math.round(nextPct)));
    safeTrigger("setVolume", clamped / 100);
  };

  return React.createElement(
    "div",
    { style: { marginTop: "10rem" } },
    React.createElement(
      "div",
      { style: { ...styles.row, marginBottom: "5rem" } },
      React.createElement("span", { style: styles.muted }, tr(ui, "volume", "Volume")),
      React.createElement("span", { style: { fontSize: "10rem", fontWeight: 700, color: muted ? "#ff9eab" : "#d9ecff" } }, muted ? tr(ui, "mute", "Mute") : `${pct}%`)
    ),
    React.createElement(
      "div",
      { style: { display: "flex", alignItems: "center", gap: "6rem" } },
      React.createElement("button", { type: "button", style: styles.btnSmall, onClick: () => setPct(pct - 5) }, "-"),
      React.createElement(
        "div",
        {
          style: {
            flex: "1 1 auto",
            height: "14rem",
            borderRadius: "999rem",
            background: "rgba(255,255,255,0.12)",
            border: "1rem solid rgba(255,255,255,0.18)",
            overflow: "hidden",
            display: "flex"
          }
        },
        VOLUME_SEGMENTS.map((step) =>
          React.createElement("div", {
            key: `vol-${step}`,
            onClick: () => setPct(step),
            style: {
              flex: "1 1 0%",
              height: "100%",
              cursor: "pointer",
              background: !muted && pct >= step ? accent : "transparent"
            }
          })
        )
      ),
      React.createElement("button", { type: "button", style: styles.btnSmall, onClick: () => setPct(pct + 5) }, "+")
    )
  );
}

function NowPlayingTab({ data, ui, artUrl }) {
  const track = data.track || {};
  const provider = data.provider || "none";
  const accent = provider === "spotify" ? "#1DB954" : provider === "youtubepremium" ? "#FF2B4F" : "#5ca4e6";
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
        { style: { display: "flex", gap: "6rem", flexWrap: "wrap" } },
        React.createElement(
          "button",
          {
            type: "button",
            style: { ...styles.btn, ...(provider === "spotify" ? styles.btnSpotify : null) },
            onClick: () => safeTrigger("selectProvider", "spotify")
          },
          tr(ui, "provider_spotify", "Spotify")
        ),
        React.createElement(
          "button",
          {
            type: "button",
            style: { ...styles.btn, ...(provider === "youtubepremium" ? styles.btnYouTube : null) },
            onClick: () => safeTrigger("selectProvider", "ytp")
          },
          tr(ui, "provider_ytp", "YT Premium")
        ),
        React.createElement(
          "button",
          {
            type: "button",
            style: styles.btn,
            onClick: () => safeTrigger("selectProvider", "off")
          },
          tr(ui, "provider_off", "Off")
        )
      )
    ),
    React.createElement(
      "div",
      { style: styles.card },
      React.createElement(
        "div",
        { style: { display: "flex", gap: "12rem", alignItems: "center" } },
        artUrl
          ? React.createElement("img", { src: artUrl, alt: "cover", style: styles.cover })
          : React.createElement(
              "div",
              {
                style: {
                  ...styles.coverFallback,
                  background: provider === "spotify" ? "rgba(29,185,84,0.24)" : provider === "youtubepremium" ? "rgba(255,0,51,0.24)" : "rgba(65,92,118,0.38)"
                }
              },
              provider === "spotify" ? "S" : provider === "youtubepremium" ? "Y" : "♪"
            ),
        React.createElement(
          "div",
          { style: { flex: "1 1 auto", minWidth: 0 } },
          React.createElement(
            "div",
            {
              style: {
                fontSize: "14rem",
                fontWeight: 700,
                lineHeight: "1.25",
                color: "#ffffff",
                wordBreak: "break-word",
                overflow: "hidden",
                maxHeight: "36rem"
              }
            },
            track.title || tr(ui, "nothing_playing", "Nothing playing")
          ),
          React.createElement(
            "div",
            {
              style: {
                fontSize: "11rem",
                color: "#c8ddf2",
                marginTop: "4rem",
                whiteSpace: "nowrap",
                overflow: "hidden",
                textOverflow: "ellipsis"
              }
            },
            track.artist || tr(ui, "select_source_hint", "Pick Spotify or YouTube Premium.")
          ),
          track.album
            ? React.createElement(
                "div",
                {
                  style: {
                    ...styles.muted,
                    marginTop: "2rem",
                    whiteSpace: "nowrap",
                    overflow: "hidden",
                    textOverflow: "ellipsis"
                  }
                },
                track.album
              )
            : null,
          track.source
            ? React.createElement(
                "div",
                { style: { marginTop: "6rem" } },
                React.createElement("span", { style: styles.pill }, track.source)
              )
            : null
        )
      ),
      Number(track.durationMs) > 0
        ? React.createElement(
            "div",
            { style: { marginTop: "10rem" } },
            React.createElement(
              "div",
              { style: { height: "5rem", borderRadius: "4rem", background: "rgba(255,255,255,0.14)", overflow: "hidden" } },
              React.createElement("div", { style: { width: `${progressPct}%`, height: "100%", background: accent } })
            ),
            React.createElement(
              "div",
              { style: { ...styles.row, marginTop: "3rem", fontSize: "9rem", color: "#9eb8d2" } },
              React.createElement("span", null, formatMs(track.progressMs)),
              React.createElement("span", null, formatMs(track.durationMs))
            )
          )
        : null,
      React.createElement(
        "div",
        { style: { display: "flex", gap: "6rem", marginTop: "10rem", flexWrap: "wrap", alignItems: "center" } },
        React.createElement("button", { type: "button", style: styles.btn, onClick: () => safeTrigger("prevTrack") }, tr(ui, "prev", "Prev")),
        React.createElement("button", { type: "button", style: { ...styles.btn, borderColor: accent }, onClick: () => safeTrigger("playPause") }, track.playing ? tr(ui, "pause", "Pause") : tr(ui, "play", "Play")),
        React.createElement("button", { type: "button", style: styles.btn, onClick: () => safeTrigger("nextTrack") }, tr(ui, "next", "Next")),
        React.createElement("button", { type: "button", style: styles.btn, onClick: () => safeTrigger("toggleMute") }, data.muted ? tr(ui, "unmute", "Unmute") : tr(ui, "mute", "Mute"))
      ),
      React.createElement(VolumeBar, { volume: data.volume, muted: !!data.muted, accent, ui })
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
      React.createElement(
        "div",
        { style: styles.row },
        React.createElement("strong", { style: { fontSize: "11rem" } }, "Spotify Web API (PKCE)"),
        React.createElement("span", { style: { ...styles.pill, ...(sp.authenticated ? styles.btnSpotify : null) } }, sp.authenticated ? "Connected" : (sp.localActive ? "App Active" : "Idle"))
      ),
      !sp.hasClientId && !sp.authenticated
        ? React.createElement("div", { style: { ...styles.muted, marginTop: "5rem" } }, tr(ui, "sp_client_id_hint", "Set Spotify Client ID in Options."))
        : null,
      sp.status
        ? React.createElement("div", { style: { fontSize: "10rem", color: "#ffe3a8", marginTop: "4rem" } }, sp.status)
        : null,
      React.createElement(
        "div",
        { style: { display: "flex", gap: "6rem", marginTop: "8rem", flexWrap: "wrap" } },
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
          React.createElement("div", { style: { fontWeight: 700, fontSize: "11rem", marginBottom: "5rem" } }, tr(ui, "sp_devices", "Playback Devices")),
          React.createElement(
            "div",
            { style: { display: "flex", gap: "5rem", flexWrap: "wrap" } },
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
      React.createElement("div", { style: { fontWeight: 700, fontSize: "11rem", marginBottom: "5rem" } }, `${tr(ui, "sp_playlists", "Your Playlists")} (${playlists.length})`),
      playlists.length === 0
        ? React.createElement("div", { style: styles.muted }, tr(ui, "sp_no_playlists", "No playlists loaded yet."))
        : playlists.map((p, i) =>
            React.createElement(
              "div",
              { key: `pl-${i}`, style: { ...styles.row, padding: "5rem 0", borderBottom: "1rem solid rgba(255,255,255,0.08)" } },
              React.createElement(
                "div",
                { style: { minWidth: 0 } },
                React.createElement("div", { style: { fontSize: "11rem", whiteSpace: "nowrap", overflow: "hidden", textOverflow: "ellipsis" } }, p.name || "Playlist"),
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
      React.createElement(
        "div",
        { style: styles.row },
        React.createElement("strong", { style: { fontSize: "11rem" } }, tr(ui, "yt_presets", "YouTube Premium Presets")),
        React.createElement("span", { style: { ...styles.pill, ...(yt.active ? styles.btnYouTube : null) } }, yt.active ? tr(ui, "yt_status_active", "Browser media detected") : "Idle")
      ),
      !yt.active
        ? React.createElement("div", { style: { ...styles.muted, marginTop: "5rem" } }, tr(ui, "yt_status_idle", "No active browser session."))
        : null
    ),
    presets.map((p, i) =>
      React.createElement(
        "div",
        { key: `yt-${i}`, style: { ...styles.card, ...styles.row } },
        React.createElement(
          "div",
          { style: { minWidth: 0, flex: "1 1 auto" } },
          React.createElement("div", { style: { fontSize: "12rem", fontWeight: 600 } }, p.name || `Preset ${p.index}`),
          React.createElement("div", { style: { ...styles.muted, whiteSpace: "nowrap", overflow: "hidden", textOverflow: "ellipsis" } }, p.url || "")
        ),
        React.createElement("button", { type: "button", style: { ...styles.btn, ...styles.btnYouTube, flexShrink: 0 }, onClick: () => safeTrigger("openYouTubePreset", Number(p.index || (i + 1))) }, tr(ui, "yt_switch_open", "Switch & Open"))
      )
    )
  );
}

function EmbeddedStreamingRadioPanel() {
  const payloadText = useValue(payload$);
  const artUrl = useValue(artUrl$);
  const [tab, setTab] = React.useState("now");
  const data = React.useMemo(() => safeParse(payloadText), [payloadText]);
  const ui = data.ui || {};

  let content = React.createElement(NowPlayingTab, { data, ui, artUrl });
  if (tab === "spotify") content = React.createElement(SpotifyTab, { data, ui });
  if (tab === "ytp") content = React.createElement(YouTubeTab, { data, ui });

  const body = Scrollable
    ? React.createElement(Scrollable, { style: styles.scrollArea }, content)
    : React.createElement("div", { style: styles.scrollArea }, content);

  return React.createElement(
    "div",
    {
      className: getStationDetailClass() || undefined,
      style: styles.panel
    },
    React.createElement(
      "div",
      { style: styles.header },
      React.createElement(
        "div",
        { style: { display: "flex", alignItems: "center", minWidth: 0 } },
        React.createElement("div", {
          style: {
            ...styles.statusDot,
            background: data.extConnected ? "#3be082" : "#ffcb6b"
          }
        }),
        React.createElement("div", { style: styles.headerTitle }, tr(ui, "title", "Spotify & YTP Radio"))
      ),
      React.createElement("span", { style: styles.muted }, `v${data.version || "1.1.4"}`)
    ),
    React.createElement(
      "div",
      { style: styles.tabs },
      React.createElement(TabButton, { label: tr(ui, "tab_now", "Now Playing"), active: tab === "now", onClick: () => setTab("now") }),
      React.createElement(TabButton, { label: tr(ui, "tab_spotify", "Spotify"), active: tab === "spotify", onClick: () => setTab("spotify") }),
      React.createElement(TabButton, { label: tr(ui, "tab_ytp", "YT Premium"), active: tab === "ytp", onClick: () => setTab("ytp") })
    ),
    data.toast
      ? React.createElement("div", { style: { fontSize: "10rem", color: "#ffe3a8", marginBottom: "6rem", flexShrink: 0 } }, data.toast)
      : null,
    body
  );
}

const StreamingStationDetailExtension = (Component) => (props) => {
  const selectedNetwork = useValue(radio.selectedNetwork$);
  const selectedStation = useValue(radio.selectedStation$);
  const isStreaming =
    selectedNetwork === "Spotify & YT Premium" ||
    (typeof selectedStation === "string" &&
      (selectedStation.indexOf("Spotify Radio") >= 0 || selectedStation.indexOf("YouTube Premium Radio") >= 0));

  if (!isStreaming) {
    return React.createElement(Component, props);
  }
  return React.createElement(EmbeddedStreamingRadioPanel, null);
};

const register = (moduleRegistry) => {
  moduleRegistry.extend(STATION_DETAIL_MODULE, "StationDetail", StreamingStationDetailExtension);
};

export const hasCSS = false;
export default register;
