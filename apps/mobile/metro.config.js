const { getDefaultConfig } = require('expo/metro-config');
const path = require('node:path');

const config = getDefaultConfig(__dirname);
// The design tokens live outside this package; Metro only bundles what it watches.
config.watchFolders = [path.resolve(__dirname, '../design-tokens')];

// expo-sqlite's web worker imports a .wasm file; without this the web preview fails to bundle.
config.resolver.assetExts.push('wasm');

module.exports = config;
