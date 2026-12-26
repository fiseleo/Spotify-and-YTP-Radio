const fs = require("fs");
const path = require("path");

const mod = require("../mod.json");
const userDataPath = process.env.CSII_USERDATAPATH;

if (!userDataPath) {
  throw new Error("CSII_USERDATAPATH is not set.");
}

const outputDir = path.resolve(userDataPath, "Mods", mod.id);
const outputPath = path.join(outputDir, "mod.json");
fs.mkdirSync(outputDir, { recursive: true });
fs.copyFileSync(path.resolve(__dirname, "../mod.json"), outputPath);
console.log(`Copied mod.json -> ${outputPath}`);
