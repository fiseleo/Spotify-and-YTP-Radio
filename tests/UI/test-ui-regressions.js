const fs = require("fs");
const path = require("path");

function assert(cond, msg) {
  if (!cond) {
    console.error(`FAIL: ${msg}`);
    process.exit(1);
  }
}

const source = fs.readFileSync(path.resolve(__dirname, "../../UI/src/index.js"), "utf8");
assert(source.includes("export const hasCSS = false;"), "Must export hasCSS = false for CS2 1.7");
assert(source.includes("export default register;"), "Must export default register");
assert(source.includes("function tr(ui, key, fallback)"), "Must use tr(ui, key, fallback) helper");
assert(source.includes('safeTrigger("selectProvider"'), "Must trigger selectProvider");
assert(source.includes('safeTrigger("spotifyLogin"'), "Must trigger spotifyLogin");
assert(source.includes('safeTrigger("playSpotifyPlaylist"'), "Must trigger playSpotifyPlaylist");
assert(source.includes('safeTrigger("openYouTubePreset"'), "Must trigger openYouTubePreset");
assert(source.includes('right: "86rem"'), "SYR button must sit clear of MS2 button");

console.log("UI regression checks passed.");
